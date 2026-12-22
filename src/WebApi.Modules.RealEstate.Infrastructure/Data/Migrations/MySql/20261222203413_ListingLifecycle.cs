using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ListingLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FeaturedUntil",
                table: "realestate_listings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HoldUntil",
                table: "realestate_listings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsFeatured",
                table: "realestate_listings",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSponsored",
                table: "realestate_listings",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_listings_IsFeatured_Status",
                table: "realestate_listings",
                columns: new[] { "IsFeatured", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_realestate_listings_IsFeatured_Status",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "FeaturedUntil",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "HoldUntil",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "IsFeatured",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "IsSponsored",
                table: "realestate_listings");
        }
    }
}
