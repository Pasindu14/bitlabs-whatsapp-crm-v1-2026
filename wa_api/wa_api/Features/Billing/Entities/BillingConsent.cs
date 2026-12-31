using wa_api.Common.Entities;
using wa_api.Common.Tenancy;
using wa_api.Features.Plans.Entities;

namespace wa_api.Features.Billing.Entities;

public enum BillingConsentKind { Plan, TopUp }

/// <summary>
/// Proof that a person agreed to a card charge before being sent to Stripe: who, when, from where, and the
/// exact wording shown. Values are snapshotted, never updated from the catalog, so a later price edit can't
/// rewrite what was agreed. Top-ups are granted from this snapshot too.
/// </summary>
public class BillingConsent : BaseEntity, ITenantEntity
{
    public Guid CompanyId { get; set; }
    public Guid UserId { get; set; }
    public BillingConsentKind Kind { get; set; }

    /// <summary>The plan or message package agreed to, depending on <see cref="Kind"/>.</summary>
    public Guid ItemId { get; set; }
    public string ItemName { get; set; } = null!;
    public int Messages { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = null!;

    /// <summary>Null for a one-time top-up.</summary>
    public BillingInterval? BillingInterval { get; set; }
    public int? BillingIntervalCount { get; set; }

    /// <summary>The exact sentence the customer ticked.</summary>
    public string Wording { get; set; } = null!;
    public DateTime AcceptedAt { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }

    /// <summary>Set once Stripe has created the checkout page.</summary>
    public string? StripeCheckoutSessionId { get; set; }
}
