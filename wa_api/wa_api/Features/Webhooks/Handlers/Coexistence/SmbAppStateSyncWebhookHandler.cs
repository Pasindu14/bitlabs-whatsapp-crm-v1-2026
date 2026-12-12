using Microsoft.EntityFrameworkCore;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Webhooks.Handlers.Coexistence;

/// <summary>
/// Coexistence: contacts from the WhatsApp Business app address book (<c>smb_app_state_sync</c>) — the one-time
/// import, then live adds/edits. Adds create the contact or fill in a missing name; a name the team already set
/// in Growchat is never overwritten. Removals on the phone are ignored: deleting a CRM contact (and its history)
/// because someone tidied their phone would lose data.
/// </summary>
public sealed class SmbAppStateSyncWebhookHandler(AppDbContext db, ILogger<SmbAppStateSyncWebhookHandler> logger)
    : IWebhookEventHandler
{
    public bool CanHandle(string field, WebhookChange change)
        => field == "smb_app_state_sync" && change.Value?.StateSync is { Count: > 0 };

    public async Task HandleAsync(WebhookContext ctx, CancellationToken ct = default)
    {
        var connection = ctx.Connection;
        if (connection is null)
        {
            logger.LogWarning("Contacts sync for an unrecognized phone_number_id — skipped.");
            return;
        }

        var added = 0;
        foreach (var item in ctx.Change.Value!.StateSync!)
        {
            if (item.Type != "contact" || item.Action != "add" || item.Contact is null) continue;
            var phone = CoexistenceThreads.NormalizePhone(item.Contact.PhoneNumber);
            if (phone is null) continue;

            var name = string.IsNullOrWhiteSpace(item.Contact.FullName) ? item.Contact.FirstName : item.Contact.FullName;
            await CoexistenceThreads.UpsertContactAsync(db, connection.CompanyId, phone, name, ct);
            added++;
        }

        // Meta gives no progress figure for contacts; the first delivery means the import has run.
        var tracked = await db.WabaConnections.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == connection.Id, ct);
        if (tracked is not null && tracked.ContactsSyncStatus != CoexistenceSyncStatus.Done)
            tracked.ContactsSyncStatus = CoexistenceSyncStatus.Done;

        logger.LogInformation("Phone {PhoneNumberId}: contacts sync applied {Count} contact(s).", connection.PhoneNumberId, added);
    }
}
