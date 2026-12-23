using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class ListingReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReviewNote",
                schema: "realestate",
                table: "listings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewRunId",
                schema: "realestate",
                table: "listings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                schema: "realestate",
                table: "listings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedBy",
                schema: "realestate",
                table: "listings",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "review_commands",
                schema: "realestate",
                columns: table => new
                {
                    CommandId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Response = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_commands", x => x.CommandId);
                });

            migrationBuilder.CreateTable(
                name: "review_occurrences",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                    ListingId = table.Column<int>(type: "integer", nullable: false),
                    Event = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    RunId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_occurrences", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_commands_TenantId",
                schema: "realestate",
                table: "review_commands",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_review_occurrences_ListingId",
                schema: "realestate",
                table: "review_occurrences",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_review_occurrences_TenantId",
                schema: "realestate",
                table: "review_occurrences",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_commands",
                schema: "realestate");

            migrationBuilder.DropTable(
                name: "review_occurrences",
                schema: "realestate");

            migrationBuilder.DropColumn(
                name: "ReviewNote",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "ReviewRunId",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                schema: "realestate",
                table: "listings");
        }
    }
}
