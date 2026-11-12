using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditTruncateGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Row triggers don't fire on TRUNCATE, which could empty the audit history in one
            // statement. A statement trigger closes that gap.
            migrationBuilder.Sql(
                """
                CREATE TRIGGER audit_events_no_truncate
                BEFORE TRUNCATE ON "AuditEvents"
                FOR EACH STATEMENT
                EXECUTE FUNCTION reject_audit_event_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS audit_events_no_truncate ON \"AuditEvents\";");
        }
    }
}
