using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace wa_api.Migrations
{
    /// <inheritdoc />
    public partial class AddEmbeddedSignup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BusinessId",
                table: "WabaConnections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactsSyncStatus",
                table: "WabaConnections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotStarted");

            migrationBuilder.AddColumn<string>(
                name: "HistorySyncStatus",
                table: "WabaConnections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotStarted");

            migrationBuilder.AddColumn<bool>(
                name: "IsCoexistence",
                table: "WabaConnections",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationPin",
                table: "WabaConnections",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "WabaConnections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BusinessId",
                table: "WabaConnections");

            migrationBuilder.DropColumn(
                name: "ContactsSyncStatus",
                table: "WabaConnections");

            migrationBuilder.DropColumn(
                name: "HistorySyncStatus",
                table: "WabaConnections");

            migrationBuilder.DropColumn(
                name: "IsCoexistence",
                table: "WabaConnections");

            migrationBuilder.DropColumn(
                name: "RegistrationPin",
                table: "WabaConnections");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "WabaConnections");
        }
    }
}
