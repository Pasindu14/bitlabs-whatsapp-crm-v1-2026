using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using wa_api.Common.Errors;
using wa_api.Common.Tenancy;
using wa_api.Features.Billing;
using wa_api.Features.Billing.Dtos;
using wa_api.Infrastructure.Persistence;
using wa_api.Infrastructure.Stripe;

namespace wa_api.Features.Subscriptions.Controllers;

/// <summary>
/// Tenant-facing subscription endpoints. <c>CompanyId</c> always comes from the JWT —
/// never from the client. Billing actions (checkout, portal) are restricted to
/// <c>CompanyAdmin</c> role; read endpoints are open to any authenticated company user.
/// </summary>
[ApiController]
[Route("my-subscription")]
[Authorize]
public class MySubscriptionController(
    ISubscriptionService service,
    IInvoiceService invoiceService,
    IStripeService stripeService,
    IBillingCheckoutService billing,
    AppDbContext db,
    ITenantContext tenant) : ControllerBase
{
    private string? CorrelationId => HttpContext.Items["CorrelationId"]?.ToString();

    /// <summary>GET /api/v1/my-subscription — active plan + usage (empty shape if none).</summary>
    [HttpGet]
    public async Task<IActionResult> GetMine(CancellationToken ct)
    {
        var result = await service.GetMineAsync(ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>GET /api/v1/my-subscription/invoices — invoice history for the calling company.</summary>
    [HttpGet("invoices")]
    public async Task<IActionResult> GetInvoices(CancellationToken ct)
    {
        var result = await invoiceService.GetForCallerAsync(ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>
    /// GET /api/v1/my-subscription/subscription-history — every plan period this
    /// company was given or paid for, newest first.
    /// </summary>
    [HttpGet("subscription-history")]
    public async Task<IActionResult> GetSubscriptionHistory(CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId)
            throw new AuthorizationException("subscription-history");

        var result = await service.GetSubscriptionHistoryAsync(companyId, ct);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>GET /api/v1/my-subscription/available-plans — plans this company can buy by card.</summary>
    [HttpGet("available-plans")]
    public async Task<IActionResult> GetAvailablePlans(CancellationToken ct) =>
        Ok(ResponseHelper.Ok(await billing.GetPlansAsync(CompanyId, ct), CorrelationId));

    /// <summary>GET /api/v1/my-subscription/available-top-ups — one-time message top-ups; empty without a running plan.</summary>
    [HttpGet("available-top-ups")]
    public async Task<IActionResult> GetAvailableTopUps(CancellationToken ct) =>
        Ok(ResponseHelper.Ok(await billing.GetTopUpsAsync(CompanyId, ct), CorrelationId));

    /// <summary>POST /api/v1/my-subscription/checkout — records consent, returns Stripe's page for a renewing plan.</summary>
    [HttpPost("checkout")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> CreateCheckout([FromBody] CheckoutRequest request, CancellationToken ct) =>
        Ok(ResponseHelper.Ok(new CheckoutSessionResponse(await billing.StartPlanAsync(CompanyId, UserId, request, ct)), CorrelationId));

    /// <summary>POST /api/v1/my-subscription/top-up-checkout — records consent, returns Stripe's page for a top-up.</summary>
    [HttpPost("top-up-checkout")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> CreateTopUpCheckout([FromBody] CheckoutRequest request, CancellationToken ct) =>
        Ok(ResponseHelper.Ok(new CheckoutSessionResponse(await billing.StartTopUpAsync(CompanyId, UserId, request, ct)), CorrelationId));

    /// <summary>POST /api/v1/my-subscription/cancel-renewal — no more charges; the plan runs until the paid period ends.</summary>
    [HttpPost("cancel-renewal")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> CancelRenewal(CancellationToken ct)
    {
        await billing.CancelRenewalAsync(CompanyId, ct);
        return Ok(ResponseHelper.Ok(await service.GetMineAsync(ct), CorrelationId));
    }

    /// <summary>POST /api/v1/my-subscription/resume-renewal — undoes cancel-renewal before the period ends.</summary>
    [HttpPost("resume-renewal")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> ResumeRenewal(CancellationToken ct)
    {
        await billing.ResumeRenewalAsync(CompanyId, ct);
        return Ok(ResponseHelper.Ok(await service.GetMineAsync(ct), CorrelationId));
    }

    /// <summary>POST /api/v1/my-subscription/portal — Stripe's own page, where the customer can change their card.</summary>
    [HttpPost("portal")]
    [Authorize(Roles = "CompanyAdmin")]
    public async Task<IActionResult> CreatePortal(CancellationToken ct)
    {
        var company = await db.Companies.FindAsync([CompanyId], ct)
            ?? throw new NotFoundException("Company", CompanyId);

        if (string.IsNullOrWhiteSpace(company.StripeCustomerId))
            throw new BusinessRuleException("NO_CARD_SUBSCRIPTION", "You have no plan paid by card.");

        var url = await stripeService.CreatePortalSessionAsync(company.StripeCustomerId, ct);
        return Ok(ResponseHelper.Ok(new PortalSessionResponse(url), CorrelationId));
    }

    private Guid CompanyId => tenant.CompanyId ?? throw new AuthorizationException("billing");

    private Guid UserId =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id)
            ? id
            : throw new AuthorizationException("billing");
}
