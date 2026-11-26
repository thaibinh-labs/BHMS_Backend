using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class StoreMembershipRoleByName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "UserPropertyScopes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // Memberships keep the shared Manager or Cashier role by name; memberships on custom
            // roles have no fixed equivalent and are removed.
            migrationBuilder.Sql(
                """
                UPDATE "UserPropertyScopes" AS scope
                SET "Role" = role."Name"
                FROM "AspNetRoles" AS role
                WHERE role."Id" = scope."RoleId"
                    AND role."IsDefault"
                    AND role."PropertyId" IS NULL
                    AND role."Name" IN ('Manager', 'CashierAccountant');
                DELETE FROM "UserPropertyScopes" WHERE "Role" IS NULL;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Role",
                table: "UserPropertyScopes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserPropertyScopes_Role",
                table: "UserPropertyScopes",
                sql: "\"Role\" IN ('Manager', 'CashierAccountant')");

            migrationBuilder.DropForeignKey(
                name: "FK_UserPropertyScopes_AspNetRoles_RoleId",
                table: "UserPropertyScopes");

            migrationBuilder.DropIndex(
                name: "IX_UserPropertyScopes_RoleId",
                table: "UserPropertyScopes");

            migrationBuilder.DropColumn(
                name: "RoleId",
                table: "UserPropertyScopes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RoleId",
                table: "UserPropertyScopes",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "UserPropertyScopes" AS scope
                SET "RoleId" = role."Id"
                FROM "AspNetRoles" AS role
                WHERE role."Name" = scope."Role"
                    AND role."IsDefault"
                    AND role."PropertyId" IS NULL;
                DELETE FROM "UserPropertyScopes" WHERE "RoleId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "RoleId",
                table: "UserPropertyScopes",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserPropertyScopes_Role",
                table: "UserPropertyScopes");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "UserPropertyScopes");

            migrationBuilder.CreateIndex(
                name: "IX_UserPropertyScopes_RoleId",
                table: "UserPropertyScopes",
                column: "RoleId");

            migrationBuilder.AddForeignKey(
                name: "FK_UserPropertyScopes_AspNetRoles_RoleId",
                table: "UserPropertyScopes",
                column: "RoleId",
                principalTable: "AspNetRoles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
