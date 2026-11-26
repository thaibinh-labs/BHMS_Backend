using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public sealed class AccessOutcomeContractTests : TestBase
{
    public static IEnumerable<TestCaseData> Rejections()
    {
        (string Name, ApplicationErrorKind Kind, string? Reason)[] cases =
        [
            // A staff member on a global route is denied by the pipeline, as in Users.
            ("global-scope", ApplicationErrorKind.Forbidden, AuditReasonCode.MissingCapability),
            (
                "missing-capability",
                ApplicationErrorKind.Forbidden,
                AuditReasonCode.MissingCapability
            ),
            ("self", ApplicationErrorKind.Forbidden, AuditReasonCode.SelfAssignment),
            ("role-self", ApplicationErrorKind.Forbidden, AuditReasonCode.SelfAssignment),
            ("protected-target", ApplicationErrorKind.Forbidden, AuditReasonCode.ProtectedOwner),
            (
                "grant-beyond-actor",
                ApplicationErrorKind.Forbidden,
                AuditReasonCode.GrantBeyondActor
            ),
            ("unknown-role", ApplicationErrorKind.Validation, AuditReasonCode.UnknownCapability),
            ("owner-role", ApplicationErrorKind.Validation, AuditReasonCode.ProtectedOwner),
            ("unknown-grant", ApplicationErrorKind.Validation, AuditReasonCode.UnknownCapability),
            ("owner-grant", ApplicationErrorKind.Validation, AuditReasonCode.ProtectedOwner),
            (
                "invalid-assignment",
                ApplicationErrorKind.Validation,
                AuditReasonCode.InvalidAssignment
            ),
            ("readability", ApplicationErrorKind.Validation, AuditReasonCode.InvalidAssignment),
            ("protected-state", ApplicationErrorKind.Lifecycle, AuditReasonCode.ProtectedOwner),
            ("duplicate-role", ApplicationErrorKind.Duplicate, AuditReasonCode.DuplicateRole),
            (
                "stale-user",
                ApplicationErrorKind.Concurrency,
                AuditReasonCode.AccessConcurrencyConflict
            ),
            (
                "stale-role",
                ApplicationErrorKind.Concurrency,
                AuditReasonCode.AccessConcurrencyConflict
            ),
            ("role-relationship", ApplicationErrorKind.NotFound, AuditReasonCode.TargetNotFound),
            ("outside-property", ApplicationErrorKind.NotFound, AuditReasonCode.TargetNotFound),
            ("shape-name", ApplicationErrorKind.Validation, null),
            ("shape-capabilities", ApplicationErrorKind.Validation, null),
            ("shape-grants", ApplicationErrorKind.Validation, null),
            ("shape-assignments", ApplicationErrorKind.Validation, null),
        ];
        foreach (var scenario in cases)
        {
            foreach (var http in new[] { false, true })
            {
                yield return new TestCaseData(
                    scenario.Name,
                    scenario.Kind,
                    scenario.Reason,
                    http
                ).SetName($"AccessRejection_{scenario.Name}_{(http ? "HTTP" : "Port")}");
            }
        }
    }

    [TestCaseSource(nameof(Rejections))]
    public async Task EveryRejectedOperationShouldHaveTheSamePortAndHttpClassificationWithoutPartialWrites(
        string scenario,
        ApplicationErrorKind expectedKind,
        string? expectedReason,
        bool http
    )
    {
        var owner = await UserAsync("outcome-owner", Roles.Owner);
        var protectedTarget = await UserAsync("outcome-protected", Roles.Owner);
        var staff = await UserAsync("outcome-staff");
        var actor = await UserAsync("outcome-delegate");
        var property = await PropertyAsync("OUTCOME-P");
        var outside = await PropertyAsync("OUTCOME-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var access = services.GetRequiredService<IAccessReader>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var local = (
            await access.CreatePropertyRoleAsync(
                owner,
                property,
                "Target",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        var other = (
            await access.CreatePropertyRoleAsync(
                owner,
                outside,
                "Other",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        var delegation = (
            await access.CreatePropertyRoleAsync(
                owner,
                property,
                "Delegate",
                [
                    Capabilities.PropertyRead,
                    Capabilities.AccessUsersManage,
                    Capabilities.AccessRolesManage,
                ]
            )
        ).ShouldSucceed();
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [new(property, local.Id, [])]
            )
        ).ShouldSucceed();
        (
            await access.SetUserAccessAsync(
                owner,
                actor,
                await access.GetAccessVersionAsync(actor),
                false,
                [new(property, delegation.Id, [])]
            )
        ).ShouldSucceed();
        var protectedRole = await RoleAsync(scope, Roles.Owner);
        var staffVersion = await access.GetAccessVersionAsync(staff);
        var actorVersion = await access.GetAccessVersionAsync(actor);
        var userVersions = await db
            .Users.AsNoTracking()
            .ToDictionaryAsync(user => user.Id, user => user.AccessVersion);
        var auditCount = await db.AuditEvents.CountAsync();
        var roleCount = await db.Roles.CountAsync();
        var actingUser = owner;
        var target = staff;
        var version = staffVersion;
        var path = $"/api/v1/properties/{property:D}/users/{target:D}/access";
        var method = HttpMethod.Put;
        object body;
        Func<Task<IApplicationResult>> invoke;

        if (scenario is "global-scope" or "shape-assignments")
        {
            actingUser = scenario == "global-scope" ? actor : owner;
            path = $"/api/v1/users/{staff:D}/access";
            body = new ReplaceUserAccessRequest(staffVersion, false, null!);
            invoke = async () =>
                await access.SetUserAccessAsync(actingUser, staff, staffVersion, false, null!);
        }
        else if (
            scenario
            is "protected-state"
                or "stale-role"
                or "role-self"
                or "role-relationship"
                or "outside-property"
        )
        {
            Guid? requestedProperty = property;
            var role = local;
            string[] capabilities = [Capabilities.PropertyRead];
            var active = true;
            if (scenario == "role-self")
            {
                actingUser = actor;
                role = delegation;
                capabilities = [Capabilities.PropertyRead, Capabilities.AccessUsersManage];
            }
            if (scenario == "role-relationship")
            {
                role = other;
            }

            if (scenario == "outside-property")
            {
                actingUser = actor;
                requestedProperty = outside;
                role = other;
            }
            var roleId = role.Id;
            var revision = scenario == "stale-role" ? Guid.NewGuid() : role.Version;
            if (scenario == "protected-state")
            {
                requestedProperty = null;
                roleId = protectedRole.Id;
                revision = protectedRole.AccessVersion;
                capabilities = CapabilityCatalog.KnownKeys.ToArray();
                active = false;
            }
            path = requestedProperty is { } id
                ? $"/api/v1/properties/{id:D}/roles/{roleId:D}"
                : $"/api/v1/roles/{roleId:D}";
            body = new UpdateRoleRequest(revision, active, capabilities);
            invoke = async () =>
                await access.UpdateScopedRoleAsync(
                    actingUser,
                    requestedProperty,
                    roleId,
                    revision,
                    capabilities,
                    active
                );
        }
        else if (
            scenario
            is "unknown-role"
                or "owner-role"
                or "duplicate-role"
                or "shape-name"
                or "shape-capabilities"
                or "missing-capability"
        )
        {
            var name =
                scenario == "duplicate-role" ? " target "
                : scenario == "shape-name" ? " "
                : "Rejected";
            string[] capabilities = scenario switch
            {
                "unknown-role" => ["unknown.capability"],
                "owner-role" => [Capabilities.PropertyCreate],
                "shape-capabilities" => null!,
                _ => [Capabilities.PropertyRead],
            };
            if (scenario == "missing-capability")
            {
                actingUser = staff;
                name = " ";
            }
            path = $"/api/v1/properties/{property:D}/roles";
            method = HttpMethod.Post;
            body = new CreatePropertyRoleRequest(name, capabilities);
            invoke = async () =>
                await access.CreatePropertyRoleAsync(actingUser, property, name, capabilities);
        }
        else
        {
            Guid? roleId = local.Id;
            string[] grants = scenario switch
            {
                "unknown-grant" => ["unknown.capability"],
                "owner-grant" => [Capabilities.PropertyCreate],
                "grant-beyond-actor" => [Capabilities.TenantManage],
                "shape-grants" => null!,
                _ => [],
            };
            if (scenario == "self")
            {
                actingUser = actor;
                target = actor;
                version = actorVersion;
                roleId = delegation.Id;
            }
            if (scenario == "protected-target")
            {
                target = protectedTarget;
                version = await access.GetAccessVersionAsync(target);
            }
            if (scenario == "grant-beyond-actor")
            {
                actingUser = actor;
            }

            if (scenario == "invalid-assignment")
            {
                roleId = other.Id;
            }

            if (scenario == "readability")
            {
                roleId = null;
            }

            if (scenario == "stale-user")
            {
                version = Guid.NewGuid();
            }

            path = $"/api/v1/properties/{property:D}/users/{target:D}/access";
            body = new ReplaceMemberAccessRequest(version, roleId, grants);
            invoke = async () =>
                await access.SetMemberAccessAsync(
                    actingUser,
                    property,
                    target,
                    version,
                    roleId,
                    grants
                );
        }

        if (http)
        {
            using var response = await SendAsync(actingUser, method, path, body);
            var (status, code) = expectedKind switch
            {
                ApplicationErrorKind.Validation => (HttpStatusCode.BadRequest, "validation_failed"),
                ApplicationErrorKind.Forbidden => (HttpStatusCode.Forbidden, "forbidden"),
                ApplicationErrorKind.NotFound => (HttpStatusCode.NotFound, "resource_not_found"),
                ApplicationErrorKind.Lifecycle => (HttpStatusCode.Conflict, "lifecycle_conflict"),
                ApplicationErrorKind.Duplicate => (HttpStatusCode.Conflict, "duplicate_resource"),
                _ => (HttpStatusCode.Conflict, "concurrency_conflict"),
            };
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync());
            response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("code").GetString().ShouldBe(code);
            problem.RootElement.TryGetProperty("denialReasonCode", out _).ShouldBeFalse();
            problem.RootElement.TryGetProperty("currentVersion", out _).ShouldBeFalse();
        }
        else
        {
            var result = await invoke();
            result.Error.Kind.ShouldBe(expectedKind);
            // The pipeline denies these before the handler; their reason is in the audit event.
            result.Error.DenialReasonCode.ShouldBe(
                scenario is "global-scope" or "missing-capability" ? null : expectedReason
            );
            result.Error.CurrentVersion.ShouldBeNull();
            // The request ran in its own scope; the stored state below shows nothing partial.
            db.Database.CurrentTransaction.ShouldBeNull();
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var persisted = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await persisted.Roles.CountAsync()).ShouldBe(roleCount);
        var currentVersions = await persisted
            .Users.AsNoTracking()
            .ToDictionaryAsync(user => user.Id, user => user.AccessVersion);
        currentVersions.OrderBy(pair => pair.Key).ShouldBe(userVersions.OrderBy(pair => pair.Key));
        var audits = await persisted
            .AuditEvents.AsNoTracking()
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync();
        audits.Count.ShouldBe(auditCount + (expectedReason is null ? 0 : 1));
        var denial = audits.Where(item => item.Outcome == AuditOutcome.Denied).ToArray();
        if (expectedReason is null)
        {
            denial.ShouldBeEmpty();
        }
        else
        {
            denial.ShouldHaveSingleItem();
            denial[0].ReasonCode.ShouldBe(expectedReason);
            denial[0].ChangesJson.ShouldBe("[]");
        }
        if (
            http
            && expectedReason
                is AuditReasonCode.DuplicateRole
                    or AuditReasonCode.AccessConcurrencyConflict
        )
        {
            using var search = await SendAsync(
                owner,
                HttpMethod.Get,
                $"/api/v1/audit-events?reasonCode={expectedReason}",
                null
            );
            search.StatusCode.ShouldBe(HttpStatusCode.OK, await search.Content.ReadAsStringAsync());
            using var result = JsonDocument.Parse(await search.Content.ReadAsStringAsync());
            result
                .RootElement.GetProperty("items")
                .EnumerateArray()
                .ShouldHaveSingleItem()
                .GetProperty("reasonCode")
                .GetString()
                .ShouldBe(expectedReason);
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(
        Guid userId,
        HttpMethod method,
        string path,
        object? body
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await HierarchyTestSupport.TokenAsync(userId)
        );
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await FunctionalTestSetup.Client.SendAsync(request);
    }
}
