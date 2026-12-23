using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class LeadUnitPath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UnitPath",
                schema: "realestate",
                table: "leads",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UnitPath",
                schema: "realestate",
                table: "leads");
        }
    }
}
