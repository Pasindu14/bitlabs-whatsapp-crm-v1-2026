using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Features.Bot;
using wa_api.Features.ClinicCrm.Dtos;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.ClinicCrm.Controllers;

/// <summary>
/// The platform admin's side of the clinic CRM link: the API address, client ID and secret for ONE company.
/// The company admin never sees these — only the on/off switches on <see cref="ClinicCrmController"/>.
/// <para>
/// A SuperAdmin request carries no tenant, so every call names the company in the route and the service
/// filters on it explicitly.
/// </para>
/// </summary>
[ApiController]
[Route("companies/{companyId:guid}/clinic-crm")]
[Authorize(Roles = "SuperAdmin")]
public class CompanyClinicCrmController(
    IClinicCrmSettingsService settings,
    IBotGate botGate,
    AppDbContext db) : ControllerBase
{
    private string? CorrelationId => HttpContext.Items["CorrelationId"]?.ToString();

    /// <summary>GET /api/v1/companies/{id}/clinic-crm — connection details (never the secret).</summary>
    [HttpGet]
    public async Task<IActionResult> Get(Guid companyId, CancellationToken ct)
    {
        await EnsureCompanyAsync(companyId, ct);
        return Ok(ResponseHelper.Ok(await settings.GetForCompanyAsync(companyId, ct), CorrelationId));
    }

    /// <summary>PUT /api/v1/companies/{id}/clinic-crm — create or update the connection.</summary>
    [HttpPut]
    public async Task<IActionResult> Save(Guid companyId, SaveClinicCrmConnectionRequest request, CancellationToken ct)
    {
        await EnsureCompanyAsync(companyId, ct);
        var result = await settings.SaveConnectionForCompanyAsync(companyId, request, ct);
        botGate.Forget(companyId);
        return Ok(ResponseHelper.Ok(result, CorrelationId));
    }

    /// <summary>POST /api/v1/companies/{id}/clinic-crm/test — token + treatment list. Creates nothing in the CRM.</summary>
    [HttpPost("test")]
    public async Task<IActionResult> Test(Guid companyId, CancellationToken ct)
    {
        await EnsureCompanyAsync(companyId, ct);
        return Ok(ResponseHelper.Ok(await settings.TestForCompanyAsync(companyId, ct), CorrelationId));
    }

    /// <summary>DELETE /api/v1/companies/{id}/clinic-crm — disconnect.</summary>
    [HttpDelete]
    public async Task<IActionResult> Delete(Guid companyId, CancellationToken ct)
    {
        await EnsureCompanyAsync(companyId, ct);
        await settings.DeleteConnectionForCompanyAsync(companyId, ct);
        botGate.Forget(companyId);
        return Ok(ResponseHelper.Ok<object?>(null, CorrelationId));
    }

    private async Task EnsureCompanyAsync(Guid companyId, CancellationToken ct)
    {
        if (!await db.Companies.AnyAsync(c => c.Id == companyId, ct))
            throw new NotFoundException("Company", companyId);
    }
}
