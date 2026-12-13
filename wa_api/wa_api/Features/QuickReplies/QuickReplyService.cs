using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using wa_api.Common.Errors;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.QuickReplies;

public interface IQuickReplyService
{
    Task<IReadOnlyList<QuickReplyResponse>> GetAllAsync(CancellationToken ct = default);
    Task<QuickReplyResponse> CreateAsync(SaveQuickReplyRequest request, CancellationToken ct = default);
    Task<QuickReplyResponse> UpdateAsync(Guid id, SaveQuickReplyRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>
/// CRUD for a company's saved replies. Relies on the tenant query filter for isolation and on
/// <c>AuditInterceptor</c> to stamp <c>CompanyId</c>; the unique index (CompanyId, Shortcut) is the backstop
/// for a concurrent duplicate.
/// </summary>
public partial class QuickReplyService(AppDbContext db) : IQuickReplyService
{
    /// <summary>A company with more than this is using quick replies as a knowledge base; keep the picker fast.</summary>
    public const int MaxPerCompany = 200;

    [GeneratedRegex("^[a-z0-9_-]{1,32}$")]
    private static partial Regex ShortcutPattern();

    public async Task<IReadOnlyList<QuickReplyResponse>> GetAllAsync(CancellationToken ct = default)
        => await db.QuickReplies.AsNoTracking()
            .OrderBy(q => q.Shortcut)
            .Select(q => new QuickReplyResponse(q.Id, q.Shortcut, q.Body, q.UpdatedAt))
            .ToListAsync(ct);

    public async Task<QuickReplyResponse> CreateAsync(SaveQuickReplyRequest request, CancellationToken ct = default)
    {
        var (shortcut, body) = Clean(request);

        if (await db.QuickReplies.CountAsync(ct) >= MaxPerCompany)
            throw new BusinessRuleException("QUICK_REPLY_LIMIT", $"You can save up to {MaxPerCompany} quick replies.");

        await EnsureUniqueAsync(shortcut, null, ct);

        var reply = new QuickReply { Shortcut = shortcut, Body = body };
        db.QuickReplies.Add(reply);
        await SaveAsync(ct);
        return Map(reply);
    }

    public async Task<QuickReplyResponse> UpdateAsync(Guid id, SaveQuickReplyRequest request, CancellationToken ct = default)
    {
        var reply = await db.QuickReplies.FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new NotFoundException("QuickReply", id);

        var (shortcut, body) = Clean(request);
        await EnsureUniqueAsync(shortcut, id, ct);

        reply.Shortcut = shortcut;
        reply.Body = body;
        await SaveAsync(ct);
        return Map(reply);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var reply = await db.QuickReplies.FirstOrDefaultAsync(q => q.Id == id, ct);
        if (reply is null) return;   // idempotent
        db.QuickReplies.Remove(reply);
        await db.SaveChangesAsync(ct);
    }

    private static (string Shortcut, string Body) Clean(SaveQuickReplyRequest request)
    {
        var shortcut = request.Shortcut.Trim().TrimStart('/').ToLowerInvariant();
        if (!ShortcutPattern().IsMatch(shortcut))
            throw new BusinessRuleException("QUICK_REPLY_SHORTCUT_INVALID",
                "Use 1–32 lowercase letters, numbers, '-' or '_' for the shortcut (for example: price).");

        var body = request.Body.Trim();
        if (body.Length == 0)
            throw new BusinessRuleException("QUICK_REPLY_BODY_REQUIRED", "Write the reply text.");

        return (shortcut, body);
    }

    private async Task EnsureUniqueAsync(string shortcut, Guid? exceptId, CancellationToken ct)
    {
        if (await db.QuickReplies.AnyAsync(q => q.Shortcut == shortcut && q.Id != exceptId, ct))
            throw new ConflictException("QUICK_REPLY_DUPLICATE", $"/{shortcut} is already used by another quick reply.");
    }

    /// <summary>Turns a lost race on the unique index into the same 409 the pre-check gives.</summary>
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_QuickReplies_Shortcut") == true)
        {
            throw new ConflictException("QUICK_REPLY_DUPLICATE", "That shortcut is already used by another quick reply.");
        }
    }

    private static QuickReplyResponse Map(QuickReply q) => new(q.Id, q.Shortcut, q.Body, q.UpdatedAt);
}
