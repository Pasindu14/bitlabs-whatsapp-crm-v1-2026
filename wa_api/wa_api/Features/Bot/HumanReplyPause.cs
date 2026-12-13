using Microsoft.EntityFrameworkCore;
using wa_api.Features.Bot.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Bot;

/// <summary>
/// How long the bot stays quiet after a person on the team replies, whether in Growchat or from the
/// WhatsApp Business app on the phone. One setting for both, so the two paths never disagree.
/// </summary>
public static class HumanReplyPause
{
    /// <summary>
    /// The company's pause length, or null when it chose never to pause. A company with no bot profile
    /// gets the default, matching how the pause behaved before it was configurable.
    /// </summary>
    public static async Task<TimeSpan?> ForCompanyAsync(AppDbContext db, Guid companyId, CancellationToken ct)
    {
        // Ignore filters: webhook handlers run without a tenant in scope.
        var minutes = await db.BotProfiles.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.CompanyId == companyId)
            .Select(p => (int?)p.HumanReplyPauseMinutes)
            .FirstOrDefaultAsync(ct) ?? BotProfile.DefaultHumanReplyPauseMinutes;

        return minutes > 0 ? TimeSpan.FromMinutes(minutes) : null;
    }
}
