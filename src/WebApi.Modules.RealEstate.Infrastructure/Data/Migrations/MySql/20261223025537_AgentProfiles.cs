using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AgentProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "realestate_agent_profiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    MemberKey = table.Column<Guid>(type: "char(36)", nullable: false),
                    DisplayName = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    OfficeUnitId = table.Column<Guid>(type: "char(36)", nullable: true),
                    OfficeName = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: true),
                    ConsentText = table.Column<string>(type: "varchar(400)", maxLength: 400, nullable: false),
                    ConsentAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_agent_profiles", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_agent_profiles_MemberKey",
                table: "realestate_agent_profiles",
                column: "MemberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_agent_profiles_TenantId",
                table: "realestate_agent_profiles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_agent_profiles_UserId",
                table: "realestate_agent_profiles",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realestate_agent_profiles");
        }
    }
}
