using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantAttachments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Side = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    BlobKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAttachments", x => x.Id);
                    table.CheckConstraint("CK_TenantAttachments_Side", "\"Side\" IN ('front', 'back')");
                    table.CheckConstraint("CK_TenantAttachments_Size", "\"Size\" BETWEEN 1 AND 5242880");
                    table.ForeignKey(
                        name: "FK_TenantAttachments_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_TenantAttachments_TenantId_Side",
                table: "TenantAttachments",
                columns: new[] { "TenantId", "Side" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantAttachments");
        }
    }
}
