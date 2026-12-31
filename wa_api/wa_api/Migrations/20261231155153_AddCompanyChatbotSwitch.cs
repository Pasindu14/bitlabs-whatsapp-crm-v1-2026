using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace wa_api.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyChatbotSwitch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ChatbotEnabled",
                table: "Companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // The switch is new, so companies whose bot is already set up and answering keep it. Everyone
            // else starts off until SuperAdmin switches them on.
            migrationBuilder.Sql("""
                UPDATE "Companies" c SET "ChatbotEnabled" = TRUE
                WHERE EXISTS (SELECT 1 FROM "BotProfiles" p
                              WHERE p."CompanyId" = c."Id" AND p."IsActive" AND p."IsEnabled")
                   OR EXISTS (SELECT 1 FROM "AutoReplyRules" r
                              WHERE r."CompanyId" = c."Id" AND r."IsActive" AND r."IsEnabled");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChatbotEnabled",
                table: "Companies");
        }
    }
}
