using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using wa_api.Common.Tenancy;
using wa_api.Features.Notifications;
using wa_api.Features.Notifications.Entities;
using wa_api.Features.Templates.Entities;
using wa_api.Features.Webhooks.Handlers;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Infrastructure.Persistence;
using Xunit;

namespace wa_api.Tests.Webhooks;

/// <summary>
/// Meta's <c>template_category_update</c>: the 24-hour notice only warns the company; the actual change updates the
/// template's category so the CRM shows what Meta bills.
/// </summary>
public class TemplateCategoryWebhookHandlerTests
{
    private sealed class Tenant : ITenantContext
    {
        public Guid? CompanyId => null;
        public bool IsSuperAdmin => false;
    }

    private sealed class RecordingNotifier : INotificationService
    {
        public List<(NotificationType Type, string Title)> Sent { get; } = [];

        public Task CreateAsync(Guid companyId, Guid? campaignId, Guid? templateId, NotificationType type,
            string title, string body, CancellationToken ct = default)
        {
            Sent.Add((type, title));
            return Task.CompletedTask;
        }

        public Task MarkReadAsync(Guid notificationId, CancellationToken ct = default) => Task.CompletedTask;
        public Task MarkAllReadAsync(Guid companyId, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static (AppDbContext Db, RecordingNotifier Notifier, TemplateCategoryWebhookHandler Handler) Build()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"tpl-category-{Guid.NewGuid()}").Options,
            new Tenant());
        db.Templates.Add(new Template
        {
            CompanyId = Guid.NewGuid(), WabaConnectionId = Guid.NewGuid(), WabaId = "w", Name = "order_ready",
            Language = "en_US", Category = TemplateCategory.Utility, Status = TemplateStatus.Approved,
            MetaTemplateId = "555",
        });
        db.SaveChanges();
        var notifier = new RecordingNotifier();
        return (db, notifier, new TemplateCategoryWebhookHandler(db, notifier, NullLogger<TemplateCategoryWebhookHandler>.Instance));
    }

    private static WebhookContext Ctx(WebhookValue value) =>
        new() { Field = "template_category_update", Change = new WebhookChange { Field = "template_category_update", Value = value } };

    [Fact]
    public async Task The_advance_notice_warns_but_keeps_the_category()
    {
        var (db, notifier, handler) = Build();

        await handler.HandleAsync(Ctx(new WebhookValue
        {
            MessageTemplateId = 555, NewCategory = "UTILITY", CorrectCategory = "MARKETING",
            CategoryUpdateTimestamp = 1_800_000_000,
        }));

        Assert.Equal(TemplateCategory.Utility, (await db.Templates.IgnoreQueryFilters().SingleAsync()).Category);
        var sent = Assert.Single(notifier.Sent);
        Assert.Equal(NotificationType.TemplateCategoryChanged, sent.Type);
        Assert.Contains("will become Marketing", sent.Title);
    }

    [Fact]
    public async Task The_actual_change_updates_the_category_once()
    {
        var (db, notifier, handler) = Build();
        var change = new WebhookValue { MessageTemplateId = 555, PreviousCategory = "UTILITY", NewCategory = "MARKETING" };

        await handler.HandleAsync(Ctx(change));
        await handler.HandleAsync(Ctx(change));   // Meta delivers at least once

        Assert.Equal(TemplateCategory.Marketing, (await db.Templates.IgnoreQueryFilters().SingleAsync()).Category);
        Assert.Single(notifier.Sent);
    }

    [Fact]
    public async Task An_unknown_template_is_ignored()
    {
        var (_, notifier, handler) = Build();

        await handler.HandleAsync(Ctx(new WebhookValue { MessageTemplateId = 999, PreviousCategory = "UTILITY", NewCategory = "MARKETING" }));

        Assert.Empty(notifier.Sent);
    }
}
