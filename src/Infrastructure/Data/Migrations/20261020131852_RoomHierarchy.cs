using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RoomHierarchy : Migration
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
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TypeLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Area = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    CurrentRentalAmount = table.Column<long>(type: "bigint", nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rooms", x => x.Id);
                    table.CheckConstraint("CK_Rooms_Area", "\"Area\" IS NULL OR \"Area\" > 0");
                    table.CheckConstraint("CK_Rooms_Capacity", "\"Capacity\" >= 1");
                    table.CheckConstraint("CK_Rooms_Code_NotBlank", "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0");
                    table.CheckConstraint("CK_Rooms_CurrentRentalAmount", "\"CurrentRentalAmount\" >= 0");
                    table.CheckConstraint("CK_Rooms_FloorRequiresBuilding", "\"FloorId\" IS NULL OR \"BuildingId\" IS NOT NULL");
                    table.CheckConstraint("CK_Rooms_Status", "\"Status\" IN ('available', 'pending_move_in', 'occupied', 'inactive')");
                    table.CheckConstraint("CK_Rooms_TypeLabel_NotBlank", "length(btrim(\"TypeLabel\")) > 0");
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
                name: "IX_Rooms_PropertyId_BuildingId_FloorId",
                table: "Rooms",
                columns: new[] { "PropertyId", "BuildingId", "FloorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_Status_NormalizedCode_Id",
                table: "Rooms",
                columns: new[] { "PropertyId", "Status", "NormalizedCode", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_TypeLabel",
                table: "Rooms",
                columns: new[] { "PropertyId", "TypeLabel" });

            migrationBuilder.CreateIndex(
                name: "UX_Rooms_PropertyId_NormalizedCode",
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
