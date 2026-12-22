using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ListingUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "UnitId",
                table: "realestate_listings",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitPath",
                table: "realestate_listings",
                type: "varchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_listings_UnitId",
                table: "realestate_listings",
                column: "UnitId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_realestate_listings_UnitId",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "UnitPath",
                table: "realestate_listings");
        }
    }
}
