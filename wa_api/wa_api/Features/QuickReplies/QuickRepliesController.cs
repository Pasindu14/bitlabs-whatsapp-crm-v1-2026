using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using wa_api.Common.Errors;

namespace wa_api.Features.QuickReplies;

/// <summary>
/// Saved replies for the inbox composer. Everyone who works the inbox can read them; only a CompanyAdmin
/// can change them, so one agent can't rewrite the price list everyone else sends.
/// </summary>
[ApiController]
[Route("quick-replies")]
[Authorize(Roles = "CompanyAdmin,Agent")]
public class QuickRepliesController(IQuickReplyService service) : ControllerBase
{
    private string? CorrelationId => HttpContext.Items["CorrelationId"]?.ToString();

    /// <summary>GET /api/v1/quick-replies — all of the company's saved replies, by shortcut.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct)
        => Ok(ResponseHelper.Ok(await service.GetAllAsync(ct), CorrelationId));

    /// <summary>POST /api/v1/quick-replies — add one. 409 when the shortcut is taken.</summary>
    [HttpPost]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> Create(SaveQuickReplyRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ResponseHelper.Created(result, CorrelationId));
    }

    /// <summary>PUT /api/v1/quick-replies/{id} — change the shortcut or text.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> Update(Guid id, SaveQuickReplyRequest request, CancellationToken ct)
        => Ok(ResponseHelper.Ok(await service.UpdateAsync(id, request, ct), CorrelationId));

    /// <summary>DELETE /api/v1/quick-replies/{id} — remove it. Idempotent.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return Ok(ResponseHelper.Ok<object?>(null, CorrelationId));
    }
}
