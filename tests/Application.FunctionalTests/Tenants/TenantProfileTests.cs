using System.Net;
using System.Text;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

public sealed class TenantProfileTests : TestBase
{
    private static readonly object s_fullProfile = new
    {
        fullName = "Nguyễn Văn An",
        phone = "0901 234 567",
        email = "an@example.vn",
        gender = "male",
        dateOfBirth = "1999-04-01",
        permanentAddress = "Số 1\nPhường Bến Nghé",
        occupation = "Kỹ sư",
        workplaceOrSchool = "Công ty A",
        note = "Ghi chú\r\nhai dòng",
        emergencyContact = new
        {
            name = "Nguyễn Thị Bình",
            relationship = "Mẹ",
            phone = "0902 000 111",
            email = (string?)null,
        },
        identityDocument = new
        {
            type = "CCCD",
            number = "079099000123",
            issueDate = "2021-06-10",
            issuePlace = (string?)null,
        },
    };

    [Test]
    public async Task MinimalTenantShouldBeCreatedActiveAndFoundByAccentFreeName()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-MIN");
        var manager = await StaffAsync(owner, "ten-min@local", property, Roles.Manager);

        using var created = await CreateAsync(
            manager,
            property.Id,
            new { fullName = " Nguyễn Văn An " }
        );
        var text = await created.Content.ReadAsStringAsync();
        created.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        using var body = JsonDocument.Parse(text);
        body.RootElement.EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "propertyId", "version"]);
        var id = body.RootElement.GetProperty("id").GetGuid();
        body.RootElement.GetProperty("propertyId").GetGuid().ShouldBe(property.Id);
        created.Headers.Location!.ToString().ShouldBe($"{Route(property.Id)}/{id:D}");
        created.Headers.CacheControl!.NoStore.ShouldBeTrue();

        foreach (var criterion in new[] { "an", "AN", "van an", "NGUYEN" })
        {
            using var page = await SearchJsonAsync(
                manager,
                property.Id,
                new { fullName = criterion }
            );
            Names(page).ShouldBe(["Nguyễn Văn An"], criterion);
        }

        using var detail = await GetJsonAsync(manager, property.Id, id);
        var root = detail.RootElement;
        root.GetProperty("fullName").GetString().ShouldBe("Nguyễn Văn An");
        root.GetProperty("status").GetString().ShouldBe("active");
        root.GetProperty("propertyId").GetGuid().ShouldBe(property.Id);
        foreach (
            var optional in new[]
            {
                "phone",
                "email",
                "gender",
                "note",
                "emergencyContact",
                "dateOfBirth",
                "permanentAddress",
                "identityDocument",
            }
        )
        {
            root.GetProperty(optional).ValueKind.ShouldBe(JsonValueKind.Null, optional);
        }
        root.TryGetProperty("contracts", out _).ShouldBeFalse();
        root.TryGetProperty("occupancies", out _).ShouldBeFalse();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var link = await db.TenantPropertyLinks.SingleAsync();
        link.TenantId.ShouldBe(id);
        link.PropertyId.ShouldBe(property.Id);
        link.EndedAt.ShouldBeNull();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CreateTenant
        );
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.ResourceType.ShouldBe(AuditResourceType.Tenant);
        audit.ResourceId.ShouldBe(id);
        audit.PropertyId.ShouldBe(property.Id);
        audit.ChangesJson.ShouldContain("HasIdentityDocument");
        audit.ChangesJson.ShouldNotContain("Nguy");
    }

    [Test]
    public async Task FullProfileShouldRoundTripWithoutPersonalValuesInAuditOrReceipt()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-FULL");
        var manager = await StaffAsync(owner, "ten-full@local", property, Roles.Manager);

        var id = await CreateIdAsync(manager, property.Id, s_fullProfile);

        using var detail = await GetJsonAsync(manager, property.Id, id);
        var root = detail.RootElement;
        root.GetProperty("dateOfBirth").GetString().ShouldBe("1999-04-01");
        root.GetProperty("permanentAddress").GetString().ShouldBe("Số 1\nPhường Bến Nghé");
        root.GetProperty("note").GetString().ShouldBe("Ghi chú\r\nhai dòng");
        root.GetProperty("emergencyContact").GetProperty("relationship").GetString().ShouldBe("Mẹ");
        var document = root.GetProperty("identityDocument");
        document.GetProperty("type").GetString().ShouldBe("CCCD");
        document.GetProperty("number").GetString().ShouldBe("079099000123");
        document.GetProperty("issueDate").GetString().ShouldBe("2021-06-10");

        using var byPhone = await SearchJsonAsync(manager, property.Id, new { phone = "234-567" });
        Names(byPhone).ShouldBe(["Nguyễn Văn An"]);
        using var byDocument = await SearchJsonAsync(
            manager,
            property.Id,
            new { documentNumber = " 079099000123 " }
        );
        Names(byDocument).ShouldBe(["Nguyễn Văn An"]);
        byDocument
            .RootElement.GetProperty("items")[0]
            .EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "fullName", "phone", "status", "version"]);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CreateTenant
        );
        foreach (var value in new[] { "Nguy", "0901", "079099000123", "an@example", "1999" })
        {
            audit.ChangesJson.ShouldNotContain(value);
        }
        var receipt = (await db.IdempotencyRecords.SingleAsync()).ResponseBody!;
        receipt.ShouldNotContain("Nguy");
        receipt.ShouldNotContain("079099000123");
    }

    [Test]
    public async Task SensitiveWritesAndDocumentSearchShouldBeRejectedAndReadsShouldOmitHiddenKeys()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-SENS");
        var manager = await StaffAsync(owner, "ten-sens-manager@local", property, Roles.Manager);
        var clerk = await StaffAsync(
            owner,
            "ten-sens-clerk@local",
            property,
            Roles.CashierAccountant,
            Capabilities.TenantManage
        );
        var id = await CreateIdAsync(manager, property.Id, s_fullProfile);

        foreach (
            var body in new object[]
            {
                new { fullName = "A", dateOfBirth = "2000-01-01" },
                new { fullName = "A", permanentAddress = "Hà Nội" },
                new { fullName = "A", identityDocument = new { type = "other", number = "X1" } },
            }
        )
        {
            using var rejected = await CreateAsync(clerk, property.Id, body);
            await ProblemAsync(rejected, HttpStatusCode.Forbidden, "forbidden");
        }
        // Whitespace becomes null, so it is not a sensitive value.
        await CreateIdAsync(clerk, property.Id, new { fullName = "B", permanentAddress = "   " });

        using var documentSearch = await SearchAsync(
            clerk,
            property.Id,
            new { documentNumber = "079099000123" }
        );
        await ProblemAsync(documentSearch, HttpStatusCode.Forbidden, "forbidden");

        using var detail = await GetJsonAsync(clerk, property.Id, id);
        var root = detail.RootElement;
        foreach (var hidden in new[] { "dateOfBirth", "permanentAddress", "identityDocument" })
        {
            root.TryGetProperty(hidden, out _).ShouldBeFalse(hidden);
        }
        root.GetProperty("phone").GetString().ShouldBe("0901 234 567");
        root.GetProperty("emergencyContact")
            .GetProperty("name")
            .GetString()
            .ShouldBe("Nguyễn Thị Bình");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Tenants.CountAsync()).ShouldBe(2);
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.CreateTenant
                && item.Outcome == AuditOutcome.Denied
                && item.ReasonCode == AuditReasonCode.MissingCapability
            )
        ).ShouldBe(3);
        // Stored hidden data is untouched by the reader that cannot see it.
        (
            await db.Tenants.AsNoTracking().SingleAsync(item => item.Id == id)
        ).IdentityDocument!.Number.ShouldBe("079099000123");
    }

    [Test]
    public async Task HiddenDuplicateDocumentShouldBeRejectedWithoutAHint()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("TEN-DUP-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("TEN-DUP-B");
        var managerA = await StaffAsync(owner, "ten-dup-a@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "ten-dup-b@local", second, Roles.Manager);
        var existing = await CreateIdAsync(managerA, first.Id, s_fullProfile);

        using var duplicate = await CreateAsync(
            managerB,
            second.Id,
            new
            {
                fullName = "Người khác",
                identityDocument = new { type = "passport", number = " 079099000123 " },
            }
        );
        using var problem = await ProblemAsync(
            duplicate,
            HttpStatusCode.Conflict,
            "duplicate_resource"
        );
        var text = problem.RootElement.GetRawText();
        text.ShouldNotContain(existing.ToString("D"));
        text.ShouldNotContain(first.Id.ToString("D"));
        text.ShouldNotContain("Nguy");
        problem.RootElement.TryGetProperty("errors", out _).ShouldBeFalse();

        using var search = await SearchJsonAsync(
            managerB,
            second.Id,
            new { documentNumber = "079099000123" }
        );
        search.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
        using var hidden = await GetAsync(managerB, second.Id, existing);
        await ProblemAsync(hidden, HttpStatusCode.NotFound, "resource_not_found");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Tenants.CountAsync()).ShouldBe(1);
        (await db.TenantPropertyLinks.CountAsync()).ShouldBe(1);
        var denial = await db.AuditEvents.SingleAsync(item => item.Outcome == AuditOutcome.Denied);
        denial.ReasonCode.ShouldBe(AuditReasonCode.TenantDuplicateDocument);
        denial.PropertyId.ShouldBe(second.Id);
        denial.ResourceId.ShouldBeNull();
        denial.ChangesJson.ShouldNotContain("079099000123");
    }

    [Test]
    public async Task OnlyAnActiveLinkAtTheRoutePropertyShouldGrantReads()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var first = await HierarchyTestSupport.AddPropertyAsync("TEN-READ-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("TEN-READ-B");
        var linked = await CreateIdAsync(ownerToken, first.Id, new { fullName = "Linked" });
        var ended = await CreateIdAsync(ownerToken, first.Id, new { fullName = "Ended" });
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var link = await db.TenantPropertyLinks.SingleAsync(item => item.TenantId == ended);
            link.End(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        (await GetAsync(ownerToken, first.Id, linked)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var endedRead = await GetAsync(ownerToken, first.Id, ended);
        using var otherProperty = await GetAsync(ownerToken, second.Id, linked);
        using var missing = await GetAsync(ownerToken, first.Id, Guid.CreateVersion7());
        var bodies = new List<string>();
        foreach (var response in new[] { endedRead, otherProperty, missing })
        {
            using var problem = await ProblemAsync(
                response,
                HttpStatusCode.NotFound,
                "resource_not_found"
            );
            bodies.Add(problem.RootElement.GetProperty("title").GetString()!);
        }
        bodies.Distinct().Count().ShouldBe(1);
        using var page = await SearchJsonAsync(ownerToken, first.Id, new { });
        Names(page).ShouldBe(["Linked"]);
        using var empty = await SearchJsonAsync(ownerToken, second.Id, new { });
        empty.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
    }

    [Test]
    public async Task PropertyAndCapabilityChecksShouldPrecedeTenantLookup()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("TEN-AUTH-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("TEN-AUTH-B");
        var reader = await StaffAsync(
            owner,
            "ten-auth-reader@local",
            first,
            Roles.CashierAccountant
        );
        var outsider = await StaffAsync(owner, "ten-auth-outsider@local", second, Roles.Manager);
        var id = await CreateIdAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            first.Id,
            new { fullName = "A" }
        );

        using var noManage = await CreateAsync(
            reader,
            first.Id,
            new { fullName = "  ", gender = "bad" }
        );
        await ProblemAsync(noManage, HttpStatusCode.Forbidden, "forbidden");
        using var hiddenProperty = await GetAsync(outsider, first.Id, id);
        await ProblemAsync(hiddenProperty, HttpStatusCode.NotFound, "resource_not_found");
        using var hiddenSearch = await SearchAsync(outsider, first.Id, new { });
        await ProblemAsync(hiddenSearch, HttpStatusCode.NotFound, "resource_not_found");
        (await GetAsync(reader, first.Id, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task ScopeShouldApplyBeforeFiltersCountAndPaging()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var first = await HierarchyTestSupport.AddPropertyAsync("TEN-PAGE-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("TEN-PAGE-B");
        foreach (var name in new[] { "Đào Chi", "an Bình", "Ân Cường" })
        {
            await CreateIdAsync(token, first.Id, new { fullName = name, phone = "0901 111 222" });
        }
        foreach (var name in new[] { "An Hidden", "Ẩn Khác" })
        {
            await CreateIdAsync(token, second.Id, new { fullName = name, phone = "0901 111 222" });
        }

        using var firstPage = await SearchJsonAsync(
            token,
            first.Id,
            new { page = 1, pageSize = 2 }
        );
        firstPage.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(3);
        Names(firstPage).ShouldBe(["an Bình", "Ân Cường"]);
        using var secondPage = await SearchJsonAsync(
            token,
            first.Id,
            new { page = 2, pageSize = 2 }
        );
        Names(secondPage).ShouldBe(["Đào Chi"]);
        using var byName = await SearchJsonAsync(token, first.Id, new { fullName = "an" });
        byName.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(2);
        using var combined = await SearchJsonAsync(
            token,
            first.Id,
            new { fullName = "an", phone = "111222" }
        );
        combined.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(2);
        using var noMatch = await SearchJsonAsync(
            token,
            first.Id,
            new { fullName = "an", phone = "999" }
        );
        noMatch.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
        using var tooLarge = await SearchAsync(token, first.Id, new { pageSize = 101 });
        await ProblemAsync(tooLarge, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Test]
    public async Task FieldRulesShouldBehaveConsistently()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-RULES");
        var today = BusinessCalendar.Today(DateTimeOffset.UtcNow);
        var tomorrow = today.AddDays(1).ToString("yyyy-MM-dd");

        await RejectAsync(new { fullName = "   " }, "FullName");
        await RejectAsync(new { fullName = new string('a', 201) }, "FullName");
        await RejectAsync(new { fullName = "A\u0007" }, "FullName");
        await RejectAsync(new { fullName = "A\nB" }, "FullName");
        await RejectAsync(new { fullName = "A", gender = "Male" }, "Gender");
        await RejectAsync(new { fullName = "A", phone = "12" }, "Phone");
        await RejectAsync(new { fullName = "A", email = "a@b@c" }, "Email");
        await RejectAsync(new { fullName = "A", occupation = "x\ny" }, "Occupation");
        await RejectAsync(new { fullName = "A", dateOfBirth = tomorrow }, "DateOfBirth");
        await RejectAsync(
            new { fullName = "A", emergencyContact = new { name = "Mẹ", phone = " " } },
            "EmergencyContact.Phone"
        );
        await RejectAsync(
            new { fullName = "A", emergencyContact = new { name = " ", phone = "0901" } },
            "EmergencyContact.Name"
        );
        await RejectAsync(
            new { fullName = "A", identityDocument = new { type = "cccd", number = "1" } },
            "IdentityDocument.Type"
        );
        await RejectAsync(
            new { fullName = "A", identityDocument = new { type = "CCCD", number = " " } },
            "IdentityDocument.Number"
        );
        await RejectAsync(
            new
            {
                fullName = "A",
                identityDocument = new
                {
                    type = "CCCD",
                    number = "1",
                    issueDate = tomorrow,
                },
            },
            "IdentityDocument.IssueDate"
        );
        await RejectAsync(
            new
            {
                fullName = "A",
                dateOfBirth = "2000-01-02",
                identityDocument = new
                {
                    type = "CCCD",
                    number = "1",
                    issueDate = "2000-01-01",
                },
            },
            "IdentityDocument.IssueDate"
        );

        // A second user, so these requests stay under the per-user create limit.
        var bindingToken = await StaffAsync(
            owner,
            "ten-rules-binding@local",
            property,
            Roles.Manager
        );
        foreach (
            var json in new[]
            {
                """{"fullName":"A","nickname":"x"}""",
                """{"fullName":"A","emergencyContact":{"name":"B","phone":"0901","extra":1}}""",
                """{"fullName":"A","dateOfBirth":"01/02/2000"}""",
                // Missing required members fail binding without a field key.
                """{"phone":"0901"}""",
                """{"fullName":"A","emergencyContact":{"phone":"0901"}}""",
                """{"fullName":"A","identityDocument":{"type":"CCCD"}}""",
            }
        )
        {
            using var unknown = await CreateAsync(
                bindingToken,
                property.Id,
                new StringContent(json, Encoding.UTF8, "application/json")
            );
            await ProblemAsync(unknown, HttpStatusCode.BadRequest, "validation_failed");
        }
        using var missingKey = await CreateAsync(
            bindingToken,
            property.Id,
            new { fullName = "A" },
            sendKey: false
        );
        using var keyProblem = await ProblemAsync(
            missingKey,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        keyProblem
            .RootElement.GetProperty("errors")
            .TryGetProperty("Idempotency-Key", out _)
            .ShouldBeTrue();

        var astral = string.Concat(Enumerable.Repeat("😀", 200));
        var id = await CreateIdAsync(
            token,
            property.Id,
            new
            {
                fullName = astral,
                phone = "  ",
                email = "",
                gender = "unspecified",
                dateOfBirth = today.ToString("yyyy-MM-dd"),
                emergencyContact = new
                {
                    name = "Bạn",
                    relationship = " ",
                    email = "b@c",
                },
            }
        );
        using var detail = await GetJsonAsync(token, property.Id, id);
        var root = detail.RootElement;
        root.GetProperty("fullName").GetString().ShouldBe(astral);
        root.GetProperty("phone").ValueKind.ShouldBe(JsonValueKind.Null);
        root.GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null);
        root.GetProperty("emergencyContact")
            .GetProperty("relationship")
            .ValueKind.ShouldBe(JsonValueKind.Null);
        (await TestApp.CountAsync<BHMS_Backend.Domain.Tenants.Tenant>()).ShouldBe(1);

        async Task RejectAsync(object body, string field)
        {
            using var response = await CreateAsync(token, property.Id, body);
            using var problem = await ProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "validation_failed"
            );
            problem
                .RootElement.GetProperty("errors")
                .EnumerateObject()
                .Select(member => member.Name)
                .ShouldContain(field, problem.RootElement.GetRawText());
        }
    }
}
