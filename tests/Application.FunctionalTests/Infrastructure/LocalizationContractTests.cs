using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class LocalizationContractTests : TestBase
{
    private WebApiFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void StartHost()
    {
        _factory = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        _client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );
    }

    [OneTimeTearDown]
    public async Task StopHost()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task RoomDataOrderingAndAuditCursorsShouldBeIndependentOfLanguage()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var property = await HierarchyTestSupport.AddPropertyAsync("I18N-DATA");
        foreach (var language in new[] { "en", "vi" })
        {
            using var created = await SendAsync(
                token,
                language,
                HttpMethod.Post,
                $"/api/v1/properties/{property.Id}/rooms",
                new CreateRoomRequest(
                    $"R-{language}",
                    "Phòng của tôi",
                    long.MaxValue,
                    2,
                    "available",
                    Area: Room.MaximumArea
                )
            );
            var room = await HierarchyTestSupport.ReadAsync<RoomResponse>(
                created,
                HttpStatusCode.Created
            );
            room.CurrentRentalAmount.ShouldBe(long.MaxValue);
            room.Area.ShouldBe(Room.MaximumArea);
            room.TypeLabel.ShouldBe("Phòng của tôi");
            using var raw = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            raw.RootElement.GetProperty("currentRentalAmount")
                .ValueKind.ShouldBe(JsonValueKind.Number);
            raw.RootElement.GetProperty("currentRentalAmount").GetInt64().ShouldBe(long.MaxValue);
            raw.RootElement.GetProperty("area").GetDecimal().ShouldBe(Room.MaximumArea);

            using var updated = await SendAsync(
                token,
                language,
                HttpMethod.Put,
                $"/api/v1/properties/{property.Id}/rooms/{room.Id}",
                new UpdateRoomRequest(
                    "Tên phòng đã đổi",
                    long.MaxValue - 1,
                    3,
                    room.Version,
                    Area: 1234.50m
                )
            );
            updated.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await updated.Content.ReadAsStringAsync()
            );
        }

        using var english = await SendAsync(
            token,
            "en",
            HttpMethod.Get,
            $"/api/v1/properties/{property.Id}/rooms?status=available&page=1&pageSize=100"
        );
        using var vietnamese = await SendAsync(
            token,
            "vi",
            HttpMethod.Get,
            $"/api/v1/properties/{property.Id}/rooms?status=available&page=1&pageSize=100"
        );
        english.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await vietnamese.Content.ReadAsStringAsync()).ShouldBe(
            await english.Content.ReadAsStringAsync()
        );

        using var firstResponse = await SendAsync(
            token,
            "vi",
            HttpMethod.Get,
            $"/api/v1/audit-events?propertyId={property.Id}&resourceType=Room&limit=1"
        );
        var first = await HierarchyTestSupport.ReadAsync<AuditPageResponse<AuditSummaryResponse>>(
            firstResponse
        );
        first.HasMore.ShouldBeTrue();
        first.NextCursor.ShouldNotBeNullOrWhiteSpace();
        using var nextResponse = await SendAsync(
            token,
            "en",
            HttpMethod.Get,
            $"/api/v1/audit-events?cursor={Uri.EscapeDataString(first.NextCursor)}"
        );
        var next = await HierarchyTestSupport.ReadAsync<AuditPageResponse<AuditSummaryResponse>>(
            nextResponse
        );
        next.Items.ShouldNotBeEmpty();
        next.Items.Select(item => item.Id)
            .Intersect(first.Items.Select(item => item.Id))
            .ShouldBeEmpty();
        first.Items[0].OccurredAtUtc.Offset.ShouldBe(TimeSpan.Zero);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rooms = await db.Rooms.AsNoTracking().ToArrayAsync();
        rooms.Length.ShouldBe(2);
        rooms.ShouldAllBe(room =>
            room.CurrentRentalPrice.Amount == long.MaxValue - 1
            && room.Area == 1234.50m
            && room.TypeLabel == "Tên phòng đã đổi"
        );
        var events = await db
            .AuditEvents.AsNoTracking()
            .Where(item => item.Action == AuditAction.UpdateRoom)
            .ToArrayAsync();
        events.Length.ShouldBe(2);
        foreach (var audit in events)
        {
            audit.ResourceType.ShouldBe("Room");
            audit.Outcome.ShouldBe("Succeeded");
            using var response = await SendAsync(
                token,
                "vi",
                HttpMethod.Get,
                $"/api/v1/audit-events/{audit.Id}"
            );
            var detail = await HierarchyTestSupport.ReadAsync<AuditDetailResponse>(response);
            detail
                .Changes.Single(change => change.Name == "TypeLabel")
                .After.ShouldBe("Tên phòng đã đổi");
            detail
                .Changes.Single(change => change.Name == "CurrentRentalAmount")
                .After.ShouldBe("9223372036854775806");
            detail.Changes.Single(change => change.Name == "Area").After.ShouldBe("1234.50");
        }

        using var enMetadata = await SendAsync(
            token,
            "en",
            HttpMethod.Get,
            "/api/v1/audit-events/filter-options"
        );
        using var viMetadata = await SendAsync(
            token,
            "vi",
            HttpMethod.Get,
            "/api/v1/audit-events/filter-options"
        );
        (await enMetadata.Content.ReadAsStringAsync()).ShouldBe(
            await viMetadata.Content.ReadAsStringAsync()
        );
    }

    [TestCase("en")]
    [TestCase("vi")]
    public async Task InvalidWritesShouldKeepAtomicityAndAuditReasons(string language)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var property = await HierarchyTestSupport.AddPropertyAsync("I18N-INVALID");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditCount = await db.AuditEvents.CountAsync();
        using var invalid = await SendAsync(
            token,
            language,
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/rooms",
            new CreateRoomRequest("R", "Studio", 0, 1, "available", Area: -1)
        );
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().ShouldBe("validation_failed");
        problem
            .RootElement.GetProperty("errors")
            .GetProperty("Area")[0]
            .GetString()
            .ShouldBe(
                language == "en"
                    ? "The supplied value is invalid."
                    : "Giá trị đã cung cấp không hợp lệ."
            );
        (await db.Rooms.CountAsync()).ShouldBe(0);
        (await db.AuditEvents.CountAsync()).ShouldBe(auditCount);

        var existing = await RoomMutationTests.AddRoomAsync(property.Id, code: "DUP");
        using var duplicate = await SendAsync(
            token,
            language,
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/rooms",
            new CreateRoomRequest(existing.Code, "Studio", 0, 1, "available")
        );
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await db.Rooms.CountAsync()).ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.CreateRoom
                && item.Outcome == AuditOutcome.Denied
                && item.ReasonCode == AuditReasonCode.RoomDuplicateCode
            )
        ).ShouldBe(1);

        using var weak = await SendAsync(
            token,
            language,
            HttpMethod.Post,
            "/api/v1/users",
            Account("aa")
        );
        weak.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await db.Users.CountAsync()).ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.CreateUser && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(0);
        (
            await db.AuditEvents.CountAsync(item =>
                item.Action == AuditAction.CreateUser
                && item.Outcome == AuditOutcome.Denied
                && item.ReasonCode == AuditReasonCode.UserCredentialRejected
            )
        ).ShouldBe(1);
        using var weakBody = JsonDocument.Parse(await weak.Content.ReadAsStringAsync());
        weakBody
            .RootElement.GetProperty("errors")
            .GetProperty("credentials.initialPassword")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldContain(
                language == "en"
                    ? "Passwords must be at least 6 characters."
                    : "Mật khẩu phải có ít nhất 6 ký tự."
            );
    }

    [TestCase("en")]
    [TestCase("vi")]
    public async Task AccountCreationChangeAndResetShouldRetainIdentityBehavior(string language)
    {
        const string originalPassword = "SyntheticCredential1234!";
        const string changedPassword = "SyntheticChanged5678!";
        const string resetPassword = "SyntheticReset9012!";
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        using var created = await SendAsync(
            token,
            language,
            HttpMethod.Post,
            "/api/v1/users",
            Account(originalPassword)
        );
        var account = await HierarchyTestSupport.ReadAsync<UserAccountResponse>(
            created,
            HttpStatusCode.Created
        );
        account.DisplayName.ShouldBe("Nguyễn Bình");
        account.CreatedAtUtc!.Value.Offset.ShouldBe(TimeSpan.Zero);
        var targetToken = await HierarchyTestSupport.TokenAsync(account.Id);
        using var rejectedChange = await SendAsync(
            targetToken,
            language,
            HttpMethod.Post,
            "/api/v1/users/change-password",
            new ChangeOwnPasswordRequest(account.AccessVersion, "WrongSecret", changedPassword)
        );
        rejectedChange.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var failure = JsonDocument.Parse(await rejectedChange.Content.ReadAsStringAsync());
        failure
            .RootElement.GetProperty("errors")
            .GetProperty("currentPassword")[0]
            .GetString()
            .ShouldBe(
                language == "en" ? "Incorrect password." : "Mật khẩu hiện tại không chính xác."
            );
        using var changed = await SendAsync(
            targetToken,
            language,
            HttpMethod.Post,
            "/api/v1/users/change-password",
            new ChangeOwnPasswordRequest(account.AccessVersion, originalPassword, changedPassword)
        );
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var revoked = await SendAsync(
            targetToken,
            language,
            HttpMethod.Get,
            "/api/v1/users/me"
        );
        revoked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var version = await db
            .Users.Where(user => user.Id == account.Id)
            .Select(user => user.AccessVersion)
            .SingleAsync();
        using var reset = await SendAsync(
            token,
            language,
            HttpMethod.Post,
            $"/api/v1/users/{account.Id}/reset-password",
            new ResetUserPasswordRequest(version, resetPassword, "Khôi phục tài khoản")
        );
        reset.StatusCode.ShouldBe(HttpStatusCode.OK, await reset.Content.ReadAsStringAsync());
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var persisted = (await manager.FindByIdAsync(account.Id.ToString()))!;
        (await manager.CheckPasswordAsync(persisted, resetPassword)).ShouldBeTrue();
        (await manager.CheckPasswordAsync(persisted, originalPassword)).ShouldBeFalse();
        persisted.DisplayName.ShouldBe("Nguyễn Bình");
    }

    private static CreateUserAccountRequest Account(string password) =>
        new(
            new("localization@example.test", "Nguyễn Bình"),
            new(password),
            new(true, []),
            "Tạo tài khoản kiểm thử"
        );

    private async Task<HttpResponseMessage> SendAsync(
        string token,
        string language,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.AcceptLanguage.ParseAdd(language);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        var response = await _client.SendAsync(request);
        response.Content.Headers.ContentLanguage.ShouldBe([language]);
        return response;
    }
}
