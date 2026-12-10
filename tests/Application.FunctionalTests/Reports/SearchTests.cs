using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Billing;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Reports;

public sealed class SearchTests : TestBase
{
    private const string Route = "/api/v1/search";
    private const string HolderPhone = "0901 234 567";
    private const string RoommatePhone = "0900 111 222";
    private const string DocumentNumber = "079099000123";

    private sealed record Seeded(
        ContractFlow.Setup Setup,
        BillingTestSupport.Issued Issued,
        string InvoiceCode,
        string ContractCode,
        Guid HolderId,
        Guid RoommateId
    );

    private static async Task<JsonDocument> SearchAsync(
        string token,
        object body,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            Route,
            body
        );
        return await ContractFlow.ReadAsync(response, expected);
    }

    private static IReadOnlyList<JsonElement> Items(JsonDocument json, string kind) =>
        [
            .. json
                .RootElement.GetProperty("groups")
                .EnumerateArray()
                .Where(group => group.GetProperty("kind").GetString() == kind)
                .SelectMany(group => group.GetProperty("items").EnumerateArray()),
        ];

    private static int Total(JsonDocument json, string kind) =>
        json
            .RootElement.GetProperty("groups")
            .EnumerateArray()
            .Where(group => group.GetProperty("kind").GetString() == kind)
            .Select(group => group.GetProperty("totalCount").GetInt32())
            .SingleOrDefault();

    private static string[] Kinds(JsonDocument json) =>
        [
            .. json
                .RootElement.GetProperty("groups")
                .EnumerateArray()
                .Select(group => group.GetProperty("kind").GetString()!),
        ];

    private static async Task<Seeded> SeedAsync(string code, string holder, Guid? owner = null)
    {
        var setup = await ContractFlow.ArrangeAsync(code, owner);
        var issued = await BillingTestSupport.IssuedAsync(
            setup,
            setup.RoomId,
            holder,
            "Trần Thị Bình"
        );
        var invoice = await BillingTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Get,
            $"{BillingTestSupport.Base(setup)}/invoices/{issued.InvoiceId:D}",
            null
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db
            .Contracts.AsNoTracking()
            .Include(candidate => candidate.Members)
            .SingleAsync(candidate => candidate.Id == issued.ContractId);
        var holderId = contract.Members.Single(member => member.IsPrimary).TenantId;
        var roommateId = await db
            .Occupancies.Where(stay =>
                stay.ContractId == issued.ContractId && stay.TenantId != holderId
            )
            .Select(stay => stay.TenantId)
            .SingleAsync();
        return new(
            setup,
            issued,
            invoice.GetProperty("code").GetString()!,
            contract.Code,
            holderId,
            roommateId
        );
    }

    private static Task<Guid> AddTenantWithDocumentAsync(Seeded seeded) =>
        TenantTestSupport.CreateIdAsync(
            seeded.Setup.Manager,
            seeded.Setup.Property.Id,
            new
            {
                fullName = "Đặng Quốc Khánh",
                phone = "0988 777 666",
                identityDocument = new
                {
                    type = "CCCD",
                    number = DocumentNumber,
                    issueDate = "2021-06-10",
                    issuePlace = (string?)null,
                },
            }
        );

    private static async Task SetDueDateAsync(Guid invoiceId, DateOnly dueDate)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db
            .Invoices.Where(invoice => invoice.Id == invoiceId)
            .ExecuteUpdateAsync(set => set.SetProperty(invoice => invoice.DueDate, dueDate));
    }

    [Test]
    public async Task CashierShouldFindATenantByPhoneInScopeWithTheHolderPhoneWholeAndOthersMasked()
    {
        var own = await SeedAsync("SRCH-PHONE-A", "Nguyễn Văn An");
        await SeedAsync("SRCH-PHONE-B", "Lý Văn Bảo", own.Setup.Owner);

        using var holder = await SearchAsync(own.Setup.Cashier, new { term = HolderPhone });
        using var roommate = await SearchAsync(own.Setup.Cashier, new { term = RoommatePhone });

        var found = Items(holder, "tenant").ShouldHaveSingleItem();
        found.GetProperty("id").GetGuid().ShouldBe(own.HolderId);
        found.GetProperty("propertyId").GetGuid().ShouldBe(own.Setup.Property.Id);
        found.GetProperty("matchedOn").GetString().ShouldBe("phone");
        found.GetProperty("isExactMatch").GetBoolean().ShouldBeTrue();
        found.GetProperty("phone").GetString().ShouldBe(HolderPhone);
        Total(holder, "tenant").ShouldBe(1);
        var masked = Items(roommate, "tenant").ShouldHaveSingleItem();
        masked.GetProperty("id").GetGuid().ShouldBe(own.RoommateId);
        masked.GetProperty("phone").GetString().ShouldBe("*******222");
    }

    [Test]
    public async Task TenantResultsShouldKeepSensitiveFieldsOutOfTheShape()
    {
        var own = await SeedAsync("SRCH-SHAPE", "Nguyễn Văn An");
        await AddTenantWithDocumentAsync(own);

        using var json = await SearchAsync(own.Setup.Cashier, new { term = "Khánh" });

        var item = Items(json, "tenant").ShouldHaveSingleItem();
        item.EnumerateObject()
            .Select(property => property.Name)
            .ShouldBe(
                [
                    "kind",
                    "id",
                    "propertyId",
                    "propertyCode",
                    "code",
                    "title",
                    "roomCode",
                    "state",
                    "matchedOn",
                    "isExactMatch",
                    "phone",
                    "isOverdue",
                    "outstanding",
                    "dueDate",
                ],
                ignoreOrder: true
            );
        item.GetProperty("phone").GetString().ShouldBe("*******666");
        json.RootElement.GetRawText().ShouldNotContain(DocumentNumber);
    }

    [Test]
    public async Task CashierSearchingByDocumentNumberShouldGetNothingWhileTheManagerFindsTheTenant()
    {
        var own = await SeedAsync("SRCH-DOC", "Nguyễn Văn An");
        var tenantId = await AddTenantWithDocumentAsync(own);

        using var cashier = await SearchAsync(own.Setup.Cashier, new { term = DocumentNumber });
        using var manager = await SearchAsync(own.Setup.Manager, new { term = DocumentNumber });

        Items(cashier, "tenant").ShouldBeEmpty();
        Total(cashier, "tenant").ShouldBe(0);
        cashier.RootElement.GetProperty("canSearchDocumentNumber").GetBoolean().ShouldBeFalse();
        cashier.RootElement.GetRawText().ShouldNotContain("Khánh");
        var found = Items(manager, "tenant").ShouldHaveSingleItem();
        found.GetProperty("id").GetGuid().ShouldBe(tenantId);
        found.GetProperty("matchedOn").GetString().ShouldBe("documentNumber");
        found.GetProperty("phone").GetString().ShouldBe("0988 777 666");
        manager.RootElement.GetProperty("canSearchDocumentNumber").GetBoolean().ShouldBeTrue();
        manager.RootElement.GetRawText().ShouldNotContain(DocumentNumber);
    }

    [Test]
    public async Task AResourceOutsideTheScopeShouldLookExactlyLikeOneThatDoesNotExist()
    {
        var own = await SeedAsync("SRCH-OUT-A", "Nguyễn Văn An");
        var other = await SeedAsync("SRCH-OUT-B", "Lý Văn Bảo", own.Setup.Owner);

        foreach (var term in new[] { other.InvoiceCode, other.ContractCode, "Lý Văn Bảo" })
        {
            using var outside = await SearchAsync(own.Setup.Cashier, new { term });
            using var missing = await SearchAsync(own.Setup.Cashier, new { term = "Zzzz Qqqq" });

            outside
                .RootElement.GetProperty("groups")
                .GetRawText()
                .ShouldBe(missing.RootElement.GetProperty("groups").GetRawText(), term);
        }
        using var detail = await HierarchyTestSupport.SendAsync(
            own.Setup.Cashier,
            HttpMethod.Get,
            $"{TenantTestSupport.Route(own.Setup.Property.Id)}/{other.HolderId:D}"
        );
        detail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task CashierShouldGetFinancialContextOnlyAndBeToldTheRoomKindIsDenied()
    {
        var own = await SeedAsync("SRCH-CASH", "Nguyễn Văn An");

        using var json = await SearchAsync(own.Setup.Cashier, new { term = "R101" });
        using var contract = await SearchAsync(
            own.Setup.Cashier,
            new { term = own.ContractCode, kinds = new[] { "contract" } }
        );

        Kinds(json).ShouldBe(["tenant", "contract", "invoice", "debt"], ignoreOrder: true);
        json.RootElement.GetProperty("deniedKinds")
            .EnumerateArray()
            .Select(kind => kind.GetString())
            .ShouldBe(["room"]);
        Total(json, "contract").ShouldBe(0);
        var item = Items(contract, "contract").ShouldHaveSingleItem();
        item.GetProperty("code").GetString().ShouldBe(own.ContractCode);
        item.GetProperty("roomCode").GetString().ShouldBe("R101");
        item.GetProperty("title").GetString().ShouldBe(own.ContractCode);
        contract.RootElement.GetRawText().ShouldNotContain("Nguyễn Văn An");
    }

    [Test]
    public async Task OnlyRequestingAKindTheCallerCannotReadShouldBeForbidden()
    {
        var own = await SeedAsync("SRCH-DENY", "Nguyễn Văn An");

        using var response = await HierarchyTestSupport.SendAsync(
            own.Setup.Cashier,
            HttpMethod.Post,
            Route,
            new { term = "R101", kinds = new[] { "room" } }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("R101");
    }

    [Test]
    public async Task AUserWithNoPropertyAccessShouldBeForbidden()
    {
        await SeedAsync("SRCH-NOACCESS", "Nguyễn Văn An");
        var userId = await TestApp.RunAsUserAsync("srch-nobody@local", "Testing1234!", []);
        var token = await HierarchyTestSupport.TokenAsync(userId);

        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            Route,
            new { term = "R101" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task ScopeShouldIntersectWithTheKindCapabilityAndOwnerShouldSeeEveryProperty()
    {
        var own = await SeedAsync("SRCH-SCOPE-A", "Nguyễn Văn An");
        var other = await SeedAsync("SRCH-SCOPE-B", "Lý Văn Bảo", own.Setup.Owner);
        var ownerToken = await HierarchyTestSupport.TokenAsync(own.Setup.Owner);

        using var manager = await SearchAsync(own.Setup.Manager, new { term = "R101" });
        using var owner = await SearchAsync(ownerToken, new { term = "R101" });

        Total(manager, "room").ShouldBe(1);
        Items(manager, "room")
            .ShouldHaveSingleItem()
            .GetProperty("propertyId")
            .GetGuid()
            .ShouldBe(own.Setup.Property.Id);
        Total(owner, "room").ShouldBe(2);
        Items(owner, "room")
            .Select(item => item.GetProperty("propertyId").GetGuid())
            .ShouldBe([own.Setup.Property.Id, other.Setup.Property.Id], ignoreOrder: true);
        Total(owner, "tenant").ShouldBe(0);
    }

    [Test]
    public async Task ExactCodeMatchesShouldComeBeforePartialOnesAndPageSizeShouldBoundEachGroup()
    {
        var own = await SeedAsync("SRCH-EXACT", "Nguyễn Văn An");
        foreach (var code in new[] { "R1010", "r101b", "X-R101" })
        {
            await ContractFlow.AddRoomAsync(own.Setup.Property.Id, code);
        }

        using var all = await SearchAsync(own.Setup.Manager, new { term = " r101 " });
        using var first = await SearchAsync(
            own.Setup.Manager,
            new
            {
                term = "R101",
                kinds = new[] { "room" },
                pageSize = 2,
            }
        );

        Total(all, "room").ShouldBe(4);
        var rooms = Items(all, "room");
        rooms[0].GetProperty("code").GetString().ShouldBe("R101");
        rooms[0].GetProperty("isExactMatch").GetBoolean().ShouldBeTrue();
        rooms.Skip(1).ShouldAllBe(room => !room.GetProperty("isExactMatch").GetBoolean());
        Items(first, "room").Count.ShouldBe(2);
        Total(first, "room").ShouldBe(4);
        Kinds(first).ShouldBe(["room"]);
    }

    [Test]
    public async Task TenantNamesShouldMatchWithoutAccentsOrCase()
    {
        var own = await SeedAsync("SRCH-NAME", "Nguyễn Văn An");

        using var json = await SearchAsync(own.Setup.Manager, new { term = "nguyen van" });

        Items(json, "tenant")
            .ShouldHaveSingleItem()
            .GetProperty("title")
            .GetString()
            .ShouldBe("Nguyễn Văn An");
        Items(json, "debt")
            .ShouldHaveSingleItem()
            .GetProperty("matchedOn")
            .GetString()
            .ShouldBe("recipient");
    }

    [Test]
    public async Task DebtStateShouldFollowTheAllocationsAndDueDateNowNotAStoredFlag()
    {
        var own = await SeedAsync("SRCH-DEBT", "Nguyễn Văn An");
        var setup = own.Setup;
        var body = new { term = own.InvoiceCode, kinds = new[] { "debt", "invoice" } };

        using (var unpaid = await SearchAsync(setup.Cashier, body))
        {
            var debt = Items(unpaid, "debt").ShouldHaveSingleItem();
            debt.GetProperty("id").GetGuid().ShouldBe(own.Issued.InvoiceId);
            debt.GetProperty("state").GetString().ShouldBe("unpaid");
            debt.GetProperty("isOverdue").GetBoolean().ShouldBeFalse();
            debt.GetProperty("outstanding").GetInt64().ShouldBe(own.Issued.Total);
            debt.GetProperty("isExactMatch").GetBoolean().ShouldBeTrue();
        }

        await SetDueDateAsync(own.Issued.InvoiceId, ContractFlow.Today.AddDays(-3));
        using (
            var overdue = await SearchAsync(
                setup.Cashier,
                new { term = own.InvoiceCode, debtState = "overdue" }
            )
        )
        {
            Items(overdue, "debt")
                .ShouldHaveSingleItem()
                .GetProperty("isOverdue")
                .GetBoolean()
                .ShouldBeTrue();
        }

        var half = own.Issued.Total / 2;
        using (
            var recorded = await BillingTestSupport.RecordAsync(
                setup.Cashier,
                setup,
                own.Issued.ContractId,
                half,
                new { invoiceId = own.Issued.InvoiceId, amount = half }
            )
        )
        {
            await BillingTestSupport.ReadAsync(recorded, HttpStatusCode.Created);
        }
        using (
            var partial = await SearchAsync(
                setup.Cashier,
                new { term = own.InvoiceCode, debtState = "partially_paid" }
            )
        )
        {
            var debt = Items(partial, "debt").ShouldHaveSingleItem();
            debt.GetProperty("state").GetString().ShouldBe("partially_paid");
            debt.GetProperty("outstanding").GetInt64().ShouldBe(own.Issued.Total - half);
        }
        using (
            var notUnpaid = await SearchAsync(
                setup.Cashier,
                new { term = own.InvoiceCode, debtState = "unpaid" }
            )
        )
        {
            Total(notUnpaid, "debt").ShouldBe(0);
        }

        using (
            var settled = await BillingTestSupport.RecordAsync(
                setup.Cashier,
                setup,
                own.Issued.ContractId,
                own.Issued.Total - half,
                new { invoiceId = own.Issued.InvoiceId, amount = own.Issued.Total - half }
            )
        )
        {
            await BillingTestSupport.ReadAsync(settled, HttpStatusCode.Created);
        }
        using var paid = await SearchAsync(setup.Cashier, body);
        Total(paid, "debt").ShouldBe(0);
        Items(paid, "invoice")
            .ShouldHaveSingleItem()
            .GetProperty("state")
            .GetString()
            .ShouldBe("issued");
    }

    [Test]
    public async Task InvalidRequestsShouldReturnFieldErrorsWithoutEchoingTheTerm()
    {
        var own = await SeedAsync("SRCH-INVALID", "Nguyễn Văn An");

        foreach (
            var (body, field) in new (object, string)[]
            {
                (new { term = "x" }, "term"),
                (new { term = "ab", kinds = new[] { "vehicle" } }, "kinds"),
                (new { term = "ab", pageSize = 26 }, "pageSize"),
                (new { term = "ab", debtState = "paid" }, "debtState"),
            }
        )
        {
            using var response = await HierarchyTestSupport.SendAsync(
                own.Setup.Cashier,
                HttpMethod.Post,
                Route,
                body
            );
            var text = await response.Content.ReadAsStringAsync();

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, text);
            text.ShouldContain($"\"{field}\"");
        }
    }

    [Test]
    public async Task ResponsesShouldNotBeCachedAndAnEmptySearchShouldBeAnExplicitEmptyState()
    {
        var own = await SeedAsync("SRCH-CACHE", "Nguyễn Văn An");

        using var response = await HierarchyTestSupport.SendAsync(
            own.Setup.Manager,
            HttpMethod.Post,
            Route,
            new { term = "no such thing" }
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        Kinds(json).ShouldBe(["room", "tenant", "contract", "invoice", "debt"]);
        foreach (var kind in Kinds(json))
        {
            Total(json, kind).ShouldBe(0);
            Items(json, kind).ShouldBeEmpty();
        }
        json.RootElement.GetProperty("deniedKinds").GetArrayLength().ShouldBe(0);
    }
}
