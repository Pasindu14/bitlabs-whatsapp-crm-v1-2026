using System.Text.Json.Serialization;
using wa_api.Features.WhatsApp.Entities;

namespace wa_api.Features.Webhooks.Payloads;

/// <summary>
/// Strongly-typed shape of Meta's WhatsApp Cloud API webhook payload. The dispatcher deserializes the
/// raw body straight into this, so snake_case keys are pinned with <c>[JsonPropertyName]</c> (the MVC
/// camelCase policy does not apply to a manual deserialize). Everything is nullable/tolerant — unknown
/// fields are ignored, and a single POST may batch multiple entries/changes across phone numbers.
/// </summary>
public sealed class MetaWebhookEnvelope
{
    [JsonPropertyName("object")] public string? Object { get; set; }
    [JsonPropertyName("entry")] public List<WebhookEntry> Entry { get; set; } = [];
}

public sealed class WebhookEntry
{
    [JsonPropertyName("id")] public string? Id { get; set; }            // WABA id
    [JsonPropertyName("changes")] public List<WebhookChange> Changes { get; set; } = [];
}

public sealed class WebhookChange
{
    [JsonPropertyName("field")] public string? Field { get; set; }      // e.g. "messages", "message_template_status_update"
    [JsonPropertyName("value")] public WebhookValue? Value { get; set; }
}

public sealed class WebhookValue
{
    [JsonPropertyName("messaging_product")] public string? MessagingProduct { get; set; }
    [JsonPropertyName("metadata")] public WebhookMetadata? Metadata { get; set; }

    // ── field = "messages" ──────────────────────────────────────────────────
    [JsonPropertyName("statuses")] public List<WebhookStatus>? Statuses { get; set; }   // outbound delivery status (6.4)
    [JsonPropertyName("messages")] public List<WebhookInboundMessage>? Messages { get; set; } // inbound (Phase 7 stub)
    [JsonPropertyName("contacts")] public List<WebhookContact>? Contacts { get; set; }

    // ── field = "message_template_status_update" ────────────────────────────
    [JsonPropertyName("event")] public string? Event { get; set; }      // APPROVED / REJECTED / PENDING ...
    [JsonPropertyName("message_template_id")] public long? MessageTemplateId { get; set; }
    [JsonPropertyName("message_template_name")] public string? MessageTemplateName { get; set; }
    [JsonPropertyName("message_template_language")] public string? MessageTemplateLanguage { get; set; }
    [JsonPropertyName("reason")] public string? Reason { get; set; }

    // ── field = "template_category_update" (shares the message_template_* ids above) ──
    // Advance notice: correct_category (what it will become) + category_update_timestamp; new_category is
    // then the CURRENT category. Actual change: previous_category + new_category (the one now in effect).
    [JsonPropertyName("previous_category")] public string? PreviousCategory { get; set; }
    [JsonPropertyName("new_category")] public string? NewCategory { get; set; }
    [JsonPropertyName("correct_category")] public string? CorrectCategory { get; set; }
    [JsonPropertyName("category_update_timestamp")] public long? CategoryUpdateTimestamp { get; set; }
}

public sealed class WebhookMetadata
{
    [JsonPropertyName("display_phone_number")] public string? DisplayPhoneNumber { get; set; }
    [JsonPropertyName("phone_number_id")] public string? PhoneNumberId { get; set; }
}

public sealed class WebhookStatus
{
    [JsonPropertyName("id")] public string? Id { get; set; }            // wamid
    [JsonPropertyName("status")] public string? Status { get; set; }    // sent / delivered / read / failed
    [JsonPropertyName("timestamp")] public string? Timestamp { get; set; } // epoch seconds (string)
    [JsonPropertyName("recipient_id")] public string? RecipientId { get; set; }
    [JsonPropertyName("pricing")] public WebhookPricing? Pricing { get; set; }
    [JsonPropertyName("errors")] public List<WebhookError>? Errors { get; set; }
}

