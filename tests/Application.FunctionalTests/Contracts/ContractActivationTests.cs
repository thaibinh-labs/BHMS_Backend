using System.Net;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Contracts.Commands.ActivateContract;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Contracts;

public sealed class ContractActivationTests : TestBase
{
    private const long Agreed = 3_000_000;
    private static readonly DateOnly s_start = new(2026, 11, 1);

    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/contracts";

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private sealed record Setup(
        Guid Owner,
        Property Property,
        string Manager,
        string Cashier,
        Guid RoomId
    );

    private sealed record Pending(Guid ContractId, Guid HolderId, Guid RoommateId, uint Version);

    private static async Task<Setup> ArrangeAsync(string code, int capacity = 2)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var cashier = await StaffAsync(
            owner,
            $"{code}-csh@local",
            property,
            Roles.CashierAccountant
        );
        var room = await AddRoomAsync(property.Id, "R101", capacity);
        return new Setup(owner, property, manager, cashier, room);
    }

    private static async Task<Guid> AddRoomAsync(Guid propertyId, string code, int capacity = 2)
    {
        var room = Room.Create(
            propertyId,
            null,
            null,
            code,
            "Studio",
            null,
            Money.Create(100),
            capacity,
            RoomStatus.Available
        );
        await TestApp.AddAsync(room);
        return room.Id;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        Setup setup,
        string path,
        object? body = null
    ) =>
        await HierarchyTestSupport.SendAsync(
            token,
            method,
            $"{Route(setup.Property.Id)}{path}",
            body
        );

    private static async Task<JsonDocument> ReadAsync(
        HttpResponseMessage response,
        HttpStatusCode expected
    )
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(expected, text);
        return JsonDocument.Parse(text);
    }

    private static async Task<uint> VersionOfAsync(
        HttpResponseMessage response,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var json = await ReadAsync(response, expected);
        return json.RootElement.GetProperty("version").GetUInt32();
    }

    private static async Task<JsonDocument> DetailAsync(string token, Setup setup, Guid contractId)
    {
        using var response = await SendAsync(token, HttpMethod.Get, setup, $"/{contractId:D}");
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    /// <summary>A contract with terms, two planned Occupants, the deposit recorded and submitted.</summary>
    private static async Task<Pending> PendingAsync(
        Setup setup,
        Guid? roomId = null,
        string holderName = "Nguyễn Văn An",
        string roommateName = "Trần Thị Bình",
        bool withDeposit = true,
        bool withOccupants = true
    )
    {
        var holder = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = holderName, phone = "0901 234 567" }
        );
        var roommate = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = roommateName, phone = "0900 111 222" }
        );
        using var created = await TenantTestSupport.CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                roomId = roomId ?? setup.RoomId,
                startDate = s_start,
                primaryContractHolderTenantId = holder,
                billingDay = 5,
                chargeStartBasis = "contract_start",
                agreedDepositAmount = Agreed,
            },
            null,
            true,
            Route(setup.Property.Id)
        );
        using var createdJson = await ReadAsync(created, HttpStatusCode.Created);
        var contractId = createdJson.RootElement.GetProperty("id").GetGuid();
        var version = createdJson.RootElement.GetProperty("version").GetUInt32();
        if (withOccupants)
        {
            using var saved = await SendAsync(
                setup.Manager,
                HttpMethod.Put,
                setup,
                $"/{contractId:D}/participants",
                new
                {
                    primaryContractHolderTenantId = holder,
                    coTenantIds = Array.Empty<Guid>(),
                    occupants = new[] { new { tenantId = holder }, new { tenantId = roommate } },
                    version,
                }
            );
            version = await VersionOfAsync(saved);
        }
        if (withDeposit)
        {
            using var deposit = await TenantTestSupport.CreateAsync(
                setup.Cashier,
                setup.Property.Id,
                new
                {
                    amount = Agreed,
                    collectedOn = Today,
                    method = "cash",
                    reference = (string?)null,
                },
                null,
                true,
                $"{Route(setup.Property.Id)}/{contractId:D}/deposits"
            );
            deposit.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                await deposit.Content.ReadAsStringAsync()
            );
        }
        using var submitted = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{contractId:D}/submit",
            new { version }
        );
        version = await VersionOfAsync(submitted);
        return new Pending(contractId, holder, roommate, version);
    }

    private static Task<HttpResponseMessage> ActivateAsync(
        string token,
        Setup setup,
        Pending contract,
        DateOnly? signedOn = null,
        DateOnly? moveIn = null,
        uint? version = null
    ) =>
        SendAsync(
            token,
            HttpMethod.Post,
            setup,
            $"/{contract.ContractId:D}/activate",
            new
            {
                signedOn = signedOn ?? s_start,
                moveInDate = moveIn,
                version = version ?? contract.Version,
            }
        );

    private static async Task<string> RoomStatusAsync(Guid roomId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (
            await db.Rooms.AsNoTracking().SingleAsync(room => room.Id == roomId)
        ).Status.ToCanonicalValue();
    }

    [Test]
    public async Task ActivationWithoutMoveInShouldHoldTheDepositAndWaitForTheRoom()
    {
        var setup = await ArrangeAsync("ACT-WAIT");
        var pending = await PendingAsync(setup);

        using var response = await ActivateAsync(
            setup.Manager,
            setup,
            pending,
            signedOn: s_start.AddDays(2)
        );

        using var body = await ReadAsync(response, HttpStatusCode.OK);
        body.RootElement.GetProperty("status").GetString().ShouldBe("active");
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("pending_move_in");
        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail
            .RootElement.GetProperty("signedOn")
            .GetString()
            .ShouldBe(s_start.AddDays(2).ToString("yyyy-MM-dd"));
        detail.RootElement.GetProperty("signedAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        detail.RootElement.GetProperty("movedInOn").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.RootElement.GetProperty("roomStatus").GetString().ShouldBe("pending_move_in");
        detail
            .RootElement.GetProperty("deposits")[0]
            .GetProperty("status")
            .GetString()
            .ShouldBe("held");
        detail
            .RootElement.GetProperty("occupants")
            .EnumerateArray()
            .Select(stay => stay.GetProperty("status").GetString())
            .ShouldAllBe(status => status == "planned");
        detail.RootElement.GetProperty("activationBlockers").GetArrayLength().ShouldBe(0);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.ActivateContract
                && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
    }

    [Test]
    public async Task ActivationWithMoveInShouldOccupyTheRoomAndStartEveryStay()
    {
        var setup = await ArrangeAsync("ACT-NOW");
        var pending = await PendingAsync(setup);
        var moveIn = s_start.AddDays(3);

        using var response = await ActivateAsync(setup.Manager, setup, pending, moveIn: moveIn);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");
        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail
            .RootElement.GetProperty("movedInOn")
            .GetString()
            .ShouldBe(moveIn.ToString("yyyy-MM-dd"));
        detail.RootElement.GetProperty("occupantCount").GetInt32().ShouldBe(2);
        var stays = detail.RootElement.GetProperty("occupants").EnumerateArray().ToList();
        stays.ShouldAllBe(stay => stay.GetProperty("status").GetString() == "active");
        stays.ShouldAllBe(stay =>
            stay.GetProperty("startDate").GetString() == moveIn.ToString("yyyy-MM-dd")
        );
    }

    [Test]
    public async Task MoveInCanBeConfirmedLaterForEveryoneAtOnce()
    {
        var setup = await ArrangeAsync("ACT-LATE");
        var pending = await PendingAsync(setup);
        using var activated = await ActivateAsync(setup.Manager, setup, pending);
        var version = await VersionOfAsync(activated);
        var moveIn = s_start.AddDays(4);

        using var response = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/move-in",
            new { moveInDate = moveIn, version }
        );

        var next = await VersionOfAsync(response);
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");
        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail
            .RootElement.GetProperty("occupants")
            .EnumerateArray()
            .ShouldAllBe(stay => stay.GetProperty("status").GetString() == "active");
        using var again = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/move-in",
            new { moveInDate = moveIn, version = next }
        );
        (await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task MoveInShouldRejectAFutureDayADayBeforeTheStartAndAnUnactivatedContract()
    {
        var setup = await ArrangeAsync("ACT-MI");
        var pending = await PendingAsync(setup);
        using var early = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/move-in",
            new { moveInDate = Today, version = pending.Version }
        );
        (await ProblemAsync(early, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var activated = await ActivateAsync(setup.Manager, setup, pending);
        var version = await VersionOfAsync(activated);

        foreach (var day in new[] { Today.AddDays(1), s_start.AddDays(-1) })
        {
            using var response = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup,
                $"/{pending.ContractId:D}/move-in",
                new { moveInDate = day, version }
            );
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
    }

    [Test]
    public async Task ActivationShouldValidateTheSignedAndMoveInDates()
    {
        var setup = await ArrangeAsync("ACT-DATE");
        var pending = await PendingAsync(setup);

        foreach (
            var (signed, moveIn, field) in new (DateOnly, DateOnly?, string)[]
            {
                (Today.AddDays(1), null, "SignedOn"),
                (s_start.AddDays(-1), null, "SignedOn"),
                (s_start, Today.AddDays(1), "MoveInDate"),
                (s_start, s_start.AddDays(-1), "MoveInDate"),
            }
        )
        {
            using var response = await ActivateAsync(setup.Manager, setup, pending, signed, moveIn);
            using var problem = await ProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "validation_failed"
            );
            problem.RootElement.GetProperty("errors").ToString().ShouldContain(field);
        }
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        // Today is a valid signed date and a valid move-in day.
        using var ok = await ActivateAsync(setup.Manager, setup, pending, Today, Today);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task TheDetailShouldNameEveryBlockerAndActivationShouldRefuseWhileAnyRemains()
    {
        var setup = await ArrangeAsync("ACT-BLOCK");
        var pending = await PendingAsync(setup, withDeposit: false, withOccupants: false);

        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail
            .RootElement.GetProperty("activationBlockers")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(["deposit_required", "no_occupants"]);
        using var refused = await ActivateAsync(setup.Manager, setup, pending);
        (await ProblemAsync(refused, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        using var cashierView = await DetailAsync(setup.Cashier, setup, pending.ContractId);
        cashierView.RootElement.GetProperty("activationBlockers").GetArrayLength().ShouldBe(2);
    }

    [Test]
    public async Task ADraftShouldListTheSameBlockersSoTheEditorCanShowThemBeforeSubmit()
    {
        var setup = await ArrangeAsync("ACT-DRAFT");
        var pending = await PendingAsync(setup, withDeposit: false, withOccupants: false);
        using var revised = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/revise",
            new { version = pending.Version }
        );
        revised.StatusCode.ShouldBe(HttpStatusCode.OK, await revised.Content.ReadAsStringAsync());

        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail.RootElement.GetProperty("status").GetString().ShouldBe("draft");
        detail
            .RootElement.GetProperty("activationBlockers")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(["deposit_required", "no_occupants"]);
    }

    [Test]
    public async Task ActivationShouldRefuseAMissingOccupantWithAFieldError()
    {
        var setup = await ArrangeAsync("ACT-OCC");
        var pending = await PendingAsync(setup, withOccupants: false);

        using var response = await ActivateAsync(setup.Manager, setup, pending);

        using var problem = await ProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        problem.RootElement.GetProperty("errors").ToString().ShouldContain("Occupants");
    }

    [Test]
    public async Task ActivationShouldRecheckTheRoomAndTheParticipantsAtTheMoment()
    {
        var setup = await ArrangeAsync("ACT-RECHK");
        var pending = await PendingAsync(setup);
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tenant = await db.Tenants.SingleAsync(row => row.Id == pending.RoommateId);
            typeof(Tenant)
                .GetProperty(nameof(Tenant.Status))!
                .SetValue(tenant, TenantStatus.Inactive);
            await db.SaveChangesAsync();
        }

        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail
            .RootElement.GetProperty("activationBlockers")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(["participant_not_eligible"]);
        using var inactive = await ActivateAsync(setup.Manager, setup, pending);
        using var problem = await ProblemAsync(
            inactive,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        problem.RootElement.GetProperty("errors").ToString().ShouldContain("Occupants");

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tenant = await db.Tenants.SingleAsync(row => row.Id == pending.RoommateId);
            typeof(Tenant)
                .GetProperty(nameof(Tenant.Status))!
                .SetValue(tenant, TenantStatus.Active);
            var room = await db.Rooms.SingleAsync(row => row.Id == setup.RoomId);
            room.Deactivate();
            await db.SaveChangesAsync();
        }
        using var roomGone = await ActivateAsync(setup.Manager, setup, pending);
        (await ProblemAsync(roomGone, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ActivationShouldRejectAStaleVersionAndAContractThatIsNotPending()
    {
        var setup = await ArrangeAsync("ACT-STATE");
        var pending = await PendingAsync(setup);

        using var stale = await ActivateAsync(
            setup.Manager,
            setup,
            pending,
            version: pending.Version + 100
        );
        (await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict")).Dispose();
        using var first = await ActivateAsync(setup.Manager, setup, pending);
        var version = await VersionOfAsync(first);
        using var second = await ActivateAsync(setup.Manager, setup, pending, version: version);
        (await ProblemAsync(second, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ACashierShouldNotActivateOrConfirmMoveIn()
    {
        var setup = await ArrangeAsync("ACT-CSH");
        var pending = await PendingAsync(setup);

        using var activate = await ActivateAsync(setup.Cashier, setup, pending);
        using var moveIn = await SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/move-in",
            new { moveInDate = Today, version = pending.Version }
        );

        activate.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        moveIn.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
    }

    [Test]
    public async Task ActiveTermsDepositAndParticipantsShouldStayLocked()
    {
        var setup = await ArrangeAsync("ACT-LOCK");
        var pending = await PendingAsync(setup);
        using var activated = await ActivateAsync(setup.Manager, setup, pending);
        var version = await VersionOfAsync(activated);
        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        var deposit = detail.RootElement.GetProperty("deposits")[0].GetProperty("id").GetGuid();

        using var edit = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup,
            $"/{pending.ContractId:D}",
            new
            {
                roomId = setup.RoomId,
                startDate = s_start,
                plannedEndDate = (DateOnly?)null,
                rentAmount = 1,
                billingDay = 5,
                chargeStartBasis = "contract_start",
                agreedDepositAmount = Agreed,
                textTerms = (string?)null,
                note = (string?)null,
                version,
            }
        );
        (await ProblemAsync(edit, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var participants = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup,
            $"/{pending.ContractId:D}/participants",
            new
            {
                primaryContractHolderTenantId = pending.HolderId,
                coTenantIds = Array.Empty<Guid>(),
                occupants = new[] { new { tenantId = pending.HolderId } },
                version,
            }
        );
        (await ProblemAsync(participants, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var voided = await HierarchyTestSupport.SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            $"{Route(setup.Property.Id)}/{pending.ContractId:D}/deposits/{deposit:D}/void",
            new { reason = "Nhầm" }
        );
        (await ProblemAsync(voided, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task TwoContractsActivatedTogetherShouldLeaveExactlyOneWinner()
    {
        var setup = await ArrangeAsync("ACT-RACE");
        var first = await PendingAsync(setup, holderName: "Người Một", roommateName: "Người Hai");
        var second = await PendingAsync(setup, holderName: "Người Ba", roommateName: "Người Bốn");

        var responses = await Task.WhenAll(
            ActivateAsync(setup.Manager, setup, first),
            ActivateAsync(setup.Manager, setup, second)
        );

        responses.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        var loser = responses.Single(response => response.StatusCode != HttpStatusCode.OK);
        loser.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        foreach (var response in responses)
        {
            response.Dispose();
        }
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contracts = await db.Contracts.AsNoTracking().ToListAsync();
        contracts.Count(contract => contract.Status == ContractStatus.Active).ShouldBe(1);
        contracts.Count(contract => contract.Status == ContractStatus.PendingSignature).ShouldBe(1);
        var winnerId = contracts.Single(contract => contract.Status == ContractStatus.Active).Id;
        var loserId = contracts
            .Single(contract => contract.Status == ContractStatus.PendingSignature)
            .Id;
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("pending_move_in");
        // The loser changed nothing: its deposit is still collected and its stays still planned.
        (
            await db
                .ContractDeposits.AsNoTracking()
                .SingleAsync(deposit => deposit.ContractId == loserId)
        ).Status.ShouldBe(DepositStatus.Collected);
        (
            await db
                .ContractDeposits.AsNoTracking()
                .SingleAsync(deposit => deposit.ContractId == winnerId)
        ).Status.ShouldBe(DepositStatus.Held);
        (
            await db
                .Occupancies.AsNoTracking()
                .Where(stay => stay.ContractId == loserId)
                .ToListAsync()
        ).ShouldAllBe(stay => stay.Status == OccupancyStatus.Planned);
    }

    [Test]
    public async Task AFailureAfterTheWritesShouldLeaveEveryEntityUntouched()
    {
        // The Contract, deposit, stays and Room commit together or not at all.
        var setup = await ArrangeAsync("ACT-ATOM");
        var pending = await PendingAsync(setup);
        // The handler runs as the current test user, so make it a manager of this Property.
        await StaffAsync(setup.Owner, "act-atom-last@local", setup.Property, Roles.Manager);
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var s = scope.ServiceProvider;
            var context = new HierarchyTestSupport.FailAfterSaveContext(
                s.GetRequiredService<IApplicationDbContext>()
            );
            var handler = new ActivateContractCommandHandler(
                context,
                s.GetRequiredService<IMapper>(),
                s.GetRequiredService<IUser>(),
                s.GetRequiredService<IAccessService>(),
                s.GetRequiredService<IAuditService>(),
                s.GetRequiredService<IDatabaseExceptionClassifier>(),
                s.GetRequiredService<TimeProvider>(),
                new MutationExecutor(
                    context,
                    s.GetRequiredService<IDatabaseExceptionClassifier>(),
                    s.GetRequiredService<IAuditService>()
                )
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new ActivateContractCommand(
                        setup.Property.Id,
                        pending.ContractId,
                        s_start,
                        Today,
                        pending.Version
                    ),
                    CancellationToken.None
                )
            );
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Contracts.AsNoTracking().SingleAsync()).Status.ShouldBe(
            ContractStatus.PendingSignature
        );
        (await db.ContractDeposits.AsNoTracking().SingleAsync()).Status.ShouldBe(
            DepositStatus.Collected
        );
        (await db.Occupancies.AsNoTracking().ToListAsync()).ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Planned
        );
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.ActivateContract
                && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(0);
    }
}
