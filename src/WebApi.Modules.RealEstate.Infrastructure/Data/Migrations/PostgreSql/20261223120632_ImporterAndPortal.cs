using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class ImporterAndPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Origin",
                schema: "realestate",
                table: "listings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Local");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PortalHiddenAt",
                schema: "realestate",
                table: "listings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PortalHiddenNote",
                schema: "realestate",
                table: "listings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                schema: "realestate",
                table: "listings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ErasedAt",
                schema: "realestate",
                table: "leads",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ForwardAttempts",
                schema: "realestate",
                table: "leads",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ForwardError",
                schema: "realestate",
                table: "leads",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForwardStatus",
                schema: "realestate",
                table: "leads",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ForwardedAt",
                schema: "realestate",
                table: "leads",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextForwardAt",
                schema: "realestate",
                table: "leads",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                schema: "realestate",
                table: "leads",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "import_states",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Watermark = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastCreated = table.Column<int>(type: "integer", nullable: false),
                    LastUpdated = table.Column<int>(type: "integer", nullable: false),
                    LastSkipped = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LastExpired = table.Column<int>(type: "integer", nullable: false),
                    LastSkipReasons = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    LastFullPassAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Failures = table.Column<int>(type: "integer", nullable: false),
                    BackoffUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockedUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_states", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "imported_listings",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ListingId = table.Column<int>(type: "integer", nullable: false),
                    SourceModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TakenDownAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imported_listings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "portal_agencies",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Slug = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    NameAr = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Website = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    BaseUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    RemoteTenant = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TokenUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ClientId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ProtectedSecret = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Scope = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ListAgentUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DefaultCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    IntervalMinutes = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    TakeDownPending = table.Column<bool>(type: "boolean", nullable: false),
                    AgreementVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AgreementBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AgreementAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_agencies", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_listings_TenantId_SourceName",
                schema: "realestate",
                table: "listings",
                columns: new[] { "TenantId", "SourceName" });

            migrationBuilder.CreateIndex(
                name: "IX_leads_TenantId_ForwardStatus_NextForwardAt",
                schema: "realestate",
                table: "leads",
                columns: new[] { "TenantId", "ForwardStatus", "NextForwardAt" });

            migrationBuilder.CreateIndex(
                name: "IX_import_states_TenantId",
                schema: "realestate",
                table: "import_states",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_import_states_TenantId_SourceName",
                schema: "realestate",
                table: "import_states",
                columns: new[] { "TenantId", "SourceName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_imported_listings_ListingId",
                schema: "realestate",
                table: "imported_listings",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_imported_listings_TenantId",
                schema: "realestate",
                table: "imported_listings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_imported_listings_TenantId_SourceName_SourceKey",
                schema: "realestate",
                table: "imported_listings",
                columns: new[] { "TenantId", "SourceName", "SourceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_agencies_TenantId",
                schema: "realestate",
                table: "portal_agencies",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_agencies_TenantId_Slug",
                schema: "realestate",
                table: "portal_agencies",
                columns: new[] { "TenantId", "Slug" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_states",
                schema: "realestate");

            migrationBuilder.DropTable(
                name: "imported_listings",
                schema: "realestate");

            migrationBuilder.DropTable(
                name: "portal_agencies",
                schema: "realestate");

            migrationBuilder.DropIndex(
                name: "IX_listings_TenantId_SourceName",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropIndex(
                name: "IX_leads_TenantId_ForwardStatus_NextForwardAt",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "Origin",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "PortalHiddenAt",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "PortalHiddenNote",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "SourceName",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "ErasedAt",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ForwardAttempts",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ForwardError",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ForwardStatus",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ForwardedAt",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "NextForwardAt",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "SourceName",
                schema: "realestate",
                table: "leads");
        }
    }
}
