using System.ComponentModel.DataAnnotations;

namespace wa_api.Features.Conversations.Dtos;

/// <summary>Body for PUT /conversations/{id}/assignee. A null <see cref="UserId"/> unassigns the chat.</summary>
public record AssignConversationRequest(Guid? UserId);

/// <summary>Body for PUT /conversations/{id}/tags — the contact's full tag set (replaces, not appends).</summary>
public record SetConversationTagsRequest([Required] List<string> Tags);

/// <summary>A team member a chat can be assigned to.</summary>
public record AssigneeResponse(Guid Id, string FullName, string Role, bool IsActive);

/// <summary>Inbox list filters. All optional; combined with AND.</summary>
public record ConversationListFilter(
    /// <summary>"me", "unassigned", or a user id.</summary>
    string? Assigned = null,
    /// <summary>Only chats whose contact carries this tag (case-insensitive).</summary>
    string? Tag = null,
    /// <summary>Only chats that came from a Click-to-WhatsApp ad or boosted post.</summary>
    bool FromAds = false);
