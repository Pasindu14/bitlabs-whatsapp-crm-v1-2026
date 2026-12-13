using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using wa_api.Features.Bot.Ai;
using wa_api.Features.Bot.Entities;
using wa_api.Features.Conversations.Dtos;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Conversations.Realtime;
using wa_api.Features.Messages.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Conversations.Insights;

/// <summary>
/// Reads a chat and tags it for the inbox: what the customer wants (booking, price, order, question,
/// complaint) and how ready they are to buy (hot, warm, cold), with one line on why. The team then
/// answers the valuable chats first.
/// <para>
/// Scheduled a short while after a customer writes, so a burst of messages costs one read, not one per
/// message. A run that finds the read already newer than the customer's last message stands down, which
/// makes extra scheduled runs harmless.
/// </para>
/// </summary>
[AutomaticRetry(Attempts = 1)]
public sealed partial class ConversationInsightJob(
    AppDbContext db,
    IAiReplyPlanner planner,
    IAiUsageLogger usageLog,
    IChatNotifier notifier,
    ILogger<ConversationInsightJob> logger)
{
    /// <summary>Wait after a customer writes, so the rest of their burst is read in the same call.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(90);

    /// <summary>A safety net on spend: reads per company per UTC day.</summary>
    public const int MaxPerCompanyPerDay = 1000;

    private const int MaxMessages = 30;
    private const int MaxMessageLength = 400;
    private const int MaxTokens = 120;
    public const int MaxNoteLength = 140;

    private const string System =
        """
        You sort WhatsApp chats for a small business's team inbox. You get the recent chat between a
        customer and the business. Decide what the customer wants and how ready they are to buy or book.

        Answer with ONE line of JSON and nothing else:
        {"intent":"...","lead":"...","note":"..."}

        intent, one of:
        - booking: wants an appointment, visit, table or slot
        - price: asking what something costs or about offers
        - order: wants to buy or order a product, or asks about delivery of an order
        - question: any other question about the business, hours, location, services
        - complaint: unhappy, a problem, a refund, something went wrong
        - other: greetings only, spam, wrong number, nothing to act on

        lead, one of:
        - hot: ready now; asked for a slot, a price to pay, how to order or pay, or gave details to book
        - warm: interested, comparing or asking questions, not committed yet
        - cold: no buying interest, done, or only chatting

        note: at most 12 words in English, what they want, for the team. No names or phone numbers.

        Judge from the customer's own messages; the business's replies are context only.
        """;

    public async Task RunAsync(Guid conversationId, CancellationToken ct = default)
    {
        if (!planner.IsConfigured) return;

        var conversation = await db.Conversations.IgnoreQueryFilters()
            .Include(c => c.Contact)
            .Include(c => c.WabaConnection)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct);
        if (conversation is null) return;

        var rows = await db.Messages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.ConversationId == conversationId && !m.IsDeleted)
            .OrderByDescending(m => m.CreatedAt)
            .Take(MaxMessages)
            .Select(m => new { m.Direction, m.Body, m.CreatedAt })
            .ToListAsync(ct);

        var lastInboundAt = rows.Where(r => r.Direction == MessageDirection.Inbound)
            .Select(r => (DateTime?)r.CreatedAt).FirstOrDefault();
        if (lastInboundAt is null) return;

        // Already read after the customer's latest message: an earlier run in this burst covered it.
        if (conversation.AiInsightAt is { } readAt && readAt >= lastInboundAt) return;

        var dayStart = DateTime.UtcNow.Date;
        var usedToday = await db.AiReplyLogs.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(l => l.CompanyId == conversation.CompanyId && l.Kind == AiCallKind.Insight
                             && l.CreatedAt >= dayStart, ct);
        if (usedToday >= MaxPerCompanyPerDay)
        {
            logger.LogWarning("Company {CompanyId} hit the daily chat-insight cap ({Cap}); skipped.",
                conversation.CompanyId, MaxPerCompanyPerDay);
            return;
        }

        rows.Reverse();
        var transcript = new StringBuilder();
        foreach (var row in rows.Where(r => !string.IsNullOrWhiteSpace(r.Body)))
        {
            var body = row.Body!.Trim().ReplaceLineEndings(" ");
            if (body.Length > MaxMessageLength) body = body[..MaxMessageLength] + "…";
            transcript.Append(row.Direction == MessageDirection.Inbound ? "Customer: " : "Business: ").AppendLine(body);
        }
        if (transcript.Length == 0) return;   // media only: nothing to read

        var startedAt = DateTime.UtcNow;
        AiAskResult asked;
        try
        {
            asked = await planner.AskAsync(System, $"CHAT:\n{transcript}", MaxTokens, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read conversation {ConversationId} for the inbox insight.", conversationId);
            return;
        }

        var insight = Parse(asked.Text);

        if (!asked.Usage.IsEmpty)
        {
            await usageLog.LogAsync(new AiUsageEntry(
                conversation.CompanyId,
                AiCallKind.Insight,
                planner.Model,
                asked.Usage,
                insight is null ? AiReplyOutcome.NoReply : AiReplyOutcome.Replied,
                ConversationId: conversationId,
                LatencyMs: (int)(DateTime.UtcNow - startedAt).TotalMilliseconds), ct);
        }

        if (insight is null)
        {
            logger.LogInformation("Insight for conversation {ConversationId} came back unreadable; left as it was.", conversationId);
            return;
        }

        conversation.AiIntent = insight.Value.Intent;
        conversation.AiLead = insight.Value.Lead;
        conversation.AiNote = insight.Value.Note;
        conversation.AiInsightAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        try
        {
            var response = new ConversationResponse(
                conversation.Id, conversation.ContactId, conversation.Contact.Name, conversation.Contact.Phone,
                conversation.WabaConnectionId, conversation.WabaConnection.DisplayPhoneNumber,
                conversation.Status, conversation.LastMessageAt, conversation.LastMessageBody,
                conversation.LastMessageDirection, conversation.UnreadCount, conversation.WindowExpiresAt,
                conversation.CreatedAt, conversation.BotState, conversation.BotResumesAt,
                conversation.BotPausedByUserId != null).WithTeamFields(conversation, conversation.Contact);
            await notifier.ConversationUpdatedAsync(conversation.CompanyId, response, ct);
        }
        catch (Exception ex)
        {
            // The tag is saved; the inbox picks it up on its next refresh.
            logger.LogWarning(ex, "Could not push the insight for conversation {ConversationId}.", conversationId);
        }
    }

    /// <summary>
    /// The model's JSON line as an insight, or null when it is missing or not one of the allowed values.
    /// Tolerates code fences and text around the object.
    /// </summary>
    public static (ConversationIntent Intent, LeadTemperature Lead, string? Note)? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = JsonObject().Match(text);
        if (!match.Success) return null;

        try
        {
            using var doc = JsonDocument.Parse(match.Value);
            var root = doc.RootElement;
            var intentRaw = root.TryGetProperty("intent", out var i) ? i.GetString() : null;
            var leadRaw = root.TryGetProperty("lead", out var l) ? l.GetString() : null;
            var noteRaw = root.TryGetProperty("note", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;

            if (!Enum.TryParse<ConversationIntent>(intentRaw, ignoreCase: true, out var intent)
                || !Enum.IsDefined(intent)
                || !Enum.TryParse<LeadTemperature>(leadRaw, ignoreCase: true, out var lead)
                || !Enum.IsDefined(lead))
                return null;

            var note = noteRaw?.Trim().ReplaceLineEndings(" ");
            if (string.IsNullOrEmpty(note)) note = null;
            else if (note.Length > MaxNoteLength) note = note[..(MaxNoteLength - 1)].TrimEnd() + "…";

            return (intent, lead, note);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"\{[^{}]*\}", RegexOptions.Singleline)]
    private static partial Regex JsonObject();
}
