using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Data;

public sealed class DatabaseExceptionClassifierTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void OptimisticConcurrencyShouldBeRecognizedThroughNestedWrappers(int depth)
    {
        using var services = CreateServices();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        Exception failure = new DbUpdateConcurrencyException("Synthetic optimistic conflict.");
        for (var index = 0; index < depth; index++)
        {
            failure = new InvalidOperationException("Synthetic wrapper.", failure);
        }

        classifier.IsOptimisticConcurrency(failure).ShouldBeTrue();
        classifier.IsSerializationFailure(failure).ShouldBeFalse();
        classifier.IsDeadlock(failure).ShouldBeFalse();
    }

    [Test]
    public void UnknownAndUncertainCommitFailuresShouldNotBeClassifiedAsConcurrencyOrTransient()
    {
        using var services = CreateServices();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        Exception[] failures =
        [
            new InvalidOperationException("Unexpected failure."),
            new DbUpdateException("Unrecognized persistence failure."),
            new NpgsqlException(
                "Connection failed during commit.",
                new IOException("Connection lost.")
            ),
            new OperationCanceledException(),
        ];
        foreach (var failure in failures)
        {
            classifier.IsOptimisticConcurrency(failure).ShouldBeFalse();
            classifier.IsSerializationFailure(failure).ShouldBeFalse();
            classifier.IsDeadlock(failure).ShouldBeFalse();
        }
        Should.Throw<ArgumentNullException>(() => classifier.IsOptimisticConcurrency(null!));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UniqueConstraintClassificationShouldRequireTheExactConstraintName(bool wrapped)
    {
        using var services = CreateServices();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        Exception failure = new PostgresException(
            "Synthetic duplicate.",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "known_business_key"
        );
        if (wrapped)
        {
            failure = new DbUpdateException("Synthetic wrapper.", failure);
        }
        classifier.IsUniqueConstraintViolation(failure, "known_business_key").ShouldBeTrue();
        classifier.IsUniqueConstraintViolation(failure, "other_business_key").ShouldBeFalse();
        classifier.IsOptimisticConcurrency(failure).ShouldBeFalse();
    }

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

    private static ServiceProvider CreateServices()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [Services.DatabaseConnectionString] = "Host=localhost;Database=classifier_test",
            }
        );
        builder.AddInfrastructureServices();
        return builder.Services.BuildServiceProvider();
    }
}
