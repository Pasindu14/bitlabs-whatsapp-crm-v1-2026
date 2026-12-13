using wa_api.Features.Contacts.Entities;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Messages.Entities;

namespace wa_api.Features.Conversations.Dtos;

/// <summary>
/// Inbox list / thread-header projection of a <see cref="Conversation"/> with its denormalized snapshot.
/// All <see cref="DateTime"/> values are UTC; the client renders them in the viewer's local zone.
/// </summary>
public record ConversationResponse(
    Guid Id,
    Guid ContactId,
    string ContactName,
    string ContactPhone,
    Guid WabaConnectionId,
    string DisplayPhoneNumber,
    ConversationStatus Status,
    DateTime LastMessageAt,
    string? LastMessageBody,
    MessageDirection LastMessageDirection,
    int UnreadCount,
    DateTime? WindowExpiresAt,
    DateTime CreatedAt,
    /// <summary>Whether the bot is answering this thread, so the composer can say who has it.</summary>
    ConversationBotState BotState,
    /// <summary>When the bot takes the thread back on its own. Null means manual hand-back only.</summary>
    DateTime? BotResumesAt,
    /// <summary>
    /// True when a person paused the bot here, false when the bot handed the thread over itself (or it is
    /// not paused). Lets the inbox say "the bot passed this to the team" instead of "you're handling it".
    /// </summary>
    bool BotPausedByAgent = false,
    /// <summary>The team member who owns this chat; null when unassigned. The client resolves the name.</summary>
    Guid? AssignedUserId = null,
    /// <summary>
    /// The contact's labels. Null (not empty) on a realtime push that didn't load them — the client keeps what
    /// it has rather than wiping the chips until the next list fetch.
    /// </summary>
    IReadOnlyList<string>? Tags = null,
    /// <summary>The Meta ad or post this chat came from, when it did.</summary>
    ConversationAdSource? Ad = null,
    /// <summary>The AI's read of what the customer wants and how hot the lead is. Null until first read.</summary>
    ConversationInsight? Insight = null
);

/// <summary>What the customer is after and how ready they are, as the AI read the chat.</summary>
public record ConversationInsight(ConversationIntent? Intent, LeadTemperature? Lead, string? Note, DateTime? At)
{
    public static ConversationInsight? From(Conversation c) =>
        c.AiInsightAt is null ? null : new ConversationInsight(c.AiIntent, c.AiLead, c.AiNote, c.AiInsightAt);
}

/// <summary>Click-to-WhatsApp attribution shown on a chat that started from an ad.</summary>
public record ConversationAdSource(string? SourceType, string? SourceId, string? Headline, string? SourceUrl, DateTime? ReferredAt)
{
    public static ConversationAdSource? From(Conversation c) =>
        c.AdSourceId is null && c.AdHeadline is null
            ? null
            : new ConversationAdSource(c.AdSourceType, c.AdSourceId, c.AdHeadline, c.AdSourceUrl, c.AdReferredAt);
}

public static class ConversationResponseExtensions
{
    /// <summary>
    /// Adds the team-inbox fields (owner, tags, ad source) to a snapshot built from loaded entities, so every
    /// realtime push carries them. <paramref name="contact"/> may be null where it wasn't loaded; tags then
    /// stay null and the client keeps its current ones.
    /// </summary>
    public static ConversationResponse WithTeamFields(this ConversationResponse r, Conversation c, Contact? contact) =>
        r with
        {
            AssignedUserId = c.AssignedUserId, Tags = contact?.Tags, Ad = ConversationAdSource.From(c),
            Insight = ConversationInsight.From(c),
        };
}
