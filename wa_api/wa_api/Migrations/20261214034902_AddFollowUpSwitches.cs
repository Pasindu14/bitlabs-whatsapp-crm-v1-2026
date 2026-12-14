using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace wa_api.Migrations
{
    /// <inheritdoc />
    public partial class AddFollowUpSwitches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FollowUpsEnabled",
                table: "BotProfiles",
                type: "boolean",
                nullable: false,
                // TRUE, not EF's false: every existing company keeps its follow-ups running. (No model-level
                // default: a CLR-true default would make EF silently drop an explicit "off" on insert.)
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FollowUpsEnabled",
                table: "BotProfiles");
        }
    }
}
