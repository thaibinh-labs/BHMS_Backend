using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Tenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FullName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NormalizedFullName = table.Column<string>(type: "text", nullable: false),
                    Phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    NormalizedPhone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    Gender = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    PermanentAddress = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Occupation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WorkplaceOrSchool = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EmergencyContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EmergencyContactRelationship = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EmergencyContactPhone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EmergencyContactEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    IdentityDocumentType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    IdentityDocumentNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IdentityDocumentNormalizedNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IdentityDocumentIssueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IdentityDocumentIssuePlace = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
                    table.CheckConstraint("CK_Tenants_EmergencyContact", "(\"EmergencyContactName\" IS NULL AND \"EmergencyContactRelationship\" IS NULL\r\n    AND \"EmergencyContactPhone\" IS NULL AND \"EmergencyContactEmail\" IS NULL)\r\nOR (\"EmergencyContactName\" IS NOT NULL AND length(btrim(\"EmergencyContactName\")) > 0\r\n    AND (\"EmergencyContactPhone\" IS NOT NULL OR \"EmergencyContactEmail\" IS NOT NULL))");
                    table.CheckConstraint("CK_Tenants_FullName_NotBlank", "length(btrim(\"FullName\")) > 0");
                    table.CheckConstraint("CK_Tenants_Gender", "\"Gender\" IS NULL OR \"Gender\" IN ('male', 'female', 'other', 'unspecified')");
                    table.CheckConstraint("CK_Tenants_IdentityDocument", "(\"IdentityDocumentType\" IS NULL AND \"IdentityDocumentNumber\" IS NULL\r\n    AND \"IdentityDocumentNormalizedNumber\" IS NULL AND \"IdentityDocumentIssueDate\" IS NULL\r\n    AND \"IdentityDocumentIssuePlace\" IS NULL)\r\nOR (\"IdentityDocumentType\" IS NOT NULL AND \"IdentityDocumentNumber\" IS NOT NULL\r\n    AND \"IdentityDocumentType\" IN ('CCCD', 'passport', 'other')\r\n    AND length(btrim(\"IdentityDocumentNumber\")) > 0\r\n    AND \"IdentityDocumentNormalizedNumber\" IS NOT NULL)");
                    table.CheckConstraint("CK_Tenants_Status", "\"Status\" IN ('active', 'inactive')");
                });

            migrationBuilder.CreateTable(
                name: "TenantPropertyLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantPropertyLinks", x => x.Id);
                    table.CheckConstraint("CK_TenantPropertyLinks_Period", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\"");
                    table.ForeignKey(
                        name: "FK_TenantPropertyLinks_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPropertyLinks_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantPropertyLinks_TenantId",
                table: "TenantPropertyLinks",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_TenantPropertyLinks_PropertyId_TenantId_Active",
                table: "TenantPropertyLinks",
                columns: new[] { "PropertyId", "TenantId" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_NormalizedFullName_Id",
                table: "Tenants",
                columns: new[] { "NormalizedFullName", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_NormalizedPhone",
                table: "Tenants",
                column: "NormalizedPhone");

            migrationBuilder.CreateIndex(
                name: "UX_Tenants_IdentityDocumentNormalizedNumber",
                table: "Tenants",
                column: "IdentityDocumentNormalizedNumber",
                unique: true,
                filter: "\"IdentityDocumentNormalizedNumber\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantPropertyLinks");

            migrationBuilder.DropTable(
                name: "Tenants");
        }
    }
}
