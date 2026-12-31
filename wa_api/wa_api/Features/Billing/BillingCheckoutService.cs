using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Features.Billing.Dtos;
using wa_api.Features.Billing.Entities;
using wa_api.Features.Subscriptions.Entities;
using wa_api.Infrastructure.Locking;
using wa_api.Infrastructure.Persistence;
using wa_api.Infrastructure.Stripe;

namespace wa_api.Features.Billing;

/// <summary>What a company can do about its own billing. Every method is scoped by an explicit company id.</summary>
public interface IBillingCheckoutService
{
    Task<IReadOnlyList<AvailablePlanResponse>> GetPlansAsync(Guid companyId, CancellationToken ct = default);

    /// <summary>Empty when the company has no plan in a paid period: a top-up needs one to attach to.</summary>
    Task<IReadOnlyList<AvailableTopUpResponse>> GetTopUpsAsync(Guid companyId, CancellationToken ct = default);

    /// <summary>Records the consent and returns Stripe's payment page for a renewing plan.</summary>
    Task<string> StartPlanAsync(Guid companyId, Guid userId, CheckoutRequest request, CancellationToken ct = default);

    /// <summary>Records the consent and returns Stripe's payment page for a one-time top-up.</summary>
    Task<string> StartTopUpAsync(Guid companyId, Guid userId, CheckoutRequest request, CancellationToken ct = default);

    /// <summary>Stops future charges. The plan keeps working until the paid period ends.</summary>
    Task CancelRenewalAsync(Guid companyId, CancellationToken ct = default);

    /// <summary>Undoes <see cref="CancelRenewalAsync"/> while the paid period is still running.</summary>
    Task ResumeRenewalAsync(Guid companyId, CancellationToken ct = default);
}

