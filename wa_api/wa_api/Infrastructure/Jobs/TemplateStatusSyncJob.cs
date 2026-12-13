using Microsoft.EntityFrameworkCore;
using wa_api.Features.Notifications;
using wa_api.Features.Notifications.Entities;
using wa_api.Features.Templates;
using wa_api.Features.Templates.Entities;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Infrastructure.Jobs;

/// <summary>
/// Polls Meta for every PENDING template and syncs its approval verdict. Runs cross-tenant —
/// bypasses the EF query filter intentionally (Plan 004 Step 3). The proper push mechanism is the
/// <c>message_template_status_update</c> webhook (PRD Phase 5.2); this poll is the interim + safety net.
/// </summary>
public class TemplateStatusSyncJob(IServiceScopeFactory scopeFactory, ILogger<TemplateStatusSyncJob> logger)
{
    public async Task RunAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var meta = scope.ServiceProvider.GetRequiredService<IMetaTemplateClient>();
        var notifier = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Only non-terminal templates need polling; include the connection for its access token. A recent
        // rejection with no reason is polled too: its webhook can arrive before the row exists and be dropped.
        var reasonCutoff = DateTime.UtcNow.AddDays(-7);
        var pending = await db.Templates
            .IgnoreQueryFilters()
            .Include(t => t.WabaConnection)
            .Where(t => t.IsActive && t.MetaTemplateId != null
                        && (t.Status == TemplateStatus.Pending
                            || (t.Status == TemplateStatus.Rejected && t.RejectionReason == null
                                && t.SubmittedAt != null && t.SubmittedAt > reasonCutoff)))
            .ToListAsync();

        if (pending.Count == 0)
        {
            logger.LogInformation("TemplateStatusSync: no pending templates to poll.");
            return;
        }

        logger.LogInformation("TemplateStatusSync: polling {Count} pending template(s).", pending.Count);
        var now = DateTime.UtcNow;
        var newlyApproved = new List<Template>();

        foreach (var t in pending)
        {
            if (t.WabaConnection is null || string.IsNullOrEmpty(t.MetaTemplateId))
                continue;

            var status = await meta.GetStatusAsync(t.MetaTemplateId, t.WabaConnection.EncryptedAccessToken);
            if (status is null)
                continue;   // transient/auth error — retry next cycle

            var prevStatus = t.Status;
            TemplateStatusMapper.Apply(t, status, now);
            // A Meta answer of "NONE" still settles it, so the row stops being re-polled.
            if (t.Status == TemplateStatus.Rejected && t.RejectionReason is null)
                t.RejectionReason = "NONE";
            if (t.Status != TemplateStatus.Pending && t.Status != prevStatus)
                logger.LogInformation("TemplateStatusSync: {Name} ({Lang}) → {Status}", t.Name, t.Language, t.Status);
            if (prevStatus != TemplateStatus.Approved && t.Status == TemplateStatus.Approved)
                newlyApproved.Add(t);
        }

        await db.SaveChangesAsync();

        foreach (var t in newlyApproved)
            await notifier.CreateAsync(
                t.CompanyId, null, t.Id,
                NotificationType.TemplateApproved,
                $"Template \"{t.Name}\" has been approved",
                "Your WhatsApp template is ready to use in campaigns.");

        logger.LogInformation("TemplateStatusSync: finished at {Time:o}.", now);
    }

    /// <summary>
    /// Daily safety net for templates already in use. Meta can re-categorize an approved template (Utility →
    /// Marketing) or pause it for quality; the <c>template_category_update</c> and status webhooks push those,
    /// but a missed webhook would leave the CRM showing the wrong category indefinitely. One Graph call per
    /// template per day, so it runs daily rather than with the 15-minute pending poll.
    /// </summary>
    public async Task RunLiveTemplatesAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var meta = scope.ServiceProvider.GetRequiredService<IMetaTemplateClient>();
        var notifier = scope.ServiceProvider.GetRequiredService<INotificationService>();

        var live = await db.Templates
            .IgnoreQueryFilters()
            .Include(t => t.WabaConnection)
            .Where(t => t.IsActive && t.MetaTemplateId != null
                        && (t.Status == TemplateStatus.Approved || t.Status == TemplateStatus.Paused))
            .ToListAsync();

        var now = DateTime.UtcNow;
        var recategorized = new List<(Template Template, TemplateCategory Previous)>();

        foreach (var t in live)
        {
            if (t.WabaConnection is null || string.IsNullOrEmpty(t.MetaTemplateId))
                continue;

            var status = await meta.GetStatusAsync(t.MetaTemplateId, t.WabaConnection.EncryptedAccessToken);
            if (status is null)
                continue;   // transient/auth error — retry tomorrow

            var (prevStatus, prevCategory) = (t.Status, t.Category);
            TemplateStatusMapper.Apply(t, status, now);
            if (t.Status != prevStatus)
                logger.LogInformation("TemplateLiveSync: {Name} ({Lang}) {Previous} → {Status}", t.Name, t.Language, prevStatus, t.Status);
            if (t.Category != prevCategory)
            {
                logger.LogWarning("TemplateLiveSync: {Name} ({Lang}) category {Previous} → {Category}", t.Name, t.Language, prevCategory, t.Category);
                recategorized.Add((t, prevCategory));
            }
        }

        await db.SaveChangesAsync();

        foreach (var (t, previous) in recategorized)
            await notifier.CreateAsync(
                t.CompanyId, NotificationType.TemplateCategoryChanged,
                $"Template \"{t.Name}\" is now {t.Category}",
                $"WhatsApp moved this template from {previous} to {t.Category}. Messages sent with it are billed at the "
                + $"{t.Category.ToString().ToLowerInvariant()} rate.");

        logger.LogInformation("TemplateLiveSync: checked {Count} template(s), {Changed} re-categorized.", live.Count, recategorized.Count);
    }
}
