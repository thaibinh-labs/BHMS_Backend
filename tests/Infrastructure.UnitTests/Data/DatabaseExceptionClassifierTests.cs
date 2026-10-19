using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Shared;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Data;

public sealed class DatabaseExceptionClassifierTests
{
    [TestCase(PostgresErrorCodes.DeadlockDetected, false)]
    [TestCase(PostgresErrorCodes.DeadlockDetected, true)]
    [TestCase(PostgresErrorCodes.SerializationFailure, false)]
    [TestCase(PostgresErrorCodes.SerializationFailure, true)]
    [TestCase(PostgresErrorCodes.UniqueViolation, false)]
    [TestCase(PostgresErrorCodes.UniqueViolation, true)]
    public void DeadlockClassificationShouldNotBroadenSerializationClassification(
        string sqlState,
        bool wrapped
    )
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [Services.DatabaseConnectionString] = "Host=localhost;Database=classifier_test",
            }
        );
        builder.AddInfrastructureServices();
        using var services = builder.Services.BuildServiceProvider();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        Exception failure = new PostgresException(
            "Synthetic database failure",
            "ERROR",
            "ERROR",
            sqlState
        );
        if (wrapped)
        {
            failure = new InvalidOperationException("Synthetic wrapper", failure);
        }

        classifier.IsDeadlock(failure).ShouldBe(sqlState == PostgresErrorCodes.DeadlockDetected);
        classifier
            .IsSerializationFailure(failure)
            .ShouldBe(sqlState == PostgresErrorCodes.SerializationFailure);
    }
}
