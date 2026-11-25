using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameContractCodeCountersToPropertySequences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PropertySequences",
                columns: table => new
                {
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Resource = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastSequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PropertySequences", x => new { x.PropertyId, x.Resource });
                    table.CheckConstraint("CK_PropertySequences_LastSequence", "\"LastSequence\" >= 1");
                    table.ForeignKey(
                        name: "FK_PropertySequences_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // The old counters only counted Contracts, so every row moves over as the Contract sequence.
            migrationBuilder.Sql(
                """
                INSERT INTO "PropertySequences" ("PropertyId", "Resource", "LastSequence")
                SELECT "PropertyId", 'Contract', "LastSequence" FROM "ContractCodeCounters"
                """);

            migrationBuilder.DropTable(
                name: "ContractCodeCounters");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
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

            // Only the Contract counters have a place in the old table.
            migrationBuilder.Sql(
                """
                INSERT INTO "ContractCodeCounters" ("PropertyId", "LastSequence")
                SELECT "PropertyId", "LastSequence" FROM "PropertySequences" WHERE "Resource" = 'Contract'
                """);

            migrationBuilder.DropTable(
                name: "PropertySequences");
        }
    }
}