public sealed class BillingCheckoutService(
    AppDbContext db,
    IStripeService stripe,
    IDistributedLockService locks,
    ILogger<BillingCheckoutService> logger) : IBillingCheckoutService
{
    /// <summary>Longer than a checkout page stays open, so a top-up can't be paid for after its plan has ended.</summary>
    private static readonly TimeSpan TopUpCutoff = TimeSpan.FromMinutes(40);

    public async Task<IReadOnlyList<AvailablePlanResponse>> GetPlansAsync(Guid companyId, CancellationToken ct = default)
    {
        var plans = await db.Plans.AsNoTracking()
            .Where(p => p.IsActive && p.IsOnline && p.Price > 0
                     && (p.OnlyForCompanyId == null || p.OnlyForCompanyId == companyId))
            .OrderBy(p => p.Price)
            .ToListAsync(ct);

        return plans.Select(p => new AvailablePlanResponse(
            p.Id, p.Name, p.MonthlyMessageQuota, p.Price, p.Currency,
            p.BillingInterval, p.BillingIntervalCount, ConsentWording.ForPlan(p))).ToList();
    }

    public async Task<IReadOnlyList<AvailableTopUpResponse>> GetTopUpsAsync(Guid companyId, CancellationToken ct = default)
    {
        var sub = await ActiveAsync(companyId, ct);
        if (!CanTopUp(sub))
            return [];

        var packages = await db.MessagePackages.AsNoTracking()
            .Where(p => p.IsActive && p.IsOnline && p.Price > 0)
            .OrderBy(p => p.Price)
            .ToListAsync(ct);

        return packages.Select(p => new AvailableTopUpResponse(
            p.Id, p.Name, p.Description, p.ExtraMessages, p.Price, p.Currency,
            sub!.CurrentPeriodEnd, ConsentWording.ForTopUp(p, sub.CurrentPeriodEnd))).ToList();
    }

    public async Task<string> StartPlanAsync(Guid companyId, Guid userId, CheckoutRequest request, CancellationToken ct = default)
    {
        await using var _ = await LockAsync(companyId, ct);

        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ItemId, ct);
        // A plan negotiated for another company must look exactly like one that doesn't exist.
        if (plan is null || (plan.OnlyForCompanyId is { } only && only != companyId))
            throw new NotFoundException("Plan", request.ItemId);
        if (!plan.IsActive || !plan.IsOnline || plan.Price <= 0)
            throw new BusinessRuleException("PLAN_NOT_SELF_SERVICE",
                "This plan can't be bought online. Contact your platform administrator.");

        EnsureSameTerms(ConsentWording.ForPlan(plan), request.ConsentText);

        var customerId = await CustomerAsync(companyId, ct);

        // Close old tabs first, then look: a payment that slipped through in between is seen by the check.
        await stripe.ExpireOpenCheckoutsAsync(customerId, ct);
        if (await stripe.HasLiveSubscriptionAsync(customerId, ct))
            throw new BusinessRuleException("ALREADY_SUBSCRIBED",
                "You already have a plan paid by card. To change it, cancel renewal and activate the new plan when the current one ends.");

        return await OpenCheckoutAsync(customerId, new BillingConsent
        {
            CompanyId = companyId,
            UserId = userId,
            Kind = BillingConsentKind.Plan,
            ItemId = plan.Id,
            ItemName = plan.Name,
            Messages = plan.MonthlyMessageQuota,
            Price = plan.Price,
            Currency = plan.Currency,
            BillingInterval = plan.BillingInterval,
            BillingIntervalCount = plan.BillingIntervalCount,
        }, request, ct);
    }

    public async Task<string> StartTopUpAsync(Guid companyId, Guid userId, CheckoutRequest request, CancellationToken ct = default)
    {
        await using var _ = await LockAsync(companyId, ct);

        var package = await db.MessagePackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ItemId, ct)
            ?? throw new NotFoundException("Package", request.ItemId);
        if (!package.IsActive || !package.IsOnline || package.Price <= 0)
            throw new BusinessRuleException("PACKAGE_NOT_SELF_SERVICE",
                "This top-up can't be bought online. Contact your platform administrator.");

        var sub = await ActiveAsync(companyId, ct);
        if (!CanTopUp(sub))
            throw new BusinessRuleException("SUBSCRIPTION_INACTIVE",
                "A top-up needs a plan that is paid and running. Activate or renew your plan first.");

        EnsureSameTerms(ConsentWording.ForTopUp(package, sub!.CurrentPeriodEnd), request.ConsentText);

        var customerId = await CustomerAsync(companyId, ct);
        await stripe.ExpireOpenCheckoutsAsync(customerId, ct);

        return await OpenCheckoutAsync(customerId, new BillingConsent
        {
            CompanyId = companyId,
            UserId = userId,
            Kind = BillingConsentKind.TopUp,
            ItemId = package.Id,
            ItemName = package.Name,
            Messages = package.ExtraMessages,
            Price = package.Price,
            Currency = package.Currency,
        }, request, ct);
    }

    public async Task CancelRenewalAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var _ = await LockAsync(companyId, ct);
        var sub = await CardSubscriptionAsync(companyId, ct);

        // Past the paid date there is no period left to keep, only a charge still being retried. Waiting for
        // "period end" would let that charge go through after the customer said stop.
        if (sub.CurrentPeriodEnd <= DateTime.UtcNow)
        {
            await stripe.CancelNowAsync(sub.StripeSubscriptionId!, ct);
            sub.Status = SubscriptionStatus.Cancelled;
            sub.IsActive = false;
        }
        else
        {
            await stripe.SetCancelAtPeriodEndAsync(sub.StripeSubscriptionId!, cancel: true, ct);
        }

        sub.AutoRenews = false;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Company {CompanyId} cancelled renewal of {SubId}", companyId, sub.StripeSubscriptionId);
    }

    public async Task ResumeRenewalAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var _ = await LockAsync(companyId, ct);
        var sub = await CardSubscriptionAsync(companyId, ct);

        if (sub.CurrentPeriodEnd <= DateTime.UtcNow)
            throw new BusinessRuleException("SUBSCRIPTION_INACTIVE", "This plan has ended. Activate a plan again.");

        await stripe.SetCancelAtPeriodEndAsync(sub.StripeSubscriptionId!, cancel: false, ct);
        sub.AutoRenews = true;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Company {CompanyId} resumed renewal of {SubId}", companyId, sub.StripeSubscriptionId);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private async Task<string> OpenCheckoutAsync(
        string customerId, BillingConsent consent, CheckoutRequest request, CancellationToken ct)
    {
        consent.Wording = request.ConsentText;
        consent.AcceptedAt = DateTime.UtcNow;
        consent.IpAddress = request.ClientIp;
        consent.UserAgent = request.UserAgent;

        // Saved before Stripe is called: there must never be a payment page without a recorded consent.
        db.BillingConsents.Add(consent);
        await db.SaveChangesAsync(ct);

        var (sessionId, url) = await stripe.CreateCheckoutAsync(customerId, consent, ct);
        consent.StripeCheckoutSessionId = sessionId;
        await db.SaveChangesAsync(ct);
        return url;
    }

    private static void EnsureSameTerms(string current, string agreed)
    {
        if (!string.Equals(current, agreed, StringComparison.Ordinal))
            throw new ConflictException("TERMS_CHANGED",
                "The price or period changed while this page was open. Check the new details and agree again.");
    }

    private static bool CanTopUp(Subscription? sub) =>
        sub is not null && sub.CurrentPeriodEnd > DateTime.UtcNow + TopUpCutoff;

    private async Task<string> CustomerAsync(Guid companyId, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct)
            ?? throw new NotFoundException("Company", companyId);
        return await stripe.EnsureCustomerAsync(companyId, company.Name, company.Email, ct);
    }

    private Task<Subscription?> ActiveAsync(Guid companyId, CancellationToken ct) =>
        db.Subscriptions
            .Where(s => s.CompanyId == companyId && s.Status == SubscriptionStatus.Active)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private async Task<Subscription> CardSubscriptionAsync(Guid companyId, CancellationToken ct)
    {
        var sub = await ActiveAsync(companyId, ct);
        return sub?.StripeSubscriptionId is not null
            ? sub
            : throw new BusinessRuleException("NO_CARD_SUBSCRIPTION", "You have no plan paid by card.");
    }

    private async Task<IAsyncDisposable> LockAsync(Guid companyId, CancellationToken ct) =>
        await locks.AcquireAsync($"billing:{companyId}", ct)
            ?? throw new ConflictException("BILLING_BUSY", "Another billing change is in progress. Try again in a moment.");
}
