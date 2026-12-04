using System.Globalization;
using Microsoft.EntityFrameworkCore;
using wa_api.Features.Notifications;
using wa_api.Features.Notifications.Entities;
using wa_api.Features.Templates;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Features.Webhooks.Handlers;

/// <summary>
/// Applies Meta's <c>template_category_update</c>. Meta re-checks approved templates and moves ones that read as
/// promotional from Utility to Marketing — usually with a 24-hour notice, instantly for an account under a misuse
/// warning. The notice only warns the company; the change itself updates the template, so the CRM shows the
/// category Meta actually bills.
/// </summary>
public sealed class TemplateCategoryWebhookHandler(
    AppDbContext db, INotificationService notifier, ILogger<TemplateCategoryWebhookHandler> logger)
    : IWebhookEventHandler
{
    public bool CanHandle(string field, WebhookChange change) => field == "template_category_update";

    public async Task HandleAsync(WebhookContext ctx, CancellationToken ct = default)
    {
        var v = ctx.Change.Value;
        if (v?.MessageTemplateId is not { } metaId)
        {
            logger.LogWarning("Template category webhook missing message_template_id — skipping.");
            return;
        }

        var metaTemplateId = metaId.ToString(CultureInfo.InvariantCulture);
        var template = await db.Templates
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.MetaTemplateId == metaTemplateId, ct);
        if (template is null)
        {
            logger.LogInformation("Template category webhook for unknown MetaTemplateId {Id} — ignored.", metaTemplateId);
            return;
        }

        // Advance notice: nothing changes yet, so only tell the company while there is still time to appeal or
        // stop using the template for bulk sends.
        if (!string.IsNullOrWhiteSpace(v.CorrectCategory) && string.IsNullOrWhiteSpace(v.PreviousCategory))
        {
            var target = Label(v.CorrectCategory);
            var when = v.CategoryUpdateTimestamp is { } ts
                ? DateTimeOffset.FromUnixTimeSeconds(ts).UtcDateTime.ToString("d MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)
                : "soon";
            logger.LogWarning("Template {Name} ({Lang}): Meta will change its category to {Category} at {When}.",
                template.Name, template.Language, target, when);
            await notifier.CreateAsync(
                template.CompanyId, NotificationType.TemplateCategoryChanged,
                $"Template \"{template.Name}\" will become {target}",
                $"WhatsApp will move this template to {target} on {when}. It will then be billed at the {target.ToLowerInvariant()} rate. "
                + "If you think it is correct as is, request a review in Meta Business Support.",
                ct);
            return;
        }

        if (TemplateStatusMapper.ParseCategory(v.NewCategory) is not { } category)
        {
            logger.LogInformation("Template {Name}: category update to unmodelled category {Category} — ignored.",
                template.Name, v.NewCategory);
            return;
        }

        if (template.Category == category) return;   // already synced (e.g. by the daily poll)

        var previous = template.Category;
        template.Category = category;
        logger.LogWarning("Template {Name} ({Lang}) category {Previous} → {Category} via webhook.",
            template.Name, template.Language, previous, category);

        await db.SaveChangesAsync(ct);

        // Not tied to the template id: the (TemplateId, Type) unique index allows one notification per template,
        // and a template can be moved more than once (notice, change, a reversal after an appeal).
        await notifier.CreateAsync(
            template.CompanyId, NotificationType.TemplateCategoryChanged,
            $"Template \"{template.Name}\" is now {category}",
            $"WhatsApp moved this template from {previous} to {category}. Messages sent with it are billed at the "
            + $"{category.ToString().ToLowerInvariant()} rate from now on.",
            ct);
    }

    private static string Label(string metaCategory) =>
        TemplateStatusMapper.ParseCategory(metaCategory)?.ToString()
        ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(metaCategory.ToLowerInvariant());
}
