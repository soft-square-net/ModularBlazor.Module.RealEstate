using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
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
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    MemberKey = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    DisplayName = table.Column<string>(type: "NVARCHAR2(150)", maxLength: 150, nullable: false),
                    OfficeUnitId = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    OfficeName = table.Column<string>(type: "NVARCHAR2(150)", maxLength: 150, nullable: true),
                    ConsentText = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: false),
                    ConsentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_agent_profiles", x => x.Id);
                });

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
