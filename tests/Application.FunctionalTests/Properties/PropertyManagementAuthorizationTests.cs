using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PropertyManagementAuthorizationTests : TestBase
{
    private const string Password = "PropertyManagement1234!";

    [Test]
    public async Task OwnerCashierAndCustomReaderShouldReceiveOnlyTheirScopedReadModel()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync(
            "read-model-owner@local",
            Password,
            [Roles.Owner]
        );
        var cashierId = await TestApp.RunAsUserAsync(
            "read-model-cashier@local",
            Password,
            [Roles.CashierAccountant]
        );
        var observerId = await TestApp.RunAsUserAsync("read-model-observer@local", Password, []);
        var first = await AddPropertyAsync("READ-MODEL-1", "First");
        var second = await AddPropertyAsync("READ-MODEL-2", "Second");

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
            (
                await service.AssignTestPropertyScopesAsync(ownerId, cashierId, [first.Id])
            ).IsSuccess.ShouldBeTrue();
            var observerRole = (
                await service.CreatePropertyRoleAsync(
                    ownerId,
                    second.Id,
                    "PropertyObserver",
                    [Capabilities.PropertyRead]
                )
            ).ShouldSucceed();
            (
                await service.SetUserAccessAsync(
                    ownerId,
                    observerId,
                    await service.GetAccessVersionAsync(observerId),
                    false,
                    [new PropertyAccessAssignment(second.Id, observerRole.Id, [])]
                )
            ).ShouldSucceed();
        }

        var ownerPage = await GetPageAsync(
            await IssueAccessTokenAsync(ownerId),
            "/api/v1/properties"
        );
        var cashierPage = await GetPageAsync(
            await IssueAccessTokenAsync(cashierId),
            "/api/v1/properties"
        );
        var observerPage = await GetPageAsync(
            await IssueAccessTokenAsync(observerId),
            "/api/v1/properties"
        );

        ownerPage.TotalCount.ShouldBe(2);
        ownerPage.Items.Select(item => item.Id).ShouldBe([first.Id, second.Id], ignoreOrder: true);
        cashierPage.TotalCount.ShouldBe(1);
        cashierPage.Items.Single().Id.ShouldBe(first.Id);
        observerPage.TotalCount.ShouldBe(1);
        observerPage.Items.Single().Id.ShouldBe(second.Id);
    }

    [Test]
    public async Task ScopeShouldApplyBeforeSearchStatusCountSortAndPagination()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync("filter-owner@local", Password, [Roles.Owner]);
        var managerId = await TestApp.RunAsUserAsync(
            "filter-manager@local",
            Password,
            [Roles.Manager]
        );
        var active = await AddPropertyAsync("FILTER-02", "Filter active");
        var inactive = await AddPropertyAsync("FILTER-01", "Filter inactive");
        var outside = await AddPropertyAsync("FILTER-00", "Filter outside");

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            (
                await services
                    .GetRequiredService<IAccessService>()
                    .AssignTestPropertyScopesAsync(ownerId, managerId, [active.Id, inactive.Id])
            ).IsSuccess.ShouldBeTrue();
            var context = services.GetRequiredService<ApplicationDbContext>();
            (await context.Properties.SingleAsync(item => item.Id == inactive.Id)).Deactivate();
            (await context.Properties.SingleAsync(item => item.Id == outside.Id)).Deactivate();
            await context.SaveChangesAsync();
        }

        var token = await IssueAccessTokenAsync(managerId);
        var inactivePage = await GetPageAsync(
            token,
            "/api/v1/properties?search=filter&status=inactive&page=1&pageSize=1"
        );
        inactivePage.TotalCount.ShouldBe(1);
        inactivePage.Items.Single().Id.ShouldBe(inactive.Id);

        var firstPage = await GetPageAsync(
            token,
            "/api/v1/properties?search=filter&page=1&pageSize=1"
        );
        var secondPage = await GetPageAsync(
            token,
            "/api/v1/properties?search=filter&page=2&pageSize=1"
        );
        firstPage.TotalCount.ShouldBe(2);
        firstPage.Items.Single().Id.ShouldBe(inactive.Id);
        secondPage.Items.Single().Id.ShouldBe(active.Id);
    }

    [Test]
    public async Task CashierUpdateShouldBeDeniedWithoutChangingPropertyOrWritingSuccessAudit()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync("cashier-owner@local", Password, [Roles.Owner]);
        var cashierId = await TestApp.RunAsUserAsync(
            "cashier-reader@local",
            Password,
            [Roles.CashierAccountant]
        );
        var property = await AddPropertyAsync("CASHIER-1", "Original name");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            (
                await scope
                    .ServiceProvider.GetRequiredService<IAccessService>()
                    .AssignTestPropertyScopesAsync(ownerId, cashierId, [property.Id])
            ).IsSuccess.ShouldBeTrue();
        }

        var token = await IssueAccessTokenAsync(cashierId);
        using var request = Authorized(
            HttpMethod.Put,
            $"/api/v1/properties/{property.Id:D}",
            token
        );
        request.Content = JsonContent.Create(
            new
            {
                Code = "MUTATION-ATTEMPT",
                Name = "Forbidden update",
                Address = (string?)null,
                Description = (string?)null,
                Version = property.Version,
            }
        );
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var verification = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await context
            .Properties.AsNoTracking()
            .SingleAsync(item => item.Id == property.Id);
        persisted.Code.Value.ShouldBe("CASHIER-1");
        persisted.Name.ShouldBe("Original name");
        (
            await context.AuditEvents.AnyAsync(item =>
                item.Action == AuditAction.UpdateProperty && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBeFalse();
        var denied = await context.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.UpdateProperty
        );
        denied.Outcome.ShouldBe(AuditOutcome.Denied);
        denied.ReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
        denied.ChangesJson.ShouldBe("[]");
    }

    [Test]
    public async Task LifecycleShouldRequireGlobalCreatorAndPersistSafeDeniedAudits()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync(
            "lifecycle-policy-owner@local",
            Password,
            [Roles.Owner]
        );
        var managerId = await TestApp.RunAsUserAsync(
            "lifecycle-policy-manager@local",
            Password,
            [Roles.Manager]
        );
        var creatorId = await TestApp.RunAsUserAsync(
            "lifecycle-policy-creator@local",
            Password,
            [Roles.Manager]
        );
        var property = await AddPropertyAsync("LIFECYCLE-POLICY-1", "Lifecycle policy");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
            (
                await service.AssignTestPropertyScopesAsync(ownerId, managerId, [property.Id])
            ).IsSuccess.ShouldBeTrue();
            (
                await service.AssignTestPropertyScopesAsync(ownerId, creatorId, [property.Id])
            ).IsSuccess.ShouldBeTrue();
        }

        using var managerResponse = await SendLifecycleAsync(
            await IssueAccessTokenAsync(managerId),
            property.Id,
            "deactivate",
            property.Version,
            "Manager attempt"
        );
        managerResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var creatorResponse = await SendLifecycleAsync(
            await IssueAccessTokenAsync(creatorId),
            property.Id,
            "deactivate",
            property.Version,
            "Non-global attempt"
        );
        creatorResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var ownerToken = await IssueAccessTokenAsync(ownerId);
        using var ownerResponse = await SendLifecycleAsync(
            ownerToken,
            property.Id,
            "deactivate",
            property.Version,
            "Owner stopped operations"
        );
        ownerResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var changed = await ownerResponse.Content.ReadFromJsonAsync<PropertyStatusResponse>();
        changed.ShouldNotBeNull();

        using var repeatedResponse = await SendLifecycleAsync(
            ownerToken,
            property.Id,
            "deactivate",
            changed.Version,
            "Repeated request"
        );
        repeatedResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var delete = Authorized(
            HttpMethod.Delete,
            $"/api/v1/properties/{property.Id:D}",
            ownerToken
        );
        using var deleteResponse = await FunctionalTestSetup.Client.SendAsync(delete);
        deleteResponse.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);

        using var verification = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await context.Properties.AsNoTracking().SingleAsync(item => item.Id == property.Id)
        ).Status.ShouldBe(PropertyStatus.Inactive);
        var audits = await context
            .AuditEvents.Where(item => item.Action == AuditAction.DeactivateProperty)
            .ToListAsync();
        audits.Count(item => item.Outcome == AuditOutcome.Succeeded).ShouldBe(1);
        audits.Count(item => item.Outcome == AuditOutcome.Denied).ShouldBe(3);
        audits
            .Single(item => item.Outcome == AuditOutcome.Succeeded)
            .BusinessReason.ShouldBe("Owner stopped operations");
        audits
            .Where(item => item.Outcome == AuditOutcome.Denied)
            .All(item => item.BusinessReason is null && item.ChangesJson == "[]")
            .ShouldBeTrue();
    }

    [Test]
    public async Task AuditFailureShouldRollbackPropertyUpdateAndLifecycleMutation()
    {
        await SeedAccessModelAsync();
        await TestApp.RunAsUserAsync("audit-rollback-owner@local", Password, [Roles.Owner]);
        var updateProperty = await AddPropertyAsync("ROLLBACK-UPDATE", "Original update name");
        var lifecycleProperty = await AddPropertyAsync("ROLLBACK-LIFECYCLE", "Lifecycle property");

        using (var updateScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = updateScope.ServiceProvider;
            var handler = new UpdatePropertyCommandHandler(
                services.GetRequiredService<IApplicationDbContext>(),
                services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(),
                services.GetRequiredService<IPropertyScopeResolver>(),
                new RejectingAuditService(),
                services.GetRequiredService<IMapper>(),
                new MutationExecutor(
                    services.GetRequiredService<IApplicationDbContext>(),
                    services.GetRequiredService<IDatabaseExceptionClassifier>(),
                    new RejectingAuditService()
                )
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new UpdatePropertyCommand(
                        updateProperty.Id,
                        "Should roll back",
                        null,
                        null,
                        updateProperty.Version
                    ),
                    CancellationToken.None
                )
            );
        }

        using (var lifecycleScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = lifecycleScope.ServiceProvider;
            var handler = new SetPropertyStatusCommandHandler(
                services.GetRequiredService<IApplicationDbContext>(),
                services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(),
                services.GetRequiredService<IPropertyScopeResolver>(),
                new RejectingAuditService(),
                services.GetRequiredService<IMapper>(),
                new MutationExecutor(
                    services.GetRequiredService<IApplicationDbContext>(),
                    services.GetRequiredService<IDatabaseExceptionClassifier>(),
                    new RejectingAuditService()
                )
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new SetPropertyStatusCommand(
                        lifecycleProperty.Id,
                        Reactivate: false,
                        "Should roll back",
                        lifecycleProperty.Version
                    ),
                    CancellationToken.None
                )
            );
        }

        using var verification = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await context
                .Properties.AsNoTracking()
                .SingleAsync(item => item.Id == updateProperty.Id)
        ).Name.ShouldBe("Original update name");
        (
            await context
                .Properties.AsNoTracking()
                .SingleAsync(item => item.Id == lifecycleProperty.Id)
        ).Status.ShouldBe(PropertyStatus.Active);
        (
            await context.AuditEvents.AnyAsync(item =>
                item.ResourceId == updateProperty.Id || item.ResourceId == lifecycleProperty.Id
            )
        ).ShouldBeFalse();
    }

    private static async Task SeedAccessModelAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
    }

    private static async Task<Property> AddPropertyAsync(string code, string name)
    {
        var property = Property.Create(code, name);
        await TestApp.AddAsync(property);
        return property;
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

    private static async Task<PageResponse<PropertySummaryResponse>> GetPageAsync(
        string token,
        string path
    )
    {
        using var request = Authorized(HttpMethod.Get, path, token);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var page = await response.Content.ReadFromJsonAsync<
            PageResponse<PropertySummaryResponse>
        >();
        page.ShouldNotBeNull();
        return page;
    }

    private static async Task<HttpResponseMessage> SendLifecycleAsync(
        string token,
        Guid propertyId,
        string action,
        uint version,
        string reason
    )
    {
        var request = Authorized(
            HttpMethod.Post,
            $"/api/v1/properties/{propertyId:D}/{action}",
            token
        );
        request.Content = JsonContent.Create(new { Reason = reason, Version = version });
        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private sealed class RejectingAuditService : IAuditService
    {
        public void StageSucceeded(AuditEventDraft auditEvent)
        {
            throw new InvalidOperationException("Injected audit failure.");
        }

        public Task WriteDeniedAsync(
            AuditEventDraft auditEvent,
            CancellationToken cancellationToken = default
        )
        {
            throw new InvalidOperationException("Injected audit failure.");
        }
    }
}
