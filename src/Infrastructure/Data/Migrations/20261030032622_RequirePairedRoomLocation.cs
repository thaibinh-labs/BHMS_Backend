using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RequirePairedRoomLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_FloorRequiresBuilding",
                table: "Rooms");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_LocationPair",
                table: "Rooms",
                sql: "(\"BuildingId\" IS NULL) = (\"FloorId\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_LocationPair",
                table: "Rooms");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_FloorRequiresBuilding",
                table: "Rooms",
                sql: "\"FloorId\" IS NULL OR \"BuildingId\" IS NOT NULL");
        }
    }
}
