using System.Data.Common;
using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Infrastructure.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class AuditActorNameRaceTests : TestBase
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task AccessChangeDuringEnrichmentShouldWithholdTheResponse(
        bool detail,
        bool identity
    )
    {
        var owner = await UserAsync("actor-name-race-owner", Roles.Owner);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        ((TestCurrentUser)services.GetRequiredService<IUser>()).OverrideId = owner;
        await db
            .Users.Where(user => user.Id == owner)
            .ExecuteUpdateAsync(update =>
                update.SetProperty(user => user.DisplayName, "Race actor")
            );
        var property = Property.Create("IDENTITY-RACE", "Identity race property");
        if (identity)
        {
            db.Properties.Add(property);
            await db.SaveChangesAsync();
        }
        var eventId = await HistoricalAuditFixture.AppendAsync(
            db,
            new(
                new(identity ? "System" : "User", identity ? null : owner, [], []),
                identity ? AuditAction.UpdateProperty : "historical.unknown",
                null,
                "Property",
                identity ? property.Id : Guid.NewGuid(),
                identity ? property.Id : null,
                null,
                []
            )
        );
        var interceptor = new ActorNameRevisionInterceptor(
            async token =>
                await db
                    .Users.Where(user => user.Id == owner)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(user => user.AccessVersion, Guid.NewGuid()),
                        token
                    ),
            identity ? "Properties" : "AspNetUsers"
        );
        await using var storeContext = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(db.Database.GetConnectionString())
                .AddInterceptors(interceptor)
                .Options
        );
        var store = new AuditReadStore(storeContext, services.GetRequiredService<IMapper>());
        var readAccess = services.GetRequiredService<AuditReadAccess>();
        var projector = services.GetRequiredService<AuditReadProjector>();

        if (detail)
        {
            var result = await new GetAuditDetailQueryHandler(
                store,
                readAccess,
                services.GetRequiredService<IAccessService>(),
                projector,
                new AuditIdentityEnricher(
                    store,
                    services.GetRequiredService<IAccessService>(),
                    services.GetRequiredService<AuditContractCatalog>()
                )
            ).Handle(new(eventId), CancellationToken.None);
            result.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        }
        else
        {
            var result = await new GetAuditEventsQueryHandler(
                store,
                readAccess,
                services.GetRequiredService<AuditSearchNormalizer>(),
                projector,
                new AuditIdentityEnricher(
                    store,
                    services.GetRequiredService<IAccessService>(),
                    services.GetRequiredService<AuditContractCatalog>()
                )
            ).Handle(new(), CancellationToken.None);
            result.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        }
        interceptor.ChangedDuringNameRead.ShouldBeTrue();
    }

    private sealed class ActorNameRevisionInterceptor(
        Func<CancellationToken, Task> changeRevision,
        string table
    ) : DbCommandInterceptor
    {
        internal bool ChangedDuringNameRead { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (command.CommandText.Contains($"FROM \"{table}\"", StringComparison.Ordinal))
            {
                await changeRevision(cancellationToken);
                ChangedDuringNameRead = true;
            }
            return result;
        }
    }
}
