using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFinalizedCharges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractChargeFinalizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillingPeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractChargeFinalizations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractChargeFinalizations_BillingPeriods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "BillingPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractChargeFinalizations_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinalizedCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillingPeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Quantity = table.Column<long>(type: "bigint", nullable: false),
                    UnitPrice = table.Column<long>(type: "bigint", nullable: true),
                    FixedAmount = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Breakdown = table.Column<string>(type: "jsonb", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinalizedCharges", x => x.Id);
                    table.CheckConstraint("CK_FinalizedCharges_Amount", "\"Amount\" >= 0");
                    table.CheckConstraint("CK_FinalizedCharges_Method", "\"Method\" IN ('metered_room', 'fixed_per_room', 'fixed_per_person', 'quantity', 'included', 'not_applicable')");
                    table.ForeignKey(
                        name: "FK_FinalizedCharges_BillingPeriods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "BillingPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinalizedCharges_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinalizedCharges_PolicyVersions_PolicyVersionId",
                        column: x => x.PolicyVersionId,
                        principalTable: "PolicyVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinalizedCharges_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractChargeFinalizations_ContractId_PeriodMonth",
                table: "ContractChargeFinalizations",
                columns: new[] { "ContractId", "PeriodMonth" });

            migrationBuilder.CreateIndex(
                name: "UX_ContractChargeFinalizations_Period_Contract",
                table: "ContractChargeFinalizations",
                columns: new[] { "BillingPeriodId", "ContractId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinalizedCharges_ContractId_PeriodMonth",
                table: "FinalizedCharges",
                columns: new[] { "ContractId", "PeriodMonth" });

            migrationBuilder.CreateIndex(
                name: "IX_FinalizedCharges_PolicyVersionId",
                table: "FinalizedCharges",
                column: "PolicyVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_FinalizedCharges_SeriesId_PeriodMonth",
                table: "FinalizedCharges",
                columns: new[] { "SeriesId", "PeriodMonth" });

            migrationBuilder.CreateIndex(
                name: "IX_FinalizedCharges_ServiceId",
                table: "FinalizedCharges",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "UX_FinalizedCharges_Period_Contract_Service",
                table: "FinalizedCharges",
                columns: new[] { "BillingPeriodId", "ContractId", "ServiceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractChargeFinalizations");

            migrationBuilder.DropTable(
                name: "FinalizedCharges");
        }
    }
}
