using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ActorId_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "ActorId", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true },
                filter: "\"ActorId\" IS NOT NULL")
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "OccurredAtUtc", "Id" },
                descending: new bool[0])
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_PropertyId_Action_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "PropertyId", "Action", "OccurredAtUtc", "Id" },
                descending: new[] { false, false, true, true },
                filter: "\"PropertyId\" IS NOT NULL")
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_PropertyId_ActorId_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "PropertyId", "ActorId", "OccurredAtUtc", "Id" },
                descending: new[] { false, false, true, true },
                filter: "\"PropertyId\" IS NOT NULL AND \"ActorId\" IS NOT NULL")
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_PropertyId_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "PropertyId", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true },
                filter: "\"PropertyId\" IS NOT NULL")
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ResourceType_ResourceId_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "ResourceType", "ResourceId", "OccurredAtUtc", "Id" },
                descending: new[] { false, false, true, true })
                .Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_WorkflowReference_OccurredAtUtc_Id",
                table: "AuditEvents",
                columns: new[] { "WorkflowReference", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true },
                filter: "\"WorkflowReference\" IS NOT NULL")
                .Annotation("Npgsql:CreatedConcurrently", true);

            // Keep prior access paths until all replacement indexes are valid.
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_ActorId_OccurredAtUtc\";", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_OccurredAtUtc\";", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_PropertyId_OccurredAtUtc\";", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_ResourceType_ResourceId_OccurredAtUtc\";", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_WorkflowReference\";", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ActorId_OccurredAtUtc",
                table: "AuditEvents",
                columns: new[] { "ActorId", "OccurredAtUtc" }).Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_OccurredAtUtc",
                table: "AuditEvents",
                column: "OccurredAtUtc").Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_PropertyId_OccurredAtUtc",
                table: "AuditEvents",
                columns: new[] { "PropertyId", "OccurredAtUtc" },
                filter: "\"PropertyId\" IS NOT NULL").Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ResourceType_ResourceId_OccurredAtUtc",
                table: "AuditEvents",
                columns: new[] { "ResourceType", "ResourceId", "OccurredAtUtc" }).Annotation("Npgsql:CreatedConcurrently", true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_WorkflowReference",
                table: "AuditEvents",
                column: "WorkflowReference",
                filter: "\"WorkflowReference\" IS NOT NULL").Annotation("Npgsql:CreatedConcurrently", true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_ActorId_OccurredAtUtc_Id\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_OccurredAtUtc_Id\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_PropertyId_Action_OccurredAtUtc_Id\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_PropertyId_ActorId_OccurredAtUtc_Id\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_PropertyId_OccurredAtUtc_Id\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_ResourceType_ResourceId_OccurredAtUtc_Id\";", suppressTransaction: true);

            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditEvents_WorkflowReference_OccurredAtUtc_Id\";", suppressTransaction: true);

        }
    }
}
