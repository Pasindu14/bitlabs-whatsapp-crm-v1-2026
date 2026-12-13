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
    /// <summary>Meta's plain-English reason and fix for a rejected template (alongside the <c>reason</c> code).</summary>
    [JsonPropertyName("rejection_info")] public WebhookRejectionInfo? RejectionInfo { get; set; }

    // ── field = "template_category_update" (shares the message_template_* ids above) ──
    // Advance notice: correct_category (what it will become) + category_update_timestamp; new_category is
    // then the CURRENT category. Actual change: previous_category + new_category (the one now in effect).
    [JsonPropertyName("previous_category")] public string? PreviousCategory { get; set; }
    [JsonPropertyName("new_category")] public string? NewCategory { get; set; }
    [JsonPropertyName("correct_category")] public string? CorrectCategory { get; set; }
    [JsonPropertyName("category_update_timestamp")] public long? CategoryUpdateTimestamp { get; set; }

    // ── Coexistence (number shared with the WhatsApp Business app) ──────────
    // field = "smb_message_echoes": what the business sent from the phone app. Same shape as an inbound
    // message plus `to`; customer names ride in `contacts` above.
    [JsonPropertyName("message_echoes")] public List<WebhookInboundMessage>? MessageEchoes { get; set; }

    // field = "history": the one-time chat-history import, in chunks.
    [JsonPropertyName("history")] public List<WebhookHistoryChunk>? History { get; set; }

    // field = "smb_app_state_sync": the one-time contacts import, then live contact edits.
    [JsonPropertyName("state_sync")] public List<WebhookStateSyncItem>? StateSync { get; set; }

    // ── field = "account_update" (`event` above carries e.g. PARTNER_REMOVED) ──
    [JsonPropertyName("waba_info")] public WebhookWabaInfo? WabaInfo { get; set; }
    [JsonPropertyName("disconnection_info")] public WebhookDisconnectionInfo? DisconnectionInfo { get; set; }
}

public sealed class WebhookHistoryChunk
{
    [JsonPropertyName("metadata")] public WebhookHistoryMetadata? Metadata { get; set; }
    [JsonPropertyName("threads")] public List<WebhookHistoryThread>? Threads { get; set; }
    /// <summary>Present instead of threads when the business declined sharing (code 2593109).</summary>
    [JsonPropertyName("errors")] public List<WebhookError>? Errors { get; set; }
}

public sealed class WebhookHistoryMetadata
{
    /// <summary>0 = last day, 1 = days 1–90, 2 = days 90–180.</summary>
    [JsonPropertyName("phase")] public int? Phase { get; set; }
    /// <summary>Chunks can arrive out of order; this is their position.</summary>
    [JsonPropertyName("chunk_order")] public int? ChunkOrder { get; set; }
    /// <summary>0–100; 100 means the whole import is complete.</summary>
    [JsonPropertyName("progress")] public int? Progress { get; set; }
}

public sealed class WebhookHistoryThread
{
    /// <summary>The customer's phone number (may be omitted; then see <see cref="Context"/>).</summary>
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("context")] public WebhookHistoryThreadContext? Context { get; set; }
    [JsonPropertyName("messages")] public List<WebhookInboundMessage>? Messages { get; set; }
}

public sealed class WebhookHistoryThreadContext
{
    [JsonPropertyName("wa_id")] public string? WaId { get; set; }
    [JsonPropertyName("user_id")] public string? UserId { get; set; }
    [JsonPropertyName("username")] public string? Username { get; set; }
}

public sealed class WebhookHistoryContext
{
    /// <summary>DELIVERED / ERROR / PENDING / PLAYED / READ / SENT.</summary>
    [JsonPropertyName("status")] public string? Status { get; set; }
}

public sealed class WebhookStateSyncItem
{
    [JsonPropertyName("type")] public string? Type { get; set; }          // "contact"
    [JsonPropertyName("contact")] public WebhookStateSyncContact? Contact { get; set; }
    [JsonPropertyName("action")] public string? Action { get; set; }      // "add" (added or edited) | "remove"
}

public sealed class WebhookStateSyncContact
{
    [JsonPropertyName("full_name")] public string? FullName { get; set; }
    [JsonPropertyName("first_name")] public string? FirstName { get; set; }
    [JsonPropertyName("phone_number")] public string? PhoneNumber { get; set; }
    [JsonPropertyName("user_id")] public string? UserId { get; set; }
}

