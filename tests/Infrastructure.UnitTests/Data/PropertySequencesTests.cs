using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Data;

public sealed class PropertySequencesTests
{
    [Test]
    public async Task ANumberShouldNotBeHandedOutOutsideATransaction()
    {
        // No connection is opened: the check returns before any SQL runs.
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=unused").Options
        );
        var sequences = new PropertySequences(context);

        await Should.ThrowAsync<InvalidOperationException>(() =>
            sequences.NextAsync(new PropertySequence("Contract"), Guid.NewGuid(), default)
        );
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task ASequenceShouldNeedAResourceName(string resource)
    {
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=unused").Options
        );
        var sequences = new PropertySequences(context);

        await Should.ThrowAsync<ArgumentException>(() =>
            sequences.NextAsync(new PropertySequence(resource), Guid.NewGuid(), default)
        );
    }
}
