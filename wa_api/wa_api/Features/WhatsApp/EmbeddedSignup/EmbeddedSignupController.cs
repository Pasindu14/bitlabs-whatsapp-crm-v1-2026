using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using wa_api.Common.Errors;

namespace wa_api.Features.WhatsApp.EmbeddedSignup;

/// <summary>
/// Self-serve WhatsApp onboarding through Meta's Embedded Signup (PRD 4.2b). A CompanyAdmin connects their own
/// number; a SuperAdmin can do it on a company's behalf.
/// </summary>
[ApiController]
[Route("embedded-signup")]   // → /api/v1/embedded-signup
[Authorize(Roles = "CompanyAdmin,SuperAdmin")]
public sealed class EmbeddedSignupController(IEmbeddedSignupService service) : ControllerBase
{
    private string? CorrelationId => HttpContext.Items["CorrelationId"]?.ToString();

    /// <summary>GET /api/v1/embedded-signup/config — app id + config id for the popup (no secrets).</summary>
    [HttpGet("config")]
    public IActionResult GetConfig() => Ok(ResponseHelper.Ok(service.GetConfig(), CorrelationId));

    /// <summary>POST /api/v1/embedded-signup/complete — finish onboarding with the popup's code and asset ids.</summary>
    [HttpPost("complete")]
    public async Task<IActionResult> Complete(CompleteEmbeddedSignupRequest request, CancellationToken ct)
    {
        var result = await service.CompleteAsync(request, ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }
}
