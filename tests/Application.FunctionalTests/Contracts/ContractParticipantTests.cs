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

/// <summary>Slice B: members, planned Occupants, capacity, overlap and the Tenant link guard.</summary>
public sealed class ContractParticipantTests : TestBase
{
    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/contracts";

    private static readonly DateOnly s_start = new(2026, 12, 1);

    private sealed record Arranged(
        Guid Owner,
        Property Property,
        string Manager,
        Guid RoomId,
        Guid HolderId,
        Guid ContractId,
        uint Version
    );

    private static async Task<Guid> NewTenantAsync(
        string token,
        Guid propertyId,
        string name,
        string? phone = "0901 234 567"
    ) => await CreateIdAsync(token, propertyId, new { fullName = name, phone });

    private static async Task<Arranged> ArrangeAsync(string code, int capacity = 2)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var room = await AddRoomAsync(property.Id, capacity);
        var holder = await NewTenantAsync(manager, property.Id, "Nguyễn Văn An");
        var created = await NewContractAsync(manager, property.Id, room, holder);
        return new Arranged(owner, property, manager, room, holder, created.Id, created.Version);
    }

    private static async Task<Guid> AddRoomAsync(
        Guid propertyId,
        int capacity,
        string code = "R101"
    )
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

    private static async Task<(Guid Id, uint Version, string Code)> NewContractAsync(
        string token,
        Guid propertyId,
        Guid roomId,
        Guid holderId
    )
    {
        using var response = await TenantTestSupport.CreateAsync(
            token,
            propertyId,
            new
            {
                roomId,
                startDate = s_start,
                primaryContractHolderTenantId = holderId,
            },
            null,
            true,
            Route(propertyId)
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        using var json = JsonDocument.Parse(text);
        return (
            json.RootElement.GetProperty("id").GetGuid(),
            json.RootElement.GetProperty("version").GetUInt32(),
            json.RootElement.GetProperty("code").GetString()!
        );
    }

    private static object Participants(
        Guid holder,
        Guid[] coTenants,
        (Guid TenantId, DateOnly? Start)[] occupants,
        uint version
    ) =>
        new
        {
            primaryContractHolderTenantId = holder,
            coTenantIds = coTenants,
            occupants = occupants.Select(item => new
            {
                tenantId = item.TenantId,
                plannedStartDate = item.Start,
            }),
            version,
        };

    private static Task<HttpResponseMessage> SaveAsync(
        string token,
        Guid propertyId,
        Guid contractId,
        object body
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{Route(propertyId)}/{contractId:D}/participants",
            body
        );

    private static async Task<uint> SaveOkAsync(
        string token,
        Guid propertyId,
        Guid contractId,
        object body
    )
    {
        using var response = await SaveAsync(token, propertyId, contractId, body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("version").GetUInt32();
    }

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

    [Test]
    public async Task SaveShouldKeepMembersAndOccupantsApartAndShowThemToAManager()
    {
        var setup = await ArrangeAsync("PAR-SAVE");
        var roommate = await NewTenantAsync(
            setup.Manager,
            setup.Property.Id,
            "Trần Thị Bình",
            null
        );
        var payer = await NewTenantAsync(setup.Manager, setup.Property.Id, "Lê Văn Cường");

        // The holder pays but does not live there; the roommate lives there without a role.
        var version = await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(
                setup.HolderId,
                [payer],
                [(roommate, null), (payer, s_start.AddDays(7))],
                setup.Version
            )
        );

        version.ShouldNotBe(setup.Version);
        using var detail = await DetailAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        var members = detail.RootElement.GetProperty("members");
        members.GetArrayLength().ShouldBe(2);
        members[0].GetProperty("tenantId").GetGuid().ShouldBe(setup.HolderId);
        members[0].GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        members[1].GetProperty("role").GetString().ShouldBe("co_tenant");
        var occupants = detail.RootElement.GetProperty("occupants");
        occupants.GetArrayLength().ShouldBe(2);
        occupants
            .EnumerateArray()
            .Select(item => item.GetProperty("status").GetString())
            .ShouldAllBe(status => status == "planned");
        detail.RootElement.GetProperty("occupantCount").GetInt32().ShouldBe(2);
        detail.RootElement.GetProperty("roomCapacity").GetInt32().ShouldBe(2);
    }

    [Test]
    public async Task SaveWithTheSameValuesShouldKeepTheVersionAndWriteNoSecondAudit()
    {
        var setup = await ArrangeAsync("PAR-SAME");
        var body = Participants(setup.HolderId, [], [(setup.HolderId, null)], setup.Version);
        var version = await SaveOkAsync(setup.Manager, setup.Property.Id, setup.ContractId, body);

        var again = await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [(setup.HolderId, null)], version)
        );

        again.ShouldBe(version);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.SaveContractParticipants
            )
        ).ShouldBe(1);
    }

    [Test]
    public async Task SaveShouldMoveThePrimaryRoleToAnotherMember()
    {
        var setup = await ArrangeAsync("PAR-SWAP");
        var other = await NewTenantAsync(setup.Manager, setup.Property.Id, "Trần Thị Bình");
        var version = await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [other], [], setup.Version)
        );

        // Swapping the roles in one save must not trip over a transient second primary.
        await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(other, [setup.HolderId], [], version)
        );

        using var detail = await DetailAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        var members = detail.RootElement.GetProperty("members");
        members.GetArrayLength().ShouldBe(2);
        members[0].GetProperty("tenantId").GetGuid().ShouldBe(other);
        members
            .EnumerateArray()
            .Count(item => item.GetProperty("isPrimary").GetBoolean())
            .ShouldBe(1);
        detail.RootElement.GetProperty("primaryHolderPhone").GetString().ShouldBe("0901 234 567");
    }

    [Test]
    public async Task SaveShouldRejectTenantsThatAreNotEligible()
    {
        var setup = await ArrangeAsync("PAR-ELIG");
        var noContact = await NewTenantAsync(
            setup.Manager,
            setup.Property.Id,
            "Không liên lạc",
            null
        );
        var otherProperty = await HierarchyTestSupport.AddPropertyAsync("PAR-ELIG2");
        var otherManager = await StaffAsync(
            setup.Owner,
            "par-elig2@local",
            otherProperty,
            Roles.Manager
        );
        var elsewhere = await NewTenantAsync(otherManager, otherProperty.Id, "Ở nơi khác");

        foreach (
            var (body, field) in new (object, string)[]
            {
                (Participants(noContact, [], [], setup.Version), "PrimaryContractHolderTenantId"),
                (
                    Participants(Guid.NewGuid(), [], [], setup.Version),
                    "PrimaryContractHolderTenantId"
                ),
                (Participants(setup.HolderId, [elsewhere], [], setup.Version), "CoTenantIds"),
                (Participants(setup.HolderId, [], [(elsewhere, null)], setup.Version), "Occupants"),
                (
                    Participants(setup.HolderId, [], [(Guid.NewGuid(), null)], setup.Version),
                    "Occupants"
                ),
            }
        )
        {
            using var response = await SaveAsync(
                setup.Manager,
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
    }

    [Test]
    public async Task SaveShouldRejectMoreOccupantsThanTheRoomHolds()
    {
        var setup = await ArrangeAsync("PAR-CAP");
        var second = await NewTenantAsync(setup.Manager, setup.Property.Id, "Trần Thị Bình");
        var third = await NewTenantAsync(setup.Manager, setup.Property.Id, "Lê Văn Cường");

        using var over = await SaveAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(
                setup.HolderId,
                [],
                [(setup.HolderId, null), (second, null), (third, null)],
                setup.Version
            )
        );
        using var problem = await ProblemAsync(
            over,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        problem.RootElement.GetProperty("errors").ToString().ShouldContain("Occupants");

        // The holder may be one of them or not, but the count is what counts.
        await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [(second, null), (third, null)], setup.Version)
        );
    }

    [Test]
    public async Task ChangingTheRoomShouldRespectTheCapacityOfTheNewRoom()
    {
        var setup = await ArrangeAsync("PAR-ROOM");
        var second = await NewTenantAsync(setup.Manager, setup.Property.Id, "Trần Thị Bình");
        var version = await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(
                setup.HolderId,
                [],
                [(setup.HolderId, null), (second, null)],
                setup.Version
            )
        );
        var tiny = await AddRoomAsync(setup.Property.Id, 1, "R1");

        using var response = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Put,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}",
            new
            {
                roomId = tiny,
                startDate = s_start,
                plannedEndDate = (DateOnly?)null,
                rentAmount = 100,
                billingDay = (int?)null,
                chargeStartBasis = (string?)null,
                agreedDepositAmount = (long?)null,
                textTerms = (string?)null,
                note = (string?)null,
                version,
            }
        );

        (await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")).Dispose();
    }

    [Test]
    public async Task SaveShouldRejectAStayThatOverlapsAnotherContractAndNameIt()
    {
        var setup = await ArrangeAsync("PAR-OVL");
        var other = await NewContractAsync(
            setup.Manager,
            setup.Property.Id,
            await AddRoomAsync(setup.Property.Id, 2, "R102"),
            setup.HolderId
        );
        await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [(setup.HolderId, null)], setup.Version)
        );

        using var response = await SaveAsync(
            setup.Manager,
            setup.Property.Id,
            other.Id,
            Participants(setup.HolderId, [], [(setup.HolderId, null)], other.Version)
        );

        using var problem = await ProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        problem.RootElement.GetProperty("detail").GetString()!.ShouldContain("HD-PAR-OVL-0001");
        using var detail = await DetailAsync(setup.Manager, setup.Property.Id, other.Id);
        detail.RootElement.GetProperty("occupantCount").GetInt32().ShouldBe(0);
    }

    [Test]
    public async Task SaveShouldRejectAStayBeforeTheContractStartAndRepeatedTenants()
    {
        var setup = await ArrangeAsync("PAR-DATE");
        var second = await NewTenantAsync(setup.Manager, setup.Property.Id, "Trần Thị Bình");

        foreach (
            var body in new[]
            {
                Participants(setup.HolderId, [], [(second, s_start.AddDays(-1))], setup.Version),
                Participants(setup.HolderId, [second, second], [], setup.Version),
                Participants(setup.HolderId, [setup.HolderId], [], setup.Version),
                Participants(setup.HolderId, [], [(second, null), (second, null)], setup.Version),
            }
        )
        {
            using var response = await SaveAsync(
                setup.Manager,
                setup.Property.Id,
                setup.ContractId,
                body
            );
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
    }

    [Test]
    public async Task SaveShouldRejectAStaleVersionAndAContractThatIsNotADraft()
    {
        var setup = await ArrangeAsync("PAR-LOCK");
        await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [(setup.HolderId, null)], setup.Version)
        );

        using var stale = await SaveAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [], setup.Version)
        );
        (await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict")).Dispose();

        using var detail = await DetailAsync(setup.Manager, setup.Property.Id, setup.ContractId);
        var version = detail.RootElement.GetProperty("version").GetUInt32();
        using (
            var filled = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Put,
                $"{Route(setup.Property.Id)}/{setup.ContractId:D}",
                new
                {
                    roomId = setup.RoomId,
                    startDate = s_start,
                    plannedEndDate = (DateOnly?)null,
                    rentAmount = 100,
                    billingDay = 5,
                    chargeStartBasis = "contract_start",
                    agreedDepositAmount = 0,
                    textTerms = (string?)null,
                    note = (string?)null,
                    version,
                }
            )
        )
        {
            version = JsonDocument
                .Parse(await filled.Content.ReadAsStringAsync())
                .RootElement.GetProperty("version")
                .GetUInt32();
        }
        using (
            var submitted = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Route(setup.Property.Id)}/{setup.ContractId:D}/submit",
                new { version }
            )
        )
        {
            version = JsonDocument
                .Parse(await submitted.Content.ReadAsStringAsync())
                .RootElement.GetProperty("version")
                .GetUInt32();
        }

        using var pending = await SaveAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [], version)
        );
        (await ProblemAsync(pending, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ACashierShouldNeitherSaveNorSeeParticipants()
    {
        var setup = await ArrangeAsync("PAR-CASH");
        await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [(setup.HolderId, null)], setup.Version)
        );
        var cashier = await StaffAsync(
            setup.Owner,
            "par-cash@local",
            setup.Property,
            Roles.CashierAccountant
        );

        using var write = await SaveAsync(
            cashier,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [], setup.Version)
        );
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var view = await DetailAsync(cashier, setup.Property.Id, setup.ContractId);
        view.RootElement.TryGetProperty("members", out _).ShouldBeFalse();
        view.RootElement.TryGetProperty("occupants", out _).ShouldBeFalse();
        view.RootElement.GetProperty("occupantCount").GetInt32().ShouldBe(1);
    }

    [Test]
    public async Task ATenantInAnUnfinishedContractShouldKeepItsLinkUntilRemoved()
    {
        // AC-MG02-016, the draft half. The cancelled half belongs to the cancel slice.
        var setup = await ArrangeAsync("PAR-LINK");
        var otherProperty = await HierarchyTestSupport.AddPropertyAsync("PAR-LINK2");
        var roommate = await NewTenantAsync(setup.Manager, setup.Property.Id, "Trần Thị Bình");
        var ownerToken = await HierarchyTestSupport.TokenAsync(setup.Owner);
        using (
            var linked = await HierarchyTestSupport.SendAsync(
                ownerToken,
                HttpMethod.Post,
                $"{TenantTestSupport.Route(otherProperty.Id)}/{roommate:D}/link",
                new
                {
                    version = await TenantVersionAsync(setup.Manager, setup.Property.Id, roommate),
                }
            )
        )
        {
            linked.StatusCode.ShouldBe(HttpStatusCode.OK, await linked.Content.ReadAsStringAsync());
        }
        var version = await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [roommate], [(roommate, null)], setup.Version)
        );

        using var refused = await EndLinkAsync(setup.Manager, setup.Property.Id, roommate);
        (await ProblemAsync(refused, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();

        await SaveOkAsync(
            setup.Manager,
            setup.Property.Id,
            setup.ContractId,
            Participants(setup.HolderId, [], [], version)
        );
        using var allowed = await EndLinkAsync(setup.Manager, setup.Property.Id, roommate);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync());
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
