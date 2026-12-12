using wa_api.Common.Entities;
using wa_api.Common.Tenancy;
using wa_api.Features.Companies;

namespace wa_api.Features.WhatsApp.Entities;

/// <summary>Lifecycle status of a WABA phone-number connection.</summary>
public enum WabaConnectionStatus { Connected, Disconnected, Invalid }

/// <summary>How a connection was created: typed in by a SuperAdmin, or self-serve through Meta's Embedded Signup.</summary>
public enum WabaConnectionSource { Manual, EmbeddedSignup }

/// <summary>
/// Progress of a one-time coexistence data sync (contacts or chat history) from the WhatsApp Business app.
/// Meta allows each sync ONCE, within 24 hours of onboarding, so the state is recorded rather than retried blindly.
/// </summary>
public enum CoexistenceSyncStatus { NotStarted, Requested, InProgress, Done, Declined, Failed }

/// <summary>
/// Meta's messaging limit tier — the number of <strong>unique recipients</strong> the number may start
/// business-initiated conversations with in a rolling 24-hour window. The enum's numeric value IS the cap
/// (so <c>(int)tier</c> yields the limit), while it is persisted by name to match the codebase's
/// string-enum convention. A freshly connected number starts at <see cref="Tier1K"/>.
/// </summary>
public enum MessagingTier
{
    Tier250 = 250,
    Tier1K = 1000,
    Tier10K = 10000,
    Tier100K = 100000,
    Unlimited = int.MaxValue,
}

/// <summary>
/// A WhatsApp Business Account (WABA) phone-number connection owned by a tenant
/// <see cref="Company"/>. Created by a SuperAdmin (manual) or by the company itself through Embedded Signup.
/// <para>
/// Inherits Id, CreatedAt, UpdatedAt, IsActive (soft-delete) from <see cref="BaseEntity"/>;
/// is tenant-scoped via <see cref="ITenantEntity.CompanyId"/>.
/// </para>
/// </summary>
public class WabaConnection : BaseEntity, ITenantEntity
{
    /// <summary>Owning tenant company.</summary>
    public Guid CompanyId { get; set; }

    /// <summary>Meta phone-number id. Unique platform-wide.</summary>
    public string PhoneNumberId { get; set; } = string.Empty;

    /// <summary>Meta WhatsApp Business Account id.</summary>
    public string WabaId { get; set; } = string.Empty;

    /// <summary>Human-readable phone number shown in the UI (e.g. +1 555 0100).</summary>
    public string DisplayPhoneNumber { get; set; } = string.Empty;

    /// <summary>
    /// WhatsApp access token (a system-user token for manual connections, the business integration token
    /// for Embedded Signup ones). Encrypted at rest by the EF value converter. NEVER returned to clients.
    /// </summary>
    public string EncryptedAccessToken { get; set; } = string.Empty;

    /// <summary>Connection status as reported / set by the platform.</summary>
    public WabaConnectionStatus Status { get; set; } = WabaConnectionStatus.Connected;

    /// <summary>
    /// Meta messaging limit tier (24-hour unique-recipient cap) enforced by the WABA rate limiter.
    /// Defaults to <see cref="MessagingTier.Tier1K"/> for a new number; auto-synced from Meta in Phase 3.
    /// </summary>
    public MessagingTier MessagingTier { get; set; } = MessagingTier.Tier1K;

    /// <summary>
    /// Latest Meta quality rating (GREEN / YELLOW / RED) from the health-check poll. Null until first
    /// synced. Surfaced on the SuperAdmin monitoring dashboard (10.2).
    /// </summary>
    public string? QualityRating { get; set; }

    /// <summary>UTC timestamp of the last Hangfire health-check poll against Meta's API.</summary>
    public DateTime? LastHealthCheckAt { get; set; }

    /// <summary>Last error message returned by Meta's API during a health check. Null when healthy.</summary>
    public string? HealthCheckErrorMessage { get; set; }

    /// <summary>
    /// Meta App Secret used to verify the X-Hub-Signature-256 HMAC on incoming webhooks, for a connection
    /// made through the company's OWN Meta app (manual setup). Empty for Embedded Signup connections: those
    /// WABAs are shared with our Tech Provider app, so webhooks are signed with the global <c>Meta:AppSecret</c>.
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>Manual (SuperAdmin typed the credentials) or EmbeddedSignup (client connected it themselves).</summary>
    public WabaConnectionSource Source { get; set; } = WabaConnectionSource.Manual;

    /// <summary>Meta business portfolio id returned by Embedded Signup. Null for manual connections.</summary>
    public string? BusinessId { get; set; }

    /// <summary>
    /// True when the number also stays on the WhatsApp Business app (Meta "coexistence"). Such numbers skip
    /// /register, are capped at 20 messages/second, and receive echoes of messages sent from the phone app.
    /// </summary>
    public bool IsCoexistence { get; set; }

    /// <summary>
    /// The 6-digit two-step-verification PIN we set when registering the number with Cloud API. Kept (encrypted)
    /// so a re-onboarding of the same number registers with the same PIN instead of failing. Null for
    /// coexistence and manual connections.
    /// </summary>
    public string? RegistrationPin { get; set; }

    /// <summary>Coexistence contacts sync (<c>smb_app_state_sync</c>) progress.</summary>
    public CoexistenceSyncStatus ContactsSyncStatus { get; set; } = CoexistenceSyncStatus.NotStarted;

    /// <summary>Coexistence chat-history sync (<c>history</c>) progress.</summary>
    public CoexistenceSyncStatus HistorySyncStatus { get; set; } = CoexistenceSyncStatus.NotStarted;

    /// <summary>Owning company navigation.</summary>
    public Company Company { get; set; } = null!;
}
