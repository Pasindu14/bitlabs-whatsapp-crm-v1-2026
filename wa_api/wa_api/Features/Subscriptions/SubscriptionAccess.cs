namespace wa_api.Features.Subscriptions;

/// <summary>
/// The one rule for when a company may still send. A card subscription gets a few days past its paid period:
/// Stripe takes about an hour to charge a renewal, and a declined card deserves a chance to be fixed.
/// Every send gate uses this, so they can never disagree.
/// </summary>
public static class SubscriptionAccess
{
    public const int UnpaidGraceDays = 3;

    public static DateTime EndsAt(DateTime paidUntil, bool autoRenews) =>
        autoRenews ? paidUntil.AddDays(UnpaidGraceDays) : paidUntil;
}
