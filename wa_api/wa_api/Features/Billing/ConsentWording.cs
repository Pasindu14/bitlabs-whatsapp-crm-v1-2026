using System.Globalization;
using wa_api.Features.Packages.Entities;
using wa_api.Features.Plans.Entities;

namespace wa_api.Features.Billing;

/// <summary>
/// Builds the sentence a customer agrees to. The server is the only author: the web page shows this text and
/// sends it back, and checkout refuses if it no longer matches (the price or period changed in between).
/// </summary>
public static class ConsentWording
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Period(BillingInterval interval, int count)
    {
        var unit = interval.ToString().ToLowerInvariant();
        return count == 1 ? unit : string.Create(Inv, $"{count} {unit}s");
    }

    public static string Money(decimal amount, string currency) =>
        string.Create(Inv, $"{currency.ToUpperInvariant()} {amount:N2}");

    public static string ForPlan(Plan plan)
    {
        var period = Period(plan.BillingInterval, plan.BillingIntervalCount);
        return string.Create(Inv,
            $"I agree that my card is charged {Money(plan.Price, plan.Currency)} today and again every {period} until I cancel, " +
            $"for the {plan.Name} plan ({plan.MonthlyMessageQuota:N0} messages every {period}). " +
            $"Unused messages and top-ups end at each renewal. " +
            $"I can cancel renewal at any time and keep the plan until the end of the period I have paid for.");
    }

    public static string ForTopUp(MessagePackage package, DateTime planEndsAt) => string.Create(Inv,
        $"I agree to a one-time card payment of {Money(package.Price, package.Currency)} for {package.Name} " +
        $"({package.ExtraMessages:N0} messages). These messages are valid until my current plan period ends " +
        $"on {planEndsAt:d MMMM yyyy} (UTC). Unused messages end on that date.");
}
