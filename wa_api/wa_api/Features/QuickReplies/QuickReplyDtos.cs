using System.ComponentModel.DataAnnotations;

namespace wa_api.Features.QuickReplies;

public record QuickReplyResponse(Guid Id, string Shortcut, string Body, DateTime UpdatedAt);

/// <summary>Body for POST and PUT /quick-replies. The shortcut may be sent with or without the leading slash.</summary>
public record SaveQuickReplyRequest(
    [Required][MaxLength(33)] string Shortcut,
    [Required][MaxLength(4096)] string Body
);