public sealed class WebhookRejectionInfo
{
    [JsonPropertyName("reason")] public string? Reason { get; set; }
    [JsonPropertyName("recommendation")] public string? Recommendation { get; set; }
}

public sealed class WebhookWabaInfo
{
    [JsonPropertyName("waba_id")] public string? WabaId { get; set; }
    [JsonPropertyName("owner_business_id")] public string? OwnerBusinessId { get; set; }
}

public sealed class WebhookDisconnectionInfo
{
    /// <summary>ACCOUNT_DISCONNECTED, BUSINESS_DOWNGRADE, CHANGE_NUMBER, COMPANION_INACTIVITY, PRIMARY_INACTIVITY, USER_RE_REGISTERED.</summary>
    [JsonPropertyName("reason")] public string? Reason { get; set; }
    [JsonPropertyName("initiated_by")] public string? InitiatedBy { get; set; }   // USER | SYSTEM
}

/// <summary>Target of an echoed delete (<c>revoke</c>) or edit (<c>edit</c>) from the WhatsApp Business app.</summary>
public sealed class WebhookMessageRef
{
    [JsonPropertyName("original_message_id")] public string? OriginalMessageId { get; set; }
    [JsonPropertyName("message")] public WebhookInboundMessage? Message { get; set; }   // edit: the new content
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
    [JsonPropertyName("to")] public string? To { get; set; }            // echoes: the customer's number
    /// <summary>History: present when the CUSTOMER sent it (business-sent history messages have none).</summary>
    [JsonPropertyName("from_user_id")] public string? FromUserId { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }            // wamid
    [JsonPropertyName("timestamp")] public string? Timestamp { get; set; }
    [JsonPropertyName("type")] public string? Type { get; set; }        // "text" | "button" | "interactive" | "image" | ...
    [JsonPropertyName("text")] public WebhookText? Text { get; set; }
    [JsonPropertyName("button")] public WebhookButton? Button { get; set; }            // tap on a template quick-reply button
    [JsonPropertyName("interactive")] public WebhookInteractive? Interactive { get; set; } // reply to an interactive message
    /// <summary>Present on the first message after the customer tapped a Click-to-WhatsApp ad or boosted post.</summary>
    [JsonPropertyName("referral")] public WebhookReferral? Referral { get; set; }

    // ── Media messages ───────────────────────────────────────────────────────
    // Meta never sends the bytes inline — each node carries an opaque media `id` that must be resolved to a
    // short-lived signed URL and downloaded with the WABA token (done asynchronously by InboundMediaDownloadJob).
    [JsonPropertyName("image")] public WebhookMedia? Image { get; set; }
    [JsonPropertyName("video")] public WebhookMedia? Video { get; set; }
    [JsonPropertyName("audio")] public WebhookMedia? Audio { get; set; }
    [JsonPropertyName("document")] public WebhookMedia? Document { get; set; }
    [JsonPropertyName("sticker")] public WebhookMedia? Sticker { get; set; }

    // ── Coexistence only ─────────────────────────────────────────────────────
    [JsonPropertyName("history_context")] public WebhookHistoryContext? HistoryContext { get; set; }
    [JsonPropertyName("revoke")] public WebhookMessageRef? Revoke { get; set; }   // echo: deleted on the phone
    [JsonPropertyName("edit")] public WebhookMessageRef? Edit { get; set; }       // echo: edited on the phone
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

/// <summary>
/// Click-to-WhatsApp attribution Meta adds to an inbound message. Every field is optional in practice — a boosted
/// post has no headline, and older payloads lack <c>ctwa_clid</c>.
/// </summary>
public sealed class WebhookReferral
{
    [JsonPropertyName("source_url")] public string? SourceUrl { get; set; }
    [JsonPropertyName("source_id")] public string? SourceId { get; set; }
    [JsonPropertyName("source_type")] public string? SourceType { get; set; }   // "ad" | "post"
    [JsonPropertyName("headline")] public string? Headline { get; set; }
    [JsonPropertyName("body")] public string? Body { get; set; }
    [JsonPropertyName("ctwa_clid")] public string? CtwaClid { get; set; }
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
    /// <summary><c>entry[].id</c> — usually the WABA id; used by WABA-level events with no phone number.</summary>
    public string? EntryId { get; init; }
    public Guid? CompanyId => Connection?.CompanyId;
}
