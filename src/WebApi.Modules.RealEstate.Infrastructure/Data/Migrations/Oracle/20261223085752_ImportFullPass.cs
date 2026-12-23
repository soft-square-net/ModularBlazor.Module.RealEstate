using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ImportFullPass : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TakenDownAt",
                table: "realestate_imported_listings",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BackoffUntil",
                table: "realestate_import_states",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Failures",
                table: "realestate_import_states",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "LastExpired",
                table: "realestate_import_states",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastFullPassAt",
                table: "realestate_import_states",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LockedUntil",
                table: "realestate_import_states",
                type: "TIMESTAMP(7) WITH TIME ZONE",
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
