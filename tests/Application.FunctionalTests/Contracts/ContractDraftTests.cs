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

/// <summary>Slice A: create, update, submit, revise, search and detail of a Contract draft (AC-MG03-001).</summary>
public sealed class ContractDraftTests : TestBase
{
    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/contracts";

    private static readonly DateOnly s_start = new(2026, 12, 1);

    private sealed record Setup(
        Guid Owner,
        Property Property,
        string Manager,
        Guid RoomId,
        Guid TenantId
    );

    private static async Task<Setup> ArrangeAsync(string code)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var room = await RoomMutationTests.AddRoomAsync(property.Id, code: "R101");
        var tenantId = await CreateIdAsync(
            manager,
            property.Id,
            new { fullName = "Nguyễn Văn An", phone = "0901 234 567" }
        );
        return new Setup(owner, property, manager, room.Id, tenantId);
    }

    private static object NewDraft(Setup setup, Guid? tenantId = null, long? rent = null) =>
        new
        {
            roomId = setup.RoomId,
            startDate = s_start,
            primaryContractHolderTenantId = tenantId ?? setup.TenantId,
            rentAmount = rent,
        };

    private static Task<HttpResponseMessage> CreateAsync(
        string token,
        Guid propertyId,
        object body,
        string? key = null
    ) =>
        TenantTestSupport.CreateAsync(
            token,
            propertyId,
            body,
            key,
            sendKey: true,
            Route(propertyId)
        );

    private static async Task<(Guid Id, uint Version, string Code)> CreateOkAsync(
        string token,
        Setup setup,
        long? rent = null
    )
    {
        using var response = await CreateAsync(
            token,
            setup.Property.Id,
            NewDraft(setup, rent: rent)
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

    private static object Replace(
        Setup setup,
        uint version,
        long rent = 100,
        int? billingDay = 5,
        string? basis = "contract_start",
        long? deposit = 200,
        string? note = null
    ) =>
        new
        {
            roomId = setup.RoomId,
            startDate = s_start,
            plannedEndDate = (DateOnly?)null,
            rentAmount = rent,
            billingDay,
            chargeStartBasis = basis,
            agreedDepositAmount = deposit,
            textTerms = (string?)null,
            note,
            version,
        };

    private static Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        Guid propertyId,
        string suffix,
        object? body = null
    ) => HierarchyTestSupport.SendAsync(token, method, Route(propertyId) + suffix, body);

    [Test]
    public async Task CreateShouldGenerateSequentialCodesAndCopyTheRoomPrice()
    {
        var setup = await ArrangeAsync("CTR-NEW");

        var first = await CreateOkAsync(setup.Manager, setup);
        var second = await CreateOkAsync(setup.Manager, setup, rent: 777);

        first.Code.ShouldBe("HD-CTR-NEW-0001");
        second.Code.ShouldBe("HD-CTR-NEW-0002");
        using var detail = await Detail(setup.Manager, setup.Property.Id, first.Id);
        var terms = detail.RootElement.GetProperty("terms");
        // The Room price is 100 in the fixture; the draft keeps its own copy.
        terms.GetProperty("rentAmount").GetInt64().ShouldBe(100);
        terms.GetProperty("currency").GetString().ShouldBe("VND");
        terms.GetProperty("billingCycle").GetString().ShouldBe("monthly");
        detail.RootElement.GetProperty("status").GetString().ShouldBe("draft");
        detail
            .RootElement.GetProperty("missingTerms")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(["BillingDay", "ChargeStartBasis", "AgreedDepositAmount"]);
        using var other = await Detail(setup.Manager, setup.Property.Id, second.Id);
        other.RootElement.GetProperty("terms").GetProperty("rentAmount").GetInt64().ShouldBe(777);
    }

    [Test]
    public async Task SnapshotShouldStayWhenTheRoomPriceChanges()
    {
        var setup = await ArrangeAsync("CTR-SNAP");
        var created = await CreateOkAsync(setup.Manager, setup);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var room = await db.Rooms.SingleAsync(candidate => candidate.Id == setup.RoomId);
            room.UpdateDetails("Studio", null, Money.Create(999), 2, null, null);
            await db.SaveChangesAsync();
        }

        using var detail = await Detail(setup.Manager, setup.Property.Id, created.Id);
        detail.RootElement.GetProperty("terms").GetProperty("rentAmount").GetInt64().ShouldBe(100);
    }

    [Test]
    public async Task CreateShouldAuditWithoutAnyTermsAndReplayWithTheSameKey()
    {
        var setup = await ArrangeAsync("CTR-IDEM");
        var key = Guid.NewGuid().ToString("D");

        using var first = await CreateAsync(setup.Manager, setup.Property.Id, NewDraft(setup), key);
        using var replay = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            NewDraft(setup),
            key
        );

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await replay.Content.ReadAsStringAsync()).ShouldBe(
            await first.Content.ReadAsStringAsync()
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Contracts.CountAsync()).ShouldBe(1);
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CreateContract
        );
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.ChangesJson.ShouldNotContain("100");
    }

    [Test]
    public async Task ConcurrentCreatesShouldNeverShareACodeOrLeaveAGap()
    {
        var setup = await ArrangeAsync("CTR-RACE");

        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(_ => CreateAsync(setup.Manager, setup.Property.Id, NewDraft(setup)))
        );

        // Creators of one Property queue on its counter; a loser gets 409 and may retry.
        var codes = new List<string>();
        foreach (var response in responses)
        {
            var text = await response.Content.ReadAsStringAsync();
            if (response.StatusCode == HttpStatusCode.Created)
            {
                codes.Add(JsonDocument.Parse(text).RootElement.GetProperty("code").GetString()!);
            }
            else
            {
                (
                    await ProblemAsync(response, HttpStatusCode.Conflict, "concurrency_conflict")
                ).Dispose();
            }
            response.Dispose();
        }
        codes.ShouldNotBeEmpty();
        codes
            .Order()
            .ShouldBe(Enumerable.Range(1, codes.Count).Select(n => $"HD-CTR-RACE-{n:0000}"));
        // A rolled-back loser gives its number back, so the next create continues the run.
        var next = await CreateOkAsync(setup.Manager, setup);
        next.Code.ShouldBe($"HD-CTR-RACE-{codes.Count + 1:0000}");
    }

    [Test]
    public async Task CreateShouldRejectAnIneligibleHolderAndAnInactiveRoom()
    {
        var setup = await ArrangeAsync("CTR-REJ");
        var noContact = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Không liên lạc" }
        );
        var otherProperty = await HierarchyTestSupport.AddPropertyAsync("CTR-REJ2");
        var otherManager = await StaffAsync(
            setup.Owner,
            "ctr-rej2@local",
            otherProperty,
            Roles.Manager
        );
        var elsewhere = await CreateIdAsync(
            otherManager,
            otherProperty.Id,
            new { fullName = "Ở nơi khác", phone = "0900 000 001" }
        );

        foreach (var tenant in new[] { noContact, elsewhere, Guid.NewGuid() })
        {
            using var response = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                NewDraft(setup, tenant)
            );
            using var problem = await ProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "validation_failed"
            );
            problem
                .RootElement.GetProperty("errors")
                .ToString()
                .ShouldContain("PrimaryContractHolderTenantId");
        }

        var inactive = await RoomMutationTests.AddRoomAsync(
            setup.Property.Id,
            code: "OFF",
            status: RoomStatus.Inactive
        );
        using var inactiveResponse = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                roomId = inactive.Id,
                startDate = s_start,
                primaryContractHolderTenantId = setup.TenantId,
            }
        );
        (
            await ProblemAsync(inactiveResponse, HttpStatusCode.Conflict, "lifecycle_conflict")
        ).Dispose();
        using var missingRoom = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                roomId = Guid.NewGuid(),
                startDate = s_start,
                primaryContractHolderTenantId = setup.TenantId,
            }
        );
        (await ProblemAsync(missingRoom, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Contracts.CountAsync()).ShouldBe(0);
    }

    [Test]
    public async Task CreateShouldRejectInvalidTermsAndDates()
    {
        var setup = await ArrangeAsync("CTR-VAL");
        foreach (
            var body in new object[]
            {
                new
                {
                    roomId = setup.RoomId,
                    startDate = s_start,
                    primaryContractHolderTenantId = setup.TenantId,
                    plannedEndDate = s_start.AddDays(-1),
                },
                new
                {
                    roomId = setup.RoomId,
                    startDate = s_start,
                    primaryContractHolderTenantId = setup.TenantId,
                    billingDay = 32,
                },
                new
                {
                    roomId = setup.RoomId,
                    startDate = s_start,
                    primaryContractHolderTenantId = setup.TenantId,
                    chargeStartBasis = "someday",
                },
                new
                {
                    roomId = setup.RoomId,
                    startDate = s_start,
                    primaryContractHolderTenantId = setup.TenantId,
                    rentAmount = -1,
                },
            }
        )
        {
            using var response = await CreateAsync(setup.Manager, setup.Property.Id, body);
            (
                await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed")
            ).Dispose();
        }
    }

    [Test]
    public async Task UpdateShouldReplaceFieldsAuditNamesAndKeepTheVersionWhenNothingChanged()
    {
        var setup = await ArrangeAsync("CTR-UPD");
        var created = await CreateOkAsync(setup.Manager, setup);

        using var changed = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            Replace(setup, created.Version, rent: 5_000_000, note: "Ghi chú riêng")
        );
        var text = await changed.Content.ReadAsStringAsync();
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        using var body = JsonDocument.Parse(text);
        body.RootElement.EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "propertyId", "code", "status", "version"]);
        var version = body.RootElement.GetProperty("version").GetUInt32();
        version.ShouldNotBe(created.Version);

        using var same = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            Replace(setup, version, rent: 5_000_000, note: "Ghi chú riêng")
        );
        same.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonDocument
            .Parse(await same.Content.ReadAsStringAsync())
            .RootElement.GetProperty("version")
            .GetUInt32()
            .ShouldBe(version);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await db
            .AuditEvents.Where(item => item.Action == AuditAction.UpdateContract)
            .ToListAsync();
        audits.Count.ShouldBe(1);
        audits[0].ChangesJson.ShouldContain("RentAmount");
        audits[0].ChangesJson.ShouldContain("Note");
        audits[0].ChangesJson.ShouldNotContain("5000000");
        audits[0].ChangesJson.ShouldNotContain("Ghi chú");
    }

    [Test]
    public async Task UpdateShouldRejectAStaleVersionAndAMissingMember()
    {
        var setup = await ArrangeAsync("CTR-STALE");
        var created = await CreateOkAsync(setup.Manager, setup);
        using (
            var first = await SendAsync(
                setup.Manager,
                HttpMethod.Put,
                setup.Property.Id,
                $"/{created.Id:D}",
                Replace(setup, created.Version, rent: 1)
            )
        )
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var stale = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            Replace(setup, created.Version, rent: 2)
        );
        (await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict")).Dispose();

        // A full replace needs every member; leaving one out is a 400, never a silent default.
        using var partial = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            new
            {
                roomId = setup.RoomId,
                startDate = s_start,
                version = 2,
            }
        );
        partial.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task SubmitShouldNameMissingTermsThenLockTheDraftUntilRevised()
    {
        var setup = await ArrangeAsync("CTR-SUB");
        var created = await CreateOkAsync(setup.Manager, setup);

        using var early = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.Property.Id,
            $"/{created.Id:D}/submit",
            new { version = created.Version }
        );
        using var problem = await ProblemAsync(
            early,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        var fields = problem.RootElement.GetProperty("errors").ToString();
        fields.ShouldContain("BillingDay");
        fields.ShouldContain("ChargeStartBasis");
        fields.ShouldContain("AgreedDepositAmount");

        // A zero deposit is a decision, so it passes.
        using var filled = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            Replace(setup, created.Version, deposit: 0)
        );
        var version = JsonDocument
            .Parse(await filled.Content.ReadAsStringAsync())
            .RootElement.GetProperty("version")
            .GetUInt32();
        using var submitted = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.Property.Id,
            $"/{created.Id:D}/submit",
            new { version }
        );
        var text = await submitted.Content.ReadAsStringAsync();
        submitted.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        using var after = JsonDocument.Parse(text);
        after.RootElement.GetProperty("status").GetString().ShouldBe("pending_signature");
        var pendingVersion = after.RootElement.GetProperty("version").GetUInt32();

        using var edit = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            Replace(setup, pendingVersion, rent: 9, deposit: 0)
        );
        (await ProblemAsync(edit, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        using var again = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.Property.Id,
            $"/{created.Id:D}/submit",
            new { version = pendingVersion }
        );
        (await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();

        using var revised = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.Property.Id,
            $"/{created.Id:D}/revise",
            new { version = pendingVersion }
        );
        revised.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonDocument
            .Parse(await revised.Content.ReadAsStringAsync())
            .RootElement.GetProperty("status")
            .GetString()
            .ShouldBe("draft");
    }

    [Test]
    public async Task SubmitShouldFailWhenTheRoomWentInactiveAfterTheDraft()
    {
        var setup = await ArrangeAsync("CTR-RECHK");
        var created = await CreateOkAsync(setup.Manager, setup);
        using var filled = await SendAsync(
            setup.Manager,
            HttpMethod.Put,
            setup.Property.Id,
            $"/{created.Id:D}",
            Replace(setup, created.Version)
        );
        var version = JsonDocument
            .Parse(await filled.Content.ReadAsStringAsync())
            .RootElement.GetProperty("version")
            .GetUInt32();
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var room = await db.Rooms.SingleAsync(candidate => candidate.Id == setup.RoomId);
            room.Deactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
            await db.SaveChangesAsync();
        }

        using var response = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup.Property.Id,
            $"/{created.Id:D}/submit",
            new { version }
        );

        (await ProblemAsync(response, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
    }

    [Test]
    public async Task ReadShouldStayInsideTheRoutePropertyAndHideParticipantsFromACashier()
    {
        var setup = await ArrangeAsync("CTR-READ");
        var created = await CreateOkAsync(setup.Manager, setup);
        var cashier = await StaffAsync(
            setup.Owner,
            "ctr-read-cash@local",
            setup.Property,
            Roles.CashierAccountant
        );
        var otherProperty = await HierarchyTestSupport.AddPropertyAsync("CTR-READ2");
        var otherManager = await StaffAsync(
            setup.Owner,
            "ctr-read2@local",
            otherProperty,
            Roles.Manager
        );

        using var manager = await Detail(setup.Manager, setup.Property.Id, created.Id);
        var members = manager.RootElement.GetProperty("members");
        members.GetArrayLength().ShouldBe(1);
        members[0].GetProperty("fullName").GetString().ShouldBe("Nguyễn Văn An");
        members[0].GetProperty("isPrimary").GetBoolean().ShouldBeTrue();

        using var cashierView = await Detail(cashier, setup.Property.Id, created.Id);
        cashierView.RootElement.TryGetProperty("members", out _).ShouldBeFalse();
        cashierView
            .RootElement.GetProperty("primaryHolderPhone")
            .GetString()
            .ShouldBe("0901 234 567");
        cashierView
            .RootElement.GetProperty("terms")
            .GetProperty("rentAmount")
            .GetInt64()
            .ShouldBe(100);

        // Another Property's manager gets the same 404 whatever the route, so existence stays hidden.
        using var foreign = await SendAsync(
            otherManager,
            HttpMethod.Get,
            setup.Property.Id,
            $"/{created.Id:D}"
        );
        (await ProblemAsync(foreign, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
        using var wrongRoute = await SendAsync(
            otherManager,
            HttpMethod.Get,
            otherProperty.Id,
            $"/{created.Id:D}"
        );
        (await ProblemAsync(wrongRoute, HttpStatusCode.NotFound, "resource_not_found")).Dispose();

        using var cashierWrite = await SendAsync(
            cashier,
            HttpMethod.Post,
            setup.Property.Id,
            $"/{created.Id:D}/revise",
            new { version = created.Version }
        );
        cashierWrite.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task SearchShouldFilterScopeFirstAndKeepHolderNamesFromACashier()
    {
        var setup = await ArrangeAsync("CTR-SRCH");
        var other = await HierarchyTestSupport.AddPropertyAsync("CTR-SRCH2");
        var otherManager = await StaffAsync(setup.Owner, "ctr-srch2@local", other, Roles.Manager);
        var otherRoom = await RoomMutationTests.AddRoomAsync(other.Id, code: "X1");
        var otherTenant = await CreateIdAsync(
            otherManager,
            other.Id,
            new { fullName = "Người Khác", phone = "0900 000 002" }
        );
        using (
            var foreign = await CreateAsync(
                otherManager,
                other.Id,
                new
                {
                    roomId = otherRoom.Id,
                    startDate = s_start,
                    primaryContractHolderTenantId = otherTenant,
                }
            )
        )
        {
            foreign.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        var first = await CreateOkAsync(setup.Manager, setup);
        var second = await CreateOkAsync(setup.Manager, setup);
        var cashier = await StaffAsync(
            setup.Owner,
            "ctr-srch-cash@local",
            setup.Property,
            Roles.CashierAccountant
        );

        using var all = await SearchAsync(setup.Manager, setup.Property.Id, new { });
        all.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(2);
        all.RootElement.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("code").GetString())
            .ShouldBe(["HD-CTR-SRCH-0002", "HD-CTR-SRCH-0001"]);
        all.RootElement.GetProperty("items")[0]
            .GetProperty("holderName")
            .GetString()
            .ShouldBe("Nguyễn Văn An");

        using var byCode = await SearchAsync(
            setup.Manager,
            setup.Property.Id,
            new { code = "0001" }
        );
        byCode.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        using var byHolder = await SearchAsync(
            setup.Manager,
            setup.Property.Id,
            new { holderName = "nguyen van an" }
        );
        byHolder.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(2);
        using var noHolder = await SearchAsync(
            setup.Manager,
            setup.Property.Id,
            new { holderName = "Người Khác" }
        );
        noHolder.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
        using var byStatus = await SearchAsync(
            setup.Manager,
            setup.Property.Id,
            new { status = "pending_signature" }
        );
        byStatus.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
        using var byDate = await SearchAsync(
            setup.Manager,
            setup.Property.Id,
            new { startFrom = s_start.AddDays(1) }
        );
        byDate.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);

        using var cashierList = await SearchAsync(cashier, setup.Property.Id, new { });
        var row = cashierList.RootElement.GetProperty("items")[0];
        row.GetProperty("holderName").ValueKind.ShouldBe(JsonValueKind.Null);
        row.GetProperty("holderPhone").GetString().ShouldBe("0901 234 567");
        using var cashierByName = await SendAsync(
            cashier,
            HttpMethod.Post,
            setup.Property.Id,
            "/search",
            new { holderName = "An" }
        );
        cashierByName.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        first.Id.ShouldNotBe(second.Id);
    }

    private static async Task<JsonDocument> Detail(string token, Guid propertyId, Guid id)
    {
        using var response = await SendAsync(token, HttpMethod.Get, propertyId, $"/{id:D}");
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }

    private static async Task<JsonDocument> SearchAsync(string token, Guid propertyId, object body)
    {
        using var response = await SendAsync(token, HttpMethod.Post, propertyId, "/search", body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }
}
