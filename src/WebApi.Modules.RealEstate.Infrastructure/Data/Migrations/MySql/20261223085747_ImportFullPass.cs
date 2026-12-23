using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ImportFullPass : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TakenDownAt",
                table: "realestate_imported_listings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BackoffUntil",
                table: "realestate_import_states",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Failures",
                table: "realestate_import_states",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "LastExpired",
                table: "realestate_import_states",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastFullPassAt",
                table: "realestate_import_states",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntil",
                table: "realestate_import_states",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TakenDownAt",
                table: "realestate_imported_listings");

            migrationBuilder.DropColumn(
                name: "BackoffUntil",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "Failures",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "LastExpired",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "LastFullPassAt",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "LockedUntil",
                table: "realestate_import_states");
        }
    }
}
