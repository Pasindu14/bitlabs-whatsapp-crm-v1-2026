using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Features.WhatsApp.Dtos;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.WhatsApp;

public class WabaConnectionService(AppDbContext db, IMetaCredentialValidator metaValidator) : IWabaConnectionService
{
    public async Task<(IReadOnlyList<WabaConnectionResponse> Items, int Total)> GetPagedAsync(
        int page, int pageSize, string? search, string? sortBy, string? sortOrder,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // SuperAdmin sees every connection (active + inactive) so deactivated rows stay visible.
        var query = db.WabaConnections.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(w =>
                EF.Functions.ILike(w.PhoneNumberId, term) ||
                EF.Functions.ILike(w.WabaId, term) ||
                EF.Functions.ILike(w.DisplayPhoneNumber, term) ||
                EF.Functions.ILike(w.Company.Name, term));
        }

        var desc = !string.Equals(sortOrder, "asc", StringComparison.OrdinalIgnoreCase);
        query = (sortBy?.ToLowerInvariant()) switch
        {
            "company" => desc ? query.OrderByDescending(w => w.Company.Name) : query.OrderBy(w => w.Company.Name),
            "displayphonenumber" => desc ? query.OrderByDescending(w => w.DisplayPhoneNumber) : query.OrderBy(w => w.DisplayPhoneNumber),
            "status" => desc ? query.OrderByDescending(w => w.Status) : query.OrderBy(w => w.Status),
            _ => desc ? query.OrderByDescending(w => w.CreatedAt) : query.OrderBy(w => w.CreatedAt),
        };

