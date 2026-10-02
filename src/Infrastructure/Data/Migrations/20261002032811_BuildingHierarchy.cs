using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BuildingHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents");

            migrationBuilder.CreateTable(
                name: "Buildings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Buildings", x => x.Id);
                    table.UniqueConstraint("AK_Buildings_PropertyId_Id", x => new { x.PropertyId, x.Id });
                    table.CheckConstraint("CK_Buildings_Code_NotBlank", "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0");
                    table.CheckConstraint("CK_Buildings_Name_NotBlank", "length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_Buildings_Status", "\"Status\" IN ('active', 'inactive')");
                    table.ForeignKey(
                        name: "FK_Buildings_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents",
                sql: "\"Action\" NOT IN ('property.deactivate', 'property.reactivate', 'building.deactivate', 'building.reactivate') OR \"Outcome\" <> 'Succeeded' OR (coalesce(length(btrim(\"BusinessReason\")), 0) > 0 AND coalesce(length(btrim(\"ResourceReference\")), 0) > 0)");

            migrationBuilder.CreateIndex(
                name: "UX_Buildings_PropertyId_NormalizedCode",
                table: "Buildings",
                columns: new[] { "PropertyId", "NormalizedCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Buildings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_PropertyLifecycleSnapshot",
                table: "AuditEvents",
                sql: "\"Action\" NOT IN ('property.deactivate', 'property.reactivate') OR \"Outcome\" <> 'Succeeded' OR (length(btrim(\"BusinessReason\")) > 0 AND length(btrim(\"ResourceReference\")) > 0)");
        }
    }
}
