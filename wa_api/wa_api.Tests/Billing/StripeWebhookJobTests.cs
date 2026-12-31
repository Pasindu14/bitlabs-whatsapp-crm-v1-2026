using Microsoft.EntityFrameworkCore;
using wa_api.Features.Billing.Entities;
using wa_api.Features.Subscriptions.Entities;
using Xunit;
using static wa_api.Tests.Billing.BillingTestWorld;

namespace wa_api.Tests.Billing;

/// <summary>What a customer ends up with after each thing Stripe can tell us, in any order.</summary>
public class StripeWebhookJobTests
{
    private static readonly DateTime Next = Now.AddMonths(1);

    [Fact]
    public async Task FirstPayment_StartsThePlan()
    {
        await using var w = await CreateAsync();
        await w.InvoicePaidAsync("in_1", Now, Next, "subscription_create");

        var sub = await w.ActiveAsync();
        Assert.Equal((Now, Next, true), (sub.CurrentPeriodStart, sub.CurrentPeriodEnd, sub.AutoRenews));
        Assert.Equal((0, 0), (sub.MessagesUsedThisPeriod, sub.ExtraMessageCredits));
        var bought = await w.Db.SubscriptionPurchases.SingleAsync();
        Assert.Equal((SubscriptionPurchaseMode.Fresh, "in_1", 100m, "AED"), (bought.Mode, bought.StripeInvoiceId, bought.Price, bought.Currency));
    }

