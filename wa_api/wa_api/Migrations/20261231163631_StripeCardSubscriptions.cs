using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace wa_api.Migrations
{
    /// <inheritdoc />
    public partial class StripeCardSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoRenews",
                table: "Subscriptions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentFailedAt",
                table: "Subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripeInvoiceId",
                table: "SubscriptionPurchases",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingInterval",
                table: "Plans",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Month");

            migrationBuilder.AddColumn<int>(
                name: "BillingIntervalCount",
                table: "Plans",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "OnlyForCompanyId",
                table: "Plans",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripeCheckoutSessionId",
                table: "PackagePurchases",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsOnline",
                table: "MessagePackages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "BillingConsents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Messages = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    BillingInterval = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    BillingIntervalCount = table.Column<int>(type: "integer", nullable: true),
                    Wording = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AcceptedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    StripeCheckoutSessionId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingConsents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillingConsents_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPurchases_StripeInvoiceId",
                table: "SubscriptionPurchases",
                column: "StripeInvoiceId",
                unique: true,
                filter: "\"StripeInvoiceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Plans_OnlyForCompanyId",
                table: "Plans",
                column: "OnlyForCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_PackagePurchases_StripeCheckoutSessionId",
                table: "PackagePurchases",
                column: "StripeCheckoutSessionId",
                unique: true,
                filter: "\"StripeCheckoutSessionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BillingConsents_CompanyId_AcceptedAt",
                table: "BillingConsents",
                columns: new[] { "CompanyId", "AcceptedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Plans_Companies_OnlyForCompanyId",
                table: "Plans",
                column: "OnlyForCompanyId",
                principalTable: "Companies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Plans_Companies_OnlyForCompanyId",
                table: "Plans");

            migrationBuilder.DropTable(
                name: "BillingConsents");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionPurchases_StripeInvoiceId",
                table: "SubscriptionPurchases");

            migrationBuilder.DropIndex(
                name: "IX_Plans_OnlyForCompanyId",
                table: "Plans");

            migrationBuilder.DropIndex(
                name: "IX_PackagePurchases_StripeCheckoutSessionId",
                table: "PackagePurchases");

            migrationBuilder.DropColumn(
                name: "AutoRenews",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "PaymentFailedAt",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "StripeInvoiceId",
                table: "SubscriptionPurchases");

            migrationBuilder.DropColumn(
                name: "BillingInterval",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "BillingIntervalCount",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "OnlyForCompanyId",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "StripeCheckoutSessionId",
                table: "PackagePurchases");

            migrationBuilder.DropColumn(
                name: "IsOnline",
                table: "MessagePackages");
        }
    }
}
