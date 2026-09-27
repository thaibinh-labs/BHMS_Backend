using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Properties.Commands.PropertyLifecycle;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Application.Properties.Queries;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PropertyManagementTests : TestBase
{
    private const string Password = "PropertyTests1234!";

    [Test]
    public async Task BuildingAndFloorHierarchySupportsScopedCrudAndLifecycleGuards()
    {
        var owner = await CreateUserAndTokenAsync("hierarchy-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("hierarchy-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("HIER-1", "Hierarchy House");
        var outside = await AddPropertyAsync("HIER-2", "Outside House");
        await AssignScopesAsync(owner.UserId, managerId, [property.Id]);
        var managerToken = await LoginAsync("hierarchy-manager@local");
        var root = $"/api/v1/properties/{property.Id:D}";
        using var buildingResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings", new { Code = " b1 ", Name = " Main " });
        buildingResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await buildingResponse.Content.ReadAsStringAsync());
        var building = (await buildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        building.Code.ShouldBe("b1");
        using var duplicateBuilding = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings", new { Code = "B1", Name = "Duplicate" });
        duplicateBuilding.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var floorResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors", new { Code = " f1 ", Name = " First " });
        floorResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await floorResponse.Content.ReadAsStringAsync());
        var floor = (await floorResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        floor.BuildingId.ShouldBe(building.Id);
        var originalFloorVersion = floor.Version;
        using var duplicateFloor = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors", new { Code = "F1", Name = "Duplicate" });
        duplicateFloor.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var propertyBlocked = await PostLifecycleAsync(owner.Token, property.Id, "deactivate", property.Version, "Has active hierarchy");
        propertyBlocked.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var list = await GetAsync(managerToken, $"{root}/buildings/{building.Id:D}/floors");
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await list.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto[]>())!.Single().Id.ShouldBe(floor.Id);
        using var update = await SendJsonAsync(managerToken, HttpMethod.Put, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}", new { Name = " First Updated ", Version = floor.Version });
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        floor = (await update.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var staleUpdate = await SendJsonAsync(managerToken, HttpMethod.Put, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}", new { Name = "Stale value", Version = originalFloorVersion });
        staleUpdate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var blockedBuilding = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/deactivate", new { Version = building.Version, Reason = "Has active floor" });
        blockedBuilding.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var inactiveFloorResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}/deactivate", new { Version = floor.Version, Reason = "Floor closure" });
        inactiveFloorResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await inactiveFloorResponse.Content.ReadAsStringAsync());
        var inactiveFloor = (await inactiveFloorResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var inactiveBuildingResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/deactivate", new { Version = building.Version, Reason = "Building closure" });
        inactiveBuildingResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await inactiveBuildingResponse.Content.ReadAsStringAsync());
        var inactiveBuilding = (await inactiveBuildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var blockedFloorReactivate = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}/reactivate", new { Version = inactiveFloor.Version, Reason = "Parent inactive" });
        blockedFloorReactivate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var readBuilding = await GetAsync(managerToken, $"{root}/buildings/{building.Id:D}");
        readBuilding.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await readBuilding.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!.Status.ShouldBe("inactive");
        using var outOfScope = await GetAsync(managerToken, $"/api/v1/properties/{outside.Id:D}/buildings/{building.Id:D}");
        outOfScope.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        inactiveBuilding.Status.ShouldBe("inactive");
    }

    [Test]
    public async Task ListAndDetailApplyAuthoritativeScopeBeforeFiltersAndCounts()
    {
        var ownerId = await CreateUserAsync("read-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("read-manager@local", Roles.Manager);
        var cashierId = await CreateUserAsync("read-cashier@local", Roles.CashierAccountant);
        var alpha = await AddPropertyAsync("ALPHA", "Alpha House");
        var beta = await AddPropertyAsync("BETA", "Beta House");
        var gamma = await AddPropertyAsync("GAMMA", "Gamma House");
        await AssignScopesAsync(ownerId, managerId, [alpha.Id, beta.Id]);
        await AssignScopesAsync(ownerId, cashierId, [beta.Id]);
        await SetInactiveAsync(beta.Id);
        var managerToken = await LoginAsync("read-manager@local");
        var cashierToken = await LoginAsync("read-cashier@local");

        using var managerList = await GetAsync(managerToken, "/api/v1/properties?search=house&page=1&pageSize=1");
        var managerPage = await managerList.Content.ReadFromJsonAsync<PropertyPage>();
        managerList.StatusCode.ShouldBe(HttpStatusCode.OK);
        managerPage!.TotalCount.ShouldBe(2);
        managerPage.Items.Count.ShouldBe(1);
        managerPage.Items[0].Code.ShouldBe("ALPHA");
        managerPage.Page.ShouldBe(1);
        managerPage.PageSize.ShouldBe(1);

        using var outsideSearch = await GetAsync(managerToken, "/api/v1/properties?search=gamma");
        var emptyPage = await outsideSearch.Content.ReadFromJsonAsync<PropertyPage>();
        emptyPage!.TotalCount.ShouldBe(0);
        emptyPage.Items.ShouldBeEmpty();

        using var cashierRead = await GetAsync(cashierToken, $"/api/v1/properties/{beta.Id:D}");
        var betaDetail = await cashierRead.Content.ReadFromJsonAsync<PropertyDto>();
        cashierRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        betaDetail!.Status.ShouldBe("inactive");
        using var activeOnly = await GetAsync(managerToken, "/api/v1/properties?status=active");
        (await activeOnly.Content.ReadFromJsonAsync<PropertyPage>())!.TotalCount.ShouldBe(1);
        using var invalidPage = await GetAsync(managerToken, "/api/v1/properties?page=0&pageSize=101");
        invalidPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var outsideDetail = await GetAsync(managerToken, $"/api/v1/properties/{gamma.Id:D}");
        using var missingDetail = await GetAsync(managerToken, $"/api/v1/properties/{Guid.CreateVersion7():D}");
        outsideDetail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingDetail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var outsideProblem = JsonDocument.Parse(await outsideDetail.Content.ReadAsStringAsync());
        using var missingProblem = JsonDocument.Parse(await missingDetail.Content.ReadAsStringAsync());
        outsideProblem.RootElement.GetProperty("code").GetString()
            .ShouldBe(missingProblem.RootElement.GetProperty("code").GetString());

        var owner = await CreateUserAndTokenAsync("read-global-owner@local", Roles.Owner);
        using var ownerList = await GetAsync(owner.Token, "/api/v1/properties?search=house");
        (await ownerList.Content.ReadFromJsonAsync<PropertyPage>())!.TotalCount.ShouldBe(3);
    }

    [Test]
    public async Task ManagerCanUpdateInScopeAndStaleVersionCannotOverwriteLatestValues()
    {
        var ownerId = await CreateUserAsync("update-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("update-manager@local", Roles.Manager);
        var cashierId = await CreateUserAsync("update-cashier@local", Roles.CashierAccountant);
        var property = await AddPropertyAsync("IMMUTABLE-1", "Original");
        var outside = await AddPropertyAsync("IMMUTABLE-2", "Outside");
        await AssignScopesAsync(ownerId, managerId, [property.Id]);
        await AssignScopesAsync(ownerId, cashierId, [property.Id]);
        var managerToken = await LoginAsync("update-manager@local");
        var cashierToken = await LoginAsync("update-cashier@local");

        using var initialResponse = await GetAsync(managerToken, $"/api/v1/properties/{property.Id:D}");
        initialResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await initialResponse.Content.ReadAsStringAsync());
        var initial = await initialResponse.Content.ReadFromJsonAsync<PropertyDto>();
        initial.ShouldNotBeNull();
        using var firstUpdate = await PutAsync(managerToken, property.Id, new
        {
            Name = "Updated",
            Address = "New Address",
            Description = "New Description",
            Version = initial.Version,
            Code = "ATTEMPTED-CODE-CHANGE",
        });
        var updated = await firstUpdate.Content.ReadFromJsonAsync<PropertyDto>();
        firstUpdate.StatusCode.ShouldBe(HttpStatusCode.OK);
        updated!.Name.ShouldBe("Updated");
        updated.Code.ShouldBe("IMMUTABLE-1");
        updated.Version.ShouldBeGreaterThan(initial.Version);

        using var stale = await PutAsync(managerToken, property.Id, new
        {
            Name = "Stale overwrite", Address = (string?)null,
            Description = (string?)null, Version = initial.Version,
        });
        using var staleProblem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        staleProblem.RootElement.GetProperty("code").GetString().ShouldBe("concurrency_conflict");
        staleProblem.RootElement.GetProperty("currentVersion").GetString()
            .ShouldBe(updated.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var readAfterStale = await GetAsync(managerToken, $"/api/v1/properties/{property.Id:D}");
        (await readAfterStale.Content.ReadFromJsonAsync<PropertyDto>())!.Name.ShouldBe("Updated");

        using var outsideUpdate = await PutAsync(managerToken, outside.Id, new
        {
            Name = "Leak", Address = (string?)null, Description = (string?)null, Version = 1u,
        });
        outsideUpdate.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var cashierUpdate = await PutAsync(cashierToken, property.Id, new
        {
            Name = "Cashier edit", Address = (string?)null, Description = (string?)null, Version = updated.Version,
        });
        cashierUpdate.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var missingVersion = await PutAsync(managerToken, property.Id, new
        {
            Name = "Missing version", Address = (string?)null, Description = (string?)null,
        });
        missingVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidFields = await PutAsync(managerToken, property.Id, new
        {
            Name = "   ", Address = (string?)null, Description = (string?)null, Version = updated.Version,
        });
        invalidFields.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var propertyAudits = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.Action == "property.update")
            .ToListAsync();
        propertyAudits.Count(item => item.Outcome == "Succeeded").ShouldBe(1);
        propertyAudits.Single(item => item.Outcome == "Succeeded").PropertyId.ShouldBe(property.Id);
        propertyAudits.Count(item => item.Outcome == "Denied").ShouldBe(2,
            string.Join(",", propertyAudits.Select(item => $"{item.Outcome}:{item.ReasonCode}")));
    }

    [Test]
    public async Task LifecycleRequiresGlobalScopeReasonAndCurrentVersion()
    {
        var owner = await CreateUserAndTokenAsync("lifecycle-owner@local", Roles.Owner);
        var creatorId = await CreatePropertyCreatorAsync("lifecycle-creator@local");
        var property = await AddPropertyAsync("LIFE-1", "Lifecycle House");
        var ownerId = owner.UserId;
        await AssignScopesAsync(ownerId, creatorId, [property.Id]);
        var creatorToken = await LoginAsync("lifecycle-creator@local");

        using var managerAttempt = await PostLifecycleAsync(creatorToken, property.Id, "deactivate", property.Version, "stop");
        managerAttempt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var missingReason = await PostLifecycleAsync(owner.Token, property.Id, "deactivate", property.Version, " ");
        missingReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var oversizedReason = await PostLifecycleAsync(owner.Token, property.Id, "deactivate",
            property.Version, new string('R', 501));
        oversizedReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var deactivate = await PostLifecycleAsync(owner.Token, property.Id, "deactivate", property.Version, "Closing this location");
        var inactive = await deactivate.Content.ReadFromJsonAsync<PropertyDto>();
        deactivate.StatusCode.ShouldBe(HttpStatusCode.OK);
        inactive!.Status.ShouldBe("inactive");
        inactive.Version.ShouldBeGreaterThan(property.Version);

        using var staleReactivate = await PostLifecycleAsync(owner.Token, property.Id,
            "reactivate", property.Version, "Stale reactivation");
        using var staleProblem = JsonDocument.Parse(await staleReactivate.Content.ReadAsStringAsync());
        staleReactivate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        staleProblem.RootElement.GetProperty("code").GetString().ShouldBe("concurrency_conflict");
        staleProblem.RootElement.GetProperty("currentVersion").GetString()
            .ShouldBe(inactive.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var reactivate = await PostLifecycleAsync(owner.Token, property.Id, "reactivate", inactive.Version, "Reopening location");
        var active = await reactivate.Content.ReadFromJsonAsync<PropertyDto>();
        reactivate.StatusCode.ShouldBe(HttpStatusCode.OK);
        active!.Status.ShouldBe("active");

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var auditRows = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.ResourceId == property.Id
                && (item.Action == "property.deactivate" || item.Action == "property.reactivate"))
            .OrderBy(item => item.OccurredAtUtc).ToListAsync();
        auditRows.Any(item => item.Action == "property.deactivate" && item.Outcome == "Succeeded"
            && item.ChangesJson.Contains("Closing this location", StringComparison.Ordinal)).ShouldBeTrue();
        auditRows.Any(item => item.Action == "property.reactivate" && item.Outcome == "Succeeded"
            && item.ChangesJson.Contains("Reopening location", StringComparison.Ordinal)).ShouldBeTrue();
        auditRows.Where(item => item.Outcome == "Succeeded").All(item => item.PropertyId == property.Id
            && item.ChangesJson.Contains("LIFE-1", StringComparison.Ordinal)).ShouldBeTrue();
        auditRows.Any(item => item.Action == "property.deactivate" && item.Outcome == "Denied"
            && item.ReasonCode == "access.global_property_scope_required" && item.ChangesJson == "[]").ShouldBeTrue();
    }

    [Test]
    public async Task ActiveDescendantGuardDeniesLifecycleAndWritesOnlyDeniedAudit()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await AddPropertyAsync("DESC-1", "Guarded House");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var service = new PropertyLifecycleService(
                services.GetRequiredService<IApplicationDbContext>(),
                services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(),
                services.GetRequiredService<IPropertyScopeResolver>(),
                new ActiveDescendantChecker(),
                services.GetRequiredService<IPropertyVersionReader>(),
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                services.GetRequiredService<IAuditService>());

            await Should.ThrowAsync<ConflictException>(() => service.HandleAsync(
                new DeactivatePropertyCommand(property.Id, property.Version, "Blocked by child"),
                CancellationToken.None));
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.AsNoTracking().SingleAsync(item => item.Id == property.Id))
            .Status.ShouldBe(PropertyStatus.Active);
        var audit = await context.AuditEvents.SingleAsync(item => item.ResourceId == property.Id);
        audit.Outcome.ShouldBe("Denied");
        audit.ReasonCode.ShouldBe("property.active_descendants");
        audit.ChangesJson.ShouldBe("[]");
    }

    private static async Task<(Guid UserId, string Token)> CreateUserAndTokenAsync(string email, string role)
    {
        var userId = await CreateUserAsync(email, role);
        var session = await LoginAsync(email);
        return (userId, session);
    }

    private static async Task<string> LoginAsync(string email)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var user = await services.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email);
        user.ShouldNotBeNull();
        var principal = await services.GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(user);
        var options = services.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties
        {
            IssuedUtc = now,
            ExpiresUtc = now.Add(options.BearerTokenExpiration),
        }, IdentityConstants.BearerScheme);
        return options.BearerTokenProtector.Protect(ticket);
    }

    private static async Task<Guid> CreateUserAsync(string email, string role)
    {
        return await TestApp.RunAsUserAsync(email, Password, [role]);
    }

    private static async Task<Guid> CreatePropertyCreatorAsync(string email)
    {
        var userId = await TestApp.RunAsUserAsync(email, Password, []);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var role = new ApplicationRole { Name = "PropertyCreator", IsActive = true };
        (await scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>().CreateAsync(role))
            .Succeeded.ShouldBeTrue();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionKey = BHMS_Backend.Application.Common.Security.Capabilities.PropertyCreate,
            IsActive = true,
        });
        await context.SaveChangesAsync();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        (await userManager.AddToRoleAsync(user!, role.Name!)).Succeeded.ShouldBeTrue();
        return userId;
    }

    private static async Task<Property> AddPropertyAsync(string code, string name)
    {
        var property = Property.Create(code, name);
        await TestApp.AddAsync(property);
        return property;
    }

    private static async Task AssignScopesAsync(Guid ownerId, Guid targetId, Guid[] ids)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IAccessService>()
            .SetUserPropertyScopesAsync(ownerId, targetId, ids)).Succeeded.ShouldBeTrue();
    }

    private static async Task SetInactiveAsync(Guid id)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var property = await context.Properties.SingleAsync(candidate => candidate.Id == id);
        property.Deactivate().ShouldBeTrue();
        await context.SaveChangesAsync();
    }

    private static Task<HttpResponseMessage> GetAsync(string token, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendJsonAsync(string token, HttpMethod method, string path, object body)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PutAsync(string token, Guid id, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/properties/{id:D}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostLifecycleAsync(string token, Guid id, string action, uint version, string reason)
    {
        return SendLifecycleAsync(token, id, action, new { Version = version, Reason = reason });
    }

    private static Task<HttpResponseMessage> SendLifecycleAsync(string token, Guid id, string action, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/properties/{id:D}/{action}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private sealed class ActiveDescendantChecker : IPropertyDescendantChecker
    {
        public Task<bool> HasActiveDescendantsAsync(Guid propertyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
