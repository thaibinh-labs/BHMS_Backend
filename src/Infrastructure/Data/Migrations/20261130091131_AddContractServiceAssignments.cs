using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddContractServiceAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractServiceAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Choice = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractServiceAssignments", x => x.Id);
                    table.CheckConstraint("CK_ContractServiceAssignments_Choice", "\"Choice\" IN ('series', 'not_applicable', 'default')");
                    table.CheckConstraint("CK_ContractServiceAssignments_Series", "(\"Choice\" = 'series') = (\"SeriesId\" IS NOT NULL)");
                    table.CheckConstraint("CK_ContractServiceAssignments_StartMonth", "EXTRACT(DAY FROM \"StartMonth\") = 1");
                    table.ForeignKey(
                        name: "FK_ContractServiceAssignments_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractServiceAssignments_PolicySeries_SeriesId",
                        column: x => x.SeriesId,
                        principalTable: "PolicySeries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractServiceAssignments_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractServiceAssignments_ContractId_ServiceId_StartMonth",
                table: "ContractServiceAssignments",
                columns: new[] { "ContractId", "ServiceId", "StartMonth" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractServiceAssignments_SeriesId",
                table: "ContractServiceAssignments",
                column: "SeriesId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractServiceAssignments_ServiceId",
                table: "ContractServiceAssignments",
                column: "ServiceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractServiceAssignments");
        }
    }
}
