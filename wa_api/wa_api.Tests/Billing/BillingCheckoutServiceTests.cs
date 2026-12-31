using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Features.Billing.Dtos;
using wa_api.Features.Companies;
using wa_api.Features.Plans.Entities;
using wa_api.Features.Subscriptions;
using wa_api.Features.Subscriptions.Dtos;
using wa_api.Features.Subscriptions.Entities;
using Xunit;
using static wa_api.Tests.Billing.BillingTestWorld;

namespace wa_api.Tests.Billing;

public class BillingCheckoutServiceTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static CheckoutRequest Agree(Guid item, string text) => new(item, text, "203.0.113.9", "Test browser");

    [Fact]
    public async Task Plan_RecordsExactlyWhatWasAgreed_BeforeThePaymentPage()
    {
        await using var w = await CreateAsync();
        var offer = Assert.Single(await w.Checkout.GetPlansAsync(w.Company.Id));
        Assert.Contains("AED 100.00 today and again every month until I cancel", offer.ConsentText);

        var url = await w.Checkout.StartPlanAsync(w.Company.Id, User, Agree(offer.Id, offer.ConsentText));

        Assert.Equal("https://checkout.test/cs_1", url);
        var c = await w.Db.BillingConsents.SingleAsync();
        Assert.Equal((User, offer.ConsentText, 100m, "203.0.113.9", "cs_1"), (c.UserId, c.Wording, c.Price, c.IpAddress, c.StripeCheckoutSessionId));
        Assert.Equal(["expire", "check", "create"], w.Stripe.Calls);   // old tabs closed before looking for a live plan
    }

    [Fact]
    public async Task Plan_RefusesWhenThePriceChangedAfterThePageLoaded()
    {
        await using var w = await CreateAsync();
        var offer = Assert.Single(await w.Checkout.GetPlansAsync(w.Company.Id));
        w.Plan.Price = 150m;
        await w.Db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ConflictException>(() => w.Checkout.StartPlanAsync(w.Company.Id, User, Agree(offer.Id, offer.ConsentText)));
        Assert.Equal("TERMS_CHANGED", ex.ErrorCode);
        Assert.Empty(w.Stripe.Checkouts);
    }

    [Fact]
    public async Task Plan_CantBeBoughtTwice()
    {
        await using var w = await CreateAsync();
        w.Stripe.HasLiveSubscription = true;
        var offer = Assert.Single(await w.Checkout.GetPlansAsync(w.Company.Id));
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Checkout.StartPlanAsync(w.Company.Id, User, Agree(offer.Id, offer.ConsentText)));
        Assert.Equal("ALREADY_SUBSCRIBED", ex.ErrorCode);
        Assert.Empty(w.Stripe.Checkouts);
    }

    [Fact]
    public async Task Plan_MadeForAnotherCompany_IsInvisibleAndUnbuyable()
    {
        await using var w = await CreateAsync();
        var other = new Company { Name = "Other", Slug = "other" };
        w.Db.Add(other);
        w.Plan.OnlyForCompanyId = other.Id;
        await w.Db.SaveChangesAsync();

        Assert.Empty(await w.Checkout.GetPlansAsync(w.Company.Id));
        Assert.Single(await w.Checkout.GetPlansAsync(other.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => w.Checkout.StartPlanAsync(w.Company.Id, User, Agree(w.Plan.Id, "x")));
    }

    [Theory]
    [InlineData(BillingInterval.Week, 1, "every week")]
    [InlineData(BillingInterval.Month, 3, "every 3 months")]
    [InlineData(BillingInterval.Year, 1, "every year")]
    public async Task Consent_SaysThePeriodWeSet(BillingInterval unit, int count, string expected)
    {
        await using var w = await CreateAsync();
        (w.Plan.BillingInterval, w.Plan.BillingIntervalCount) = (unit, count);
        await w.Db.SaveChangesAsync();
        Assert.Contains(expected, Assert.Single(await w.Checkout.GetPlansAsync(w.Company.Id)).ConsentText);
    }

    [Fact]
    public async Task TopUp_NeedsARunningPlan_AndSaysWhenItEnds()
    {
        await using var w = await CreateAsync();
        Assert.Empty(await w.Checkout.GetTopUpsAsync(w.Company.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => w.Checkout.StartTopUpAsync(w.Company.Id, User, Agree(w.TopUp.Id, "x")));

        var end = Now.AddDays(20);
        await w.AddSubAsync(end, card: false);
        var offer = Assert.Single(await w.Checkout.GetTopUpsAsync(w.Company.Id));
        Assert.Equal(end, offer.ValidUntil);
        await w.Checkout.StartTopUpAsync(w.Company.Id, User, Agree(offer.Id, offer.ConsentText));
        Assert.Null(Assert.Single(w.Stripe.Checkouts).BillingInterval);
    }

    [Fact]
    public async Task CancelRenewal_KeepsThePlanUntilTheEnd_AndCanBeUndone()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now.AddDays(20), card: true);
        await w.Checkout.CancelRenewalAsync(w.Company.Id);
        Assert.False((await w.ActiveAsync()).AutoRenews);
        await w.Checkout.ResumeRenewalAsync(w.Company.Id);
        Assert.True((await w.ActiveAsync()).AutoRenews);
        Assert.Equal([(SubId, true), (SubId, false)], w.Stripe.RenewalChanges);
    }

    [Fact]
    public async Task CancelRenewal_WhileAPaymentIsBeingRetried_StopsItAtOnce()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now.AddDays(-1), card: true);
        await w.Checkout.CancelRenewalAsync(w.Company.Id);
        Assert.Equal([SubId], w.Stripe.CancelledNow);
        Assert.False(await w.Db.Subscriptions.AnyAsync(s => s.Status == SubscriptionStatus.Active));
    }

    [Fact]
    public async Task SuperAdmin_CantOverwriteACardPlan_AndCancellingItStopsTheCharges()
    {
        await using var w = await CreateAsync();
        await w.AddSubAsync(Now.AddDays(20), card: true);
        var admin = new SubscriptionService(w.Db, new Platform(), w.Stripe);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => admin.AssignAsync(new AssignSubscriptionRequest(w.Company.Id, w.Plan.Id, null)));
        Assert.Equal("PAID_BY_CARD", ex.ErrorCode);

        await admin.CancelAsync(w.Company.Id);
        Assert.Equal([SubId], w.Stripe.CancelledNow);
        await admin.AssignAsync(new AssignSubscriptionRequest(w.Company.Id, w.Plan.Id, null));
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 0)]
    public void GraceDays_OnlyWhenACardWillStillBeCharged(bool renews, int days) =>
        Assert.Equal(Now.AddDays(days), SubscriptionAccess.EndsAt(Now, renews));
}
