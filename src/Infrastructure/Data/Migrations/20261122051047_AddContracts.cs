using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractCodeCounters",
                columns: table => new
                {
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastSequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractCodeCounters", x => x.PropertyId);
                    table.CheckConstraint("CK_ContractCodeCounters_LastSequence", "\"LastSequence\" >= 1");
                    table.ForeignKey(
                        name: "FK_ContractCodeCounters_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Contracts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CodeSequence = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PlannedEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RentAmount = table.Column<long>(type: "bigint", nullable: false),
                    BillingDay = table.Column<int>(type: "integer", nullable: true),
                    ChargeStartBasis = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    AgreedDepositAmount = table.Column<long>(type: "bigint", nullable: true),
                    TextTerms = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contracts", x => x.Id);
                    table.CheckConstraint("CK_Contracts_AgreedDepositAmount", "\"AgreedDepositAmount\" IS NULL OR \"AgreedDepositAmount\" >= 0");
                    table.CheckConstraint("CK_Contracts_BillingDay", "\"BillingDay\" IS NULL OR \"BillingDay\" BETWEEN 1 AND 31");
                    table.CheckConstraint("CK_Contracts_ChargeStartBasis", "\"ChargeStartBasis\" IS NULL OR \"ChargeStartBasis\" IN ('contract_start', 'actual_move_in')");
                    table.CheckConstraint("CK_Contracts_CodeSequence", "\"CodeSequence\" >= 1");
                    table.CheckConstraint("CK_Contracts_PlannedEndDate", "\"PlannedEndDate\" IS NULL OR \"PlannedEndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_Contracts_RentAmount", "\"RentAmount\" >= 0");
                    table.CheckConstraint("CK_Contracts_Status", "\"Status\" IN ('draft', 'pending_signature', 'active', 'ended', 'cancelled')");
                    table.CheckConstraint("CK_Contracts_TermsComplete", "\"Status\" IN ('draft', 'cancelled') OR (\"BillingDay\" IS NOT NULL AND \"ChargeStartBasis\" IS NOT NULL AND \"AgreedDepositAmount\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Contracts_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Contracts_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractMembers", x => x.Id);
                    table.CheckConstraint("CK_ContractMembers_Role", "\"Role\" IN ('primary_contract_holder', 'co_tenant')");
                    table.ForeignKey(
                        name: "FK_ContractMembers_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractMembers_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractMembers_TenantId",
                table: "ContractMembers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_ContractMembers_ContractId_Primary",
                table: "ContractMembers",
                column: "ContractId",
                unique: true,
                filter: "\"Role\" = 'primary_contract_holder'");

            migrationBuilder.CreateIndex(
                name: "UX_ContractMembers_ContractId_TenantId",
                table: "ContractMembers",
                columns: new[] { "ContractId", "TenantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_PropertyId_Status_StartDate",
                table: "Contracts",
                columns: new[] { "PropertyId", "Status", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_RoomId",
                table: "Contracts",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "UX_Contracts_Code",
                table: "Contracts",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Contracts_PropertyId_CodeSequence",
                table: "Contracts",
                columns: new[] { "PropertyId", "CodeSequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractCodeCounters");

            migrationBuilder.DropTable(
                name: "ContractMembers");

            migrationBuilder.DropTable(
                name: "Contracts");
        }
    }
}
