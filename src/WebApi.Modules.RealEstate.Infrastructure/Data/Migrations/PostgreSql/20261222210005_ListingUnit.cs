using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class ListingUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "UnitId",
                schema: "realestate",
                table: "listings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitPath",
                schema: "realestate",
                table: "listings",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_listings_UnitId",
                schema: "realestate",
                table: "listings",
                column: "UnitId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_listings_UnitId",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "UnitId",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "UnitPath",
                schema: "realestate",
                table: "listings");
        }
    }
}
