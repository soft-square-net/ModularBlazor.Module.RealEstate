using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ImportedListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "realestate_listings",
                type: "NVARCHAR2(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Local");

            migrationBuilder.CreateTable(
                name: "realestate_import_states",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    SourceName = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Watermark = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    LastRunAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    LastCreated = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastUpdated = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastSkipped = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastError = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_import_states", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "realestate_imported_listings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    SourceName = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    SourceKey = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    ListingId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    SourceModifiedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    ContentHash = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_imported_listings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_realestate_import_states_TenantId",
                table: "realestate_import_states",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_import_states_TenantId_SourceName",
                table: "realestate_import_states",
                columns: new[] { "TenantId", "SourceName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_imported_listings_ListingId",
                table: "realestate_imported_listings",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_imported_listings_TenantId",
                table: "realestate_imported_listings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_imported_listings_TenantId_SourceName_SourceKey",
                table: "realestate_imported_listings",
                columns: new[] { "TenantId", "SourceName", "SourceKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realestate_import_states");

            migrationBuilder.DropTable(
                name: "realestate_imported_listings");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "realestate_listings");
        }
    }
}
