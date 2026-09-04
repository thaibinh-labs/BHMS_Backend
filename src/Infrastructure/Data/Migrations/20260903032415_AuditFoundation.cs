using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuditEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    ActorRolesJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorCapabilitiesJson = table.Column<string>(type: "jsonb", nullable: false),
                    Action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RequiredCapability = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ResourceType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    PropertyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ChangesJson = table.Column<string>(type: "jsonb", nullable: false),
                    WorkflowReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    TraceId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvents", x => x.Id);
                    table.CheckConstraint("CK_AuditEvents_OutcomeReason", "(\"Outcome\" = 'Succeeded' AND \"ReasonCode\" IS NULL) OR (\"Outcome\" = 'Denied' AND \"ReasonCode\" IS NOT NULL)");
                    table.CheckConstraint("CK_AuditEvents_UserActor", "\"ActorKind\" <> 'User' OR \"ActorId\" IS NOT NULL");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ActorId_OccurredAtUtc",
                table: "AuditEvents",
                columns: new[] { "ActorId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_OccurredAtUtc",
                table: "AuditEvents",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_PropertyId_OccurredAtUtc",
                table: "AuditEvents",
                columns: new[] { "PropertyId", "OccurredAtUtc" },
                filter: "\"PropertyId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ResourceType_ResourceId_OccurredAtUtc",
                table: "AuditEvents",
                columns: new[] { "ResourceType", "ResourceId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_WorkflowReference",
                table: "AuditEvents",
                column: "WorkflowReference",
                filter: "\"WorkflowReference\" IS NOT NULL");

            migrationBuilder.Sql(
                """
                CREATE FUNCTION reject_audit_event_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $function$
                BEGIN
                    RAISE EXCEPTION 'AuditEvent records are append-only.';
                END;
                $function$;

                CREATE TRIGGER audit_events_append_only
                BEFORE UPDATE OR DELETE ON "AuditEvents"
                FOR EACH ROW
                EXECUTE FUNCTION reject_audit_event_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS audit_events_append_only ON \"AuditEvents\";");

            migrationBuilder.DropTable(
                name: "AuditEvents");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS reject_audit_event_mutation();");
        }
    }
}
