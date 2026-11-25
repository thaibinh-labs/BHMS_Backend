using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOccupancies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_ContractMembers_ContractId_Primary",
                table: "ContractMembers");

            migrationBuilder.CreateTable(
                name: "Occupancies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Occupancies", x => x.Id);
                    table.CheckConstraint("CK_Occupancies_EndByStatus", "(\"Status\" IN ('planned', 'active') AND \"EndDate\" IS NULL) OR \"Status\" = 'cancelled' OR (\"Status\" = 'ended' AND \"EndDate\" IS NOT NULL)");
                    table.CheckConstraint("CK_Occupancies_Period", "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_Occupancies_Status", "\"Status\" IN ('planned', 'active', 'ended', 'cancelled')");
                    table.ForeignKey(
                        name: "FK_Occupancies_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Occupancies_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Occupancies_TenantId_Status",
                table: "Occupancies",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_Occupancies_ContractId_TenantId",
                table: "Occupancies",
                columns: new[] { "ContractId", "TenantId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Occupancies");

            migrationBuilder.CreateIndex(
                name: "UX_ContractMembers_ContractId_Primary",
                table: "ContractMembers",
                column: "ContractId",
                unique: true,
                filter: "\"Role\" = 'primary_contract_holder'");
        }
    }
}
