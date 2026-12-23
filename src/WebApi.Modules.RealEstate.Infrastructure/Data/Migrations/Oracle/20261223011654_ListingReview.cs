using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ListingReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReviewNote",
                table: "realestate_listings",
                type: "NVARCHAR2(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewRunId",
                table: "realestate_listings",
                type: "NVARCHAR2(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "realestate_listings",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedBy",
                table: "realestate_listings",
                type: "NVARCHAR2(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "realestate_review_commands",
                columns: table => new
                {
                    CommandId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    RequestHash = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Response = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: false),
                    AppliedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_review_commands", x => x.CommandId);
                });

            migrationBuilder.CreateTable(
                name: "realestate_review_occurrences",
                columns: table => new
                {
                    Id = table.Column<string>(type: "NVARCHAR2(36)", maxLength: 36, nullable: false),
                    ListingId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Event = table.Column<string>(type: "NVARCHAR2(24)", maxLength: 24, nullable: false),
                    RunId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_review_occurrences", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_realestate_review_commands_TenantId",
                table: "realestate_review_commands",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_review_occurrences_ListingId",
                table: "realestate_review_occurrences",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_review_occurrences_TenantId",
                table: "realestate_review_occurrences",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realestate_review_commands");

            migrationBuilder.DropTable(
                name: "realestate_review_occurrences");

            migrationBuilder.DropColumn(
                name: "ReviewNote",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "ReviewRunId",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                table: "realestate_listings");
        }
    }
}
