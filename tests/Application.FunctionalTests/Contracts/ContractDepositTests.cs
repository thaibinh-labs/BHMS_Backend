using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Contracts;

/// <summary>Slice C: record and void a deposit, the term lock and the Property list (AC-MG03-003, AC-MG03-007).</summary>
public sealed class ContractDepositTests : TestBase
{
    private const long Agreed = 3_000_000;

    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/contracts";

    private static readonly DateOnly s_start = new(2026, 12, 1);

    private sealed record Arranged(
        Guid Owner,
        Property Property,
        string Manager,
        string Cashier,
        Guid RoomId,
        Guid HolderId,
        Guid ContractId
    );

    private static async Task<Arranged> ArrangeAsync(
        string code,
        long? agreed = Agreed,
        Guid? existingOwner = null
    )
    {
        var owner = existingOwner ?? await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var cashier = await StaffAsync(
            owner,
            $"{code}-csh@local",
            property,
            Roles.CashierAccountant
        );
        var roomEntity = Room.Create(
            property.Id,
            null,
            null,
            "R101",
            "Studio",
            null,
            Money.Create(100),
            2,
            RoomStatus.Available
        );
        await TestApp.AddAsync(roomEntity);
        var holder = await CreateIdAsync(
            manager,
            property.Id,
            new { fullName = "Nguyễn Văn An", phone = "0901 234 567" }
        );
        var contractId = await NewContractAsync(
            manager,
            property.Id,
            roomEntity.Id,
            holder,
            agreed
        );
        return new Arranged(owner, property, manager, cashier, roomEntity.Id, holder, contractId);
    }

    private static async Task<Guid> NewContractAsync(
        string token,
        Guid propertyId,
        Guid roomId,
        Guid holderId,
        long? agreed
    )
    {
        using var created = await TenantTestSupport.CreateAsync(
            token,
            propertyId,
            new
            {
                roomId,
                startDate = s_start,
                primaryContractHolderTenantId = holderId,
                billingDay = 5,
                chargeStartBasis = "contract_start",
                agreedDepositAmount = agreed,
            },
            null,
            true,
            Route(propertyId)
        );
        var text = await created.Content.ReadAsStringAsync();
        created.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }

