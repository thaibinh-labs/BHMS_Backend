using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditDeniedReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_Denied_PropertyTime",
                table: "AuditEvents",
                columns: new[] { "PropertyId", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true },
                filter: "\"PropertyId\" IS NOT NULL AND \"Outcome\" = 'Denied'")
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_Denied_Time",
                table: "AuditEvents",
                columns: new[] { "OccurredAtUtc", "Id" },
                descending: new bool[0],
                filter: "\"Outcome\" = 'Denied'")
                .Annotation("Npgsql:CreatedConcurrently", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_Denied_PropertyTime\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_Denied_Time\";", suppressTransaction: true);
        }
    }
}
