using Hangfire;
using Microsoft.EntityFrameworkCore;
using Stripe;
using wa_api.Features.Billing.Entities;
using wa_api.Features.Notifications;
using wa_api.Features.Notifications.Entities;
using wa_api.Features.Packages.Entities;
using wa_api.Features.Subscriptions;
using wa_api.Features.Subscriptions.Entities;
using wa_api.Infrastructure.Persistence;
using wa_api.Infrastructure.Stripe;
using LocalInvoice = wa_api.Features.Billing.Entities.Invoice;
using LocalSub = wa_api.Features.Subscriptions.Entities.Subscription;

namespace wa_api.Features.Billing.Jobs;

/// <summary>
/// Applies one Stripe event. Runs without a tenant (no HTTP request), so queries use
/// <c>IgnoreQueryFilters</c> and <c>CompanyId</c> is set explicitly.
/// <para>
/// One rule keeps this correct whatever order Stripe delivers in: <b>only money moves a plan forward</b>.
/// <c>invoice.paid</c> alone starts a period and refills messages. <c>customer.subscription.*</c> only
/// says whether there will be a next charge, and is answered by asking Stripe for the current state.
/// </para>
/// Replays are harmless: each event id is recorded in the same transaction as its effects, and unique
/// indexes allow one period per invoice and one top-up per checkout.
/// </summary>
[AutomaticRetry(Attempts = 5, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
// One event at a time: Stripe sends several within a second, and two of them may change the same plan.
[DisableConcurrentExecution(timeoutInSeconds: 60)]
public class StripeWebhookProcessingJob(
    AppDbContext db,
    IStripeService stripe,
    INotificationService notifier,
    ILogger<StripeWebhookProcessingJob> logger)
{
    private record Notice(Guid CompanyId, string Title, string Body);

    public async Task ProcessAsync(string eventType, string eventJson, CancellationToken ct = default)
    {
        var stripeEvent = EventUtility.ParseEvent(eventJson);
        var notices = new List<Notice>();

        // The retrying execution strategy must own the whole transaction. It may run this block again after a
        // transient fault, so each attempt starts from a clean change tracker and an empty notice list.
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            notices.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            if (await db.ProcessedStripeEvents.AnyAsync(e => e.StripeEventId == stripeEvent.Id, ct))
            {
                logger.LogInformation("Stripe event {EventId} ({Type}) already processed — skipping replay.",
                    stripeEvent.Id, eventType);
                return;
            }

            switch (stripeEvent.Data.Object)
            {
                case global::Stripe.Invoice inv when eventType == "invoice.paid":
                    await OnInvoicePaidAsync(inv, notices, ct);
                    break;
                case global::Stripe.Invoice inv when eventType == "invoice.payment_failed":
                    await OnPaymentFailedAsync(inv, notices, ct);
                    break;
                case global::Stripe.Subscription sub when eventType == "customer.subscription.updated":
                    await OnSubscriptionUpdatedAsync(sub, ct);
                    break;
                case global::Stripe.Subscription sub when eventType == "customer.subscription.deleted":
                    await OnSubscriptionEndedAsync(sub, ct);
                    break;
                case global::Stripe.Checkout.Session session
                    when eventType is "checkout.session.completed" or "checkout.session.async_payment_succeeded":
                    await OnCheckoutCompletedAsync(session, notices, ct);
                    break;
                default:
                    logger.LogDebug("Stripe event {EventType} ignored (no handler)", eventType);
                    break;
            }

            db.ProcessedStripeEvents.Add(new ProcessedStripeEvent
            {
                StripeEventId = stripeEvent.Id,
                EventType = eventType,
                ProcessedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });

        // After the commit: a notice about something that was rolled back would be a lie. Losing one is
        // better than re-running the job, so failures are only logged.
        foreach (var n in notices)
        {
            try
            {
                await notifier.CreateAsync(n.CompanyId, NotificationType.System, n.Title, n.Body, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Billing notice for company {CompanyId} could not be sent", n.CompanyId);
            }
        }
    }

    // ── Payments ─────────────────────────────────────────────────────────────

    private async Task OnInvoicePaidAsync(global::Stripe.Invoice inv, List<Notice> notices, CancellationToken ct)
    {
        var company = await FindCompanyAsync(inv.CustomerId, ct);
        if (company is null) return;

        await UpsertInvoiceAsync(inv, company.Id, ct);

        var details = inv.Parent?.SubscriptionDetails;
        if (string.IsNullOrWhiteSpace(details?.SubscriptionId)) return;   // a top-up receipt; its checkout event grants it

        // Mid-period corrections (subscription_update) must not refill anything.
        if (inv.BillingReason is not ("subscription_create" or "subscription_cycle")) return;

        if (BillingPeriod(inv) is not { } period)
        {
            logger.LogError("Invoice {InvoiceId} was paid but has no billing period — nothing granted.", inv.Id);
            return;
        }

        var existing = await db.Subscriptions.IgnoreQueryFilters().Include(s => s.Plan)
            .FirstOrDefaultAsync(s => s.StripeSubscriptionId == details.SubscriptionId, ct);

        if (existing is null)
            await ActivateAsync(inv, details, company.Id, period, notices, ct);
        else
            Renew(existing, inv, period);
    }

    private async Task ActivateAsync(
        global::Stripe.Invoice inv, global::Stripe.InvoiceParentSubscriptionDetails details,
        Guid companyId, (DateTime Start, DateTime End) period, List<Notice> notices, CancellationToken ct)
    {
        var planId = details.Metadata is not null
                     && details.Metadata.TryGetValue(StripeMetadata.ItemId, out var raw)
                     && Guid.TryParse(raw, out var parsed) ? parsed : (Guid?)null;
        var plan = planId is null ? null : await db.Plans.FirstOrDefaultAsync(p => p.Id == planId, ct);
        if (plan is null)
        {
            // Someone paid and we can't tell for what. Loud on purpose: a person has to fix or refund it.
            logger.LogCritical("Stripe subscription {SubId} was PAID (invoice {InvoiceId}) but names no known plan — company {CompanyId} got nothing.",
                details.SubscriptionId, inv.Id, companyId);
            notices.Add(new Notice(companyId, "Payment received, plan not started",
                "We received your payment but couldn't start the plan. Contact support and we'll sort it out."));
            return;
        }

        var now = DateTime.UtcNow;
        var actives = await db.Subscriptions.IgnoreQueryFilters().Include(s => s.Plan)
            .Where(s => s.CompanyId == companyId && s.Status == SubscriptionStatus.Active)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        // Messages left on a plan we set up by hand move over once. A card plan's leftovers don't.
        var carried = actives.Where(s => s.StripeSubscriptionId is null)
            .Select(s => SubscriptionAssignmentEngine.Leftover(s, now)).FirstOrDefault();

        foreach (var old in actives)
        {
            if (old.StripeSubscriptionId is not null)
            {
                // Checkout prevents this; if it ever happens, make sure only one keeps charging.
                logger.LogCritical("Company {CompanyId} paid for {NewSub} while {OldSub} was active — cancelling the old one. Check whether a refund is due.",
                    companyId, details.SubscriptionId, old.StripeSubscriptionId);
                await stripe.CancelNowAsync(old.StripeSubscriptionId, ct);
            }
            End(old);
        }
        // Saved first: the unique index allows one active row per company.
        if (actives.Count > 0) await db.SaveChangesAsync(ct);

        var sub = new LocalSub
        {
            CompanyId = companyId,
            PlanId = plan.Id,
            Plan = plan,
            StripeSubscriptionId = details.SubscriptionId,
            Status = SubscriptionStatus.Active,
            CurrentPeriodStart = period.Start,
            CurrentPeriodEnd = period.End,
            ExtraMessageCredits = carried,
            AutoRenews = (await stripe.GetSubscriptionStateAsync(details.SubscriptionId, ct)).AutoRenews,
        };
        db.Subscriptions.Add(sub);
        RecordPurchase(sub, inv, SubscriptionPurchaseMode.Fresh);
        logger.LogInformation("Company {CompanyId} activated {Plan} by card until {End:o} ({Carried} messages carried over)",
            companyId, plan.Name, period.End, carried);
    }

    private void Renew(LocalSub sub, global::Stripe.Invoice inv, (DateTime Start, DateTime End) period)
    {
        if (sub.Status != SubscriptionStatus.Active)
        {
            logger.LogCritical("Invoice {InvoiceId} was paid for {SubId}, which already ended here — nothing granted. Check whether a refund is due.",
                inv.Id, sub.StripeSubscriptionId);
            return;
        }

        // Not newer = the period we already granted, or a late payment for an older one.
        if (period.Start <= sub.CurrentPeriodStart) return;

        sub.CurrentPeriodStart = period.Start;
        sub.CurrentPeriodEnd = period.End;
        sub.MessagesUsedThisPeriod = 0;
        sub.ExtraMessageCredits = 0;
        sub.PaymentFailedAt = null;
        RecordPurchase(sub, inv, SubscriptionPurchaseMode.Renewal);
        logger.LogInformation("Subscription {SubId} renewed until {End:o}", sub.StripeSubscriptionId, period.End);
    }

    private void RecordPurchase(LocalSub sub, global::Stripe.Invoice inv, SubscriptionPurchaseMode mode)
    {
        var days = (int)Math.Round((sub.CurrentPeriodEnd - sub.CurrentPeriodStart).TotalDays);
        var purchase = SubscriptionAssignmentEngine.BuildPurchase(sub.CompanyId, sub, sub.Plan, mode, days);
        purchase.StripeInvoiceId = inv.Id;
        // What was really paid: the catalog price may have changed since this customer signed up.
        purchase.Price = StripeCurrency.ToMajorUnit(inv.AmountPaid, inv.Currency);
        purchase.Currency = inv.Currency.ToUpperInvariant();
        db.SubscriptionPurchases.Add(purchase);
    }

    private async Task OnPaymentFailedAsync(global::Stripe.Invoice inv, List<Notice> notices, CancellationToken ct)
    {
        var subId = inv.Parent?.SubscriptionDetails?.SubscriptionId;
        if (string.IsNullOrWhiteSpace(subId)) return;

        var sub = await db.Subscriptions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.StripeSubscriptionId == subId && s.Status == SubscriptionStatus.Active, ct);

        // No row: the very first payment was declined, and Stripe's own page already told them.
        // Period not newer: this failure was overtaken by a successful retry.
        if (sub is null || BillingPeriod(inv) is not { } period || period.Start <= sub.CurrentPeriodStart) return;
        if (sub.PaymentFailedAt is not null) return;   // one warning per renewal, not one per retry

        sub.PaymentFailedAt = DateTime.UtcNow;
        notices.Add(new Notice(sub.CompanyId, "Your card payment didn't go through",
            $"We couldn't renew your plan. Update your card before {sub.AccessEndsAt:d MMMM yyyy, HH:mm} UTC or sending will stop. " +
            "We'll keep trying the card in the meantime."));
        logger.LogWarning("Renewal payment failed for {SubId}; sending stops at {End:o}", subId, sub.AccessEndsAt);
    }

    private async Task OnCheckoutCompletedAsync(
        global::Stripe.Checkout.Session session, List<Notice> notices, CancellationToken ct)
    {
        // Plans are granted by their invoice. Unpaid = a slow payment method; its own event follows.
        if (session.Mode != "payment" || session.PaymentStatus != "paid") return;
        if (session.Metadata is null
            || !session.Metadata.TryGetValue(StripeMetadata.ConsentId, out var raw)
            || !Guid.TryParse(raw, out var consentId)) return;

        if (await db.PackagePurchases.IgnoreQueryFilters().AnyAsync(p => p.StripeCheckoutSessionId == session.Id, ct)) return;

        var consent = await db.BillingConsents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == consentId && c.Kind == BillingConsentKind.TopUp, ct);
        if (consent is null)
        {
            logger.LogCritical("Top-up checkout {SessionId} was PAID but its consent {ConsentId} is missing — nothing granted.",
                session.Id, consentId);
            return;
        }

        var paid = StripeCurrency.ToMajorUnit(session.AmountTotal ?? 0, session.Currency);
        var sub = await db.Subscriptions.IgnoreQueryFilters()
            .Where(s => s.CompanyId == consent.CompanyId && s.Status == SubscriptionStatus.Active)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (paid != consent.Price || !string.Equals(session.Currency, consent.Currency, StringComparison.OrdinalIgnoreCase)
            || sub is null)
        {
            logger.LogCritical("Top-up checkout {SessionId} for company {CompanyId} was PAID ({Paid} {Currency}) but can't be applied (active plan: {HasPlan}) — refund it or add it by hand.",
                session.Id, consent.CompanyId, paid, session.Currency, sub is not null);
            notices.Add(new Notice(consent.CompanyId, "Payment received, top-up not added",
                "We received your payment but couldn't add the messages. Contact support and we'll sort it out."));
            return;
        }

        sub.ExtraMessageCredits += consent.Messages;
        db.PackagePurchases.Add(new PackagePurchase
        {
            CompanyId = consent.CompanyId,
            SubscriptionId = sub.Id,
            PackageId = consent.ItemId,
            PackageName = consent.ItemName,
            MessagesAdded = consent.Messages,
            Price = consent.Price,
            Currency = consent.Currency,
            StripeCheckoutSessionId = session.Id,
        });
        logger.LogInformation("Company {CompanyId} bought top-up {Name} (+{Messages})", consent.CompanyId, consent.ItemName, consent.Messages);
    }

    // ── Subscription state ───────────────────────────────────────────────────

    private async Task OnSubscriptionUpdatedAsync(global::Stripe.Subscription stripeSub, CancellationToken ct)
    {
        var sub = await db.Subscriptions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.StripeSubscriptionId == stripeSub.Id && s.Status == SubscriptionStatus.Active, ct);
        if (sub is null) return;   // not paid for yet, or already ended here

        // Ask instead of trusting the payload: updates can arrive late or out of order.
        sub.AutoRenews = (await stripe.GetSubscriptionStateAsync(stripeSub.Id, ct)).AutoRenews;
    }

    private async Task OnSubscriptionEndedAsync(global::Stripe.Subscription stripeSub, CancellationToken ct)
    {
        var sub = await db.Subscriptions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.StripeSubscriptionId == stripeSub.Id && s.Status == SubscriptionStatus.Active, ct);
        if (sub is null) return;

        End(sub);
        logger.LogInformation("Subscription {SubId} ended for company {CompanyId}", stripeSub.Id, sub.CompanyId);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static void End(LocalSub sub)
    {
        sub.Status = SubscriptionStatus.Cancelled;
        sub.IsActive = false;
        sub.AutoRenews = false;
    }

    private async Task UpsertInvoiceAsync(global::Stripe.Invoice inv, Guid companyId, CancellationToken ct)
    {
        var row = await db.Invoices.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.StripeInvoiceId == inv.Id, ct);
        if (row is null)
        {
            row = new LocalInvoice
            {
                CompanyId = companyId,
                StripeInvoiceId = inv.Id,
                StripeSubscriptionId = inv.Parent?.SubscriptionDetails?.SubscriptionId,
                AmountPaid = inv.AmountPaid,
                Currency = inv.Currency ?? "usd",
                IsActive = true,
            };
            db.Invoices.Add(row);
        }
        row.Status = inv.Status ?? "paid";
        row.PaidAt = inv.StatusTransitions?.PaidAt ?? inv.EffectiveAt;
        row.HostedInvoiceUrl = inv.HostedInvoiceUrl;
        row.InvoicePdfUrl = inv.InvoicePdf;
    }

    /// <summary>The newest period the invoice's lines cover, or null when it has none.</summary>
    public static (DateTime Start, DateTime End)? BillingPeriod(global::Stripe.Invoice inv)
    {
        var periods = inv.Lines?.Data?
            .Where(l => l.Period is not null)
            .Select(l => (l.Period.Start, l.Period.End))
            .ToList();
        return periods is { Count: > 0 } ? periods.MaxBy(p => p.Start) : null;
    }

    private async Task<Features.Companies.Company?> FindCompanyAsync(string? customerId, CancellationToken ct)
    {
        var company = string.IsNullOrWhiteSpace(customerId) ? null
            : await db.Companies.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.StripeCustomerId == customerId, ct);
        if (company is null)
            logger.LogError("No company found for Stripe customer {CustomerId} — event skipped", customerId);
        return company;
    }
}