public sealed class WebhookPricing
{
    [JsonPropertyName("billable")] public bool? Billable { get; set; }
    [JsonPropertyName("pricing_model")] public string? PricingModel { get; set; }
    [JsonPropertyName("category")] public string? Category { get; set; }
}

public sealed class WebhookError
{
    [JsonPropertyName("code")] public long? Code { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public sealed class WebhookInboundMessage
{
    [JsonPropertyName("from")] public string? From { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }            // wamid
    [JsonPropertyName("timestamp")] public string? Timestamp { get; set; }
    [JsonPropertyName("type")] public string? Type { get; set; }        // "text" | "button" | "interactive" | "image" | ...
    [JsonPropertyName("text")] public WebhookText? Text { get; set; }
    [JsonPropertyName("button")] public WebhookButton? Button { get; set; }            // tap on a template quick-reply button
    [JsonPropertyName("interactive")] public WebhookInteractive? Interactive { get; set; } // reply to an interactive message

    // ── Media messages ───────────────────────────────────────────────────────
    // Meta never sends the bytes inline — each node carries an opaque media `id` that must be resolved to a
    // short-lived signed URL and downloaded with the WABA token (done asynchronously by InboundMediaDownloadJob).
    [JsonPropertyName("image")] public WebhookMedia? Image { get; set; }
    [JsonPropertyName("video")] public WebhookMedia? Video { get; set; }
    [JsonPropertyName("audio")] public WebhookMedia? Audio { get; set; }
    [JsonPropertyName("document")] public WebhookMedia? Document { get; set; }
    [JsonPropertyName("sticker")] public WebhookMedia? Sticker { get; set; }
}

/// <summary>
/// A media node on an inbound message (image / video / audio / document / sticker). Only <see cref="Id"/> and
/// <see cref="MimeType"/> are guaranteed; <see cref="Caption"/> appears on image/video/document, and
/// <see cref="Filename"/> on document.
/// </summary>
public sealed class WebhookMedia
{
    [JsonPropertyName("id")] public string? Id { get; set; }             // Meta media id — resolve → download
    [JsonPropertyName("mime_type")] public string? MimeType { get; set; }
    [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
    [JsonPropertyName("caption")] public string? Caption { get; set; }   // image / video / document
    [JsonPropertyName("filename")] public string? Filename { get; set; } // document
    [JsonPropertyName("voice")] public bool? Voice { get; set; }         // audio: true when a voice note
}

public sealed class WebhookText
{
    [JsonPropertyName("body")] public string? Body { get; set; }
}

public sealed class WebhookButton
{
    [JsonPropertyName("text")] public string? Text { get; set; }        // the button's display label, e.g. "Stop"
    [JsonPropertyName("payload")] public string? Payload { get; set; }  // dev-defined payload (if set at send time)
}

public sealed class WebhookInteractive
{
    [JsonPropertyName("type")] public string? Type { get; set; }        // "button_reply" | "list_reply"
    [JsonPropertyName("button_reply")] public WebhookButtonReply? ButtonReply { get; set; }
    [JsonPropertyName("list_reply")] public WebhookButtonReply? ListReply { get; set; }
}

public sealed class WebhookButtonReply
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
}

public sealed class WebhookContact
{
    [JsonPropertyName("wa_id")] public string? WaId { get; set; }
    [JsonPropertyName("profile")] public WebhookContactProfile? Profile { get; set; }
}

public sealed class WebhookContactProfile
{
    [JsonPropertyName("name")] public string? Name { get; set; }
}

/// <summary>
/// Per-change context handed to each handler: the change itself plus the resolved owning connection
/// (and thus company). <see cref="Connection"/> is null for events that don't carry a phone_number_id
/// (e.g. template status) or for an un-onboarded number.
/// </summary>
public sealed class WebhookContext
{
    public required string Field { get; init; }
    public required WebhookChange Change { get; init; }
    public WabaConnection? Connection { get; init; }
    public Guid? CompanyId => Connection?.CompanyId;
}
