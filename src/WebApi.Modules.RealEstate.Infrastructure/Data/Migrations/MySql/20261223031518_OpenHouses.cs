using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ListingId = table.Column<int>(type: "int", nullable: false),
                    OpenHouseKey = table.Column<Guid>(type: "char(36)", nullable: false),
                    StartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Remarks = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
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
                })
                .Annotation("MySQL:Charset", "utf8mb4");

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
