using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using wa_api.Common.Tenancy;
using wa_api.Features.Billing;
using wa_api.Features.Billing.Entities;
using wa_api.Features.Billing.Jobs;
using wa_api.Features.Companies;
using wa_api.Features.Notifications;
using wa_api.Features.Notifications.Entities;
using wa_api.Features.Packages.Entities;
using wa_api.Features.Plans.Entities;
using wa_api.Features.Subscriptions.Entities;
using wa_api.Infrastructure.Locking;
using wa_api.Infrastructure.Persistence;

namespace wa_api.Tests.Billing;

/// <summary>One company, one online plan, one online top-up, and helpers to feed the webhook job Stripe-shaped events.</summary>
internal sealed class BillingTestWorld : IAsyncDisposable
{
    public const string SubId = "sub_1";
    public static readonly DateTime Now = Trim(DateTime.UtcNow);

    public AppDbContext Db { get; }
    public FakeStripe Stripe { get; } = new();
    public Notices Sent { get; } = new();
    public Company Company { get; } = new() { Name = "Acme", Slug = "acme", StripeCustomerId = "cus_1" };
    public Plan Plan { get; } = new() { Name = "Growth", MonthlyMessageQuota = 1000, Price = 100m, Currency = "AED", IsOnline = true };
    public MessagePackage TopUp { get; } = new() { Name = "Extra 500", ExtraMessages = 500, Price = 40m, Currency = "AED", IsOnline = true };
    public BillingCheckoutService Checkout { get; }

    private readonly StripeWebhookProcessingJob _job;

    private BillingTestWorld()
    {
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"billing-{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options, new Platform());
        _job = new StripeWebhookProcessingJob(Db, Stripe, Sent, NullLogger<StripeWebhookProcessingJob>.Instance);
        Checkout = new BillingCheckoutService(Db, Stripe, new Locks(), NullLogger<BillingCheckoutService>.Instance);
    }

    public static async Task<BillingTestWorld> CreateAsync()
    {
        var w = new BillingTestWorld();
        w.Db.AddRange(w.Company, w.Plan, w.TopUp);
        await w.Db.SaveChangesAsync();
        return w;
    }

    public async Task<Subscription> AddSubAsync(DateTime end, bool card, int used = 0, int extra = 0, bool renews = true)
    {
        var sub = new Subscription
        {
            CompanyId = Company.Id, PlanId = Plan.Id, CurrentPeriodStart = end.AddMonths(-1), CurrentPeriodEnd = end,
            MessagesUsedThisPeriod = used, ExtraMessageCredits = extra,
            StripeSubscriptionId = card ? SubId : null, AutoRenews = card && renews,
        };
        Db.Subscriptions.Add(sub);
        await Db.SaveChangesAsync();
        return sub;
    }

    public Task<Subscription> ActiveAsync() =>
        Db.Subscriptions.AsNoTracking().SingleAsync(s => s.Status == SubscriptionStatus.Active);

    public Task InvoicePaidAsync(string id, DateTime start, DateTime end, string reason = "subscription_cycle",
        string? eventId = null, string sub = SubId, Guid? planId = null, long amount = 10000) =>
        SendAsync("invoice.paid", InvoiceJson(id, start, end, reason, sub, planId ?? Plan.Id, amount), eventId);

    public Task PaymentFailedAsync(string id, DateTime start, DateTime end) =>
        SendAsync("invoice.payment_failed", InvoiceJson(id, start, end, "subscription_cycle", SubId, Plan.Id, 0));

    public Task SubscriptionEventAsync(string type) =>
        SendAsync(type, new { id = SubId, @object = "subscription", customer = "cus_1", status = "active" });

    public Task TopUpPaidAsync(Guid consentId, long amount = 4000, string status = "paid", string session = "cs_1", string? eventId = null) =>
        SendAsync("checkout.session.completed", new
        {
            id = session, @object = "checkout.session", customer = "cus_1", mode = "payment", payment_status = status,
            amount_total = amount, currency = "aed", metadata = new Dictionary<string, string> { ["consentId"] = consentId.ToString() },
        }, eventId);

    private static object InvoiceJson(string id, DateTime start, DateTime end, string reason, string sub, Guid planId, long amount) => new
    {
        id, @object = "invoice", customer = "cus_1", currency = "aed", amount_paid = amount, status = "paid", billing_reason = reason,
        parent = new
        {
            type = "subscription_details",
            subscription_details = new { subscription = sub, metadata = new Dictionary<string, string> { ["itemId"] = planId.ToString() } },
        },
        lines = new { @object = "list", data = new[] { new { id = "il_1", @object = "line_item", period = new { start = Unix(start), end = Unix(end) } } } },
    };

    private Task SendAsync(string type, object payload, string? eventId = null) => _job.ProcessAsync(type, JsonSerializer.Serialize(new
    {
        id = eventId ?? "evt_" + Guid.NewGuid().ToString("N"), @object = "event", type,
        api_version = global::Stripe.StripeConfiguration.ApiVersion, created = Unix(DateTime.UtcNow), data = new { @object = payload },
    }));

    private static long Unix(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();
    private static DateTime Trim(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    public ValueTask DisposeAsync() => Db.DisposeAsync();

    internal sealed class Platform : ITenantContext
    {
        public Guid? CompanyId => null;
        public bool IsSuperAdmin => true;
    }

    private sealed class Locks : IDistributedLockService, IAsyncDisposable
    {
        public Task<IAsyncDisposable?> AcquireAsync(string resource, CancellationToken ct = default) => Task.FromResult<IAsyncDisposable?>(this);
        public ValueTask DisposeAsync() => default;
    }

    internal sealed class Notices : INotificationService
    {
        public List<string> Titles { get; } = [];
        public Task CreateAsync(Guid companyId, Guid? campaignId, Guid? templateId, NotificationType type, string title, string body, CancellationToken ct = default)
        { Titles.Add(title); return Task.CompletedTask; }
        public Task CreateAsync(Guid companyId, NotificationType type, string title, string body, CancellationToken ct = default)
        { Titles.Add(title); return Task.CompletedTask; }
        public Task MarkReadAsync(Guid notificationId, CancellationToken ct = default) => Task.CompletedTask;
        public Task MarkAllReadAsync(Guid companyId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
