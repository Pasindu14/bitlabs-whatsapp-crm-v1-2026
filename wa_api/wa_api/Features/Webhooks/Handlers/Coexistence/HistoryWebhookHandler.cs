using Hangfire;
using Microsoft.EntityFrameworkCore;
using wa_api.Features.Messages.Entities;
using wa_api.Features.Messages.InboundMedia;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Webhooks.Handlers.Coexistence;

/// <summary>
/// Coexistence: the one-time import of up to 180 days of WhatsApp Business app chats (<c>history</c>). Each chunk
/// carries threads per customer; every message is stored with its ORIGINAL send time, deduped on the wamid, and
/// marked inbound or outbound. Nothing here bills, opens a 24-hour window, bumps unread counts, wakes the bot or
/// pings the clinic CRM — it is history, not new traffic. Progress lands on the connection
/// (<see cref="WabaConnection.HistorySyncStatus"/>); error 2593109 means the business turned sharing off.
/// </summary>
public sealed class HistoryWebhookHandler(
    AppDbContext db,
    IBackgroundJobClient jobs,
    ILogger<HistoryWebhookHandler> logger) : IWebhookEventHandler
{
    public const long SharingDeclinedCode = 2593109;

    public bool CanHandle(string field, WebhookChange change)
        => field == "history" && change.Value?.History is { Count: > 0 };

    public async Task HandleAsync(WebhookContext ctx, CancellationToken ct = default)
    {
        var connection = ctx.Connection;
        if (connection is null)
        {
            logger.LogWarning("History chunk for an unrecognized phone_number_id — skipped.");
            return;
        }

        var tracked = await db.WabaConnections.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == connection.Id, ct);
        var companyId = connection.CompanyId;
        var businessPhone = CoexistenceThreads.NormalizePhone(ctx.Change.Value!.Metadata?.DisplayPhoneNumber)
            ?? CoexistenceThreads.NormalizePhone(connection.DisplayPhoneNumber);
        var now = DateTime.UtcNow;
        var imported = 0;

        foreach (var chunk in ctx.Change.Value!.History!.OrderBy(c => c.Metadata?.ChunkOrder ?? 0))
        {
            if (chunk.Errors?.Any(e => e.Code == SharingDeclinedCode) == true)
            {
                logger.LogInformation("Phone {PhoneNumberId}: the business declined chat history sharing.", connection.PhoneNumberId);
                if (tracked is not null) tracked.HistorySyncStatus = CoexistenceSyncStatus.Declined;
                continue;
            }

            if (tracked is not null && tracked.HistorySyncStatus is not (CoexistenceSyncStatus.Done or CoexistenceSyncStatus.Declined))
                tracked.HistorySyncStatus = chunk.Metadata?.Progress >= 100 ? CoexistenceSyncStatus.Done : CoexistenceSyncStatus.InProgress;

            var threads = chunk.Threads ?? [];
            var wamids = threads.SelectMany(t => t.Messages ?? []).Select(m => m.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!).Distinct().ToList();
            var existing = await CoexistenceThreads.ExistingByWamidAsync(db, wamids, ct);

            foreach (var thread in threads)
            {
                var phone = CoexistenceThreads.NormalizePhone(thread.Id) ?? CoexistenceThreads.NormalizePhone(thread.Context?.WaId);
                if (phone is null || thread.Messages is not { Count: > 0 })
                    continue;   // no phone number (BSUID-only user) — we can't key the contact

                var contact = await CoexistenceThreads.UpsertContactAsync(db, companyId, phone, thread.Context?.Username, ct);
                var ordered = thread.Messages.OrderBy(m => CoexistenceThreads.SentAt(m.Timestamp, now)).ToList();
                var first = CoexistenceThreads.SentAt(ordered[0].Timestamp, now);
                var (conversation, isNew) = await CoexistenceThreads.FindOrCreateOpenAsync(db, companyId, connection.Id, contact, first, ct);

                foreach (var m in ordered)
                {
                    var sentAt = CoexistenceThreads.SentAt(m.Timestamp, now);
                    var (body, mediaType, media) = CoexistenceThreads.Content(m);

                    if (!string.IsNullOrWhiteSpace(m.Id) && existing.TryGetValue(m.Id!, out var stored))
                    {
                        // Media in the last 14 days comes as a placeholder first, then again with the media id.
                        if (stored.MetaMediaId is null && mediaType is not null && !string.IsNullOrWhiteSpace(media?.Id))
                        {
                            stored.MediaType = mediaType;
                            stored.MediaMimeType = media.MimeType;
                            stored.MediaFileName = media.Filename;
                            stored.MetaMediaId = media.Id;
                            if (stored.Body == "[media]") stored.Body = body;
                            var storedId = stored.Id;
                            jobs.Enqueue<InboundMediaDownloadJob>(j => j.RunAsync(storedId, CancellationToken.None));
                        }
                        continue;
                    }

                    var direction = IsFromBusiness(m, businessPhone) ? MessageDirection.Outbound : MessageDirection.Inbound;
                    var message = new Message
                    {
                        CompanyId = companyId,
                        Contact = contact,
                        WabaConnectionId = connection.Id,
                        Conversation = conversation,
                        Body = body,
                        Direction = direction,
                        Status = direction == MessageDirection.Inbound ? MessageStatus.Delivered : MapStatus(m.HistoryContext?.Status),
                        StatusAt = sentAt,
                        ExternalMessageId = m.Id,
                        CreatedAt = sentAt,     // original time, so the thread reads in order
                        Billable = false,
                        MediaType = mediaType,
                        MediaMimeType = media?.MimeType,
                        MediaFileName = media?.Filename,
                        MetaMediaId = media?.Id,
                    };
                    db.Messages.Add(message);
                    if (!string.IsNullOrWhiteSpace(m.Id)) existing[m.Id!] = message;
                    imported++;

                    CoexistenceThreads.BumpSnapshot(conversation, isNew, sentAt, body, direction);
                    isNew = false;

                    if (mediaType is not null && !string.IsNullOrWhiteSpace(media?.Id))
                    {
                        var messageId = message.Id;
                        jobs.Enqueue<InboundMediaDownloadJob>(j => j.RunAsync(messageId, CancellationToken.None));
                    }
                }
            }

            logger.LogInformation(
                "Phone {PhoneNumberId}: history phase {Phase} chunk {Chunk} at {Progress}% — {Count} new message(s).",
                connection.PhoneNumberId, chunk.Metadata?.Phase, chunk.Metadata?.ChunkOrder, chunk.Metadata?.Progress, imported);
        }
    }

    /// <summary>
    /// Customer-sent history messages carry <c>from_user_id</c>; business-sent ones come from the business's own
    /// number. Anything else (no sender at all) is treated as the customer's.
    /// </summary>
    private static bool IsFromBusiness(WebhookInboundMessage m, string? businessPhone)
        => string.IsNullOrWhiteSpace(m.FromUserId)
           && businessPhone is not null
           && CoexistenceThreads.NormalizePhone(m.From) == businessPhone;

    private static MessageStatus MapStatus(string? status) => status?.ToUpperInvariant() switch
    {
        "READ" or "PLAYED" => MessageStatus.Read,
        "DELIVERED" => MessageStatus.Delivered,
        "ERROR" => MessageStatus.Failed,
        _ => MessageStatus.Sent,
    };
}
