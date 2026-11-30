using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Infrastructure.Idempotency;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Architecture;

public sealed class MutationCompositionTests
{
    [Test]
    public async Task CommitHookShouldBeTheScopesIdempotencyStore()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        // The filter arms this instance, so the transaction behaviour's hook must be the same one.
        scope
            .ServiceProvider.GetRequiredService<IMutationCommitHook>()
            .ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<IdempotencyStore>());
    }
}
