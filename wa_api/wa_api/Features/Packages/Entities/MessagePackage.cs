using wa_api.Common.Entities;

namespace wa_api.Features.Packages.Entities;

/// <summary>
/// An add-on bundle of extra message credits in the shared platform catalog. PLATFORM-LEVEL:
/// like <see cref="Plans.Entities.Plan"/> this is NOT tenant-scoped — it carries no
/// <c>CompanyId</c> and is not covered by the global query filter. Managed ONLY by SuperAdmin.
/// <para>
/// Adding a package to a company tops up its subscription's
/// <see cref="Subscriptions.Entities.Subscription.ExtraMessageCredits"/> by <see cref="ExtraMessages"/>.
/// Credits stack on top of the plan's quota and are valid only until the current plan period ends: a card
/// renewal clears them. SuperAdmin can add a package by hand; companies buy the <see cref="IsOnline"/> ones by card.
/// </para>
/// <para>Inherits Id, CreatedAt, UpdatedAt, IsActive (soft-delete) from <see cref="BaseEntity"/>.</para>
/// </summary>
public class MessagePackage : BaseEntity
{
    /// <summary>Display name. Unique platform-wide (e.g. "10k Top-up", "Bulk Pack").</summary>
    public string Name { get; set; } = null!;

    /// <summary>Optional human description shown in the catalog.</summary>
    public string? Description { get; set; }

    /// <summary>Number of extra message credits this package grants when added to a subscription.</summary>
    public int ExtraMessages { get; set; }

    /// <summary>Price of the bundle, charged once.</summary>
    public decimal Price { get; set; }

    /// <summary>ISO 4217 currency code for <see cref="Price"/>.</summary>
    public string Currency { get; set; } = "USD";

    /// <summary>Whether customers can buy this top-up themselves by card. Defaults to <c>false</c>.</summary>
    public bool IsOnline { get; set; }
}
