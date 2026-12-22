using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class ListingLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FeaturedUntil",
                schema: "realestate",
                table: "listings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HoldUntil",
                schema: "realestate",
                table: "listings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsFeatured",
                schema: "realestate",
                table: "listings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSponsored",
                schema: "realestate",
                table: "listings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_listings_IsFeatured_Status",
                schema: "realestate",
                table: "listings",
                columns: new[] { "IsFeatured", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_listings_IsFeatured_Status",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "FeaturedUntil",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "HoldUntil",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "IsFeatured",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "IsSponsored",
                schema: "realestate",
                table: "listings");
        }
    }
}
