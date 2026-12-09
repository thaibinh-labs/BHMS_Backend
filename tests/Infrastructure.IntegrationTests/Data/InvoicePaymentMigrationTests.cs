using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task InvoiceAndPaymentMigrationsShouldCreateTheirChecksAndTheSingleReversalIndex()
    {
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connectionString).Options
        );
        await context.Database.MigrateAsync();

        var constraints = await context
            .Database.SqlQueryRaw<string>(
                "SELECT conname AS \"Value\" FROM pg_constraint WHERE contype = 'c'"
            )
            .ToListAsync();
        constraints.ShouldContain("CK_Invoices_Issued");
        constraints.ShouldContain("CK_Payments_Amount");
        constraints.ShouldContain("CK_Payments_Method");
        constraints.ShouldContain("CK_PaymentAllocations_Amount");
        constraints.ShouldContain("CK_PaymentRefunds_Amount");
        constraints.ShouldContain("CK_PaymentRefunds_Method");

        var reversalIndexes = await context
            .Database.SqlQueryRaw<string>(
                "SELECT indexdef AS \"Value\" FROM pg_indexes "
                    + "WHERE tablename = 'PaymentAllocations' AND indexdef LIKE 'CREATE UNIQUE%' "
                    + "AND indexdef LIKE '%ReversesAllocationId%'"
            )
            .ToListAsync();
        reversalIndexes.Count.ShouldBe(1);
    }
}
