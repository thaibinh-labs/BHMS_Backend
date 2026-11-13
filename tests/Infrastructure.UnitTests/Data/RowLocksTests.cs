using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Data;

public sealed class RowLocksTests
{
    [Test]
    public async Task OutsideATransactionAWriteLockShouldFailAndAReadLockShouldBeSkipped()
    {
        // No connection is opened: both paths return before any SQL runs.
        await using var context = new DbContext(
            new DbContextOptionsBuilder().UseNpgsql("Host=unused").Options
        );

        await Should.ThrowAsync<InvalidOperationException>(() =>
            context.LockAsync<ApplicationUser>([Guid.NewGuid()], write: true, default)
        );
        await context.LockAsync<ApplicationUser>([Guid.NewGuid()], write: false, default);
    }
}
