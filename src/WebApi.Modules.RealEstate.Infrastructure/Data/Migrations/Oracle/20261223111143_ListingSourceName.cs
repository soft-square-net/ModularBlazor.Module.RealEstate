using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ListingSourceName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                table: "realestate_listings",
                type: "NVARCHAR2(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_listings_TenantId_SourceName",
                table: "realestate_listings",
                columns: new[] { "TenantId", "SourceName" });

            // Listings imported before this column existed: take the source name from the import mapping.
            migrationBuilder.Sql(@"UPDATE ""realestate_listings"" l SET l.""SourceName"" = (SELECT MIN(i.""SourceName"") FROM ""realestate_imported_listings"" i WHERE i.""ListingId"" = l.""Id"") WHERE l.""Origin"" = 'Imported' AND l.""SourceName"" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_realestate_listings_TenantId_SourceName",
                table: "realestate_listings");

            migrationBuilder.DropColumn(
                name: "SourceName",
                table: "realestate_listings");
        }
    }
}
