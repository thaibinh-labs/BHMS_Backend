using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreateRoom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Rooms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uuid", nullable: true),
                    FloorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TypeLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Area = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    CurrentRentAmount = table.Column<long>(type: "bigint", nullable: false),
                    CurrentRentCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NormalizedTypeLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rooms", x => x.Id);
                    table.CheckConstraint("CK_Rooms_Area_Positive", "\"Area\" IS NULL OR (\"Area\" > 0 AND \"Area\" <= 99999999.99)");
                    table.CheckConstraint("CK_Rooms_Capacity_Minimum", "\"Capacity\" >= 1");
                    table.CheckConstraint("CK_Rooms_Code_NotBlank", "length(btrim(\"Code\")) > 0 AND \"NormalizedCode\" = upper(btrim(\"Code\"))");
                    table.CheckConstraint("CK_Rooms_Floor_Requires_Building", "\"FloorId\" IS NULL OR \"BuildingId\" IS NOT NULL");
                    table.CheckConstraint("CK_Rooms_Rent_VND_NonNegative", "\"CurrentRentAmount\" >= 0 AND \"CurrentRentCurrency\" = 'VND'");
                    table.CheckConstraint("CK_Rooms_Status", "\"Status\" IN ('available', 'pending_move_in', 'occupied', 'inactive')");
                    table.CheckConstraint("CK_Rooms_TypeLabel_NotBlank", "length(btrim(\"TypeLabel\")) > 0 AND \"NormalizedTypeLabel\" = upper(btrim(\"TypeLabel\"))");
                    table.ForeignKey(
                        name: "FK_Rooms_Buildings_PropertyId_BuildingId",
                        columns: x => new { x.PropertyId, x.BuildingId },
                        principalTable: "Buildings",
                        principalColumns: new[] { "PropertyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Rooms_Floors_PropertyId_BuildingId_FloorId",
                        columns: x => new { x.PropertyId, x.BuildingId, x.FloorId },
                        principalTable: "Floors",
                        principalColumns: new[] { "PropertyId", "BuildingId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Rooms_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_BuildingId",
                table: "Rooms",
                columns: new[] { "PropertyId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_BuildingId_FloorId",
                table: "Rooms",
                columns: new[] { "PropertyId", "BuildingId", "FloorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_FloorId",
                table: "Rooms",
                columns: new[] { "PropertyId", "FloorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_NormalizedTypeLabel",
                table: "Rooms",
                columns: new[] { "PropertyId", "NormalizedTypeLabel" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_Status",
                table: "Rooms",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "UX_Rooms_Property_NormalizedCode",
                table: "Rooms",
                columns: new[] { "PropertyId", "NormalizedCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Rooms");
        }
    }
}
