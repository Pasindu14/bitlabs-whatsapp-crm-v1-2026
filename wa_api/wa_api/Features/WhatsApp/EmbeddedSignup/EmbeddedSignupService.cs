using System.Security.Cryptography;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using wa_api.Common.Errors;
using wa_api.Common.Tenancy;
using wa_api.Features.WhatsApp.Dtos;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.WhatsApp.EmbeddedSignup;

public interface IEmbeddedSignupService
{
    EmbeddedSignupConfigResponse GetConfig();

    /// <summary>
    /// Finishes a self-serve onboarding (PRD 4.2b): exchange the code, verify the assets, subscribe webhooks,
    /// register the number (unless coexistence), then create or refresh the company's <see cref="WabaConnection"/>.
    /// </summary>
    Task<WabaConnectionResponse> CompleteAsync(CompleteEmbeddedSignupRequest request, CancellationToken ct = default);
}

public sealed class EmbeddedSignupService(
    AppDbContext db,
    ITenantContext tenant,
    IEmbeddedSignupClient meta,
    IMetaCredentialValidator validator,
    IBackgroundJobClient jobs,
    IOptions<MetaOptions> options,
    ILogger<EmbeddedSignupService> logger) : IEmbeddedSignupService
{
    public EmbeddedSignupConfigResponse GetConfig()
    {
        var o = options.Value;
        // The app secret never leaves the server; app id and config id are public by design (they're in the page).
        return o.IsEmbeddedSignupConfigured
            ? new EmbeddedSignupConfigResponse(true, o.AppId, o.ConfigId, o.GraphApiVersion)
            : new EmbeddedSignupConfigResponse(false, null, null, o.GraphApiVersion);
    }

    public async Task<WabaConnectionResponse> CompleteAsync(CompleteEmbeddedSignupRequest request, CancellationToken ct = default)
    {
        if (!options.Value.IsEmbeddedSignupConfigured)
            throw new BusinessRuleException("ES_NOT_CONFIGURED", "Self-serve WhatsApp connection isn't switched on yet.");

        var companyId = ResolveCompanyId(request);
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct)
            ?? throw new NotFoundException("Company", companyId);

        var phoneNumberId = request.PhoneNumberId.Trim();
        var wabaId = request.WabaId.Trim();

        // A number can belong to one company only. Checked BEFORE the code exchange's side effects
        // (subscribe/register), and via a projection so an undecryptable row can't break the check.
        var owner = await db.WabaConnections.IgnoreQueryFilters()
            .Where(w => w.PhoneNumberId == phoneNumberId)
            .Select(w => new { w.Id, w.CompanyId })
            .FirstOrDefaultAsync(ct);
        if (owner is not null && owner.CompanyId != companyId)
            throw new ConflictException("WABA_PHONE_NUMBER_DUPLICATE",
                "This WhatsApp number is already connected to another company in Growchat.");

        // 1. The code is single-use and short-lived, so it goes first.
        var token = await meta.ExchangeCodeAsync(request.Code.Trim(), ct);

        // 2. Never trust ids from the browser: prove the token can see this WABA and that it owns the number.
        await validator.ValidateAsync(phoneNumberId, wabaId, token, ct);
        var info = await meta.GetPhoneNumberAsync(phoneNumberId, token, ct);

        // Meta's own flag wins: a number still on the WhatsApp Business app is coexistence even if the
        // browser missed the FINISH_WHATSAPP_BUSINESS_APP_ONBOARDING event.
        var isCoexistence = request.IsCoexistence || info.IsOnBizApp == true;

        // 3. Webhooks for this WABA → our app.
        await meta.SubscribeAppAsync(wabaId, token, ct);

        var conn = owner is null
            ? null
            : await db.WabaConnections.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == owner.Id, ct);

        // 4. Register with Cloud API — unless it already is: coexistence numbers (registered by the Business app)
        //    and numbers already on Cloud API (e.g. connected manually before). Re-registering one of those with a
        //    new PIN fails with a two-step-verification mismatch (133005) and gains nothing.
        var alreadyOnCloudApi = string.Equals(info.PlatformType, "CLOUD_API", StringComparison.OrdinalIgnoreCase);
        string? pin = null;
        if (!isCoexistence && !alreadyOnCloudApi)
        {
            pin = conn?.RegistrationPin is { Length: 6 } existingPin
                ? existingPin
                : RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            await meta.RegisterAsync(phoneNumberId, pin, token, ct);
        }

        // 5. Create or refresh the connection.
        if (conn is null)
        {
            conn = new WabaConnection { CompanyId = companyId, PhoneNumberId = phoneNumberId };
            db.WabaConnections.Add(conn);
        }

        conn.WabaId = wabaId;
        conn.BusinessId = request.BusinessId?.Trim();
        conn.DisplayPhoneNumber = info.DisplayPhoneNumber ?? conn.DisplayPhoneNumber;
        conn.QualityRating = info.QualityRating ?? conn.QualityRating;
        conn.EncryptedAccessToken = token;
        // Meta signs this WABA's webhooks with the Tech Provider app's secret; storing it on the row lets the
        // webhook path verify per connection, exactly like a manual connection with its own app.
        conn.AppSecret = options.Value.AppSecret!;
        conn.Source = WabaConnectionSource.EmbeddedSignup;
        conn.IsCoexistence = isCoexistence;
        conn.RegistrationPin = pin ?? conn.RegistrationPin;
        conn.Status = WabaConnectionStatus.Connected;
        conn.HealthCheckErrorMessage = null;
        conn.IsActive = true;

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Embedded Signup: company {CompanyId} connected phone {PhoneNumberId} (WABA {WabaId}, coexistence={Coexistence}).",
            companyId, phoneNumberId, wabaId, isCoexistence);

        // 6. Meta allows the coexistence contacts/history sync only within 24h of onboarding — start it now.
        if (isCoexistence && (conn.ContactsSyncStatus == CoexistenceSyncStatus.NotStarted
                              || conn.HistorySyncStatus == CoexistenceSyncStatus.NotStarted))
        {
            var connectionId = conn.Id;
            jobs.Enqueue<CoexistenceSyncJob>(j => j.RunAsync(connectionId, CancellationToken.None));
        }

        return new WabaConnectionResponse(
            conn.Id, conn.CompanyId, company.Name, conn.PhoneNumberId, conn.WabaId, conn.DisplayPhoneNumber,
            conn.Status, true, conn.IsActive, conn.CreatedAt, conn.LastHealthCheckAt, conn.HealthCheckErrorMessage,
            conn.QualityRating, conn.MessagingTier, 0, conn.Source, conn.IsCoexistence,
            conn.ContactsSyncStatus, conn.HistorySyncStatus);
    }

    /// <summary>CompanyAdmin: always their own company (JWT). SuperAdmin: must name the company explicitly.</summary>
    private Guid ResolveCompanyId(CompleteEmbeddedSignupRequest request)
    {
        if (tenant.IsSuperAdmin)
            return request.CompanyId is { } id && id != Guid.Empty
                ? id
                : throw new ValidationException(new() { ["companyId"] = ["Choose the company to connect this number to."] });

        return tenant.CompanyId ?? throw new AuthorizationException("WabaConnection");
    }
}
