using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using wa_api.Common.Errors;
using wa_api.Common.Subscriptions;
using wa_api.Features.Conversations.Dtos;
using wa_api.Infrastructure.Caching;

namespace wa_api.Features.Conversations.Controllers;

[ApiController]
[Route("conversations")]
// Agents work the inbox (the Agent role is defined as "operates within a company: chats, contacts"), so the
// whole thread plane — list/view/reply/mark-read — is open to CompanyAdmin AND Agent (L10). Tenant isolation
// still holds: agents are company-scoped, so the global query filter limits them to their own company's rows.
[Authorize(Roles = "CompanyAdmin,Agent")]
public class ConversationsController(IConversationService service, IIdempotencyService idempotency) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private string? CorrelationId => HttpContext.Items["CorrelationId"]?.ToString();

    /// <summary>GET /api/v1/conversations — paged, searchable inbox for the caller's company.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? assigned = null,
        [FromQuery] string? tag = null,
        [FromQuery] bool fromAds = false,
        CancellationToken ct = default)
    {
        var filter = new ConversationListFilter(assigned, tag, fromAds);
        var (items, total) = await service.GetPagedAsync(page, pageSize, search, filter, ct);
        return Ok(ResponseHelper.Paged(items, page, pageSize, total, CorrelationId));
    }

    /// <summary>GET /api/v1/conversations/assignees — team members a chat can be given to.</summary>
    [HttpGet("assignees")]
    public async Task<IActionResult> GetAssignees(CancellationToken ct)
        => Ok(ResponseHelper.Ok(await service.GetAssigneesAsync(ct), CorrelationId));

    /// <summary>GET /api/v1/conversations/tags — every tag in use in the company.</summary>
    [HttpGet("tags")]
    public async Task<IActionResult> GetTags(CancellationToken ct)
        => Ok(ResponseHelper.Ok(await service.GetTagsAsync(ct), CorrelationId));

    /// <summary>PUT /api/v1/conversations/{id}/assignee — assign to a team member, or unassign with null.</summary>
    [HttpPut("{id:guid}/assignee")]
    public async Task<IActionResult> Assign(Guid id, AssignConversationRequest request, CancellationToken ct)
        => Ok(ResponseHelper.Ok(await service.AssignAsync(id, request.UserId, ct), CorrelationId));

    /// <summary>PUT /api/v1/conversations/{id}/tags — replace the contact's tags.</summary>
    [HttpPut("{id:guid}/tags")]
    public async Task<IActionResult> SetTags(Guid id, SetConversationTagsRequest request, CancellationToken ct)
        => Ok(ResponseHelper.Ok(await service.SetTagsAsync(id, request.Tags, ct), CorrelationId));

    /// <summary>GET /api/v1/conversations/{id} — a single conversation (404 if not visible).</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await service.GetByIdAsync(id, ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>GET /api/v1/conversations/{id}/messages — paged thread history (newest-first).</summary>
    [HttpGet("{id:guid}/messages")]
    public async Task<IActionResult> GetMessages(
        Guid id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30,
        CancellationToken ct = default)
    {
        var (items, total) = await service.GetMessagesAsync(id, page, pageSize, ct);
        return Ok(ResponseHelper.Paged(items, page, pageSize, total, CorrelationId));
    }

    /// <summary>
    /// POST /api/v1/conversations — start (or reuse) a conversation with a contact and send the first
    /// message. Gated by an active subscription; the quota check is left to the meter because this endpoint
    /// can REUSE an existing thread whose 24-hour window is still open, and that send is free. A genuine
    /// cold-contact start still consumes a credit and so still fails with QUOTA_EXCEEDED at the ceiling.
    /// Returns the conversation so the client can open the thread. A closed-window send failure is recorded
    /// on the message (shown in the thread), not surfaced as an error.
    /// </summary>
    [HttpPost]
    [RequireActiveSubscription(SkipQuotaCheck = true)]
    public async Task<IActionResult> Start(StartConversationRequest request, CancellationToken ct)
    {
        var result = await service.StartConversationAsync(
            request.ContactId, request.WabaConnectionId, request.Body, request.TemplateId, request.TemplateVariables, ct);
        return StatusCode(StatusCodes.Status201Created, ResponseHelper.Created(result, CorrelationId));
    }

    /// <summary>
    /// POST /api/v1/conversations/{id}/messages — reply in a conversation.
    /// Gated by an active subscription, but NOT by the quota: a reply here only happens inside the open
    /// 24-hour customer-service window, which is free, so an exhausted balance must not block it.
    /// Supports at-most-once delivery via the optional <c>Idempotency-Key</c> header (a client-generated
    /// UUID), remembered for 24 hours.
    /// </summary>
    [HttpPost("{id:guid}/messages")]
    [RequireActiveSubscription(SkipQuotaCheck = true)]
    public async Task<IActionResult> SendMessage(Guid id, SendConversationMessageRequest request, CancellationToken ct)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();

        if (idempotencyKey is not null)
        {
            var cached = await idempotency.GetAsync($"conv:send:{id}:{idempotencyKey}", ct);
            if (cached is not null)
                return new ContentResult
                {
                    Content = cached.ResponseJson,
                    ContentType = "application/json",
                    StatusCode = cached.StatusCode
                };
        }

        var result = await service.SendMessageAsync(id, request.Body, ct);
        var envelope = ResponseHelper.Created(result, CorrelationId);

        if (idempotencyKey is not null)
        {
            var json = JsonSerializer.Serialize(envelope, JsonOpts);
            await idempotency.StoreAsync($"conv:send:{id}:{idempotencyKey}", StatusCodes.Status201Created, json, ct);
        }

        return StatusCode(StatusCodes.Status201Created, envelope);
    }

    /// <summary>
    /// POST /api/v1/conversations/{id}/messages/media — send an image, audio file, video or document
    /// (multipart: <c>file</c> + optional <c>caption</c>). Same gate as a text reply: free inside the open
    /// 24-hour window, so an exhausted quota must not block it. Type and size are validated in the service.
    /// </summary>
    [HttpPost("{id:guid}/messages/media")]
    [RequireActiveSubscription(SkipQuotaCheck = true)]
    [RequestSizeLimit(100L * 1024 * 1024)]
    public async Task<IActionResult> SendMedia(
        Guid id, IFormFile file, [FromForm] string? caption, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            throw new BusinessRuleException("MEDIA_EMPTY", "Choose a file to send.");

        using var ms = new MemoryStream((int)Math.Min(file.Length, int.MaxValue));
        await file.CopyToAsync(ms, ct);

        var result = await service.SendMediaAsync(id, ms.ToArray(), file.FileName, file.ContentType, caption, ct);
        return StatusCode(StatusCodes.Status201Created, ResponseHelper.Created(result, CorrelationId));
    }

    /// <summary>POST /api/v1/conversations/{id}/read — clear the unread count (agent opened the thread).</summary>
    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        await service.MarkReadAsync(id, ct);
        return Ok(ResponseHelper.Ok(new { id }, CorrelationId));
    }

    /// <summary>
    /// POST /api/v1/conversations/{id}/bot/pause — take the thread off the bot.
    /// <para>
    /// Replying by hand pauses it automatically, so this is for taking over BEFORE saying anything, or
    /// for parking a thread indefinitely (omit <c>resumeAfterMinutes</c>).
    /// </para>
    /// </summary>
    [HttpPost("{id:guid}/bot/pause")]
    public async Task<IActionResult> PauseBot(
        Guid id, [FromBody] PauseBotRequest? request, CancellationToken ct)
    {
        var result = await service.SetBotStateAsync(id, paused: true, request?.ResumeAfterMinutes, ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>POST /api/v1/conversations/{id}/bot/resume — hand the thread back to the bot.</summary>
    [HttpPost("{id:guid}/bot/resume")]
    public async Task<IActionResult> ResumeBot(Guid id, CancellationToken ct)
    {
        var result = await service.SetBotStateAsync(id, paused: false, null, ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>
    /// DELETE /api/v1/conversations/{id}/messages/{messageId} — "delete for me": hides the message from
    /// this company's inbox + history. It does NOT unsend it on the customer's phone (WhatsApp's Cloud API
    /// has no revoke). Idempotent; 404 when the message isn't in the conversation.
    /// </summary>
    [HttpDelete("{id:guid}/messages/{messageId:guid}")]
    public async Task<IActionResult> DeleteMessage(Guid id, Guid messageId, CancellationToken ct)
    {
        await service.DeleteMessageForMeAsync(id, messageId, ct);
        return Ok(ResponseHelper.Ok(new { id, messageId }, CorrelationId));
    }
}
