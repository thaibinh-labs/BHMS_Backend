using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddContractActivation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Contracts_RoomId",
                table: "Contracts");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SignedAt",
                table: "Contracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SignedBy",
                table: "Contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "SignedOn",
                table: "Contracts",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Contracts_RoomId_Active",
                table: "Contracts",
                column: "RoomId",
                unique: true,
                filter: "\"Status\" = 'active'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Contracts_Signed",
                table: "Contracts",
                sql: "(\"Status\" IN ('active', 'ended') AND \"SignedOn\" IS NOT NULL AND \"SignedBy\" IS NOT NULL AND \"SignedAt\" IS NOT NULL) OR (\"Status\" IN ('draft', 'pending_signature', 'cancelled') AND \"SignedOn\" IS NULL AND \"SignedBy\" IS NULL AND \"SignedAt\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Contracts_RoomId_Active",
                table: "Contracts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Contracts_Signed",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "SignedAt",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "SignedBy",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "SignedOn",
                table: "Contracts");

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_RoomId",
                table: "Contracts",
                column: "RoomId");
        }
    }
}
