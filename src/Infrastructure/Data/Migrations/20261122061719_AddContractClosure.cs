using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddContractClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ActualEndDate",
                table: "Contracts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "Contracts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAt",
                table: "Contracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBy",
                table: "Contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "Contracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClosedBy",
                table: "Contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosureReason",
                table: "Contracts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Contracts_Cancelled",
                table: "Contracts",
                sql: "(\"Status\" = 'cancelled' AND \"CancelReason\" IS NOT NULL AND length(btrim(\"CancelReason\")) > 0 AND \"CancelledAt\" IS NOT NULL AND \"CancelledBy\" IS NOT NULL) OR (\"Status\" <> 'cancelled' AND \"CancelReason\" IS NULL AND \"CancelledAt\" IS NULL AND \"CancelledBy\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Contracts_Closed",
                table: "Contracts",
                sql: "(\"Status\" = 'ended' AND \"ActualEndDate\" IS NOT NULL AND \"ActualEndDate\" >= \"StartDate\" AND \"ClosureReason\" IS NOT NULL AND length(btrim(\"ClosureReason\")) > 0 AND \"ClosedAt\" IS NOT NULL AND \"ClosedBy\" IS NOT NULL) OR (\"Status\" <> 'ended' AND \"ActualEndDate\" IS NULL AND \"ClosureReason\" IS NULL AND \"ClosedAt\" IS NULL AND \"ClosedBy\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Contracts_Cancelled",
                table: "Contracts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Contracts_Closed",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "ActualEndDate",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "ClosedBy",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "ClosureReason",
                table: "Contracts");
        }
    }
}
