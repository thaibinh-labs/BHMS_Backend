using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PropertyScopeAndLifecycleAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_BusinessReason_Succeeded",
                table: "AuditEvents",
                sql: "\"BusinessReason\" IS NULL OR \"Outcome\" = 'Succeeded'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents",
                sql: "\"Action\" NOT IN ('property.deactivate', 'property.reactivate') OR \"Outcome\" <> 'Succeeded' OR (length(btrim(\"BusinessReason\")) > 0 AND length(btrim(\"ResourceReference\")) > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_BusinessReason_Succeeded",
                table: "AuditEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents");
        }
    }
}
