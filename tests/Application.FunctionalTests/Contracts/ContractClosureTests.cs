using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Contracts.Commands.CloseContract;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Contracts.ContractFlow;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Contracts;

/// <summary>Slice F: cancel before activation and administrative closure (AC-MG03-005, 006, 008, AC-MG02-006, 015, 016).</summary>
public sealed class ContractClosureTests : TestBase
{
    private static Task<HttpResponseMessage> CancelAsync(
        string token,
        Setup setup,
        Guid contractId,
        uint version,
        string? reason = "Khách đổi ý"
    ) =>
        SendAsync(
            token,
            HttpMethod.Post,
            setup,
            $"/{contractId:D}/cancel",
            new { reason, version }
        );

    private static Task<HttpResponseMessage> CloseAsync(
        string token,
        Setup setup,
        Pending contract,
        DateOnly? endDate = null,
        string target = "available",
        string? reason = "Hết thuê",
        uint? version = null
    ) =>
        SendAsync(
            token,
            HttpMethod.Post,
            setup,
            $"/{contract.ContractId:D}/close",
            new
            {
                actualEndDate = endDate ?? Today,
                roomTarget = target,
                reason,
                version = version ?? contract.Version,
            }
        );

    [Test]
    public async Task CancelShouldKeepADraftWithItsReasonCancelItsStaysAndLeaveTheRoomAlone()
    {
        // AC-MG03-005, the cancellable half.
        var setup = await ArrangeAsync("CAN-DRAFT");
        var draft = await DraftAsync(setup, withDeposit: false);
        var version = await CurrentVersionAsync(setup.Manager, setup, draft.ContractId);

        using var response = await CancelAsync(
            setup.Manager,
            setup,
            draft.ContractId,
            version,
            " Khách đổi ý "
        );

        using var body = await ReadAsync(response, HttpStatusCode.OK);
        body.RootElement.GetProperty("status").GetString().ShouldBe("cancelled");
        using var detail = await DetailAsync(setup.Manager, setup, draft.ContractId);
        detail.RootElement.GetProperty("cancelReason").GetString().ShouldBe("Khách đổi ý");
        detail.RootElement.GetProperty("cancelledAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        detail
            .RootElement.GetProperty("occupants")
            .EnumerateArray()
            .ShouldAllBe(stay => stay.GetProperty("status").GetString() == "cancelled");
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CancelContract && item.Outcome == AuditOutcome.Succeeded
        );
        audit.BusinessReason.ShouldBe("Khách đổi ý");
    }

