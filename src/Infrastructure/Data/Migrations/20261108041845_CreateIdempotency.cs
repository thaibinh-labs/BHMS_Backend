using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreateIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IdempotencyRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    KeyDigest = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    IntentDigest = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    DigestKeyId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IntentVersion = table.Column<int>(type: "integer", nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResponseStatus = table.Column<int>(type: "integer", nullable: true),
                    ResponseLocation = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ResponseBody = table.Column<string>(type: "text", nullable: true),
                    ReceiptExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdempotencyRecords", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IdempotencyRecords_ActorId_KeyDigest",
                table: "IdempotencyRecords",
                columns: new[] { "ActorId", "KeyDigest" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IdempotencyRecords_ReceiptExpiresAt",
                table: "IdempotencyRecords",
                column: "ReceiptExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdempotencyRecords");
        }
    }
}
