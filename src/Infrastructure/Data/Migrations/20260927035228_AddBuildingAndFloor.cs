using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBuildingAndFloor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Buildings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Buildings", x => x.Id);
                    table.UniqueConstraint("AK_Buildings_PropertyId_Id", x => new { x.PropertyId, x.Id });
                    table.CheckConstraint("CK_Buildings_Code_NotBlank", "length(btrim(\"Code\")) > 0 AND \"NormalizedCode\" = upper(btrim(\"Code\"))");
                    table.CheckConstraint("CK_Buildings_Name_NotBlank", "length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_Buildings_Status", "\"Status\" IN ('active', 'inactive')");
                    table.ForeignKey(
                        name: "FK_Buildings_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Floors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Floors", x => x.Id);
                    table.UniqueConstraint("AK_Floors_PropertyId_BuildingId_Id", x => new { x.PropertyId, x.BuildingId, x.Id });
                    table.CheckConstraint("CK_Floors_Code_NotBlank", "length(btrim(\"Code\")) > 0 AND \"NormalizedCode\" = upper(btrim(\"Code\"))");
                    table.CheckConstraint("CK_Floors_Name_NotBlank", "length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_Floors_Status", "\"Status\" IN ('active', 'inactive')");
                    table.ForeignKey(
                        name: "FK_Floors_Buildings_PropertyId_BuildingId",
                        columns: x => new { x.PropertyId, x.BuildingId },
                        principalTable: "Buildings",
                        principalColumns: new[] { "PropertyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_Buildings_Property_NormalizedCode",
                table: "Buildings",
                columns: new[] { "PropertyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Floors_Building_NormalizedCode",
                table: "Floors",
                columns: new[] { "PropertyId", "BuildingId", "NormalizedCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Floors");

            migrationBuilder.DropTable(
                name: "Buildings");
        }
    }
}
