using wa_api.Features.Templates.Entities;

namespace wa_api.Features.Templates;

/// <summary>
/// Shared mapping of Meta <c>message_template</c> statuses onto our entity — used by the submit
/// path, the on-demand refresh, and the recurring poll job so the rules stay in one place.
/// </summary>
public static class TemplateStatusMapper
{
    /// <summary>Maps a Meta status string to our enum (null when unrecognized → leave as-is).</summary>
    public static TemplateStatus? Parse(string? metaStatus) => metaStatus?.ToUpperInvariant() switch
    {
        "APPROVED" => TemplateStatus.Approved,
        "PENDING" => TemplateStatus.Pending,
        "REJECTED" => TemplateStatus.Rejected,
        "PAUSED" => TemplateStatus.Paused,
        "DISABLED" => TemplateStatus.Disabled,
        _ => null,
    };

    /// <summary>Maps Meta's category; null for ones we don't model (e.g. AUTHENTICATION) → leave as-is.</summary>
    public static TemplateCategory? ParseCategory(string? metaCategory) => metaCategory?.ToUpperInvariant() switch
    {
        "MARKETING" => TemplateCategory.Marketing,
        "UTILITY" => TemplateCategory.Utility,
        _ => null,
    };

    /// <summary>Applies a polled status onto the template: maps status, captures/clears the
    /// rejection reason, stamps <c>ApprovedAt</c> on first approval, and stamps <c>LastSyncedAt</c>.</summary>
    public static void Apply(Template t, MetaTemplateStatus status, DateTime now)
    {
        if (Parse(status.Status) is { } mapped)
            t.Status = mapped;
        // A rejection with no reason in this update keeps the one already captured: the webhook carries
        // Meta's plain-English reason, and a later poll (code only, or none) must not wipe it.
        t.RejectionReason = t.Status == TemplateStatus.Rejected
            ? (string.IsNullOrWhiteSpace(status.RejectionReason) ? t.RejectionReason : status.RejectionReason)
            : null;
        // Meta decides the final category and may move a "utility" template to Marketing (it is billed as
        // whatever Meta says). Mirror it so the UI and the opt-out rules match what is actually sent.
        if (ParseCategory(status.Category) is { } category)
            t.Category = category;
        // Record when Meta first approved it. Set once and never overwritten, so a later
        // Paused→Approved cycle keeps the original approval time.
        if (t.Status == TemplateStatus.Approved && t.ApprovedAt is null)
            t.ApprovedAt = now;
        t.LastSyncedAt = now;
    }
}
