using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GuidEntityKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            DropIdentityForeignKeys(migrationBuilder);

            migrationBuilder.Sql(
                """
                DO $migration$
                DECLARE
                    uuid_pattern CONSTANT text :=
                        '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$';
                BEGIN
                    IF EXISTS (SELECT 1 FROM "AspNetRoles" WHERE "Id" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AspNetUsers" WHERE "Id" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AspNetRoleClaims" WHERE "RoleId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AspNetUserClaims" WHERE "UserId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AspNetUserLogins" WHERE "UserId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AspNetUserRoles" WHERE "UserId" !~* uuid_pattern OR "RoleId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AspNetUserTokens" WHERE "UserId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "RolePermissions" WHERE "RoleId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AuditEvents" WHERE "ActorId" IS NOT NULL AND "ActorId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AuditEvents" WHERE "ResourceId" IS NOT NULL AND "ResourceId" !~* uuid_pattern)
                        OR EXISTS (SELECT 1 FROM "AuditEvents" WHERE "PropertyId" IS NOT NULL AND "PropertyId" !~* uuid_pattern)
                    THEN
                        RAISE EXCEPTION 'GUID key migration stopped because at least one ID is not a valid UUID.';
                    END IF;
                END
                $migration$;

                ALTER TABLE "AspNetRoles"
                    ALTER COLUMN "Id" TYPE uuid USING "Id"::uuid;
                ALTER TABLE "AspNetUsers"
                    ALTER COLUMN "Id" TYPE uuid USING "Id"::uuid;
                ALTER TABLE "AspNetRoleClaims"
                    ALTER COLUMN "RoleId" TYPE uuid USING "RoleId"::uuid;
                ALTER TABLE "AspNetUserClaims"
                    ALTER COLUMN "UserId" TYPE uuid USING "UserId"::uuid;
                ALTER TABLE "AspNetUserLogins"
                    ALTER COLUMN "UserId" TYPE uuid USING "UserId"::uuid;
                ALTER TABLE "AspNetUserRoles"
                    ALTER COLUMN "UserId" TYPE uuid USING "UserId"::uuid,
                    ALTER COLUMN "RoleId" TYPE uuid USING "RoleId"::uuid;
                ALTER TABLE "AspNetUserTokens"
                    ALTER COLUMN "UserId" TYPE uuid USING "UserId"::uuid;
                ALTER TABLE "RolePermissions"
                    ALTER COLUMN "RoleId" TYPE uuid USING "RoleId"::uuid;
                ALTER TABLE "AuditEvents"
                    ALTER COLUMN "ActorId" TYPE uuid USING "ActorId"::uuid,
                    ALTER COLUMN "ResourceId" TYPE uuid USING "ResourceId"::uuid,
                    ALTER COLUMN "PropertyId" TYPE uuid USING "PropertyId"::uuid;
                """);

            AddIdentityForeignKeys(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            DropIdentityForeignKeys(migrationBuilder);

            migrationBuilder.Sql(
                """
                ALTER TABLE "AspNetRoles"
                    ALTER COLUMN "Id" TYPE text USING "Id"::text;
                ALTER TABLE "AspNetUsers"
                    ALTER COLUMN "Id" TYPE text USING "Id"::text;
                ALTER TABLE "AspNetRoleClaims"
                    ALTER COLUMN "RoleId" TYPE text USING "RoleId"::text;
                ALTER TABLE "AspNetUserClaims"
                    ALTER COLUMN "UserId" TYPE text USING "UserId"::text;
                ALTER TABLE "AspNetUserLogins"
                    ALTER COLUMN "UserId" TYPE text USING "UserId"::text;
                ALTER TABLE "AspNetUserRoles"
                    ALTER COLUMN "UserId" TYPE text USING "UserId"::text,
                    ALTER COLUMN "RoleId" TYPE text USING "RoleId"::text;
                ALTER TABLE "AspNetUserTokens"
                    ALTER COLUMN "UserId" TYPE text USING "UserId"::text;
                ALTER TABLE "RolePermissions"
                    ALTER COLUMN "RoleId" TYPE text USING "RoleId"::text;
                ALTER TABLE "AuditEvents"
                    ALTER COLUMN "ActorId" TYPE character varying(450) USING "ActorId"::text,
                    ALTER COLUMN "ResourceId" TYPE character varying(450) USING "ResourceId"::text,
                    ALTER COLUMN "PropertyId" TYPE character varying(450) USING "PropertyId"::text;
                """);

            AddIdentityForeignKeys(migrationBuilder);
        }

        private static void DropIdentityForeignKeys(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey("FK_AspNetRoleClaims_AspNetRoles_RoleId", "AspNetRoleClaims");
            migrationBuilder.DropForeignKey("FK_AspNetUserClaims_AspNetUsers_UserId", "AspNetUserClaims");
            migrationBuilder.DropForeignKey("FK_AspNetUserLogins_AspNetUsers_UserId", "AspNetUserLogins");
            migrationBuilder.DropForeignKey("FK_AspNetUserRoles_AspNetRoles_RoleId", "AspNetUserRoles");
            migrationBuilder.DropForeignKey("FK_AspNetUserRoles_AspNetUsers_UserId", "AspNetUserRoles");
            migrationBuilder.DropForeignKey("FK_AspNetUserTokens_AspNetUsers_UserId", "AspNetUserTokens");
            migrationBuilder.DropForeignKey("FK_RolePermissions_AspNetRoles_RoleId", "RolePermissions");
        }

        private static void AddIdentityForeignKeys(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                "AspNetRoleClaims",
                "RoleId",
                "AspNetRoles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                "FK_AspNetUserClaims_AspNetUsers_UserId",
                "AspNetUserClaims",
                "UserId",
                "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                "FK_AspNetUserLogins_AspNetUsers_UserId",
                "AspNetUserLogins",
                "UserId",
                "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                "FK_AspNetUserRoles_AspNetRoles_RoleId",
                "AspNetUserRoles",
                "RoleId",
                "AspNetRoles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                "FK_AspNetUserRoles_AspNetUsers_UserId",
                "AspNetUserRoles",
                "UserId",
                "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                "FK_AspNetUserTokens_AspNetUsers_UserId",
                "AspNetUserTokens",
                "UserId",
                "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                "FK_RolePermissions_AspNetRoles_RoleId",
                "RolePermissions",
                "RoleId",
                "AspNetRoles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
