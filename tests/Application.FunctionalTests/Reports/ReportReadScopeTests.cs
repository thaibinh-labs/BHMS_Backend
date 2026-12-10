using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Reports;

public sealed class ReportReadScopeTests : TestBase
{
    [Test]
    public async Task ReadsInsideTheScopeShouldNotSeeLaterCommitsAndNothingCanBeWritten()
    {
        await HierarchyTestSupport.AddPropertyAsync("SNAP-1");
        using var services = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var database = services.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = services.ServiceProvider.GetRequiredService<TimeProvider>();
        var before = clock.GetUtcNow();

        await using var scope = await ReportReadScope.BeginAsync(
            context,
            clock,
            CancellationToken.None
        );
        var first = await context.Properties.CountAsync();
        await HierarchyTestSupport.AddPropertyAsync("SNAP-2");
        var second = await context.Properties.CountAsync();

        second.ShouldBe(first);
        scope.GeneratedAt.ShouldBeGreaterThanOrEqualTo(before);
        await Should.ThrowAsync<PostgresException>(() =>
            database.Database.ExecuteSqlRawAsync("DELETE FROM \"Properties\" WHERE false")
        );
    }
}
