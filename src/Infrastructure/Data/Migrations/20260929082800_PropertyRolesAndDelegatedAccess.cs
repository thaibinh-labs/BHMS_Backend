using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PropertyRolesAndDelegatedAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RoleId",
                table: "UserPropertyScopes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AccessVersion",
                table: "AspNetUsers",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.AddColumn<Guid>(
                name: "AccessVersion",
                table: "AspNetRoles",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.AddColumn<string>(
                name: "DisplayName",
                table: "AspNetRoles",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PropertyId",
                table: "AspNetRoles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UserPropertyGrants",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CapabilityKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastModifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedByUserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPropertyGrants", x => new { x.UserId, x.PropertyId, x.CapabilityKey });
                    table.ForeignKey(
                        name: "FK_UserPropertyGrants_PermissionDefinitions_CapabilityKey",
                        column: x => x.CapabilityKey,
                        principalTable: "PermissionDefinitions",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserPropertyGrants_UserPropertyScopes_UserId_PropertyId",
                        columns: x => new { x.UserId, x.PropertyId },
                        principalTable: "UserPropertyScopes",
                        principalColumns: new[] { "UserId", "PropertyId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserPropertyScopes_RoleId",
                table: "UserPropertyScopes",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoles_PropertyId",
                table: "AspNetRoles",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_UserPropertyGrants_CapabilityKey",
                table: "UserPropertyGrants",
                column: "CapabilityKey");

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetRoles_Properties_PropertyId",
                table: "AspNetRoles",
                column: "PropertyId",
                principalTable: "Properties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserPropertyScopes_AspNetRoles_RoleId",
                table: "UserPropertyScopes",
                column: "RoleId",
                principalTable: "AspNetRoles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetRoles_Properties_PropertyId",
                table: "AspNetRoles");

            migrationBuilder.DropForeignKey(
                name: "FK_UserPropertyScopes_AspNetRoles_RoleId",
                table: "UserPropertyScopes");

            migrationBuilder.DropTable(
                name: "UserPropertyGrants");

            migrationBuilder.DropIndex(
                name: "IX_UserPropertyScopes_RoleId",
                table: "UserPropertyScopes");

            migrationBuilder.DropIndex(
                name: "IX_AspNetRoles_PropertyId",
                table: "AspNetRoles");

            migrationBuilder.DropColumn(
                name: "RoleId",
                table: "UserPropertyScopes");

            migrationBuilder.DropColumn(
                name: "AccessVersion",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "AccessVersion",
                table: "AspNetRoles");

            migrationBuilder.DropColumn(
                name: "DisplayName",
                table: "AspNetRoles");

            migrationBuilder.DropColumn(
                name: "PropertyId",
                table: "AspNetRoles");
        }
    }
}
