using wa_api.Features.Billing.Entities;

namespace wa_api.Infrastructure.Stripe;

/// <summary>What Stripe says about a subscription right now.</summary>
/// <param name="IsLive">Stripe will still try to charge for it (active, trialing, past due, unpaid or paused).</param>
/// <param name="CancelsAtPeriodEnd">A cancellation is scheduled, so there is no next charge.</param>
public record StripeSubscriptionState(bool IsLive, bool CancelsAtPeriodEnd)
{
    public bool AutoRenews => IsLive && !CancelsAtPeriodEnd;
}

/// <summary>
/// The only place that talks to Stripe. Failures surface as <c>InfrastructureException</c> (503) with a
/// message safe to show a customer.
/// </summary>
public interface IStripeService
{
    /// <summary>Gets or creates the company's Stripe customer and stores its id on the company row.</summary>
    Task<string> EnsureCustomerAsync(Guid companyId, string companyName, string? email, CancellationToken ct = default);

    /// <summary>Closes checkout pages still open for this customer, so an old tab can't take a second payment.</summary>
    Task ExpireOpenCheckoutsAsync(string customerId, CancellationToken ct = default);

    /// <summary>Whether Stripe already holds a subscription for this customer that can still charge.</summary>
    Task<bool> HasLiveSubscriptionAsync(string customerId, CancellationToken ct = default);

    /// <summary>
    /// Creates the hosted payment page for exactly what <paramref name="consent"/> says: recurring for a plan,
    /// one-time for a top-up.
    /// </summary>
    Task<(string SessionId, string Url)> CreateCheckoutAsync(string customerId, BillingConsent consent, CancellationToken ct = default);

    Task<StripeSubscriptionState> GetSubscriptionStateAsync(string subscriptionId, CancellationToken ct = default);

    /// <summary>Turns the scheduled cancellation at the end of the paid period on or off.</summary>
    Task SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct = default);

    /// <summary>Ends the subscription now. Stripe stops collecting its unpaid invoices. Safe to repeat.</summary>
    Task CancelNowAsync(string subscriptionId, CancellationToken ct = default);

    /// <summary>Stripe's own page for changing the card.</summary>
    Task<string> CreatePortalSessionAsync(string customerId, CancellationToken ct = default);
}
