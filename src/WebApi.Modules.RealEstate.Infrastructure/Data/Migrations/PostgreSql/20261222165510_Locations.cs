using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class Locations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LocationId",
                schema: "realestate",
                table: "listings",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "locations",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ParentId = table.Column<int>(type: "integer", nullable: true),
                    Code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NameAr = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_locations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_locations_locations_ParentId",
                        column: x => x.ParentId,
                        principalSchema: "realestate",
                        principalTable: "locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_listings_LocationId",
                schema: "realestate",
                table: "listings",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_locations_ParentId",
                schema: "realestate",
                table: "locations",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_locations_TenantId",
                schema: "realestate",
                table: "locations",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_locations_TenantId_Code",
                schema: "realestate",
                table: "locations",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_listings_locations_LocationId",
                schema: "realestate",
                table: "listings",
                column: "LocationId",
                principalSchema: "realestate",
                principalTable: "locations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_listings_locations_LocationId",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropTable(
                name: "locations",
                schema: "realestate");

            migrationBuilder.DropIndex(
                name: "IX_listings_LocationId",
                schema: "realestate",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "LocationId",
                schema: "realestate",
                table: "listings");
        }
    }
}
