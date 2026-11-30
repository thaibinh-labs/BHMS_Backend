using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BHMS_Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddServicePolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Services",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Services", x => x.Id);
                    table.CheckConstraint("CK_Services_Category", "\"Category\" IN ('electricity', 'water', 'other')");
                    table.ForeignKey(
                        name: "FK_Services_Properties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "Properties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PolicySeries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Timing = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PolicySeries", x => x.Id);
                    table.CheckConstraint("CK_PolicySeries_Timing", "\"Timing\" IN ('prepaid', 'arrears')");
                    table.ForeignKey(
                        name: "FK_PolicySeries_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PolicyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    UnitPrice = table.Column<long>(type: "bigint", nullable: true),
                    FixedAmount = table.Column<long>(type: "bigint", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PolicyVersions", x => x.Id);
                    table.CheckConstraint("CK_PolicyVersions_Method", "\"Method\" IN ('metered_room', 'fixed_per_room', 'fixed_per_person', 'quantity', 'included', 'not_applicable')");
                    table.CheckConstraint("CK_PolicyVersions_Price", "(\"Method\" IN ('metered_room', 'quantity')) = (\"UnitPrice\" IS NOT NULL) AND (\"Method\" IN ('fixed_per_room', 'fixed_per_person')) = (\"FixedAmount\" IS NOT NULL) AND coalesce(\"UnitPrice\", 0) >= 0 AND coalesce(\"FixedAmount\", 0) >= 0");
                    table.CheckConstraint("CK_PolicyVersions_StartMonth", "EXTRACT(DAY FROM \"StartMonth\") = 1");
                    table.CheckConstraint("CK_PolicyVersions_Status", "\"Status\" IN ('draft', 'active', 'cancelled')");
                    table.ForeignKey(
                        name: "FK_PolicyVersions_PolicySeries_SeriesId",
                        column: x => x.SeriesId,
                        principalTable: "PolicySeries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PolicySeries_PropertyId",
                table: "PolicySeries",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "UX_PolicySeries_ServiceId_Default",
                table: "PolicySeries",
                column: "ServiceId",
                unique: true,
                filter: "\"IsDefault\"");

            migrationBuilder.CreateIndex(
                name: "IX_PolicyVersions_PropertyId",
                table: "PolicyVersions",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "UX_PolicyVersions_SeriesId_StartMonth_Active",
                table: "PolicyVersions",
                columns: new[] { "SeriesId", "StartMonth" },
                unique: true,
                filter: "\"Status\" = 'active'");

            migrationBuilder.CreateIndex(
                name: "UX_Services_PropertyId_Category_Utility",
                table: "Services",
                columns: new[] { "PropertyId", "Category" },
                unique: true,
                filter: "\"Category\" <> 'other'");

            migrationBuilder.CreateIndex(
                name: "UX_Services_PropertyId_NormalizedCode",
                table: "Services",
                columns: new[] { "PropertyId", "NormalizedCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PolicyVersions");

            migrationBuilder.DropTable(
                name: "PolicySeries");

            migrationBuilder.DropTable(
                name: "Services");
        }
    }
}
