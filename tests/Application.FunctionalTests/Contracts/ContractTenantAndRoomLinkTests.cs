using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Contracts.ContractFlow;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Contracts;

public sealed class ContractTenantAndRoomLinkTests : TestBase
{
    private static async Task<HttpResponseMessage> StatusAsync(
        string token,
        Setup setup,
        Guid tenantId,
        string action,
        string? reason = "Ngừng hợp tác",
        uint? version = null
    ) =>
        await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{TenantTestSupport.Route(setup.Property.Id)}/{tenantId:D}/status",
            new
            {
                isActive = action == "reactivate",
                reason,
                version = version ?? await TenantVersionAsync(token, setup.Property.Id, tenantId),
            }
        );

    private static async Task<uint> TenantVersionAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await GetJsonAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    private static async Task<string> TenantStatusAsync(string token, Setup setup, Guid id)
    {
        using var detail = await GetJsonAsync(token, setup.Property.Id, id);
        return detail.RootElement.GetProperty("status").GetString()!;
    }

    private static Task<HttpResponseMessage> UpdateProfileAsync(
        string token,
        Setup setup,
        Guid tenantId,
        string? phone,
        string? email,
        uint version
    ) =>
        UpdateAsync(
            token,
            setup.Property.Id,
            tenantId,
            new
            {
                fullName = "Nguyễn Văn An",
                phone,
                email,
                gender = (string?)null,
                dateOfBirth = (string?)null,
                permanentAddress = (string?)null,
                occupation = (string?)null,
                workplaceOrSchool = (string?)null,
                note = (string?)null,
                emergencyContact = (object?)null,
                identityDocument = (object?)null,
                version,
                reason = "Cập nhật",
            }
        );

    [Test]
    public async Task ATenantShouldGoInactiveAndBackWithAReasonAndARepeatShouldWriteNothing()
    {
        var setup = await ArrangeAsync("TSK-STAT");
        var tenant = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Lê Văn Cường", phone = "0902 000 000" }
        );

        using var deactivated = await StatusAsync(
            setup.Manager,
            setup,
            tenant,
            "deactivate",
            " Chuyển đi "
        );
        using var body = await ReadAsync(deactivated, HttpStatusCode.OK);
        body.RootElement.EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "propertyId", "version"]);
        (await TenantStatusAsync(setup.Manager, setup, tenant)).ShouldBe("inactive");
        var version = await TenantVersionAsync(setup.Manager, setup.Property.Id, tenant);

        using var repeat = await StatusAsync(
            setup.Manager,
            setup,
            tenant,
            "deactivate",
            "Lại",
            version
        );
        (await VersionOfAsync(repeat)).ShouldBe(version);
        using var reactivated = await StatusAsync(
            setup.Manager,
            setup,
            tenant,
            "reactivate",
            "Quay lại"
        );
        reactivated.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            await reactivated.Content.ReadAsStringAsync()
        );
        (await TenantStatusAsync(setup.Manager, setup, tenant)).ShouldBe("active");
        using var again = await StatusAsync(setup.Manager, setup, tenant, "reactivate", "Lại");
        again.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await db
            .AuditEvents.Where(item =>
                item.Outcome == AuditOutcome.Succeeded && item.Action == AuditAction.SetTenantStatus
            )
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync();
        // Repeated requests add no event; the direction is the recorded Status.
        audits
            .Select(item => item.ChangesJson)
            .ShouldBe([
                """[{"name": "Status", "after": "inactive", "before": "active"}]""",
                """[{"name": "Status", "after": "active", "before": "inactive"}]""",
            ]);
        audits[0].BusinessReason.ShouldBe("Chuyển đi");
    }

    [Test]
    public async Task StatusChangeShouldNeedAReasonTheCurrentVersionAndTheCapability()
    {
        var setup = await ArrangeAsync("TSK-VAL");
        var tenant = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Lê Văn Cường", phone = "0902 000 000" }
        );
        var version = await TenantVersionAsync(setup.Manager, setup.Property.Id, tenant);

        foreach (var reason in new string?[] { null, "", "  " })
        {
            using var response = await StatusAsync(
                setup.Manager,
                setup,
                tenant,
                "deactivate",
                reason,
                version
            );
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
        using var stale = await StatusAsync(
            setup.Manager,
            setup,
            tenant,
            "deactivate",
            "Lý do",
            version + 100
        );
        (await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict")).Dispose();
        using var cashier = await StatusAsync(
            setup.Cashier,
            setup,
            tenant,
            "deactivate",
            "Lý do",
            version
        );
        cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await TenantStatusAsync(setup.Manager, setup, tenant)).ShouldBe("active");
    }

    [Test]
    public async Task AnActiveRoleOrAStayShouldKeepATenantActiveUntilTheContractEnds()
    {
        var setup = await ArrangeAsync("TSK-ROLE");
        var active = await ActiveAsync(setup, await PendingAsync(setup), Start);

        foreach (var tenant in new[] { active.HolderId, active.RoommateId })
        {
            using var refused = await StatusAsync(setup.Manager, setup, tenant, "deactivate");
            (await ProblemAsync(refused, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
            (await TenantStatusAsync(setup.Manager, setup, tenant)).ShouldBe("active");
        }

        using var closed = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{active.ContractId:D}/close",
            new
            {
                actualEndDate = Today,
                roomTarget = "available",
                reason = "Hết thuê",
                version = active.Version,
            }
        );
        closed.StatusCode.ShouldBe(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        using var allowed = await StatusAsync(
            setup.Manager,
            setup,
            active.RoommateId,
            "deactivate"
        );
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task ADraftOrPendingContractShouldNotBlockDeactivationButShouldRefuseActivation()
    {
        // An inactive participant of an unfinished Contract is allowed, and activation says no.
        var setup = await ArrangeAsync("TSK-DRAFT");
        var pending = await PendingAsync(setup);

        using var deactivated = await StatusAsync(
            setup.Manager,
            setup,
            pending.RoommateId,
            "deactivate"
        );
        deactivated.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            await deactivated.Content.ReadAsStringAsync()
        );

        using var detail = await DetailAsync(setup.Manager, setup, pending.ContractId);
        detail
            .RootElement.GetProperty("activationBlockers")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(["participant_not_eligible"]);
        using var activate = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/activate",
            new
            {
                signedOn = Start,
                moveInDate = (DateOnly?)null,
                version = pending.Version,
            }
        );
        (await ProblemAsync(activate, HttpStatusCode.BadRequest, "validation_failed")).Dispose();
    }

    [Test]
    public async Task ThePrimaryHolderOfAnOpenContractShouldKeepAPhoneOrAnEmail()
    {
        var setup = await ArrangeAsync("TSK-CONT");
        var draft = await DraftAsync(setup, withDeposit: false);
        var version = await TenantVersionAsync(setup.Manager, setup.Property.Id, draft.HolderId);

        using var cleared = await UpdateProfileAsync(
            setup.Manager,
            setup,
            draft.HolderId,
            null,
            null,
            version
        );
        using var problem = await ProblemAsync(
            cleared,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        problem.RootElement.GetProperty("errors").ToString().ShouldContain("Phone");

        // Keeping one of the two is fine, and so is changing the other.
        using var emailOnly = await UpdateProfileAsync(
            setup.Manager,
            setup,
            draft.HolderId,
            null,
            "an@example.com",
            version
        );
        emailOnly.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            await emailOnly.Content.ReadAsStringAsync()
        );
        // A member who is not the primary holder may clear both.
        var roommateVersion = await TenantVersionAsync(
            setup.Manager,
            setup.Property.Id,
            draft.RoommateId
        );
        using var roommate = await UpdateProfileAsync(
            setup.Manager,
            setup,
            draft.RoommateId,
            null,
            null,
            roommateVersion
        );
        roommate.StatusCode.ShouldBe(HttpStatusCode.OK, await roommate.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task TheContactGuardShouldLiftWhenTheContractIsCancelled()
    {
        var setup = await ArrangeAsync("TSK-LIFT");
        var draft = await DraftAsync(setup, withDeposit: false);
        var contractVersion = await CurrentVersionAsync(setup.Manager, setup, draft.ContractId);
        using (
            var cancelled = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup,
                $"/{draft.ContractId:D}/cancel",
                new { reason = "Hủy", version = contractVersion }
            )
        )
        {
            cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        var version = await TenantVersionAsync(setup.Manager, setup.Property.Id, draft.HolderId);

        using var cleared = await UpdateProfileAsync(
            setup.Manager,
            setup,
            draft.HolderId,
            null,
            null,
            version
        );

        cleared.StatusCode.ShouldBe(HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task TheTenantShouldShowItsContractRolesAndStaysAsSeparateReadsInsideItsProperty()
    {
        var setup = await ArrangeAsync("TSK-VIEW");
        var active = await ActiveAsync(setup, await PendingAsync(setup), Start.AddDays(2));
        var other = await HierarchyTestSupport.AddPropertyAsync("TSK-VIEW2");
        var otherManager = await StaffAsync(
            setup.Owner,
            "tsk-view2@local",
            other,
            BHMS_Backend.Domain.Constants.Roles.Manager
        );

        using var roles = await GetJsonListAsync(
            setup.Manager,
            setup,
            active.HolderId,
            "contract-roles"
        );
        var role = roles.RootElement[0];
        role.GetProperty("contractCode").GetString().ShouldBe("HD-TSK-VIEW-0001");
        role.GetProperty("contractStatus").GetString().ShouldBe("active");
        role.GetProperty("role").GetString().ShouldBe("primary_contract_holder");
        role.GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        role.GetProperty("roomCode").GetString().ShouldBe("R101");
        using var stays = await GetJsonListAsync(
            setup.Cashier,
            setup,
            active.RoommateId,
            "occupancies"
        );
        stays.RootElement.GetArrayLength().ShouldBe(1);
        stays.RootElement[0].GetProperty("status").GetString().ShouldBe("active");
        stays
            .RootElement[0]
            .GetProperty("startDate")
            .GetString()
            .ShouldBe(Start.AddDays(2).ToString("yyyy-MM-dd"));
        stays.RootElement[0].GetProperty("endDate").ValueKind.ShouldBe(JsonValueKind.Null);
        // The roommate is an Occupant without a member role.
        using var noRole = await GetJsonListAsync(
            setup.Manager,
            setup,
            active.RoommateId,
            "contract-roles"
        );
        noRole.RootElement.GetArrayLength().ShouldBe(0);

        using var hidden = await HierarchyTestSupport.SendAsync(
            otherManager,
            HttpMethod.Get,
            $"{TenantTestSupport.Route(other.Id)}/{active.HolderId:D}/contract-roles"
        );
        (await ProblemAsync(hidden, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
    }

    [Test]
    public async Task TheStaysOfAClosedContractShouldStayInTheHistory()
    {
        var setup = await ArrangeAsync("TSK-HIST");
        var active = await ActiveAsync(setup, await PendingAsync(setup), Start.AddDays(2));
        var end = Start.AddDays(20);
        using (
            var closed = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup,
                $"/{active.ContractId:D}/close",
                new
                {
                    actualEndDate = end,
                    roomTarget = "available",
                    reason = "Hết thuê",
                    version = active.Version,
                }
            )
        )
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var stays = await GetJsonListAsync(
            setup.Manager,
            setup,
            active.HolderId,
            "occupancies"
        );
        stays.RootElement[0].GetProperty("status").GetString().ShouldBe("ended");
        stays
            .RootElement[0]
            .GetProperty("endDate")
            .GetString()
            .ShouldBe(end.ToString("yyyy-MM-dd"));
        using var roles = await GetJsonListAsync(
            setup.Manager,
            setup,
            active.HolderId,
            "contract-roles"
        );
        roles.RootElement[0].GetProperty("contractStatus").GetString().ShouldBe("ended");
        roles
            .RootElement[0]
            .GetProperty("actualEndDate")
            .GetString()
            .ShouldBe(end.ToString("yyyy-MM-dd"));
    }

    [Test]
    public async Task TheRoomShouldCountOnlyActiveStaysAndShowItsContractHistory()
    {
        var setup = await ArrangeAsync("TSK-ROOM");
        var token = setup.Manager;
        var pending = await PendingAsync(setup);
        (await RoomCountAsync(token, setup)).ShouldBe(0);

        var active = await ActiveAsync(setup, pending);
        (await RoomCountAsync(token, setup)).ShouldBe(0);
        using (
            var moved = await SendAsync(
                token,
                HttpMethod.Post,
                setup,
                $"/{active.ContractId:D}/move-in",
                new { moveInDate = Start.AddDays(1), version = active.Version }
            )
        )
        {
            moved.StatusCode.ShouldBe(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
            active = active with { Version = await VersionOfAsync(moved) };
        }
        (await RoomCountAsync(token, setup)).ShouldBe(2);
        using var history = await SendAsync(
            token,
            HttpMethod.Post,
            setup,
            "/search",
            new { roomId = setup.RoomId }
        );
        using var page = await ReadAsync(history, HttpStatusCode.OK);
        page.RootElement.GetProperty("items")[0]
            .GetProperty("code")
            .GetString()
            .ShouldBe("HD-TSK-ROOM-0001");

        using (
            var closed = await SendAsync(
                token,
                HttpMethod.Post,
                setup,
                $"/{active.ContractId:D}/close",
                new
                {
                    actualEndDate = Today,
                    roomTarget = "available",
                    reason = "Hết thuê",
                    version = active.Version,
                }
            )
        )
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        (await RoomCountAsync(token, setup)).ShouldBe(0);
    }

    [Test]
    public async Task ARoomHeldByAContractShouldNotBeDeactivatedButAnAvailableOneShould()
    {
        var setup = await ArrangeAsync("TSK-DEACT");
        var other = await AddRoomAsync(setup.Property.Id, "R102");
        await ActiveAsync(setup, await PendingAsync(setup));
        var roomVersion = await RoomVersionAsync(setup.Manager, setup, setup.RoomId);

        using var held = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"/api/v1/properties/{setup.Property.Id:D}/rooms/{setup.RoomId:D}/status",
            new
            {
                IsActive = false,
                reason = "Đóng phòng",
                version = roomVersion,
            }
        );
        (await ProblemAsync(held, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        (await RoomStatusAsync(setup.RoomId)).ShouldBe("pending_move_in");

        using var free = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"/api/v1/properties/{setup.Property.Id:D}/rooms/{other:D}/status",
            new
            {
                isActive = false,
                reason = "Đóng phòng",
                version = await RoomVersionAsync(setup.Manager, setup, other),
            }
        );
        free.StatusCode.ShouldBe(HttpStatusCode.OK, await free.Content.ReadAsStringAsync());
    }

    private static async Task<JsonDocument> GetJsonListAsync(
        string token,
        Setup setup,
        Guid tenantId,
        string part
    )
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{TenantTestSupport.Route(setup.Property.Id)}/{tenantId:D}/{part}"
        );
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private static async Task<int> RoomCountAsync(string token, Setup setup)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{setup.Property.Id:D}/rooms/{setup.RoomId:D}"
        );
        using var room = await ReadAsync(response, HttpStatusCode.OK);
        return room.RootElement.GetProperty("currentOccupantCount").GetInt32();
    }

    private static async Task<uint> RoomVersionAsync(string token, Setup setup, Guid roomId)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{setup.Property.Id:D}/rooms/{roomId:D}"
        );
        using var room = await ReadAsync(response, HttpStatusCode.OK);
        return room.RootElement.GetProperty("version").GetUInt32();
    }
}
