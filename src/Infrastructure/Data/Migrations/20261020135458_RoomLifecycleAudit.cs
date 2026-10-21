using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RoomLifecycleAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents",
                sql: "\"Action\" NOT IN ('property.deactivate', 'property.reactivate', 'building.deactivate', 'building.reactivate', 'floor.deactivate', 'floor.reactivate', 'room.deactivate', 'room.reactivate') OR \"Outcome\" <> 'Succeeded' OR (coalesce(length(btrim(\"BusinessReason\")), 0) > 0 AND coalesce(length(btrim(\"ResourceReference\")), 0) > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents",
                sql: "\"Action\" NOT IN ('property.deactivate', 'property.reactivate', 'building.deactivate', 'building.reactivate', 'floor.deactivate', 'floor.reactivate') OR \"Outcome\" <> 'Succeeded' OR (coalesce(length(btrim(\"BusinessReason\")), 0) > 0 AND coalesce(length(btrim(\"ResourceReference\")), 0) > 0)");
        }
    }
}
