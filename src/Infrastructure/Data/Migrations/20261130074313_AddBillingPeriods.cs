using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BillingPeriodId",
                table: "MeterReadings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "MeterReadings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupersededById",
                table: "MeterReadings",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BillingPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingPeriods", x => x.Id);
                    table.CheckConstraint("CK_BillingPeriods_Dates", "\"EndDate\" >= \"StartDate\" AND \"Code\" = to_char(\"StartDate\", 'YYYY-MM')");
                    table.CheckConstraint("CK_BillingPeriods_Status", "\"Status\" IN ('open', 'finalized')");
                    table.ForeignKey(
                        name: "FK_BillingPeriods_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_BillingPeriodId",
                table: "MeterReadings",
                column: "BillingPeriodId");

            migrationBuilder.CreateIndex(
                name: "UX_MeterReadings_MeterId_BillingPeriodId_Periodic",
                table: "MeterReadings",
                columns: new[] { "MeterId", "BillingPeriodId" },
                unique: true,
                filter: "\"Context\" = 'periodic' AND \"Status\" = 'official'");

            migrationBuilder.CreateIndex(
                name: "UX_BillingPeriods_PropertyId_Code",
                table: "BillingPeriods",
                columns: new[] { "PropertyId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MeterReadings_BillingPeriods_BillingPeriodId",
                table: "MeterReadings",
                column: "BillingPeriodId",
                principalTable: "BillingPeriods",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MeterReadings_BillingPeriods_BillingPeriodId",
                table: "MeterReadings");

            migrationBuilder.DropTable(
                name: "BillingPeriods");

            migrationBuilder.DropIndex(
                name: "IX_MeterReadings_BillingPeriodId",
                table: "MeterReadings");

            migrationBuilder.DropIndex(
                name: "UX_MeterReadings_MeterId_BillingPeriodId_Periodic",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "BillingPeriodId",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "SupersededById",
                table: "MeterReadings");
        }
    }
}
