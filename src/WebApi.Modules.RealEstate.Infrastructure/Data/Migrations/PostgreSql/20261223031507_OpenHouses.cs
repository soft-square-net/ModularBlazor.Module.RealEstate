using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class OpenHouses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "open_houses",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ListingId = table.Column<int>(type: "integer", nullable: false),
                    OpenHouseKey = table.Column<Guid>(type: "uuid", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_open_houses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_open_houses_listings_ListingId",
                        column: x => x.ListingId,
                        principalSchema: "realestate",
                        principalTable: "listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_open_houses_EndsAt",
                schema: "realestate",
                table: "open_houses",
                column: "EndsAt");

            migrationBuilder.CreateIndex(
                name: "IX_open_houses_ListingId_StartsAt",
                schema: "realestate",
                table: "open_houses",
                columns: new[] { "ListingId", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_open_houses_OpenHouseKey",
                schema: "realestate",
                table: "open_houses",
                column: "OpenHouseKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_open_houses_TenantId",
                schema: "realestate",
                table: "open_houses",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "open_houses",
                schema: "realestate");
        }
    }
}
