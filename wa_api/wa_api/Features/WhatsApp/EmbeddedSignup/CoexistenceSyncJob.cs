using Hangfire;
using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.WhatsApp.EmbeddedSignup;

/// <summary>
/// Starts Meta's one-time coexistence syncs for a freshly onboarded WhatsApp Business app number: contacts
/// (<c>smb_app_state_sync</c>) then up to 180 days of chat history (<c>history</c>). Results arrive later as
/// webhooks, which the inbox stores durably. Each sync may be requested ONCE and only within 24 hours, so a
/// Meta rejection is recorded as Failed instead of retried; only network errors throw (Hangfire retries those).
/// </summary>
public sealed class CoexistenceSyncJob(AppDbContext db, IEmbeddedSignupClient meta, ILogger<CoexistenceSyncJob> logger)
{
    public const string ContactsSync = "smb_app_state_sync";
    public const string HistorySync = "history";

    [AutomaticRetry(Attempts = 5)]
    public async Task RunAsync(Guid connectionId, CancellationToken ct)
    {
        var conn = await db.WabaConnections.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == connectionId, ct);
        if (conn is null || !conn.IsActive || !conn.IsCoexistence)
        {
            logger.LogInformation("Coexistence sync skipped for {ConnectionId}: not an active coexistence connection.", connectionId);
            return;
        }

        if (conn.ContactsSyncStatus == CoexistenceSyncStatus.NotStarted)
        {
            conn.ContactsSyncStatus = await RequestAsync(conn, ContactsSync, ct);
            await db.SaveChangesAsync(ct);   // persist before the next call so a retry never re-requests it
        }

        if (conn.HistorySyncStatus == CoexistenceSyncStatus.NotStarted)
        {
            conn.HistorySyncStatus = await RequestAsync(conn, HistorySync, ct);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<CoexistenceSyncStatus> RequestAsync(WabaConnection conn, string syncType, CancellationToken ct)
    {
        try
        {
            await meta.RequestSmbSyncAsync(conn.PhoneNumberId, syncType, conn.EncryptedAccessToken, ct);
            logger.LogInformation("Coexistence {SyncType} sync requested for phone {PhoneNumberId}.", syncType, conn.PhoneNumberId);
            return CoexistenceSyncStatus.Requested;
        }
        catch (BusinessRuleException ex)
        {
            logger.LogWarning("Coexistence {SyncType} sync refused for phone {PhoneNumberId}: {Message}",
                syncType, conn.PhoneNumberId, ex.Message);
            return CoexistenceSyncStatus.Failed;
        }
    }
}
