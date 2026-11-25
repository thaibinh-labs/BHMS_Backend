using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddContractDeposits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractDeposits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    CollectedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    VoidReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    VoidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VoidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractDeposits", x => x.Id);
                    table.CheckConstraint("CK_ContractDeposits_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_ContractDeposits_BankReference", "\"Method\" <> 'bank_transfer' OR (\"Reference\" IS NOT NULL AND length(btrim(\"Reference\")) > 0)");
                    table.CheckConstraint("CK_ContractDeposits_Method", "\"Method\" IN ('cash', 'bank_transfer')");
                    table.CheckConstraint("CK_ContractDeposits_Status", "\"Status\" IN ('collected', 'held', 'voided')");
                    table.CheckConstraint("CK_ContractDeposits_Void", "(\"Status\" = 'voided' AND \"VoidReason\" IS NOT NULL AND length(btrim(\"VoidReason\")) > 0 AND \"VoidedAt\" IS NOT NULL AND \"VoidedBy\" IS NOT NULL) OR (\"Status\" <> 'voided' AND \"VoidReason\" IS NULL AND \"VoidedAt\" IS NULL AND \"VoidedBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_ContractDeposits_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractDeposits_Status_CollectedOn",
                table: "ContractDeposits",
                columns: new[] { "Status", "CollectedOn" });

            migrationBuilder.CreateIndex(
                name: "UX_ContractDeposits_ContractId_Open",
                table: "ContractDeposits",
                column: "ContractId",
                unique: true,
                filter: "\"Status\" <> 'voided'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractDeposits");
        }
    }
}
