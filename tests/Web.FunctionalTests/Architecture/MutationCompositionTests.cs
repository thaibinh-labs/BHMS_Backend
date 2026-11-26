using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Idempotency;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Architecture;

public sealed class MutationCompositionTests
{
    [Test]
    public async Task ExecutorShouldBeScopedAndResolveAlongsideTheExistingMutationOwners()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        await using var firstScope = factory.Services.CreateAsyncScope();
        await using var secondScope = factory.Services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<MutationExecutor>();

        firstScope.ServiceProvider.GetRequiredService<MutationExecutor>().ShouldBeSameAs(first);
        secondScope.ServiceProvider.GetRequiredService<MutationExecutor>().ShouldNotBeSameAs(first);
        firstScope.ServiceProvider.GetRequiredService<IAccessService>().ShouldNotBeNull();
        firstScope
            .ServiceProvider.GetRequiredService<UserAccountMutationRunner>()
            .ShouldNotBeNull();
        // The filter arms this instance, so the executor's hook must be the same one.
        firstScope
            .ServiceProvider.GetRequiredService<IMutationCommitHook>()
            .ShouldBeSameAs(firstScope.ServiceProvider.GetRequiredService<IdempotencyStore>());
    }
}