        var total = await query.CountAsync(ct);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => new WabaConnectionResponse(
                w.Id, w.CompanyId, w.Company.Name, w.PhoneNumberId, w.WabaId,
                w.DisplayPhoneNumber, w.Status, w.EncryptedAccessToken != "", w.IsActive, w.CreatedAt,
                w.LastHealthCheckAt, w.HealthCheckErrorMessage, w.QualityRating, w.MessagingTier, 0,
                w.Source, w.IsCoexistence, w.ContactsSyncStatus, w.HistorySyncStatus))
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<WabaConnectionResponse> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var conn = await db.WabaConnections.AsNoTracking()
            .Include(w => w.Company)
            .FirstOrDefaultAsync(w => w.Id == id, ct)
            ?? throw new NotFoundException("WabaConnection", id);
        return Map(conn);
    }

    public Task<WabaConnection?> GetConnectionByPhoneNumberIdAsync(string phoneNumberId, CancellationToken ct = default)
        // Cross-tenant lookup for the webhook processor (no JWT/tenant context). Deliberate filter bypass,
        // like the Hangfire jobs. AsNoTracking — the dispatcher only reads CompanyId / token off it.
        => db.WabaConnections
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.PhoneNumberId == phoneNumberId && w.IsActive, ct);

    public Task<WabaConnection?> GetConnectionByWabaIdAsync(string wabaId, CancellationToken ct = default)
        // Same cross-tenant bypass as above. Used to verify template-status webhooks, which carry no
        // phone_number_id — only the WABA id in entry[].id — so we can pick the owning connection's App Secret.
        => db.WabaConnections
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.WabaId == wabaId && w.IsActive, ct);

    public async Task<WabaConnectionResponse> CreateAsync(CreateWabaConnectionRequest request, CancellationToken ct = default)
    {
        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == request.CompanyId, ct)
            ?? throw new NotFoundException("Company", request.CompanyId);

        var phoneNumberId = request.PhoneNumberId.Trim();
        var wabaId = request.WabaId.Trim();

        if (await db.WabaConnections.AnyAsync(w => w.PhoneNumberId == phoneNumberId, ct))
            throw new ConflictException("WABA_PHONE_NUMBER_DUPLICATE",
                "A connection with this phone number id already exists.");

        await metaValidator.ValidateAsync(phoneNumberId, wabaId, request.AccessToken.Trim(), ct);

        var conn = new WabaConnection
        {
            CompanyId = company.Id,
            PhoneNumberId = phoneNumberId,
            WabaId = wabaId,
            DisplayPhoneNumber = Normalize(request.DisplayPhoneNumber) ?? string.Empty,
            EncryptedAccessToken = request.AccessToken.Trim(),
            AppSecret = request.AppSecret.Trim(),
            Status = request.Status ?? WabaConnectionStatus.Connected,
        };
        db.WabaConnections.Add(conn);
        await db.SaveChangesAsync(ct);

        return Map(conn, company.Name);
    }

    public async Task<WabaConnectionResponse> UpdateAsync(Guid id, UpdateWabaConnectionRequest request, CancellationToken ct = default)
    {
        WabaConnection conn;
        try
        {
            conn = await db.WabaConnections
                .Include(w => w.Company)
                .FirstOrDefaultAsync(w => w.Id == id, ct)
                ?? throw new NotFoundException("WabaConnection", id);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // The stored secrets were encrypted under a different Encryption:Key, so the row can't even be
            // loaded. Re-entering them is the only way out, and that must work without reading the old values.
            return await ReplaceUndecryptableSecretsAsync(id, request, ct);
        }

        var company = conn.CompanyId == request.CompanyId
            ? conn.Company
            : await db.Companies.FirstOrDefaultAsync(c => c.Id == request.CompanyId, ct)
                ?? throw new NotFoundException("Company", request.CompanyId);

        var phoneNumberId = request.PhoneNumberId.Trim();

        // Uniqueness on phone-number id must exclude the row being edited.
        if (await db.WabaConnections.AnyAsync(w => w.Id != id && w.PhoneNumberId == phoneNumberId, ct))
            throw new ConflictException("WABA_PHONE_NUMBER_DUPLICATE",
                "A connection with this phone number id already exists.");

        var wabaId = request.WabaId.Trim();

        // Validate the FINAL combination that will be stored — phone id, WABA id, and the token that
        // will be in effect (the new one if supplied, otherwise the existing stored token). This catches
        // a WABA-id-only edit (the typo that motivated this guard) even when the token is left unchanged.
        var newToken = Normalize(request.AccessToken);
        var effectiveToken = newToken ?? conn.EncryptedAccessToken;
        await metaValidator.ValidateAsync(phoneNumberId, wabaId, effectiveToken, ct);

        conn.CompanyId = company.Id;
        conn.PhoneNumberId = phoneNumberId;
        conn.WabaId = wabaId;
        conn.DisplayPhoneNumber = Normalize(request.DisplayPhoneNumber) ?? string.Empty;
        conn.Status = request.Status ?? conn.Status;

        if (newToken is not null)
            conn.EncryptedAccessToken = newToken;

        var newSecret = Normalize(request.AppSecret);
        if (newSecret is not null)
            conn.AppSecret = newSecret;

        await db.SaveChangesAsync(ct);

        return Map(conn, company.Name);
    }

    /// <summary>
    /// Recovery path for <see cref="UpdateAsync"/> when the row's secrets can't be decrypted. Reads only the
    /// non-secret columns (a projection never runs the secret converter) and overwrites everything with a
    /// set-based update, so the unreadable ciphertext is replaced without ever being decrypted. Both secrets
    /// are required: keeping either "current" value would keep an undecryptable one.
    /// </summary>
    private async Task<WabaConnectionResponse> ReplaceUndecryptableSecretsAsync(
        Guid id, UpdateWabaConnectionRequest request, CancellationToken ct)
    {
        var newToken = Normalize(request.AccessToken);
        var newSecret = Normalize(request.AppSecret);
        if (newToken is null || newSecret is null)
            throw new BusinessRuleException("WABA_SECRETS_UNREADABLE",
                "This connection's stored Access Token / App Secret can't be decrypted with the current " +
                "encryption key. Enter both a new Access Token and App Secret to replace them.");

        var existing = await db.WabaConnections
            .Where(w => w.Id == id)
            .Select(w => new { w.CompanyId, w.Status })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("WabaConnection", id);

        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == request.CompanyId, ct)
            ?? throw new NotFoundException("Company", request.CompanyId);

        var phoneNumberId = request.PhoneNumberId.Trim();
        if (await db.WabaConnections.AnyAsync(w => w.Id != id && w.PhoneNumberId == phoneNumberId, ct))
            throw new ConflictException("WABA_PHONE_NUMBER_DUPLICATE",
                "A connection with this phone number id already exists.");

        var wabaId = request.WabaId.Trim();
        await metaValidator.ValidateAsync(phoneNumberId, wabaId, newToken, ct);

        var displayPhoneNumber = Normalize(request.DisplayPhoneNumber) ?? string.Empty;
        var status = request.Status ?? existing.Status;

        // ExecuteUpdate runs the secret converter on the NEW values (encrypting them under the current key)
        // but bypasses the change tracker, so UpdatedAt is stamped here rather than by the interceptor.
        await db.WabaConnections
            .Where(w => w.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(w => w.CompanyId, company.Id)
                .SetProperty(w => w.PhoneNumberId, phoneNumberId)
                .SetProperty(w => w.WabaId, wabaId)
                .SetProperty(w => w.DisplayPhoneNumber, displayPhoneNumber)
                .SetProperty(w => w.Status, status)
                .SetProperty(w => w.EncryptedAccessToken, newToken)
                .SetProperty(w => w.AppSecret, newSecret)
                .SetProperty(w => w.UpdatedAt, DateTime.UtcNow), ct);

        return await GetByIdAsync(id, ct);
    }

    public Task<WabaConnectionResponse> ActivateAsync(Guid id, CancellationToken ct = default)
        => SetActiveAsync(id, true, ct);

    public Task<WabaConnectionResponse> DeactivateAsync(Guid id, CancellationToken ct = default)
        => SetActiveAsync(id, false, ct);

    private async Task<WabaConnectionResponse> SetActiveAsync(Guid id, bool isActive, CancellationToken ct)
    {
        var conn = await db.WabaConnections
            .Include(w => w.Company)
            .FirstOrDefaultAsync(w => w.Id == id, ct)
            ?? throw new NotFoundException("WabaConnection", id);

        conn.IsActive = isActive;
        conn.Status = isActive ? WabaConnectionStatus.Connected : WabaConnectionStatus.Disconnected;
        await db.SaveChangesAsync(ct);
        return Map(conn);
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static WabaConnectionResponse Map(WabaConnection w, string? companyName = null)
        => new(
            w.Id, w.CompanyId, companyName ?? w.Company?.Name,
            w.PhoneNumberId, w.WabaId, w.DisplayPhoneNumber, w.Status,
            !string.IsNullOrEmpty(w.EncryptedAccessToken), w.IsActive, w.CreatedAt,
            w.LastHealthCheckAt, w.HealthCheckErrorMessage, w.QualityRating, w.MessagingTier, 0,
            w.Source, w.IsCoexistence, w.ContactsSyncStatus, w.HistorySyncStatus);
}
