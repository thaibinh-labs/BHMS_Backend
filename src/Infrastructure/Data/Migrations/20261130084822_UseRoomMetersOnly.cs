using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UseRoomMetersOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Master Meters left P1 (DEC-091); a database that has one cannot be converted.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "Meters" WHERE "Kind" <> 'room') THEN
                        RAISE EXCEPTION 'Master Meters exist; remove them before this migration.';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.AddColumn<Guid>(
                name: "RoomId",
                table: "Meters",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "Meters" AS m
                SET "RoomId" = r."RoomId"
                FROM "MeterRooms" AS r
                WHERE r."MeterId" = m."Id";
                """
            );

            migrationBuilder.AlterColumn<Guid>(
                name: "RoomId",
                table: "Meters",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropTable(
                name: "MeterRooms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Meters_Kind",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Meters");

            migrationBuilder.CreateIndex(
                name: "UX_Meters_RoomId_Utility_Active",
                table: "Meters",
                columns: new[] { "RoomId", "Utility" },
                unique: true,
                filter: "\"Status\" = 'active'");

            migrationBuilder.AddForeignKey(
                name: "FK_Meters_Rooms_RoomId",
                table: "Meters",
                column: "RoomId",
                principalTable: "Rooms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Meters_Rooms_RoomId",
                table: "Meters");

            migrationBuilder.DropIndex(
                name: "UX_Meters_RoomId_Utility_Active",
                table: "Meters");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Meters",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "room");

            migrationBuilder.CreateTable(
                name: "MeterRooms",
                columns: table => new
                {
                    MeterId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Utility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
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

            migrationBuilder.Sql(
                """
                INSERT INTO "MeterRooms" ("MeterId", "RoomId", "IsActive", "Kind", "Utility")
                SELECT "Id", "RoomId", "Status" = 'active', 'room', "Utility" FROM "Meters";
                """
            );

            migrationBuilder.DropColumn(
                name: "RoomId",
                table: "Meters");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meters_Kind",
                table: "Meters",
                sql: "\"Kind\" IN ('room', 'master')");

            migrationBuilder.CreateIndex(
                name: "UX_MeterRooms_RoomId_Utility_Kind_Active",
                table: "MeterRooms",
                columns: new[] { "RoomId", "Utility", "Kind" },
                unique: true,
                filter: "\"IsActive\"");
        }
    }
}
