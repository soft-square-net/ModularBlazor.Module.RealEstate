using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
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
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Local");

            migrationBuilder.CreateTable(
                name: "realestate_import_states",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SourceName = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Watermark = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LastRunAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LastCreated = table.Column<int>(type: "int", nullable: false),
                    LastUpdated = table.Column<int>(type: "int", nullable: false),
                    LastSkipped = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_import_states", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "realestate_imported_listings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SourceName = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SourceKey = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    ListingId = table.Column<int>(type: "int", nullable: false),
                    SourceModifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ContentHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_imported_listings", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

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
