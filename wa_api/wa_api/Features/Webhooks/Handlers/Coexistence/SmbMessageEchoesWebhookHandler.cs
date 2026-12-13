using Hangfire;
using wa_api.Features.Bot;
using wa_api.Features.Conversations.Dtos;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Conversations.Realtime;
using wa_api.Features.Messages.Entities;
using wa_api.Features.Messages.InboundMedia;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Features.Webhooks.Processing;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Webhooks.Handlers.Coexistence;

/// <summary>
/// Coexistence: a message the business sent from the WhatsApp Business app on its phone (<c>smb_message_echoes</c>).
/// Stored as an outbound message so the Growchat inbox shows both sides of the chat. Such messages are free and
/// don't open or extend the Cloud API 24-hour window, so no credit is charged and the window is left alone.
/// A person replying from the phone is a human takeover, so an active chatbot is paused like an agent reply.
/// Echoed edits and deletes update the original message.
/// </summary>
public sealed class SmbMessageEchoesWebhookHandler(
    AppDbContext db,
    IChatNotifier notifier,
    WebhookPostCommitActions postCommit,
    IBackgroundJobClient jobs,
    ILogger<SmbMessageEchoesWebhookHandler> logger,
    IBotGate? botGate = null) : IWebhookEventHandler
{
    public bool CanHandle(string field, WebhookChange change)
        => field == "smb_message_echoes" && change.Value?.MessageEchoes is { Count: > 0 };

    public async Task HandleAsync(WebhookContext ctx, CancellationToken ct = default)
    {
        var connection = ctx.Connection;
        if (connection is null)
        {
            logger.LogWarning("Message echoes for an unrecognized phone_number_id — skipped.");
            return;
        }

        var companyId = connection.CompanyId;
        var value = ctx.Change.Value!;
        var echoes = value.MessageEchoes!;
        var now = DateTime.UtcNow;

        var wamids = echoes.Select(e => e.Id)
            .Concat(echoes.Select(e => e.Revoke?.OriginalMessageId ?? e.Edit?.OriginalMessageId))
            .Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!).Distinct().ToList();
        var existing = await CoexistenceThreads.ExistingByWamidAsync(db, wamids, ct);
        bool? botLive = null;
        TimeSpan? pause = null;
        var pauseLoaded = false;   // looked up once per batch, only when a live bot needs pausing

        foreach (var echo in echoes)
        {
            // Edited or deleted on the phone → apply to the message we already have.
            if (echo.Type is "revoke" or "edit")
            {
                ApplyEditOrRevoke(echo, existing);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(echo.Id) && existing.ContainsKey(echo.Id!))
                continue;   // duplicate delivery

            var phone = CoexistenceThreads.NormalizePhone(echo.To);
            if (phone is null)
            {
                // Meta omits `to` for some users (BSUID only). We key contacts by phone, so we can't place it.
                logger.LogInformation("Echo {Wamid} has no recipient phone number — skipped.", echo.Id);
                continue;
            }

            var sentAt = CoexistenceThreads.SentAt(echo.Timestamp, now);
            var name = value.Contacts?.FirstOrDefault(c => CoexistenceThreads.NormalizePhone(c.WaId) == phone)?.Profile?.Name;
            var contact = await CoexistenceThreads.UpsertContactAsync(db, companyId, phone, name, ct);
            var (conversation, isNew) = await CoexistenceThreads.FindOrCreateOpenAsync(db, companyId, connection.Id, contact, sentAt, ct);
            var (body, mediaType, media) = CoexistenceThreads.Content(echo);

            var message = new Message
            {
                CompanyId = companyId,
                Contact = contact,
                WabaConnectionId = connection.Id,
                Conversation = conversation,
                Body = body,
                Direction = MessageDirection.Outbound,
                Status = MessageStatus.Sent,
                StatusAt = sentAt,
                ExternalMessageId = echo.Id,
                CreatedAt = sentAt,           // when it was sent on the phone (the interceptor keeps a preset value)
                Billable = false,             // Business app messages are free
                MediaType = mediaType,
                MediaMimeType = media?.MimeType,
                MediaFileName = media?.Filename,
                MetaMediaId = media?.Id,
            };
            db.Messages.Add(message);
            if (!string.IsNullOrWhiteSpace(echo.Id)) existing[echo.Id!] = message;

            CoexistenceThreads.BumpSnapshot(conversation, isNew, sentAt, body, MessageDirection.Outbound);
            conversation.UnreadCount = 0;     // they replied from the phone, so they've read the chat

            if (conversation.BotState == ConversationBotState.Active)
            {
                botLive ??= botGate is null || await botGate.IsLiveAsync(companyId, ct);
                // Same pause as an agent replying in Growchat; the company sets how long (or turns it off).
                if (botLive == true && !pauseLoaded)
                {
                    pause = await HumanReplyPause.ForCompanyAsync(db, companyId, ct);
                    pauseLoaded = true;
                }
                if (botLive == true && pause is { } pauseFor)
                {
                    conversation.BotState = ConversationBotState.Paused;
                    conversation.BotPausedAt = now;
                    conversation.BotPausedByUserId = null;
                    conversation.BotResumesAt = now + pauseFor;
                }
            }

            QueueNotify(companyId, conversation, contact.Name, contact.Phone, connection.Id, connection.DisplayPhoneNumber, message, now);

            if (mediaType is not null && !string.IsNullOrWhiteSpace(media!.Id))
                jobs.Enqueue<InboundMediaDownloadJob>(j => j.RunAsync(message.Id, CancellationToken.None));
        }
    }

    private void ApplyEditOrRevoke(WebhookInboundMessage echo, Dictionary<string, Message> existing)
    {
        var target = echo.Revoke?.OriginalMessageId ?? echo.Edit?.OriginalMessageId;
        if (target is null || !existing.TryGetValue(target, out var original))
        {
            logger.LogInformation("Echoed {Type} for unknown message {Wamid} — skipped.", echo.Type, target);
            return;
        }

        if (echo.Type == "revoke")
        {
            original.IsDeleted = true;
            original.DeletedAt = DateTime.UtcNow;
        }
        else if (echo.Edit?.Message is { } edited)
        {
            original.Body = CoexistenceThreads.Content(edited).Body;
        }
    }

    private void QueueNotify(
        Guid companyId, Conversation conversation, string contactName, string contactPhone,
        Guid connectionId, string displayPhone, Message message, DateTime now)
    {
        var conversationDto = new ConversationResponse(
            conversation.Id, conversation.ContactId, contactName, contactPhone,
            connectionId, displayPhone, conversation.Status,
            conversation.LastMessageAt, conversation.LastMessageBody, conversation.LastMessageDirection,
            conversation.UnreadCount, conversation.WindowExpiresAt,
            conversation.CreatedAt == default ? now : conversation.CreatedAt,
            conversation.BotState, conversation.BotResumesAt, conversation.BotPausedByUserId != null).WithTeamFields(conversation, conversation.Contact);

        var messageDto = new ConversationMessageResponse(
            message.Id, conversation.Id, message.Body, message.Direction, message.Status,
            message.ExternalMessageId, message.ErrorMessage, message.CreatedAt, null,
            message.MediaType, message.MediaMimeType, MediaReady: false,
            MediaFileName: message.MediaFileName);

        postCommit.Add(token => notifier.MessageAsync(companyId, conversationDto, messageDto, token));
    }
}
