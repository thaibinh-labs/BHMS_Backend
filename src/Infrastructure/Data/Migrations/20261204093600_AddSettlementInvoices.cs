using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSettlementInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Invoices_ContractId_Month_Active",
                table: "Invoices");

            migrationBuilder.AddColumn<bool>(
                name: "IsSettlement",
                table: "Invoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsMoveOutReduction",
                table: "InvoiceAdjustments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_ContractId_Month_Active",
                table: "Invoices",
                columns: new[] { "ContractId", "Month" },
                unique: true,
                filter: "\"Status\" <> 'cancelled' AND NOT \"IsSettlement\"");

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_ContractId_Settlement_Active",
                table: "Invoices",
                column: "ContractId",
                unique: true,
                filter: "\"Status\" <> 'cancelled' AND \"IsSettlement\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Invoices_ContractId_Month_Active",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "UX_Invoices_ContractId_Settlement_Active",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "IsSettlement",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "IsMoveOutReduction",
                table: "InvoiceAdjustments");

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_ContractId_Month_Active",
                table: "Invoices",
                columns: new[] { "ContractId", "Month" },
                unique: true,
                filter: "\"Status\" <> 'cancelled'");
        }
    }
}