    [Fact]
    public async Task FirstPayment_CarriesOverWhatWasLeftOnAHandAssignedPlan()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now.AddDays(10), card: false, used: 300, extra: 500);
        await w.InvoicePaidAsync("in_1", Now, Next, "subscription_create");

        Assert.Equal(1200, (await w.ActiveAsync()).ExtraMessageCredits);   // 1000 + 500 - 300
        Assert.Equal(1, await w.Db.Subscriptions.CountAsync(s => s.Status == SubscriptionStatus.Cancelled));
    }

    [Fact]
    public async Task FirstPayment_CarriesNothingFromAnExpiredPlan()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now.AddDays(-1), card: false, extra: 500);
        await w.InvoicePaidAsync("in_1", Now, Next, "subscription_create");
        Assert.Equal(0, (await w.ActiveAsync()).ExtraMessageCredits);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Renewal_RefillsMessages_WhicheverEventComesFirst(bool updateFirst)
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now, card: true, used: 700, extra: 500);

        if (updateFirst) await w.SubscriptionEventAsync("customer.subscription.updated");
        await w.InvoicePaidAsync("in_2", Now, Next);
        if (!updateFirst) await w.SubscriptionEventAsync("customer.subscription.updated");

        var sub = await w.ActiveAsync();
        Assert.Equal((0, 0, Next), (sub.MessagesUsedThisPeriod, sub.ExtraMessageCredits, sub.CurrentPeriodEnd));
    }

    [Fact]
    public async Task UpdateAlone_NeverMovesThePeriod()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now, card: true, used: 700);
        await w.SubscriptionEventAsync("customer.subscription.updated");
        var sub = await w.ActiveAsync();
        Assert.Equal((700, Now), (sub.MessagesUsedThisPeriod, sub.CurrentPeriodEnd));
    }

    [Theory]
    [InlineData("in_1", "subscription_cycle", 0)]     // the period we already granted
    [InlineData("in_0", "subscription_cycle", -1)]    // a late payment for an older one
    [InlineData("in_9", "subscription_update", 1)]    // a mid-period correction that looks newer
    public async Task OtherPaidInvoices_DoNotRefill(string id, string reason, int monthsFromStart)
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Next, card: true, used: 700);
        var start = Next.AddMonths(-1).AddMonths(monthsFromStart);
        await w.InvoicePaidAsync(id, start, start.AddMonths(1), reason);
        Assert.Equal(700, (await w.ActiveAsync()).MessagesUsedThisPeriod);
    }

    [Fact]
    public async Task SameEventTwice_CountsOnce()
    {
        await using var w = await CreateAsync();
        await w.InvoicePaidAsync("in_1", Now, Next, "subscription_create", "evt_same");
        await w.InvoicePaidAsync("in_1", Now, Next, "subscription_create", "evt_same");
        Assert.Equal(1, await w.Db.SubscriptionPurchases.CountAsync());
        Assert.Equal(1, await w.Db.Invoices.CountAsync());
    }

    [Fact]
    public async Task FailedRenewal_WarnsOnce_AndKeepsSendingForThreeDays()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now, card: true, used: 700);
        await w.PaymentFailedAsync("in_2", Now, Next);
        await w.PaymentFailedAsync("in_2", Now, Next);

        var sub = await w.ActiveAsync();
        Assert.NotNull(sub.PaymentFailedAt);
        Assert.Equal(Now.AddDays(3), sub.AccessEndsAt);
        Assert.Equal(["Your card payment didn't go through"], w.Sent.Titles);
    }

    [Fact]
    public async Task PayingAfterAFailure_RefillsAndClearsTheWarning()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now.AddDays(-5), card: true, used: 700);
        await w.PaymentFailedAsync("in_2", Now.AddDays(-5), Next.AddDays(-5));
        await w.InvoicePaidAsync("in_2", Now.AddDays(-5), Next.AddDays(-5));
        await w.PaymentFailedAsync("in_2", Now.AddDays(-5), Next.AddDays(-5));   // delivered late

        var sub = await w.ActiveAsync();
        Assert.Null(sub.PaymentFailedAt);
        Assert.Equal(0, sub.MessagesUsedThisPeriod);
    }

    [Fact]
    public async Task CancellingInStripesOwnPage_TurnsRenewalOff_AndEndingStopsThePlan()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Next, card: true);
        w.Stripe.State = new(IsLive: true, CancelsAtPeriodEnd: true);
        await w.SubscriptionEventAsync("customer.subscription.updated");
        var sub = await w.ActiveAsync();
        Assert.False(sub.AutoRenews);
        Assert.Equal(Next, sub.AccessEndsAt);   // no grace days: nothing is owed

        await w.SubscriptionEventAsync("customer.subscription.deleted");
        Assert.False(await w.Db.Subscriptions.AnyAsync(s => s.Status == SubscriptionStatus.Active));
    }

    [Fact]
    public async Task SecondCardSubscription_StopsTheFirstFromCharging()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Next, card: true, extra: 500);
        await w.InvoicePaidAsync("in_2", Now, Next, "subscription_create", sub: "sub_2");
        Assert.Equal([SubId], w.Stripe.CancelledNow);
        var sub = await w.ActiveAsync();
        Assert.Equal(("sub_2", 0), (sub.StripeSubscriptionId, sub.ExtraMessageCredits));
    }

    [Fact]
    public async Task PaidForAnUnknownPlan_TellsTheCustomerInsteadOfFailingSilently()
    {
        await using var w = await CreateAsync();
        await w.InvoicePaidAsync("in_1", Now, Next, "subscription_create", planId: Guid.NewGuid());
        Assert.Empty(await w.Db.Subscriptions.ToListAsync());
        Assert.Single(w.Sent.Titles);
    }

    // ── Top-ups ──────────────────────────────────────────────────────────────

    private static async Task<Guid> ConsentAsync(BillingTestWorld w)
    {
        var c = new BillingConsent
        {
            CompanyId = w.Company.Id, Kind = BillingConsentKind.TopUp, ItemId = w.TopUp.Id, ItemName = w.TopUp.Name,
            Messages = 500, Price = 40m, Currency = "AED", Wording = "x", AcceptedAt = Now,
        };
        w.Db.BillingConsents.Add(c);
        await w.Db.SaveChangesAsync();
        return c.Id;
    }

    [Fact]
    public async Task PaidTopUp_AddsMessagesOnce_EvenIfRedelivered()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Next, card: true);
        var consent = await ConsentAsync(w);
        await w.TopUpPaidAsync(consent);
        await w.TopUpPaidAsync(consent);   // a different event for the same checkout
        Assert.Equal(500, (await w.ActiveAsync()).ExtraMessageCredits);
        Assert.Equal(1, await w.Db.PackagePurchases.CountAsync());
    }

    [Theory]
    [InlineData(4000, "unpaid", 0)]   // a slow payment method that hasn't settled
    [InlineData(100, "paid", 1)]      // not the price that was agreed
    public async Task TopUp_ThatIsntFullyPaid_AddsNothing(long amount, string status, int warnings)
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Next, card: true);
        await w.TopUpPaidAsync(await ConsentAsync(w), amount, status);
        Assert.Equal(0, (await w.ActiveAsync()).ExtraMessageCredits);
        Assert.Equal(warnings, w.Sent.Titles.Count);
    }
}
