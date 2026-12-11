using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SearchTrigramIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                table: "Invoices",
                type: "text",
                nullable: true,
                computedColumnSql: "upper(\"Code\")",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedContractCode",
                table: "Invoices",
                type: "text",
                nullable: false,
                computedColumnSql: "upper(\"ContractCode\")",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedRoomCode",
                table: "Invoices",
                type: "text",
                nullable: false,
                computedColumnSql: "upper(\"RoomCode\")",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                table: "Contracts",
                type: "text",
                nullable: false,
                computedColumnSql: "upper(\"Code\")",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_NormalizedFullName_Trigram",
                table: "Tenants",
                column: "NormalizedFullName")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_NormalizedPhone_Trigram",
                table: "Tenants",
                column: "NormalizedPhone")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_NormalizedCode_Trigram",
                table: "Rooms",
                column: "NormalizedCode")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_NormalizedCode",
                table: "Invoices",
                column: "NormalizedCode")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_NormalizedContractCode",
                table: "Invoices",
                column: "NormalizedContractCode")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_NormalizedRoomCode",
                table: "Invoices",
                column: "NormalizedRoomCode")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_NormalizedCode",
                table: "Contracts",
                column: "NormalizedCode")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tenants_NormalizedFullName_Trigram",
                table: "Tenants");

            migrationBuilder.DropIndex(
                name: "IX_Tenants_NormalizedPhone_Trigram",
                table: "Tenants");

            migrationBuilder.DropIndex(
                name: "IX_Rooms_NormalizedCode_Trigram",
                table: "Rooms");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_NormalizedCode",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_NormalizedContractCode",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_NormalizedRoomCode",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Contracts_NormalizedCode",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "NormalizedContractCode",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "NormalizedRoomCode",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                table: "Contracts");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