    private static object Cash(
        long amount = Agreed,
        DateOnly? on = null,
        string? reference = null
    ) =>
        new
        {
            amount,
            collectedOn = on ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)),
            method = "cash",
            reference,
        };

    private static Task<HttpResponseMessage> RecordAsync(
        string token,
        Guid propertyId,
        Guid contractId,
        object body,
        string? key = null
    ) =>
        TenantTestSupport.CreateAsync(
            token,
            propertyId,
            body,
            key,
            true,
            $"{Route(propertyId)}/{contractId:D}/deposits"
        );

    private static async Task<Guid> RecordOkAsync(
        string token,
        Guid propertyId,
        Guid contractId,
        object? body = null
    )
    {
        using var response = await RecordAsync(token, propertyId, contractId, body ?? Cash());
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> VoidAsync(
        string token,
        Guid propertyId,
        Guid contractId,
        Guid depositId,
        string? reason
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Route(propertyId)}/{contractId:D}/deposits/{depositId:D}/void",
            new { reason }
        );

    private static async Task<JsonDocument> DetailAsync(string token, Guid propertyId, Guid id)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Route(propertyId)}/{id:D}"
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }

    private static async Task<JsonDocument> ListAsync(string token, Guid propertyId, object body)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{propertyId:D}/deposits/search",
            body
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }

    private static object Replace(
        Arranged setup,
        uint version,
        long rent = 100,
        long? agreed = Agreed,
        Guid? room = null,
        string? note = null
    ) =>
        new
        {
            roomId = room ?? setup.RoomId,
            startDate = s_start,
            plannedEndDate = (DateOnly?)null,
            rentAmount = rent,
            billingDay = 5,
            chargeStartBasis = "contract_start",
            agreedDepositAmount = agreed,
            textTerms = (string?)null,
            note,
            version,
        };

    private static async Task<uint> VersionAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await DetailAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    [Test]
    public async Task ACashierShouldRecordTheAgreedDepositAndTheContractShowsItAndLocksItsTerms()
    {
        var setup = await ArrangeAsync("DEP-REC");

        var id = await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId);

        using var detail = await DetailAsync(setup.Cashier, setup.Property.Id, setup.ContractId);
        detail.RootElement.GetProperty("termsLocked").GetBoolean().ShouldBeTrue();
        var deposits = detail.RootElement.GetProperty("deposits");
        deposits.GetArrayLength().ShouldBe(1);
        deposits[0].GetProperty("id").GetGuid().ShouldBe(id);
        deposits[0].GetProperty("amount").GetInt64().ShouldBe(Agreed);
        deposits[0].GetProperty("status").GetString().ShouldBe("collected");
        deposits[0].GetProperty("method").GetString().ShouldBe("cash");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.RecordContractDeposit
        );
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.ChangesJson.ShouldContain("cash");
        audit.ChangesJson.ShouldNotContain(Agreed.ToString());
    }

    [Test]
    public async Task RecordShouldRequireTheExactAmountAReferenceForBankTransferAndAPastDate()
    {
        var setup = await ArrangeAsync("DEP-VAL");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

        foreach (
            var (body, field) in new (object, string)[]
            {
                (Cash(Agreed - 1), "Amount"),
                (Cash(Agreed + 1), "Amount"),
                (Cash(0), "Amount"),
                (Cash(on: today.AddDays(2)), "CollectedOn"),
                (
                    new
                    {
                        amount = Agreed,
                        collectedOn = today,
                        method = "bank_transfer",
                        reference = (string?)null,
                    },
                    "Reference"
                ),
                (
                    new
                    {
                        amount = Agreed,
                        collectedOn = today,
                        method = "bank_transfer",
                        reference = "   ",
                    },
                    "Reference"
                ),
                (
                    new
                    {
                        amount = Agreed,
                        collectedOn = today,
                        method = "card",
                        reference = (string?)null,
                    },
                    "Method"
                ),
            }
        )
        {
            using var response = await RecordAsync(
                setup.Cashier,
                setup.Property.Id,
                setup.ContractId,
                body
            );
            using var problem = await ProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "validation_failed"
            );
            problem.RootElement.GetProperty("errors").ToString().ShouldContain(field);
        }
        using var detail = await DetailAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        detail.RootElement.GetProperty("deposits").GetArrayLength().ShouldBe(0);

        using var bank = await RecordAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            new
            {
                amount = Agreed,
                collectedOn = today,
                method = "bank_transfer",
                reference = "FT26-0001",
            }
        );
        bank.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Test]
    public async Task RecordShouldBeRefusedWhenNoDepositIsAgreedOrTheTermIsNotSet()
    {
        var zero = await ArrangeAsync("DEP-ZERO", agreed: 0);
        using var none = await RecordAsync(zero.Cashier, zero.Property.Id, zero.ContractId, Cash());
        (await ProblemAsync(none, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();

        var unset = await ArrangeAsync("DEP-UNSET", agreed: null, existingOwner: zero.Owner);
        using var missing = await RecordAsync(
            unset.Cashier,
            unset.Property.Id,
            unset.ContractId,
            Cash()
        );
        (await ProblemAsync(missing, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task OnlyOneLiveDepositShouldExistEvenWhenRecordedConcurrently()
    {
        var setup = await ArrangeAsync("DEP-RACE");

        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ =>
                    RecordAsync(setup.Cashier, setup.Property.Id, setup.ContractId, Cash())
                )
        );

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses
            .Where(response => response.StatusCode != HttpStatusCode.Created)
            .ShouldAllBe(response => response.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in responses)
        {
            response.Dispose();
        }
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.ContractDeposits.CountAsync()).ShouldBe(1);
    }

    [Test]
    public async Task ASecondDepositShouldBeRefusedAndTheSameKeyShouldReplay()
    {
        var setup = await ArrangeAsync("DEP-DUP");
        var key = Guid.NewGuid().ToString("D");
        using var first = await RecordAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            Cash(),
            key
        );
        using var replay = await RecordAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            Cash(),
            key
        );

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await replay.Content.ReadAsStringAsync()).ShouldBe(
            await first.Content.ReadAsStringAsync()
        );
        using var second = await RecordAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            Cash()
        );
        (await ProblemAsync(second, HttpStatusCode.Conflict, "duplicate_resource")).Dispose();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.ContractDeposits.CountAsync()).ShouldBe(1);
    }

    [Test]
    public async Task ADepositShouldLockRentDepositRoomAndParticipantsUntilVoided()
    {
        var setup = await ArrangeAsync("DEP-LOCK");
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId);
        version = await VersionAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        var otherRoom = Room.Create(
            setup.Property.Id,
            null,
            null,
            "R102",
            "Studio",
            null,
            Money.Create(1),
            2,
            RoomStatus.Available
        );
        await TestApp.AddAsync(otherRoom);

        using var locked = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}",
            Replace(setup, version, rent: 999, agreed: 1, room: otherRoom.Id)
        );
        using var problem = await ProblemAsync(
            locked,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        var errors = problem.RootElement.GetProperty("errors").ToString();
        errors.ShouldContain("RoomId");
        errors.ShouldContain("RentAmount");
        errors.ShouldContain("AgreedDepositAmount");

        // The other fields stay editable.
        using var note = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}",
            Replace(setup, version, note: "Ghi chú")
        );
        note.StatusCode.ShouldBe(HttpStatusCode.OK, await note.Content.ReadAsStringAsync());
        version = await VersionAsync(setup.Manager, setup.Property.Id, setup.ContractId);

        var newcomer = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Trần Thị Bình", phone = "0900 111 222" }
        );
        using var participants = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}/participants",
            new
            {
                primaryContractHolderTenantId = setup.HolderId,
                coTenantIds = new[] { newcomer },
                occupants = Array.Empty<object>(),
                version,
            }
        );
        using var participantsProblem = await ProblemAsync(
            participants,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        participantsProblem
            .RootElement.GetProperty("errors")
            .ToString()
            .ShouldContain("Participants");

        // Saving the same participants is not a change, so it is not refused.
        using var same = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}/participants",
            new
            {
                primaryContractHolderTenantId = setup.HolderId,
                coTenantIds = Array.Empty<Guid>(),
                occupants = Array.Empty<object>(),
                version,
            }
        );
        same.StatusCode.ShouldBe(HttpStatusCode.OK, await same.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task VoidShouldKeepTheRecordFreeTheTermsAndAllowTheCorrectDeposit()
    {
        // AC-MG03-007, the part before activation.
        var setup = await ArrangeAsync("DEP-VOID");
        var wrong = await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId);

        using var noReason = await VoidAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            wrong,
            "  "
        );
        noReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var voided = await VoidAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            wrong,
            " Ghi nhầm phương thức "
        );
        var text = await voided.Content.ReadAsStringAsync();
        voided.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        JsonDocument.Parse(text).RootElement.GetProperty("status").GetString().ShouldBe("voided");
        using var again = await VoidAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            wrong,
            "Lại"
        );
        (await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var missing = await VoidAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            Guid.NewGuid(),
            "Không có"
        );
        (await ProblemAsync(missing, HttpStatusCode.NotFound, "resource_not_found")).Dispose();

        using var afterVoid = await DetailAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        afterVoid.RootElement.GetProperty("termsLocked").GetBoolean().ShouldBeFalse();
        var kept = afterVoid.RootElement.GetProperty("deposits")[0];
        kept.GetProperty("status").GetString().ShouldBe("voided");
        kept.GetProperty("voidReason").GetString().ShouldBe("Ghi nhầm phương thức");
        kept.GetProperty("amount").GetInt64().ShouldBe(Agreed);

        var version = afterVoid.RootElement.GetProperty("version").GetUInt32();
        using var edit = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}",
            Replace(setup, version, rent: 200, agreed: 4_000_000)
        );
        edit.StatusCode.ShouldBe(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync());
        await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId, Cash(4_000_000));

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.VoidContractDeposit && item.Outcome == AuditOutcome.Succeeded
        );
        audit.BusinessReason.ShouldBe("Ghi nhầm phương thức");
        (await db.ContractDeposits.CountAsync()).ShouldBe(2);
    }

    [Test]
    public async Task ADepositShouldBeRecordedAndVoidedOnAPendingContractToo()
    {
        var setup = await ArrangeAsync("DEP-PEND");
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        using var submitted = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}/submit",
            new { version }
        );
        submitted.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            await submitted.Content.ReadAsStringAsync()
        );

        var id = await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId);
        using var voided = await VoidAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            id,
            "Nhầm"
        );

        voided.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task ACashierShouldSeeDepositsButNotParticipantsAndAnotherPropertyIsHidden()
    {
        var setup = await ArrangeAsync("DEP-SCOPE");
        var other = await ArrangeAsync("DEP-SCOPE2", existingOwner: setup.Owner);
        var mine = await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId);
        await RecordOkAsync(other.Cashier, other.Property.Id, other.ContractId);

        using var all = await ListAsync(setup.Cashier, setup.Property.Id, new { });
        all.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        var row = all.RootElement.GetProperty("items")[0];
        row.GetProperty("id").GetGuid().ShouldBe(mine);
        row.GetProperty("contractCode").GetString().ShouldBe("HD-DEP-SCOPE-0001");
        row.GetProperty("roomCode").GetString().ShouldBe("R101");
        using var cashierDetail = await DetailAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId
        );
        cashierDetail.RootElement.TryGetProperty("members", out _).ShouldBeFalse();
        cashierDetail.RootElement.GetProperty("deposits").GetArrayLength().ShouldBe(1);

        using var foreign = await HierarchyTestSupport.SendAsync(
            other.Manager,
            HttpMethod.Post,
            $"/api/v1/properties/{setup.Property.Id:D}/deposits/search",
            new { }
        );
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task TheDepositListShouldFilterByStatusMethodDateAndContract()
    {
        var setup = await ArrangeAsync("DEP-FILT");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var first = await RecordOkAsync(
            setup.Cashier,
            setup.Property.Id,
            setup.ContractId,
            new
            {
                amount = Agreed,
                collectedOn = today.AddDays(-10),
                method = "bank_transfer",
                reference = "FT-1",
            }
        );
        using (
            var voided = await VoidAsync(
                setup.Cashier,
                setup.Property.Id,
                setup.ContractId,
                first,
                "Nhầm"
            )
        )
        {
            voided.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        await RecordOkAsync(setup.Cashier, setup.Property.Id, setup.ContractId, Cash(on: today));

        using var all = await ListAsync(setup.Manager, setup.Property.Id, new { });
        all.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(2);
        all.RootElement.GetProperty("items")[0]
            .GetProperty("status")
            .GetString()
            .ShouldBe("collected");
        using var voidedOnly = await ListAsync(
            setup.Manager,
            setup.Property.Id,
            new { status = "voided" }
        );
        voidedOnly.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        voidedOnly
            .RootElement.GetProperty("items")[0]
            .GetProperty("voidReason")
            .GetString()
            .ShouldBe("Nhầm");
        using var bank = await ListAsync(
            setup.Manager,
            setup.Property.Id,
            new { method = "bank_transfer" }
        );
        bank.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        using var recent = await ListAsync(
            setup.Manager,
            setup.Property.Id,
            new { collectedFrom = today.AddDays(-1) }
        );
        recent.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        using var byContract = await ListAsync(
            setup.Manager,
            setup.Property.Id,
            new { contractId = setup.ContractId }
        );
        byContract.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(2);
        using var otherContract = await ListAsync(
            setup.Manager,
            setup.Property.Id,
            new { contractId = Guid.NewGuid() }
        );
        otherContract.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
    }
}
