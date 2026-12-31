using wa_api.Common.Entities;
using wa_api.Common.Tenancy;
using wa_api.Features.Companies;
using wa_api.Features.Plans.Entities;

namespace wa_api.Features.Subscriptions.Entities;

/// <summary>Lifecycle of a single PayHere checkout attempt.</summary>
public enum PayHereOrderStatus
{
    /// <summary>Created, awaiting the PayHere notify callback.</summary>
    Pending,

    /// <summary>Payment succeeded (status_code 2) — the subscription was assigned.</summary>
    Completed,

    /// <summary>Customer cancelled/dismissed the checkout (status_code -1).</summary>
    Cancelled,

    /// <summary>Payment failed (status_code -2).</summary>
    Failed,

    /// <summary>Payment was later charged back (status_code -3).</summary>
    ChargedBack,
}

/// <summary>
/// HISTORY ONLY. Card payments moved from PayHere to Stripe; nothing writes this table any more. It stays so
/// past purchases still show how they were paid.
/// </summary>
public class PayHereOrder : BaseEntity, ITenantEntity
{
    public Guid CompanyId { get; set; }

    public Guid PlanId { get; set; }

    /// <summary>Snapshot of Plan.Price at order time — PayHere's checkout amount.</summary>
    public decimal Amount { get; set; }

    /// <summary>Snapshot of Plan.Currency at order time (e.g. "USD").</summary>
    public string Currency { get; set; } = "USD";

    public PayHereOrderStatus Status { get; set; } = PayHereOrderStatus.Pending;

    /// <summary>PayHere's payment_id, set once the notify callback arrives.</summary>
    public string? PayHerePaymentId { get; set; }

    /// <summary>PayHere's status_message from the notify callback, for diagnostics.</summary>
    public string? StatusMessage { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>The subscription this order resulted in, once applied.</summary>
    public Guid? SubscriptionId { get; set; }

    public Company Company { get; set; } = null!;

    public Plan Plan { get; set; } = null!;
}
