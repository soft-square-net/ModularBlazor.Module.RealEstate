using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class AgentProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_profiles",
                schema: "realestate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    MemberKey = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    OfficeUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    OfficeName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ConsentText = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    ConsentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agent_profiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agent_profiles_MemberKey",
                schema: "realestate",
                table: "agent_profiles",
                column: "MemberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_agent_profiles_TenantId",
                schema: "realestate",
                table: "agent_profiles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_agent_profiles_UserId",
                schema: "realestate",
                table: "agent_profiles",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_profiles",
                schema: "realestate");
        }
    }
}
