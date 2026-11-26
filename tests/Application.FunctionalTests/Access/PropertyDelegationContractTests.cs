using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public sealed class PropertyDelegationContractTests : TestBase
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task AuditOrInvalidationFailureShouldRollbackMembershipGrantsAndSecurityStamp(
        bool failInvalidation
    )
    {
        var owner = await UserAsync("failure-owner", Roles.Owner);
        var staff = await UserAsync("failure-staff");
        var p = await PropertyAsync("FAILURE");
        Guid roleId;
        Guid revision;
        string? stamp;
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = setup.ServiceProvider.GetRequiredService<IAccessReader>();
            var cashier = await RoleAsync(setup, Roles.CashierAccountant);
            roleId = cashier.Id;
            (
                await service.SetUserAccessAsync(
                    owner,
                    staff,
                    await service.GetAccessVersionAsync(staff),
                    false,
                    [new(p, roleId, [])]
                )
            ).ShouldSucceed();
            revision = await service.GetAccessVersionAsync(staff);
            stamp = await setup
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.Where(user => user.Id == staff)
                .Select(user => user.SecurityStamp)
                .SingleAsync();
        }
        using (var mutation = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = mutation.ServiceProvider;
            var manager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var audit = services.GetRequiredService<IAuditService>();
            if (failInvalidation)
            {
                manager.UserValidators.Add(new RejectingUserValidator());
            }
            else
            {
                var rejecting = new Mock<IAuditService>();
                rejecting
                    .Setup(service => service.StageSucceeded(It.IsAny<AuditEventDraft>()))
                    .Throws(new InvalidOperationException("Injected audit failure"));
                audit = rejecting.Object;
            }
            var service = new ComposedAccess(services, audit, manager);
            await Should.ThrowAsync<InvalidOperationException>(() =>
                service.SetMemberAccessAsync(
                    owner,
                    p,
                    staff,
                    revision,
                    roleId,
                    [Capabilities.AuditRead]
                )
            );
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var target = await context.Users.SingleAsync(user => user.Id == staff);
        target.AccessVersion.ShouldBe(revision);
        target.SecurityStamp.ShouldBe(stamp);
        (
            await context.UserPropertyGrants.AnyAsync(grant =>
                grant.UserId == staff && grant.IsActive
            )
        ).ShouldBeFalse();
        (
            await context.AuditEvents.AnyAsync(item =>
                item.Action == "access.property.replace" && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBeFalse();
    }

    private sealed class BarrierAuditService(IAuditService inner) : IAuditService, IDisposable
    {
        public TaskCompletionSource Reached { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new(false);

        public void StageSucceeded(AuditEventDraft draft)
        {
            inner.StageSucceeded(draft);
            Reached.TrySetResult();
            if (!Release.Wait(TimeSpan.FromSeconds(15)))
            {
                throw new TimeoutException("Test barrier was not released.");
            }
        }

        public Task WriteDeniedAsync(
            AuditEventDraft draft,
            CancellationToken cancellationToken = default
        ) => inner.WriteDeniedAsync(draft, cancellationToken);

        public void Dispose() => Release.Dispose();
    }

    private static async Task<string> LoginAsync(string name)
    {
        using var response = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = name + "@local", Password = "CapabilityTesting1234!" }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AccessTokenResponse>())!.AccessToken;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    private sealed class RejectingUserValidator : IUserValidator<ApplicationUser>
    {
        public Task<IdentityResult> ValidateAsync(
            UserManager<ApplicationUser> manager,
            ApplicationUser user
        ) =>
            Task.FromResult(
                IdentityResult.Failed(
                    new IdentityError
                    {
                        Code = "InjectedFailure",
                        Description = "Injected invalidation failure",
                    }
                )
            );
    }
}
