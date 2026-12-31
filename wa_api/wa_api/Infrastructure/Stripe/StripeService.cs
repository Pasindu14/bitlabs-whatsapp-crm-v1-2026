using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using wa_api.Common.Errors;
using wa_api.Features.Billing;
using wa_api.Features.Billing.Entities;
using wa_api.Features.Plans.Entities;
using wa_api.Infrastructure.Persistence;
// global:: keeps "Stripe" from resolving to our own wa_api.Infrastructure.Stripe namespace.
using StripeLib = global::Stripe;
using Checkout = global::Stripe.Checkout;
using Portal = global::Stripe.BillingPortal;

namespace wa_api.Infrastructure.Stripe;

public sealed class StripeService(
    IOptions<StripeOptions> options,
    AppDbContext db,
    ILogger<StripeService> logger) : IStripeService
{
    private static readonly HashSet<string> LiveStatuses =
        new(StringComparer.Ordinal) { "active", "trialing", "past_due", "unpaid", "paused" };

    /// <summary>Where Stripe sends the customer back to.</summary>
    private string BillingPage => $"{options.Value.WebUrl.TrimEnd('/')}/my-subscription";

    private StripeLib.StripeClient Client()
    {
        var key = options.Value.SecretKey;
        // Without WebUrl a customer would pay and then land on a dead page, so refuse before they can.
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(options.Value.WebUrl))
            throw new InfrastructureException("PAYMENTS_NOT_CONFIGURED",
                "Card payments aren't switched on yet. Contact your platform administrator.");
        return new StripeLib.StripeClient(key);
    }

    public Task<string> EnsureCustomerAsync(
        Guid companyId, string companyName, string? email, CancellationToken ct = default) =>
        CallAsync("create customer", async client =>
        {
            var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == companyId, ct)
                ?? throw new NotFoundException("Company", companyId);

            if (!string.IsNullOrWhiteSpace(company.StripeCustomerId))
                return company.StripeCustomerId;

            var customer = await new StripeLib.CustomerService(client).CreateAsync(
                new StripeLib.CustomerCreateOptions
                {
                    Name = companyName,
                    Email = email,
                    Metadata = new() { ["companyId"] = companyId.ToString() },
                }, cancellationToken: ct);

            company.StripeCustomerId = customer.Id;
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Created Stripe customer {CustomerId} for company {CompanyId}", customer.Id, companyId);
            return customer.Id;
        });

    public Task ExpireOpenCheckoutsAsync(string customerId, CancellationToken ct = default) =>
        CallAsync("expire checkouts", async client =>
        {
            var sessions = new Checkout.SessionService(client);
            var open = await sessions.ListAsync(
                new Checkout.SessionListOptions { Customer = customerId, Status = "open", Limit = 100 }, cancellationToken: ct);
            foreach (var session in open.Data)
            {
                try
                {
                    await sessions.ExpireAsync(session.Id, cancellationToken: ct);
                }
                catch (StripeLib.StripeException ex)
                {
                    // Paid or expired since we listed it. A paid one is caught by the live-subscription check.
                    logger.LogInformation(ex, "Checkout {SessionId} could not be expired", session.Id);
                }
            }
            return true;
        });

    public Task<bool> HasLiveSubscriptionAsync(string customerId, CancellationToken ct = default) =>
        CallAsync("list subscriptions", async client =>
        {
            // Stripe leaves out cancelled subscriptions unless asked for them.
            var subs = await new StripeLib.SubscriptionService(client).ListAsync(
                new StripeLib.SubscriptionListOptions { Customer = customerId, Limit = 100 }, cancellationToken: ct);
            return subs.Data.Any(s => LiveStatuses.Contains(s.Status));
        });

    public Task<(string SessionId, string Url)> CreateCheckoutAsync(
        string customerId, BillingConsent consent, CancellationToken ct = default) =>
        CallAsync("create checkout", async client =>
        {
            var isPlan = consent.Kind == BillingConsentKind.Plan;
            var metadata = new Dictionary<string, string>
            {
                [StripeMetadata.CompanyId] = consent.CompanyId.ToString(),
                [StripeMetadata.ConsentId] = consent.Id.ToString(),
                [StripeMetadata.Kind] = consent.Kind.ToString(),
                [StripeMetadata.ItemId] = consent.ItemId.ToString(),
            };

            var create = new Checkout.SessionCreateOptions
            {
                Customer = customerId,
                Mode = isPlan ? "subscription" : "payment",
                SuccessUrl = $"{BillingPage}?checkout={(isPlan ? "plan" : "topup")}",
                CancelUrl = BillingPage,
                Metadata = metadata,
                // Charge the exact currency the customer agreed to; otherwise Stripe offers a converted
                // price that moves with the exchange rate.
                AdaptivePricing = new Checkout.SessionAdaptivePricingOptions { Enabled = false },
                // 30 minutes is Stripe's minimum; the extra minute covers clock drift.
                ExpiresAt = DateTime.UtcNow.AddMinutes(31),
                LineItems =
                [
                    new Checkout.SessionLineItemOptions
                    {
                        Quantity = 1,
                        PriceData = new Checkout.SessionLineItemPriceDataOptions
                        {
                            Currency = consent.Currency.ToLowerInvariant(),
                            UnitAmount = StripeCurrency.ToMinorUnit(consent.Price, consent.Currency),
                            ProductData = new Checkout.SessionLineItemPriceDataProductDataOptions
                            {
                                Name = consent.ItemName,
                                Description = isPlan
                                    ? $"{consent.Messages:N0} messages every {ConsentWording.Period(consent.BillingInterval!.Value, consent.BillingIntervalCount!.Value)}"
                                    : $"{consent.Messages:N0} messages, valid until your current plan period ends",
                            },
                            Recurring = isPlan
                                ? new Checkout.SessionLineItemPriceDataRecurringOptions
                                {
                                    Interval = consent.BillingInterval switch
                                    {
                                        BillingInterval.Week => "week",
                                        BillingInterval.Year => "year",
                                        _ => "month",
                                    },
                                    IntervalCount = consent.BillingIntervalCount,
                                }
                                : null,
                        },
                    },
                ],
            };

            if (isPlan)
                create.SubscriptionData = new Checkout.SessionSubscriptionDataOptions { Metadata = metadata };
            else
                create.InvoiceCreation = new Checkout.SessionInvoiceCreationOptions { Enabled = true };   // a receipt for the customer

            var session = await new Checkout.SessionService(client).CreateAsync(create, cancellationToken: ct);
            return (session.Id, session.Url);
        });

    public Task<StripeSubscriptionState> GetSubscriptionStateAsync(string subscriptionId, CancellationToken ct = default) =>
        CallAsync("read subscription", async client =>
        {
            var sub = await new StripeLib.SubscriptionService(client).GetAsync(subscriptionId, cancellationToken: ct);
            // Stripe's own billing page may schedule a date (CancelAt) instead of setting the flag.
            return new StripeSubscriptionState(LiveStatuses.Contains(sub.Status), sub.CancelAtPeriodEnd || sub.CancelAt is not null);
        });

    public Task SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct = default) =>
        CallAsync("change renewal", async client =>
        {
            await new StripeLib.SubscriptionService(client).UpdateAsync(subscriptionId,
                new StripeLib.SubscriptionUpdateOptions { CancelAtPeriodEnd = cancel }, cancellationToken: ct);
            return true;
        });

    public Task CancelNowAsync(string subscriptionId, CancellationToken ct = default) =>
        CallAsync("cancel subscription", async client =>
        {
            var service = new StripeLib.SubscriptionService(client);
            var sub = await service.GetAsync(subscriptionId, cancellationToken: ct);
            if (sub.Status is not ("canceled" or "incomplete_expired"))
                await service.CancelAsync(subscriptionId, cancellationToken: ct);
            return true;
        });

    public Task<string> CreatePortalSessionAsync(string customerId, CancellationToken ct = default) =>
        CallAsync("open billing portal", async client =>
        {
            var session = await new Portal.SessionService(client).CreateAsync(
                new Portal.SessionCreateOptions { Customer = customerId, ReturnUrl = BillingPage }, cancellationToken: ct);
            return session.Url;
        });

    private async Task<T> CallAsync<T>(string what, Func<StripeLib.StripeClient, Task<T>> call)
    {
        var client = Client();
        try
        {
            return await call(client);
        }
        catch (StripeLib.StripeException ex)
        {
            logger.LogError(ex, "Stripe failed to {What} ({Code})", what, ex.StripeError?.Code);
            throw new InfrastructureException("PAYMENT_PROVIDER_ERROR",
                "The payment provider didn't accept that. Nothing was charged. Try again in a few minutes.");
        }
    }
}

/// <summary>Keys we attach to Stripe objects so a webhook can find its way back to our rows.</summary>
public static class StripeMetadata
{
    public const string CompanyId = "companyId";
    public const string ConsentId = "consentId";
    public const string Kind = "kind";
    public const string ItemId = "itemId";
}
