using wa_api.Features.Billing.Entities;
using wa_api.Infrastructure.Stripe;

namespace wa_api.Tests.Billing;

/// <summary>Stripe with the network removed. Records calls and answers with whatever the test sets.</summary>
internal sealed class FakeStripe : IStripeService
{
    public StripeSubscriptionState State { get; set; } = new(IsLive: true, CancelsAtPeriodEnd: false);
    public bool HasLiveSubscription { get; set; }
    public List<string> CancelledNow { get; } = [];
    public List<(string Id, bool Cancel)> RenewalChanges { get; } = [];
    public List<BillingConsent> Checkouts { get; } = [];
    public List<string> Calls { get; } = [];

    public Task<string> EnsureCustomerAsync(Guid companyId, string companyName, string? email, CancellationToken ct = default) =>
        Task.FromResult("cus_1");

    public Task ExpireOpenCheckoutsAsync(string customerId, CancellationToken ct = default)
    {
        Calls.Add("expire");
        return Task.CompletedTask;
    }

    public Task<bool> HasLiveSubscriptionAsync(string customerId, CancellationToken ct = default)
    {
        Calls.Add("check");
        return Task.FromResult(HasLiveSubscription);
    }

    public Task<(string SessionId, string Url)> CreateCheckoutAsync(string customerId, BillingConsent consent, CancellationToken ct = default)
    {
        Calls.Add("create");
        Checkouts.Add(consent);
        return Task.FromResult(("cs_1", "https://checkout.test/cs_1"));
    }

    public Task<StripeSubscriptionState> GetSubscriptionStateAsync(string subscriptionId, CancellationToken ct = default) =>
        Task.FromResult(State);

    public Task SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct = default)
    {
        RenewalChanges.Add((subscriptionId, cancel));
        return Task.CompletedTask;
    }

    public Task CancelNowAsync(string subscriptionId, CancellationToken ct = default)
    {
        CancelledNow.Add(subscriptionId);
        return Task.CompletedTask;
    }

    public Task<string> CreatePortalSessionAsync(string customerId, CancellationToken ct = default) =>
        Task.FromResult("https://portal.test");
}
