using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Access;

/// <summary>
/// Pins what each role may do at an assigned Property over HTTP, so changes to how access is
/// stored or checked cannot change the outcome. Authorization runs before validation, so an
/// allowed probe fails later with 400 or 404 and a denied one returns 403.
/// </summary>
public sealed class RoleMatrixTests : TestBase
{
    private const string Password = "RoleMatrix1234!";

    // Bodies bind but fail validation, so an allowed request ends in 400 without writing.
    private static readonly object PropertyUpdate = new
    {
        Name = "",
        Address = (string?)null,
        Description = (string?)null,
        Version = 1,
    };
    private static readonly object PropertyCreate = new { Code = "", Name = "" };
    private static readonly object TenantUpdate = new
    {
        FullName = "",
        Phone = (string?)null,
        Email = (string?)null,
        Gender = (string?)null,
        DateOfBirth = (string?)null,
        PermanentAddress = (string?)null,
        Occupation = (string?)null,
        WorkplaceOrSchool = (string?)null,
        Note = (string?)null,
        EmergencyContact = (object?)null,
        IdentityDocument = (object?)null,
        Version = 1,
        Reason = "",
    };
    private static readonly object ContractUpdate = new
    {
        RoomId = Guid.Empty,
        StartDate = "2026-01-01",
        PlannedEndDate = (string?)null,
        RentAmount = 0,
        BillingDay = (int?)null,
        ChargeStartBasis = (string?)null,
        AgreedDepositAmount = (long?)null,
        TextTerms = (string?)null,
        Note = (string?)null,
        Version = 1,
    };
    private static readonly object DepositRecord = new
    {
        Amount = 0,
        CollectedOn = "2026-01-01",
        Method = "",
    };

    private static readonly (
        string Capability,
        HttpMethod Method,
        string Path,
        object? Body
    )[] Probes =
    [
        (Capabilities.PropertyRead, HttpMethod.Get, "/api/v1/properties/{p}", null),
        (Capabilities.PropertyManage, HttpMethod.Put, "/api/v1/properties/{p}", PropertyUpdate),
        (Capabilities.PropertyCreate, HttpMethod.Post, "/api/v1/properties", PropertyCreate),
        (Capabilities.TenantRead, HttpMethod.Get, "/api/v1/properties/{p}/tenants/{r}", null),
        (
            Capabilities.TenantManage,
            HttpMethod.Put,
            "/api/v1/properties/{p}/tenants/{r}",
            TenantUpdate
        ),
        (Capabilities.ContractRead, HttpMethod.Get, "/api/v1/properties/{p}/contracts/{r}", null),
        (
            Capabilities.ContractManage,
            HttpMethod.Put,
            "/api/v1/properties/{p}/contracts/{r}",
            ContractUpdate
        ),
        (
            Capabilities.DepositRecord,
            HttpMethod.Post,
            "/api/v1/properties/{p}/contracts/{r}/deposits",
            DepositRecord
        ),
        (Capabilities.AuditRead, HttpMethod.Get, "/api/v1/audit-events", null),
        (Capabilities.AccessUsersManage, HttpMethod.Get, "/api/v1/properties/{p}/users", null),
        (Capabilities.AccessUsersManage, HttpMethod.Get, "/api/v1/users", null),
        (Capabilities.AccessUsersManage, HttpMethod.Get, "/api/v1/roles", null),
    ];

    [Test]
    public async Task RolesShouldListThePropertyRolesWithTheirFixedCapabilities()
    {
        var (token, _) = await SignInAtPropertyAsync(Roles.Owner);

        using var response = await SendAsync(token, HttpMethod.Get, "/api/v1/roles", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var roles = document
            .RootElement.EnumerateArray()
            .ToDictionary(
                role => role.GetProperty("name").GetString()!,
                role =>
                    role.GetProperty("capabilities")
                        .EnumerateArray()
                        .Select(item => item.GetString()!)
                        .ToArray()
            );
        roles.Keys.ShouldBe(Roles.PropertyRoles, ignoreOrder: true);
        foreach (var (name, capabilities) in roles)
        {
            capabilities.ShouldBe(CapabilityCatalog.DefaultRoleMappings[name], ignoreOrder: true);
        }
    }

    [TestCase(Roles.Owner)]
    [TestCase(Roles.Manager)]
    [TestCase(Roles.CashierAccountant)]
    public async Task CurrentAccessShouldListExactlyTheRoleCapabilities(string role)
    {
        var (token, propertyId) = await SignInAtPropertyAsync(role);

        using var response = await SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{propertyId:D}/access",
            null
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        document
            .RootElement.GetProperty("effectiveCapabilities")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(Expected(role), ignoreOrder: true);
    }

    [TestCase(Roles.Owner)]
    [TestCase(Roles.Manager)]
    [TestCase(Roles.CashierAccountant)]
    public async Task EndpointsShouldAllowExactlyTheRoleCapabilities(string role)
    {
        var (token, propertyId) = await SignInAtPropertyAsync(role);
        var allowed = Expected(role);

        foreach (var (capability, method, template, body) in Probes)
        {
            var path = template
                .Replace("{p}", propertyId.ToString("D"))
                .Replace("{r}", Guid.NewGuid().ToString("D"));
            using var response = await SendAsync(token, method, path, body);

            var denied = response.StatusCode == HttpStatusCode.Forbidden;
            response.StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized, path);
            denied.ShouldBe(
                !allowed.Contains(capability),
                $"{role} {method} {path} ({capability}) returned {(int)response.StatusCode}"
            );
        }
    }

    private static IReadOnlySet<string> Expected(string role) =>
        role == Roles.Owner
            ? CapabilityCatalog.KnownKeys
            : CapabilityCatalog.DefaultRoleMappings[role];

    private static async Task<(string Token, Guid PropertyId)> SignInAtPropertyAsync(string role)
    {
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
                .TrySeedAsync();
        }
        var property = Property.Create("MATRIX-01", "Role matrix");
        await TestApp.AddAsync(property);
        var ownerId = await TestApp.RunAsUserAsync("matrix-owner@local", Password, [Roles.Owner]);
        var userId =
            role == Roles.Owner
                ? ownerId
                : await TestApp.RunAsUserAsync($"matrix-{role}@local", Password, [role]);
        if (role != Roles.Owner)
        {
            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            (
                await scope
                    .ServiceProvider.GetRequiredService<IAccessReader>()
                    .AssignTestPropertyScopesAsync(ownerId, userId, [property.Id])
            ).IsSuccess.ShouldBeTrue();
        }
        return (await IssueAccessTokenAsync(userId), property.Id);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        string path,
        object? body
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        // Create routes require the key; without it they fail before authorization.
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    private static async Task<string> IssueAccessTokenAsync(Guid userId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var user = await services
            .GetRequiredService<UserManager<ApplicationUser>>()
            .FindByIdAsync(userId.ToString("D"));
        user.ShouldNotBeNull();
        var principal = await services
            .GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(user);
        var options = services
            .GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        return options.BearerTokenProtector.Protect(
            new AuthenticationTicket(
                principal,
                new AuthenticationProperties
                {
                    IssuedUtc = now,
                    ExpiresUtc = now.Add(options.BearerTokenExpiration),
                },
                IdentityConstants.BearerScheme
            )
        );
    }
}
