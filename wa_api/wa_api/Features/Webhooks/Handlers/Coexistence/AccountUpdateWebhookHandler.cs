using Microsoft.EntityFrameworkCore;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Webhooks.Handlers.Coexistence;

/// <summary>
/// <c>account_update</c> events that end our access to a WhatsApp account: the business removed Growchat as a
/// partner (PARTNER_REMOVED — for coexistence, e.g. "Disconnect account" in the WhatsApp Business app) or was
/// offboarded. The account's connections are switched off so nothing tries to send from them; connecting again
/// through Embedded Signup reactivates the same rows.
/// </summary>
public sealed class AccountUpdateWebhookHandler(AppDbContext db, ILogger<AccountUpdateWebhookHandler> logger)
    : IWebhookEventHandler
{
    private static readonly HashSet<string> EndingEvents = ["PARTNER_REMOVED", "ACCOUNT_OFFBOARDED"];

    public bool CanHandle(string field, WebhookChange change)
        => field == "account_update" && change.Value?.Event is { } e && EndingEvents.Contains(e);

    public async Task HandleAsync(WebhookContext ctx, CancellationToken ct = default)
    {
        var value = ctx.Change.Value!;
        // Meta's docs disagree on what entry[].id is here; waba_info.waba_id is authoritative when present.
        var wabaId = value.WabaInfo?.WabaId ?? ctx.EntryId;
        if (string.IsNullOrWhiteSpace(wabaId))
        {
            logger.LogWarning("account_update {Event} without a WABA id — skipped.", value.Event);
            return;
        }

        var connections = await db.WabaConnections.IgnoreQueryFilters()
            .Where(w => w.WabaId == wabaId && w.IsActive)
            .ToListAsync(ct);

        var reason = value.DisconnectionInfo?.Reason;
        foreach (var conn in connections)
        {
            conn.IsActive = false;
            conn.Status = WabaConnectionStatus.Disconnected;
            conn.HealthCheckErrorMessage = reason is null
                ? "The business removed Growchat's access to this WhatsApp account. Connect it again to keep sending."
                : $"WhatsApp disconnected this number ({reason.Replace('_', ' ').ToLowerInvariant()}). Connect it again to keep sending.";
        }

        logger.LogWarning("account_update {Event} ({Reason}) for WABA {WabaId}: {Count} connection(s) switched off.",
            value.Event, reason, wabaId, connections.Count);
    }
}
