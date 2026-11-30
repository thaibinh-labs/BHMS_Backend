using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMeters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Meters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    NormalizedSerial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Utility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReplacesMeterId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Meters", x => x.Id);
                    table.CheckConstraint("CK_Meters_Code_NotBlank", "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0");
                    table.CheckConstraint("CK_Meters_Kind", "\"Kind\" IN ('room', 'master')");
                    table.CheckConstraint("CK_Meters_Status", "\"Status\" IN ('active', 'inactive', 'replaced')");
                    table.CheckConstraint("CK_Meters_Utility", "\"Utility\" IN ('electricity', 'water')");
                    table.ForeignKey(
                        name: "FK_Meters_Meters_ReplacesMeterId",
                        column: x => x.ReplacesMeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Meters_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MeterReadings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MeterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Context = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReadingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Value = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterReadings", x => x.Id);
                    table.CheckConstraint("CK_MeterReadings_Context", "\"Context\" IN ('initial', 'periodic', 'move_in', 'move_out', 'replacement_out', 'replacement_in')");
                    table.CheckConstraint("CK_MeterReadings_Status", "\"Status\" IN ('official', 'superseded')");
                    table.CheckConstraint("CK_MeterReadings_Value", "\"Value\" >= 0");
                    table.ForeignKey(
                        name: "FK_MeterReadings_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MeterRooms",
                columns: table => new
                {
                    MeterId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Utility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterRooms", x => new { x.MeterId, x.RoomId });
                    table.ForeignKey(
                        name: "FK_MeterRooms_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterRooms_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_MeterId_Status_ReadingDate",
                table: "MeterReadings",
                columns: new[] { "MeterId", "Status", "ReadingDate" });

            migrationBuilder.CreateIndex(
                name: "UX_MeterRooms_RoomId_Utility_Kind_Active",
                table: "MeterRooms",
                columns: new[] { "RoomId", "Utility", "Kind" },
                unique: true,
                filter: "\"IsActive\"");

            migrationBuilder.CreateIndex(
                name: "UX_Meters_PropertyId_NormalizedCode",
                table: "Meters",
                columns: new[] { "PropertyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Meters_PropertyId_NormalizedSerial_Active",
                table: "Meters",
                columns: new[] { "PropertyId", "NormalizedSerial" },
                unique: true,
                filter: "\"Status\" = 'active' AND \"NormalizedSerial\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Meters_ReplacesMeterId",
                table: "Meters",
                column: "ReplacesMeterId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeterReadings");

            migrationBuilder.DropTable(
                name: "MeterRooms");

            migrationBuilder.DropTable(
                name: "Meters");
        }
    }
}
