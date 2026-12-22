using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class Locations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LocationId",
                table: "realestate_listings",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "realestate_locations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    ParentId = table.Column<int>(type: "int", nullable: true),
                    Code = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false),
                    NameAr = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    NameEn = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_locations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_realestate_locations_realestate_locations_ParentId",
                        column: x => x.ParentId,
                        principalTable: "realestate_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_listings_LocationId",
                table: "realestate_listings",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_locations_ParentId",
                table: "realestate_locations",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_locations_TenantId",
                table: "realestate_locations",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_locations_TenantId_Code",
                table: "realestate_locations",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_realestate_listings_realestate_locations_LocationId",
                table: "realestate_listings",
                column: "LocationId",
                principalTable: "realestate_locations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_realestate_listings_realestate_locations_LocationId",
                table: "realestate_listings");

            migrationBuilder.DropTable(
                name: "realestate_locations");

            migrationBuilder.DropIndex(
                name: "IX_realestate_listings_LocationId",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "realestate_listings");
        }
    }
}
