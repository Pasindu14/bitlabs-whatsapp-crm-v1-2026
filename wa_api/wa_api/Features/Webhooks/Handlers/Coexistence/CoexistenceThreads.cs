using System.Globalization;
using Microsoft.EntityFrameworkCore;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Messages.Entities;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Webhooks.Handlers.Coexistence;

/// <summary>
/// Shared lookups for the coexistence handlers (echoes, history, contacts). Like the inbound handler they run
/// in the webhook job: no tenant context, so CompanyId is stamped explicitly, reads bypass the query filter,
/// uncommitted rows are found through <c>Local</c>, and nothing calls SaveChanges.
/// </summary>
public static class CoexistenceThreads
{
    private const int PreviewLength = 200;

    /// <summary>Digits only — contacts are stored as E.164 without "+" (Meta's wa_id form).</summary>
    public static string? NormalizePhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        return digits.Length >= 6 ? digits : null;
    }

    /// <summary>
    /// Finds or creates the contact. A contact first seen through the business's phone app has NOT opted in
    /// to marketing as far as we know, so consent is left unset (unlike a customer writing to us first).
    /// </summary>
    public static async Task<Contact> UpsertContactAsync(
        AppDbContext db, Guid companyId, string phone, string? name, CancellationToken ct)
    {
        var contact = db.Contacts.Local.FirstOrDefault(c => c.CompanyId == companyId && c.Phone == phone)
            ?? await db.Contacts.IgnoreQueryFilters()
                .FirstOrDefaultAsync(c => c.CompanyId == companyId && c.Phone == phone, ct);

        if (contact is null)
        {
            contact = new Contact
            {
                CompanyId = companyId,
                Phone = phone,
                Name = string.IsNullOrWhiteSpace(name) ? phone : name.Trim(),
                ConsentSource = ConsentSource.None,
            };
            db.Contacts.Add(contact);
        }
        else if (!string.IsNullOrWhiteSpace(name) && (string.IsNullOrWhiteSpace(contact.Name) || contact.Name == contact.Phone))
        {
            contact.Name = name.Trim();
        }

        return contact;
    }

    public static async Task<(Conversation Conversation, bool IsNew)> FindOrCreateOpenAsync(
        AppDbContext db, Guid companyId, Guid wabaConnectionId, Contact contact, DateTime lastMessageAt, CancellationToken ct)
    {
        var conversation = db.Conversations.Local.FirstOrDefault(c =>
                c.CompanyId == companyId && c.ContactId == contact.Id
                && c.WabaConnectionId == wabaConnectionId && c.Status == ConversationStatus.Open)
            ?? await db.Conversations.IgnoreQueryFilters().FirstOrDefaultAsync(c =>
                c.CompanyId == companyId && c.ContactId == contact.Id
                && c.WabaConnectionId == wabaConnectionId && c.Status == ConversationStatus.Open, ct);

        if (conversation is not null) return (conversation, false);

        conversation = new Conversation
        {
            CompanyId = companyId,
            Contact = contact,
            WabaConnectionId = wabaConnectionId,
            Status = ConversationStatus.Open,
            LastMessageAt = lastMessageAt,
        };
        db.Conversations.Add(conversation);
        return (conversation, true);
    }

    /// <summary>Moves the inbox preview forward only — an older (imported) message never replaces a newer one.</summary>
    public static void BumpSnapshot(Conversation conversation, bool isNew, DateTime at, string body, MessageDirection direction)
    {
        if (!isNew && conversation.LastMessageAt > at && conversation.LastMessageBody is not null) return;
        conversation.LastMessageAt = at;
        conversation.LastMessageBody = body.Length <= PreviewLength ? body : body[..PreviewLength];
        conversation.LastMessageDirection = direction;
    }

    /// <summary>Text, media and a readable body for one WhatsApp message node.</summary>
    public static (string Body, string? MediaType, WebhookMedia? Media) Content(WebhookInboundMessage m)
    {
        (string? type, WebhookMedia? node) = m switch
        {
            { Image: not null } => ("image", m.Image),
            { Video: not null } => ("video", m.Video),
            { Audio: not null } => ("audio", m.Audio),
            { Document: not null } => ("document", m.Document),
            { Sticker: not null } => ("sticker", m.Sticker),
            _ => ((string?)null, (WebhookMedia?)null),
        };

        var body = new[] { node?.Caption, m.Text?.Body, m.Button?.Text, m.Interactive?.ButtonReply?.Title, m.Interactive?.ListReply?.Title }
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
            ?? (m.Type == "media_placeholder" ? "[media]" : $"[{type ?? m.Type ?? "message"}]");
        if (body.Length > 4096) body = body[..4096];
        return (body, type, node);
    }

    /// <summary>Meta epoch-seconds timestamp → UTC; missing/garbage → <paramref name="fallback"/>; never in the future.</summary>
    public static DateTime SentAt(string? timestamp, DateTime fallback)
    {
        if (!long.TryParse(timestamp, NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch))
            return fallback;
        var sent = DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
        return sent > fallback ? fallback : sent;
    }

    /// <summary>
    /// Loads the already-stored messages among <paramref name="wamids"/> in ONE query (plus this batch's
    /// uncommitted ones), so a 500-message history chunk doesn't become 500 lookups.
    /// </summary>
    public static async Task<Dictionary<string, Message>> ExistingByWamidAsync(
        AppDbContext db, IReadOnlyCollection<string> wamids, CancellationToken ct)
    {
        var result = new Dictionary<string, Message>(StringComparer.Ordinal);
        if (wamids.Count == 0) return result;

        foreach (var local in db.Messages.Local.Where(m => m.ExternalMessageId is not null && wamids.Contains(m.ExternalMessageId)))
            result[local.ExternalMessageId!] = local;

        var missing = wamids.Where(w => !result.ContainsKey(w)).ToList();
        if (missing.Count > 0)
        {
            var stored = await db.Messages.IgnoreQueryFilters()
                .Where(m => m.ExternalMessageId != null && missing.Contains(m.ExternalMessageId))
                .ToListAsync(ct);
            foreach (var m in stored)
                result.TryAdd(m.ExternalMessageId!, m);
        }

        return result;
    }
}
