using System.Security.Claims;
using wa_api.Features.Templates.Entities;
using wa_api.Features.Templates;
using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Features.Auth;
using wa_api.Features.Bot;
using wa_api.Features.Contacts;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.Conversations.Dtos;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Conversations.Realtime;
using wa_api.Features.Messages;
using wa_api.Features.Messages.Dtos;
using wa_api.Features.Messages.Entities;
using wa_api.Features.Messages.OutboundMedia;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Conversations;

/// <summary>
/// Owns the conversation inbox + the single outbound send pathway (used by both the conversation reply
/// endpoint and the standalone /messages adapter). HTTP-scoped: relies on the tenant query filter for
/// isolation and on <c>AuditInterceptor</c> to stamp <c>CompanyId</c>. The inbound (webhook) path is
/// deliberately NOT here — it runs with no tenant context and is handled in InboundMessageWebhookHandler.
/// </summary>
public class ConversationService(
    AppDbContext db,
    IWhatsAppMessageSender sender,
    IChatNotifier notifier,
    IHttpContextAccessor httpContextAccessor,
    IBotGate? botGate = null,
    IMediaStorage? mediaStorage = null,
    IWabaMediaUploader? mediaUploader = null) : IConversationService
{
    /// <summary>Max preview length stored on the conversation snapshot.</summary>
    private const int PreviewLength = 200;

    public async Task<(IReadOnlyList<ConversationResponse> Items, int Total)> GetPagedAsync(
        int page, int pageSize, string? search, ConversationListFilter? filter = null, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Conversations.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(c =>
                EF.Functions.ILike(c.Contact.Name, term) ||
                EF.Functions.ILike(c.Contact.Phone, term));
        }

        if (filter is not null)
            query = ApplyFilter(query, filter);

        query = query.OrderByDescending(c => c.LastMessageAt);

        var total = await query.CountAsync(ct);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new ConversationResponse(
                c.Id, c.ContactId, c.Contact.Name, c.Contact.Phone,
                c.WabaConnectionId, c.WabaConnection.DisplayPhoneNumber,
                c.Status, c.LastMessageAt, c.LastMessageBody, c.LastMessageDirection,
                c.UnreadCount, c.WindowExpiresAt, c.CreatedAt, c.BotState, c.BotResumesAt,
                c.BotPausedByUserId != null,
                c.AssignedUserId,
                c.Contact.Tags,
                c.AdSourceId != null || c.AdHeadline != null
                    ? new ConversationAdSource(c.AdSourceType, c.AdSourceId, c.AdHeadline, c.AdSourceUrl, c.AdReferredAt)
                    : null,
                c.AiInsightAt != null
                    ? new ConversationInsight(c.AiIntent, c.AiLead, c.AiNote, c.AiInsightAt)
                    : null))
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<ConversationResponse> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var conversation = await db.Conversations.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new ConversationResponse(
                c.Id, c.ContactId, c.Contact.Name, c.Contact.Phone,
                c.WabaConnectionId, c.WabaConnection.DisplayPhoneNumber,
                c.Status, c.LastMessageAt, c.LastMessageBody, c.LastMessageDirection,
                c.UnreadCount, c.WindowExpiresAt, c.CreatedAt, c.BotState, c.BotResumesAt,
                c.BotPausedByUserId != null,
                c.AssignedUserId,
                c.Contact.Tags,
                c.AdSourceId != null || c.AdHeadline != null
                    ? new ConversationAdSource(c.AdSourceType, c.AdSourceId, c.AdHeadline, c.AdSourceUrl, c.AdReferredAt)
                    : null,
                c.AiInsightAt != null
                    ? new ConversationInsight(c.AiIntent, c.AiLead, c.AiNote, c.AiInsightAt)
                    : null))
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Conversation", id);

        return conversation;
    }

    public async Task<(IReadOnlyList<ConversationMessageResponse> Items, int Total)> GetMessagesAsync(
        Guid conversationId, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Existence check under the tenant filter → a clean 404 for an unknown / foreign conversation.
        var exists = await db.Conversations.AnyAsync(c => c.Id == conversationId, ct);
        if (!exists) throw new NotFoundException("Conversation", conversationId);

        // Exclude messages an agent deleted from the inbox ("delete for me").
        var query = db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && !m.IsDeleted);

        var total = await query.CountAsync(ct);
        // Newest-first so page 1 is the latest block; the client reverses each page for display
        // (newest at the bottom) and pages backwards to load older history.
        var items = await query
            .OrderByDescending(m => m.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new ConversationMessageResponse(
                m.Id, m.ConversationId, m.Body, m.Direction, m.Status,
                m.ExternalMessageId, m.ErrorMessage, m.CreatedAt, m.StatusAt,
                m.MediaType, m.MediaMimeType, m.MediaDownloadedAt != null, m.MediaPurgedAt != null, m.MediaFileName))
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<ConversationMessageResponse> SendMessageAsync(
        Guid conversationId, string body, CancellationToken ct = default)
    {
        var conversation = await db.Conversations
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        if (!conversation.WabaConnection.IsActive)
            throw new BusinessRuleException("WABA_INACTIVE",
                "The WhatsApp connection for this conversation is inactive.");

        // Opted-out contacts: warn only — the UI surfaces IsOptedOut from ContactResponse so
        // agents can proceed deliberately (e.g. support replies after a marketing STOP).
        // Only campaign / business-initiated sends are hard-blocked.

        // 24-hour customer-service window pre-check. Meta's 131047 is the authoritative backstop, but
        // pre-checking gives a clean error + a disabled composer instead of a wasted API round-trip.
        if (conversation.WindowExpiresAt is null || conversation.WindowExpiresAt <= DateTime.UtcNow)
            throw new BusinessRuleException("WINDOW_CLOSED",
                "The 24-hour customer service window has closed. You can reply again after the customer "
                + "messages you (or by sending an approved template).");

        await PauseBotForTakeoverAsync(conversation, ct);
        ClaimIfUnassigned(conversation);

        var message = await SendInThreadAsync(
            conversation, conversation.Contact, conversation.WabaConnection, body, ct);

        return MapMessage(message);
    }

    /// <summary>
    /// An agent typing IS the takeover. Pausing here rather than rejecting the send (the stricter
    /// design in plan 005 D2) keeps the composer working exactly as it does today while closing the
    /// real hazard: an AI running a multi-turn conversation talking over the person who just stepped
    /// in. The bot comes back on its own after the company's pause (an hour by default, or never pauses if
    /// set to 0), or the agent hands it back sooner.
    /// <para>
    /// Only when there is a bot to pause: for a company without the chatbot this would stamp every
    /// thread an agent replies on as "paused", then have the auto-resume job undo it an hour later.
    /// </para>
    /// </summary>
    private async Task PauseBotForTakeoverAsync(Conversation conversation, CancellationToken ct)
    {
        if (conversation.BotState == ConversationBotState.Active
            && (botGate is null || await botGate.IsLiveAsync(conversation.CompanyId, ct))
            && await HumanReplyPause.ForCompanyAsync(db, conversation.CompanyId, ct) is { } pauseFor)
        {
            conversation.BotState = ConversationBotState.Paused;
            conversation.BotPausedAt = DateTime.UtcNow;
            conversation.BotPausedByUserId = CurrentUserId();
            conversation.BotResumesAt = DateTime.UtcNow + pauseFor;
        }
    }

    public async Task<ConversationMessageResponse> SendMediaAsync(
        Guid conversationId, byte[] data, string fileName, string contentType, string? caption,
        CancellationToken ct = default)
    {
        if (mediaStorage is null || mediaUploader is null)
            throw new InvalidOperationException("Media sending is not configured.");

        var conversation = await db.Conversations
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        if (!conversation.WabaConnection.IsActive)
            throw new BusinessRuleException("WABA_INACTIVE",
                "The WhatsApp connection for this conversation is inactive.");

        if (conversation.WindowExpiresAt is null || conversation.WindowExpiresAt <= DateTime.UtcNow)
            throw new BusinessRuleException("WINDOW_CLOSED",
                "The 24-hour customer service window has closed. You can reply again after the customer "
                + "messages you (or by sending an approved template).");

        // Validate before anything leaves the building: type, size, caption.
        var kind = OutboundMediaRules.Classify(contentType)
            ?? throw new BusinessRuleException("MEDIA_TYPE_NOT_ALLOWED",
                "WhatsApp can't send this kind of file. Use a JPG or PNG photo, an MP3/AAC/OGG/AMR audio file, "
                + "an MP4 video, or a PDF, Word, Excel, PowerPoint or text document.");
        if (data.Length == 0)
            throw new BusinessRuleException("MEDIA_EMPTY", "The file is empty.");
        if (data.Length > kind.MaxBytes)
            throw new BusinessRuleException("MEDIA_TOO_LARGE",
                $"This {kind.MediaType} is too large. WhatsApp allows up to {kind.MaxBytes / (1024 * 1024)} MB.");

        var cleanCaption = string.IsNullOrWhiteSpace(caption) || !OutboundMediaRules.SupportsCaption(kind.MediaType)
            ? null
            : caption.Trim();
        if (cleanCaption is { Length: > OutboundMediaRules.MaxCaptionLength })
            throw new BusinessRuleException("CAPTION_TOO_LONG",
                $"A caption can be up to {OutboundMediaRules.MaxCaptionLength} characters.");

        var mime = OutboundMediaRules.NormalizeMime(contentType);
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "file" + kind.Extension;

        await PauseBotForTakeoverAsync(conversation, ct);
        ClaimIfUnassigned(conversation);

        // Upload first: a refusal here leaves no message row, no quota spent and nothing to clean up.
        var metaMediaId = await mediaUploader.UploadAsync(conversation.WabaConnection, data, mime, safeName, ct);

        var chargeCredit = conversation.WindowExpiresAt is null || conversation.WindowExpiresAt <= DateTime.UtcNow;
        var message = await sender.SendMediaAsync(
            conversation.Contact, conversation.WabaConnection, kind.MediaType, metaMediaId, mime,
            safeName, cleanCaption, conversation.Id, chargeCredit, ct);

        // Keep our own copy so the thread can show it (Meta's id expires, and its URL needs the token). A
        // disk failure must not turn a delivered message into an error: mark the file unavailable instead.
        try
        {
            var path = await mediaStorage.SaveAsync(conversation.CompanyId, message.Id, kind.Extension, data, ct);
            db.MessageMedia.Add(new MessageMedia
            {
                CompanyId = conversation.CompanyId,
                MessageId = message.Id,
                ContentType = mime,
                StoragePath = path,
            });
            message.MediaDownloadedAt = DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            message.MediaPurgedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);

        await RecordOutboundAsync(
            conversation, conversation.Contact, conversation.WabaConnection, message,
            cleanCaption ?? OutboundMediaRules.PreviewLabel(kind.MediaType), ct);

        if (message.Status == MessageStatus.Failed)
            throw new BusinessRuleException("WHATSAPP_SEND_FAILED",
                message.ErrorMessage ?? "Failed to send message via WhatsApp.");

        return MapMessage(message);
    }

    public async Task<ConversationResponse> SetBotStateAsync(
        Guid conversationId, bool paused, int? resumeAfterMinutes, CancellationToken ct = default)
    {
        var conversation = await db.Conversations
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        if (paused)
        {
            conversation.BotState = ConversationBotState.Paused;
            conversation.BotPausedAt = DateTime.UtcNow;
            conversation.BotPausedByUserId = CurrentUserId();
            // No duration means the agent owns this thread until they say otherwise.
            conversation.BotResumesAt = resumeAfterMinutes is > 0
                ? DateTime.UtcNow.AddMinutes(resumeAfterMinutes.Value)
                : null;
        }
        else
        {
            conversation.BotState = ConversationBotState.Active;
            conversation.BotPausedAt = null;
            conversation.BotPausedByUserId = null;
            conversation.BotResumesAt = null;
        }

        await db.SaveChangesAsync(ct);

        var response = MapConversation(conversation, conversation.Contact, conversation.WabaConnection);

        // Push it so a second agent's open inbox sees the handover rather than typing over the first.
        try
        {
            await notifier.BotStateChangedAsync(conversation.CompanyId, response, ct);
        }
        catch (Exception)
        {
            // Realtime is a convenience; the state is already committed.
        }

        return response;
    }

    // ── Team inbox: assignment + tags ──────────────────────────────────────

    private IQueryable<Conversation> ApplyFilter(IQueryable<Conversation> query, ConversationListFilter filter)
    {
        var assigned = filter.Assigned?.Trim();
        if (string.Equals(assigned, "unassigned", StringComparison.OrdinalIgnoreCase))
            query = query.Where(c => c.AssignedUserId == null);
        else if (string.Equals(assigned, "me", StringComparison.OrdinalIgnoreCase))
        {
            // No user (shouldn't happen behind [Authorize]) → an empty "mine", never everyone's chats.
            var me = CurrentUserId() ?? Guid.Empty;
            query = query.Where(c => c.AssignedUserId == me);
        }
        else if (Guid.TryParse(assigned, out var userId))
            query = query.Where(c => c.AssignedUserId == userId);

        if (!string.IsNullOrWhiteSpace(filter.Tag))
        {
            // Exact match: SetTagsAsync folds every spelling onto the company's first one, so "lead" and
            // "Lead" are the same stored tag — and an exact array match can use the GIN index.
            var tag = filter.Tag.Trim();
            query = query.Where(c => c.Contact.Tags.Contains(tag));
        }

        if (filter.FromAds)
            query = query.Where(c => c.AdSourceId != null || c.AdHeadline != null);

        return query;
    }

    /// <summary>
    /// The first person to answer an unassigned chat owns it — so "Mine" fills itself without anyone having
    /// to remember to click Assign. Never steals a chat someone else already owns.
    /// </summary>
    private void ClaimIfUnassigned(Conversation conversation)
    {
        if (conversation.AssignedUserId is not null) return;
        if (CurrentUserId() is not { } me) return;

        conversation.AssignedUserId = me;
        conversation.AssignedAt = DateTime.UtcNow;
    }

    public async Task<ConversationResponse> AssignAsync(Guid conversationId, Guid? userId, CancellationToken ct = default)
    {
        var conversation = await db.Conversations
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        if (userId is { } id)
        {
            // Users carry no tenant filter, so scope by hand: only an active member of THIS company.
            var companyId = conversation.CompanyId;
            var valid = await db.Users.AnyAsync(u =>
                u.Id == id && u.CompanyId == companyId && u.IsActive
                && (u.Role == UserRole.CompanyAdmin || u.Role == UserRole.Agent), ct);
            if (!valid)
                throw new BusinessRuleException("ASSIGNEE_INVALID", "Pick an active member of your team.");
        }

        if (conversation.AssignedUserId == userId)
            return MapConversation(conversation, conversation.Contact, conversation.WabaConnection);

        conversation.AssignedUserId = userId;
        conversation.AssignedAt = userId is null ? null : DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return await PushUpdatedAsync(conversation, ct);
    }

    public async Task<ConversationResponse> SetTagsAsync(
        Guid conversationId, IEnumerable<string> tags, CancellationToken ct = default)
    {
        var conversation = await db.Conversations
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        var cleaned = ContactTags.Normalize(tags);

        // Fold each tag onto the spelling the company already uses, so "lead" typed today matches the
        // "Lead" chips from last week and the filter finds both.
        var existing = await GetTagsAsync(ct);
        var canonical = existing.ToDictionary(t => t, StringComparer.OrdinalIgnoreCase);
        conversation.Contact.Tags = cleaned
            .Select(t => canonical.TryGetValue(t, out var known) ? known : t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await db.SaveChangesAsync(ct);
        return await PushUpdatedAsync(conversation, ct);
    }

    public async Task<IReadOnlyList<string>> GetTagsAsync(CancellationToken ct = default)
    {
        // Only tagged contacts come back (cardinality > 0), a small slice of the table; the flattening and
        // de-duplication happen here because EF 8 can't translate SelectMany over a text[] column.
        var arrays = await TaggedContactsQuery(db).ToListAsync(ct);
        return arrays
            .SelectMany(t => t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Take(500)
            .ToList();
    }

    /// <summary>The tag arrays of every tagged contact in the tenant. Public for the SQL-translation test.</summary>
    public static IQueryable<List<string>> TaggedContactsQuery(AppDbContext db) =>
        db.Contacts.AsNoTracking().Where(c => c.Tags.Count > 0).Select(c => c.Tags);

    public async Task<IReadOnlyList<AssigneeResponse>> GetAssigneesAsync(CancellationToken ct = default)
    {
        if (db.Tenant.CompanyId is not { } companyId) return [];

        // Inactive members are included (flagged) so a chat still owned by someone who left shows their
        // name instead of a blank; the picker only offers the active ones.
        return await db.Users.AsNoTracking()
            .Where(u => u.CompanyId == companyId && (u.Role == UserRole.CompanyAdmin || u.Role == UserRole.Agent))
            .OrderBy(u => u.FullName)
            .Select(u => new AssigneeResponse(u.Id, u.FullName, u.Role.ToString(), u.IsActive))
            .ToListAsync(ct);
    }

    private async Task<ConversationResponse> PushUpdatedAsync(Conversation conversation, CancellationToken ct)
    {
        var response = MapConversation(conversation, conversation.Contact, conversation.WabaConnection);
        try
        {
            await notifier.ConversationUpdatedAsync(conversation.CompanyId, response, ct);
        }
        catch (Exception)
        {
            // Realtime is a convenience; the change is already committed.
        }
        return response;
    }

    /// <summary>
    /// The acting agent, for the audit trail on a takeover. Null outside a request (and harmless there —
    /// the bot pausing itself has no user to record).
    /// </summary>
    private Guid? CurrentUserId()
    {
        var raw = httpContextAccessor.HttpContext?.User?.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    public async Task MarkReadAsync(Guid conversationId, CancellationToken ct = default)
    {
        var conversation = await db.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        if (conversation.UnreadCount == 0) return;

        conversation.UnreadCount = 0;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteMessageForMeAsync(Guid conversationId, Guid messageId, CancellationToken ct = default)
    {
        // Tenant filter scopes both loads to the caller's company → a foreign id is a clean 404.
        var conversation = await db.Conversations
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new NotFoundException("Conversation", conversationId);

        var message = await db.Messages
            .FirstOrDefaultAsync(m => m.Id == messageId && m.ConversationId == conversationId, ct)
            ?? throw new NotFoundException("Message", messageId);

        if (message.IsDeleted) return; // Idempotent: already deleted → nothing to do.

        message.IsDeleted = true;
        message.DeletedAt = DateTime.UtcNow;

        // If the deleted message was the conversation's latest, refresh the inbox preview from the newest
        // remaining (non-deleted) message so the list doesn't keep showing the removed text.
        var latest = await db.Messages
            .Where(m => m.ConversationId == conversationId && !m.IsDeleted && m.Id != messageId)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new { m.CreatedAt, m.Body, m.Direction })
            .FirstOrDefaultAsync(ct);

        if (latest is not null)
        {
            conversation.LastMessageAt = latest.CreatedAt;
            conversation.LastMessageBody = Truncate(latest.Body);
            conversation.LastMessageDirection = latest.Direction;
        }
        else
        {
            // The thread's last visible message was removed — clear the preview (keep LastMessageAt as the
            // sort anchor so the empty thread doesn't jump around the inbox).
            conversation.LastMessageBody = null;
        }

        await db.SaveChangesAsync(ct);

        await notifier.MessageDeletedAsync(
            conversation.CompanyId, conversationId, messageId,
            MapConversation(conversation, conversation.Contact, conversation.WabaConnection), ct);
    }

    public async Task<MessageResponse> SendToContactAsync(
        Guid contactId, Guid wabaConnectionId, string body, CancellationToken ct = default)
    {
        var contact = await db.Contacts.FirstOrDefaultAsync(c => c.Id == contactId, ct)
            ?? throw new NotFoundException("Contact", contactId);

        var waba = await db.WabaConnections.FirstOrDefaultAsync(w => w.Id == wabaConnectionId, ct)
            ?? throw new NotFoundException("WabaConnection", wabaConnectionId);

        if (!waba.IsActive)
            throw new BusinessRuleException("WABA_INACTIVE",
                "The selected WhatsApp connection is inactive.");

        var conversation = await FindOrCreateOpenAsync(contact, waba, ct);

        // 24-hour customer-service window pre-check (M6) — mirror the two primary send paths. Meta's 131047 is
        // the authoritative backstop, but pre-checking avoids a quality-damaging rejection round-trip on a
        // cold / expired-window contact and returns a clean error instead.
        if (conversation.WindowExpiresAt is null || conversation.WindowExpiresAt <= DateTime.UtcNow)
            throw new BusinessRuleException("WINDOW_CLOSED",
                "The 24-hour customer service window has closed. You can reply again after the customer "
                + "messages you (or by sending an approved template).");

        var message = await SendInThreadAsync(conversation, contact, waba, body, ct);

        return new MessageResponse(
            message.Id, contact.Id, contact.Name, contact.Phone,
            waba.Id, waba.DisplayPhoneNumber, message.Body, message.Direction,
            message.Status, message.ExternalMessageId, message.ErrorMessage, message.CreatedAt);
    }

    public async Task<ConversationResponse> StartConversationAsync(
        Guid contactId, Guid wabaConnectionId, string? body,
        Guid? templateId = null, IReadOnlyList<string>? templateVariables = null, CancellationToken ct = default)
    {
        var contact = await db.Contacts.FirstOrDefaultAsync(c => c.Id == contactId, ct)
            ?? throw new NotFoundException("Contact", contactId);

        var waba = await db.WabaConnections.FirstOrDefaultAsync(w => w.Id == wabaConnectionId, ct)
            ?? throw new NotFoundException("WabaConnection", wabaConnectionId);

        if (!waba.IsActive)
            throw new BusinessRuleException("WABA_INACTIVE",
                "The selected WhatsApp connection is inactive.");

        if (templateId is null && string.IsNullOrWhiteSpace(body))
            throw new BusinessRuleException("MESSAGE_REQUIRED", "Write a message or choose a template to send.");

        // Free text only reaches a customer inside their 24-hour window; outside it Meta refuses it (131047)
        // after we have already opened a thread and spent a send. Refuse it here instead, with the fix.
        if (templateId is null)
        {
            var existing = await db.Conversations.FirstOrDefaultAsync(
                c => c.ContactId == contact.Id && c.WabaConnectionId == waba.Id && c.Status == ConversationStatus.Open, ct);
            if (existing?.WindowExpiresAt is not { } until || until <= DateTime.UtcNow)
                throw new BusinessRuleException("WINDOW_CLOSED",
                    $"{(string.IsNullOrWhiteSpace(contact.Name) ? "This customer" : contact.Name)} hasn't messaged "
                    + "this number in the last 24 hours, so WhatsApp only allows an approved template. "
                    + "Choose a template to start the chat.");
        }

        // Validate the template before a thread is opened, so a bad pick leaves nothing behind.
        Template? template = null;
        TemplateFillResult? fill = null;
        if (templateId is { } tid)
        {
            template = await db.Templates.FirstOrDefaultAsync(t => t.Id == tid, ct)
                ?? throw new NotFoundException("Template", tid);

            if (template.Status != TemplateStatus.Approved)
                throw new BusinessRuleException("TEMPLATE_NOT_APPROVED",
                    "Only templates Meta has approved can be sent. This one is " + template.Status.ToString().ToLowerInvariant() + ".");

            if (template.WabaConnectionId != waba.Id)
                throw new BusinessRuleException("TEMPLATE_WRONG_NUMBER",
                    $"This template belongs to a different WhatsApp number. Choose one made for {waba.DisplayPhoneNumber}.");

            if (!TemplateSendability.IsBodyOnly(template))
                throw new BusinessRuleException("TEMPLATE_NEEDS_CAMPAIGN",
                    "This template has an image, a header value or a button link to fill in. Send it from Campaigns instead.");

            var values = templateVariables ?? [];
            fill = TemplateFill.Build(template, values.ElementAtOrDefault(0), values.Skip(1).ToList());
            if (!fill.CanSend)
                throw new BusinessRuleException("TEMPLATE_VALUES_INVALID",
                    $"Fill in every value in the template ({fill.Problem}). Each value must be under {TemplateFill.MaxParameterLength} characters.");
        }

        var conversation = await FindOrCreateOpenAsync(contact, waba, ct);

        if (template is not null && fill is not null)
        {
            // Same rule as the reply path: a rejection is recorded on the message and shown in the thread,
            // not thrown, so the agent sees what happened where they are looking.
            var sent = await sender.SendTemplateAsync(
                contact, waba, template.Name, template.Language, fill.Parameters, fill.RenderedBody, conversation.Id, ct);
            await RecordOutboundAsync(conversation, contact, waba, sent, fill.RenderedBody, ct);
        }
        else
        {
            await SendInThreadAsync(conversation, contact, waba, body!, ct, throwOnFailure: false);
        }

        return MapConversation(conversation, contact, waba);
    }

    /// <summary>
    /// Shared outbound tail: send via the core, update the snapshot (outbound never resets the window or
    /// the unread count), push the realtime event, then throw if Meta rejected — so the thread shows the
    /// failed attempt and the caller still gets a 422.
    /// </summary>
    private async Task<Message> SendInThreadAsync(
        Conversation conversation, Contact contact, WabaConnection waba, string body, CancellationToken ct,
        bool throwOnFailure = true)
    {
        // Billing: a reply inside the open 24-hour customer-service window is FREE. Meta bills that whole
        // window as one conversation, not per message, so only the business-initiated send that opens a
        // cold thread (WindowExpiresAt still null) costs a credit. Read-only — the outbound path must never
        // write WindowExpiresAt, or the SaveChanges below would clobber the inbound webhook's anchor.
        var chargeCredit = conversation.WindowExpiresAt is null || conversation.WindowExpiresAt <= DateTime.UtcNow;

        var message = await sender.SendAsync(contact, waba, body, conversation.Id, chargeCredit, ct);

        await RecordOutboundAsync(conversation, contact, waba, message, body, ct);

        if (throwOnFailure && message.Status == MessageStatus.Failed)
            throw new BusinessRuleException("WHATSAPP_SEND_FAILED",
                message.ErrorMessage ?? "Failed to send message via WhatsApp.");

        return message;
    }

    /// <summary>
    /// After any outbound send: refresh the thread snapshot (outbound never touches the window or the unread
    /// count) and push the realtime event so every open inbox shows it.
    /// </summary>
    private async Task RecordOutboundAsync(
        Conversation conversation, Contact contact, WabaConnection waba, Message message, string preview,
        CancellationToken ct)
    {
        conversation.LastMessageAt = message.CreatedAt;
        conversation.LastMessageBody = Truncate(preview);
        conversation.LastMessageDirection = MessageDirection.Outbound;
        await db.SaveChangesAsync(ct);

        await notifier.MessageAsync(
            conversation.CompanyId, MapConversation(conversation, contact, waba), MapMessage(message), ct);
    }

    /// <summary>
    /// Returns the contact's open conversation, creating one when none exists. Tolerates the partial-unique
    /// race (a concurrent create) by detaching + re-querying — mirrors WebhookInboxService.PersistAsync.
    /// </summary>
    private async Task<Conversation> FindOrCreateOpenAsync(Contact contact, WabaConnection waba, CancellationToken ct)
    {
        var existing = await db.Conversations.FirstOrDefaultAsync(
            c => c.ContactId == contact.Id && c.WabaConnectionId == waba.Id && c.Status == ConversationStatus.Open, ct);
        if (existing is not null) return existing;

        var conversation = new Conversation
        {
            ContactId = contact.Id,
            WabaConnectionId = waba.Id,
            Status = ConversationStatus.Open,
            LastMessageAt = DateTime.UtcNow,
            // CompanyId auto-stamped by AuditInterceptor (HTTP path).
        };
        db.Conversations.Add(conversation);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(conversation).State = EntityState.Detached;
            existing = await db.Conversations.FirstOrDefaultAsync(
                c => c.ContactId == contact.Id && c.WabaConnectionId == waba.Id && c.Status == ConversationStatus.Open, ct);
            if (existing is not null) return existing;
            throw;
        }

        return conversation;
    }

    // ── Mapping ────────────────────────────────────────────────────────────
    // In-memory map for the realtime push (entities already loaded, so no SQL translation needed).
    private static ConversationResponse MapConversation(Conversation c, Contact contact, WabaConnection waba) => new ConversationResponse(
        c.Id, c.ContactId, contact.Name, contact.Phone,
        c.WabaConnectionId, waba.DisplayPhoneNumber,
        c.Status, c.LastMessageAt, c.LastMessageBody, c.LastMessageDirection,
        c.UnreadCount, c.WindowExpiresAt, c.CreatedAt, c.BotState, c.BotResumesAt,
        c.BotPausedByUserId != null).WithTeamFields(c, contact);

    private static ConversationMessageResponse MapMessage(Message m) => new(
        m.Id, m.ConversationId, m.Body, m.Direction, m.Status,
        m.ExternalMessageId, m.ErrorMessage, m.CreatedAt, m.StatusAt,
        m.MediaType, m.MediaMimeType, m.MediaDownloadedAt != null, m.MediaPurgedAt != null, m.MediaFileName);

    private static string Truncate(string s) => s.Length <= PreviewLength ? s : s[..PreviewLength];
}
