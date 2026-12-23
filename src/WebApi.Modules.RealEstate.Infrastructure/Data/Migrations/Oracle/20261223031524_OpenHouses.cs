using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class OpenHouses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "realestate_open_houses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    ListingId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    OpenHouseKey = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Remarks = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_open_houses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_realestate_open_houses_realestate_listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "realestate_listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_realestate_open_houses_EndsAt",
                table: "realestate_open_houses",
                column: "EndsAt");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_open_houses_ListingId_StartsAt",
                table: "realestate_open_houses",
                columns: new[] { "ListingId", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_realestate_open_houses_OpenHouseKey",
                table: "realestate_open_houses",
                column: "OpenHouseKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_open_houses_TenantId",
                table: "realestate_open_houses",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realestate_open_houses");
        }
    }
}