    [Test]
    public async Task APendingContractCanBeCancelledToo()
    {
        var setup = await ArrangeAsync("CAN-PEND");
        var pending = await PendingAsync(setup, withDeposit: false);

        using var response = await CancelAsync(
            setup.Manager,
            setup,
            pending.ContractId,
            pending.Version
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var again = await CancelAsync(
            setup.Manager,
            setup,
            pending.ContractId,
            await CurrentVersionAsync(setup.Manager, setup, pending.ContractId)
        );
        (await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ADepositShouldBlockCancelUntilItIsVoidedAndThenTheTenantLinkCanEnd()
    {
        // AC-MG03-005 with the deposit rule, and AC-MG02-016, the cancelled half.
        var setup = await ArrangeAsync("CAN-DEP");
        var other = await HierarchyTestSupport.AddPropertyAsync("CAN-DEP2");
        var holder = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Nguyễn Văn An", phone = "0901 234 567" }
        );
        var roommate = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Trần Thị Bình", phone = "0900 111 222" }
        );
        var ownerToken = await HierarchyTestSupport.TokenAsync(setup.Owner);
        using (
            var linked = await HierarchyTestSupport.SendAsync(
                ownerToken,
                HttpMethod.Post,
                $"{TenantTestSupport.Route(other.Id)}/{roommate:D}/link",
                new
                {
                    version = await TenantVersionAsync(setup.Manager, setup.Property.Id, roommate),
                }
            )
        )
        {
            linked.StatusCode.ShouldBe(HttpStatusCode.OK, await linked.Content.ReadAsStringAsync());
        }
        var draft = await DraftWithAsync(setup, holder, roommate);
        var version = await CurrentVersionAsync(setup.Manager, setup, draft.ContractId);

        using var blocked = await CancelAsync(setup.Manager, setup, draft.ContractId, version);
        (await ProblemAsync(blocked, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using (var tied = await EndLinkAsync(setup.Manager, setup.Property.Id, roommate))
        {
            (await ProblemAsync(tied, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        }

        using var detail = await DetailAsync(setup.Manager, setup, draft.ContractId);
        var deposit = detail.RootElement.GetProperty("deposits")[0].GetProperty("id").GetGuid();
        using (
            var voided = await SendAsync(
                setup.Cashier,
                HttpMethod.Post,
                setup,
                $"/{draft.ContractId:D}/deposits/{deposit:D}/void",
                new { reason = "Hủy hợp đồng" }
            )
        )
        {
            voided.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        using var cancelled = await CancelAsync(setup.Manager, setup, draft.ContractId, version);
        cancelled.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            await cancelled.Content.ReadAsStringAsync()
        );

        // The Contract is over: its participants may leave the Property, and the name stays visible.
        using var ended = await EndLinkAsync(setup.Manager, setup.Property.Id, roommate);
        ended.StatusCode.ShouldBe(HttpStatusCode.OK, await ended.Content.ReadAsStringAsync());
        using var after = await DetailAsync(setup.Manager, setup, draft.ContractId);
        after
            .RootElement.GetProperty("occupants")
            .EnumerateArray()
            .Select(member => member.GetProperty("fullName").GetString())
            .ShouldContain("Trần Thị Bình");
    }

    [Test]
    public async Task CancelShouldNeedAReasonTheCurrentVersionAndTheRightCapability()
    {
        var setup = await ArrangeAsync("CAN-VAL");
        var draft = await DraftAsync(setup, withDeposit: false);
        var version = await CurrentVersionAsync(setup.Manager, setup, draft.ContractId);

        foreach (var reason in new string?[] { null, "", "   " })
        {
            using var response = await CancelAsync(
                setup.Manager,
                setup,
                draft.ContractId,
                version,
                reason
            );
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
        using var stale = await CancelAsync(setup.Manager, setup, draft.ContractId, version + 100);
        (await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict")).Dispose();
        using var cashier = await CancelAsync(setup.Cashier, setup, draft.ContractId, version);
        cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var detail = await DetailAsync(setup.Manager, setup, draft.ContractId);
        detail.RootElement.GetProperty("status").GetString().ShouldBe("draft");
    }

    [Test]
    public async Task AnActiveContractShouldNotBeCancelledOrEditedOnlyClosed()
    {
        // AC-MG03-005, the active half.
        var setup = await ArrangeAsync("CAN-ACT");
        var active = await ActiveAsync(setup, await PendingAsync(setup));

        using var cancel = await CancelAsync(
            setup.Manager,
            setup,
            active.ContractId,
            active.Version
        );
        (await ProblemAsync(cancel, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var edit = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup,
            $"/{active.ContractId:D}",
            new
            {
                roomId = setup.RoomId,
                startDate = Start,
                plannedEndDate = (DateOnly?)null,
                rentAmount = 1,
                billingDay = 5,
                chargeStartBasis = "contract_start",
                agreedDepositAmount = Agreed,
                textTerms = (string?)null,
                note = (string?)null,
                version = active.Version,
            }
        );
        (await ProblemAsync(edit, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ClosureShouldEndTheStaysFreeTheRoomAndKeepTheDepositHeld()
    {
        // AC-MG03-006, the deposit and Occupancy half.
        var setup = await ArrangeAsync("CLO-OK");
        var moveIn = Start.AddDays(3);
        var active = await ActiveAsync(setup, await PendingAsync(setup), moveIn);
        var end = Start.AddDays(20);

        using var response = await CloseAsync(
            setup.Manager,
            setup,
            active,
            end,
            reason: " Hết thuê "
        );

        using var body = await ReadAsync(response, HttpStatusCode.OK);
        body.RootElement.GetProperty("status").GetString().ShouldBe("ended");
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        using var detail = await DetailAsync(setup.Manager, setup, active.ContractId);
        detail
            .RootElement.GetProperty("actualEndDate")
            .GetString()
            .ShouldBe(end.ToString("yyyy-MM-dd"));
        detail.RootElement.GetProperty("closureReason").GetString().ShouldBe("Hết thuê");
        detail.RootElement.GetProperty("closedAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        var stays = detail.RootElement.GetProperty("occupants").EnumerateArray().ToList();
        stays.ShouldAllBe(stay => stay.GetProperty("status").GetString() == "ended");
        stays.ShouldAllBe(stay =>
            stay.GetProperty("endDate").GetString() == end.ToString("yyyy-MM-dd")
        );
        stays.ShouldAllBe(stay =>
            stay.GetProperty("startDate").GetString() == moveIn.ToString("yyyy-MM-dd")
        );
        // The deposit is held, not refunded, voided or turned into a payment.
        var deposit = detail.RootElement.GetProperty("deposits")[0];
        deposit.GetProperty("status").GetString().ShouldBe("held");
        deposit.GetProperty("amount").GetInt64().ShouldBe(Agreed);
        using var list = await HierarchyTestSupport.SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            $"/api/v1/properties/{setup.Property.Id:D}/deposits/search",
            new { status = "held" }
        );
        using var held = await ReadAsync(list, HttpStatusCode.OK);
        held.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CloseContract && item.Outcome == AuditOutcome.Succeeded
        );
        audit.BusinessReason.ShouldBe("Hết thuê");
        audit.ChangesJson.ShouldContain("available");
    }

    [Test]
    public async Task ClosureOfAnOccupiedRoomCanStopRentingIt()
    {
        var setup = await ArrangeAsync("CLO-OFF");
        var active = await ActiveAsync(setup, await PendingAsync(setup), Start);

        using var response = await CloseAsync(setup.Manager, setup, active, target: "inactive");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("inactive");
        // An inactive Room cannot be rented again.
        var next = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Người mới", phone = "0900 000 009" }
        );
        using var create = await TenantTestSupport.CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                roomId = setup.RoomId,
                startDate = Start,
                primaryContractHolderTenantId = next,
            },
            null,
            true,
            ContractFlow.Route(setup.Property.Id)
        );
        (await ProblemAsync(create, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ClosingAContractNobodyMovedIntoShouldCancelTheStaysAndCreateNone()
    {
        // AC-MG03-008.
        var setup = await ArrangeAsync("CLO-NONE");
        var active = await ActiveAsync(setup, await PendingAsync(setup));
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("pending_move_in");

        using var inactive = await CloseAsync(setup.Manager, setup, active, target: "inactive");
        using var problem = await ProblemAsync(
            inactive,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        problem.RootElement.GetProperty("errors").ToString().ShouldContain("RoomTarget");
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("pending_move_in");

        using var response = await CloseAsync(setup.Manager, setup, active, Start);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stays = await db.Occupancies.AsNoTracking().ToListAsync();
        stays.Count.ShouldBe(2);
        stays.ShouldAllBe(stay => stay.Status == OccupancyStatus.Cancelled);
        stays.ShouldAllBe(stay => stay.EndDate == null);
        (await db.ContractDeposits.AsNoTracking().SingleAsync()).Status.ShouldBe(
            DepositStatus.Held
        );
    }

    [Test]
    public async Task ClosureShouldValidateTheEndDateAndAllowTheMoveInDayItself()
    {
        var setup = await ArrangeAsync("CLO-DATE");
        var moveIn = Start.AddDays(10);
        var active = await ActiveAsync(setup, await PendingAsync(setup), moveIn);

        foreach (var day in new[] { Today.AddDays(1), Start.AddDays(-1), moveIn.AddDays(-1) })
        {
            using var response = await CloseAsync(setup.Manager, setup, active, day);
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");

        // Leaving on the day they arrived is a zero-length stay and is valid.
        using var same = await CloseAsync(setup.Manager, setup, active, moveIn);
        same.StatusCode.ShouldBe(HttpStatusCode.OK, await same.Content.ReadAsStringAsync());
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Occupancies.AsNoTracking().ToListAsync()).ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Ended && stay.StartDate == stay.EndDate
        );
    }

    [Test]
    public async Task ClosureShouldNeedAReasonATargetAndAnActiveContract()
    {
        var setup = await ArrangeAsync("CLO-VAL");
        var pending = await PendingAsync(setup);
        using var notActive = await CloseAsync(setup.Manager, setup, pending);
        (await ProblemAsync(notActive, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        var active = await ActiveAsync(setup, pending, Start);

        foreach (
            var (target, reason) in new (string, string?)[]
            {
                ("available", " "),
                ("available", null),
                ("closed", "Lý do"),
                ("", "Lý do"),
            }
        )
        {
            using var response = await CloseAsync(
                setup.Manager,
                setup,
                active,
                target: target,
                reason: reason
            );
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
        using var stale = await CloseAsync(
            setup.Manager,
            setup,
            active,
            version: active.Version + 100
        );
        (await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict")).Dispose();
        using var cashier = await CloseAsync(setup.Cashier, setup, active);
        cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");
    }

    [Test]
    public async Task AnEndedContractShouldStayFrozenButReadable()
    {
        var setup = await ArrangeAsync("CLO-FRZ");
        var active = await ActiveAsync(setup, await PendingAsync(setup), Start);
        using var closed = await CloseAsync(setup.Manager, setup, active);
        var version = await VersionOfAsync(closed);
        using var detail = await DetailAsync(setup.Manager, setup, active.ContractId);
        var deposit = detail.RootElement.GetProperty("deposits")[0].GetProperty("id").GetGuid();

        using var again = await CloseAsync(setup.Manager, setup, active, version: version);
        (await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var cancel = await CancelAsync(setup.Manager, setup, active.ContractId, version);
        (await ProblemAsync(cancel, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var voided = await SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            setup,
            $"/{active.ContractId:D}/deposits/{deposit:D}/void",
            new { reason = "Muộn" }
        );
        (await ProblemAsync(voided, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var file = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{ContractFlow.Route(setup.Property.Id)}/{active.ContractId:D}/attachments",
            null
        );
        file.StatusCode.ShouldNotBe(HttpStatusCode.Created);
        using var read = await DetailAsync(setup.Cashier, setup, active.ContractId);
        read.RootElement.GetProperty("status").GetString().ShouldBe("ended");
    }

    [Test]
    public async Task ATenantMayEnterAnotherContractOnTheDayItLeavesButNotBefore()
    {
        // AC-MG02-015: end = D and start = D do not overlap; an earlier start does.
        var setup = await ArrangeAsync("CLO-HAND");
        var first = await PendingAsync(setup);
        var active = await ActiveAsync(setup, first, Start);
        var end = Start.AddDays(20);
        using (var closed = await CloseAsync(setup.Manager, setup, active, end))
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        var secondRoom = await AddRoomAsync(setup.Property.Id, "R102");
        var draft = await DraftWithAsync(
            setup,
            first.HolderId,
            first.RoommateId,
            secondRoom,
            withDeposit: false,
            start: Start,
            savePlan: false
        );
        var version = await CurrentVersionAsync(setup.Manager, setup, draft.ContractId);

        using var early = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup,
            $"/{draft.ContractId:D}/participants",
            new
            {
                primaryContractHolderTenantId = first.HolderId,
                coTenantIds = Array.Empty<Guid>(),
                occupants = new[]
                {
                    new { tenantId = first.HolderId, plannedStartDate = end.AddDays(-1) },
                },
                version,
            }
        );
        using var problem = await ProblemAsync(
            early,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        problem.RootElement.GetProperty("detail").GetString()!.ShouldContain("HD-CLO-HAND-0001");

        using var sameDay = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup,
            $"/{draft.ContractId:D}/participants",
            new
            {
                primaryContractHolderTenantId = first.HolderId,
                coTenantIds = Array.Empty<Guid>(),
                occupants = new[] { new { tenantId = first.HolderId, plannedStartDate = end } },
                version,
            }
        );
        sameDay.StatusCode.ShouldBe(HttpStatusCode.OK, await sameDay.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task AFailureAfterTheClosureWritesShouldLeaveEverythingUntouched()
    {
        var setup = await ArrangeAsync("CLO-ATOM");
        var active = await ActiveAsync(setup, await PendingAsync(setup), Start);
        await StaffAsync(
            setup.Owner,
            "clo-atom-last@local",
            setup.Property,
            BHMS_Backend.Domain.Constants.Roles.Manager
        );
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var s = scope.ServiceProvider;
            var context = new HierarchyTestSupport.FailAfterSaveContext(
                s.GetRequiredService<IApplicationDbContext>()
            );
            var handler = new CloseContractCommandHandler(
                context,
                s.GetRequiredService<IUser>(),
                s.GetRequiredService<IAccessService>(),
                s.GetRequiredService<IAuditService>(),
                s.GetRequiredService<TimeProvider>(),
                new MutationExecutor(
                    context,
                    s.GetRequiredService<IDatabaseExceptionClassifier>(),
                    s.GetRequiredService<IAuditService>()
                )
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new CloseContractCommand(
                        setup.Property.Id,
                        active.ContractId,
                        Today,
                        "available",
                        "Hết thuê",
                        active.Version
                    ),
                    CancellationToken.None
                )
            );
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Contracts.AsNoTracking().SingleAsync()).Status.ShouldBe(ContractStatus.Active);
        (await db.Occupancies.AsNoTracking().ToListAsync()).ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Active
        );
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");
        (await db.ContractDeposits.AsNoTracking().SingleAsync()).Status.ShouldBe(
            DepositStatus.Held
        );
    }

    private static async Task<uint> TenantVersionAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await GetJsonAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    private static async Task<HttpResponseMessage> EndLinkAsync(
        string token,
        Guid propertyId,
        Guid id
    ) =>
        await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{TenantTestSupport.Route(propertyId)}/{id:D}/end-link",
            new { version = await TenantVersionAsync(token, propertyId, id) }
        );
}
