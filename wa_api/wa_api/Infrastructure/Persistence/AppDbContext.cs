using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using wa_api.Common.Audit;
using wa_api.Common.Tenancy;
using wa_api.Features.Auth;
using wa_api.Features.Campaigns.Entities;
using wa_api.Features.Companies;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.ContactLists.Entities;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Messages.Entities;
using wa_api.Features.Packages.Entities;
using wa_api.Features.Plans.Entities;
using wa_api.Features.QuickReplies;
using wa_api.Features.Subscriptions.Entities;
using wa_api.Features.Templates.Entities;
using wa_api.Features.Billing.Entities;
using wa_api.Features.Bot.Entities;
using wa_api.Features.Calendar.Entities;
using wa_api.Features.ClinicCrm.Entities;
using wa_api.Features.Notifications.Entities;
using wa_api.Features.Webhooks.Entities;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Security;

namespace wa_api.Infrastructure.Persistence;

public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ITenantContext? tenant = null,
    ITokenProtector? tokenProtector = null)
    : DbContext(options)
{
    // Per-request tenant; falls back to the fail-closed null object for design-time
    // (EF CLI) and other non-HTTP scopes where no ITenantContext is injected.
    private readonly ITenantContext _tenant = tenant ?? NullTenantContext.Instance;

    /// <summary>
    /// The tenant this context is filtering by. Exposed so <c>AuditInterceptor</c> can stamp
    /// <c>CompanyId</c> from the context's OWN scope rather than from <c>HttpContext</c> — the two are
    /// the same instance during a request, but only this one exists inside a background job.
    /// </summary>
    internal ITenantContext Tenant => _tenant;

    // At-rest secret protector (H3); passthrough when unset (design-time / tests / no key). Registered as a
    // singleton, so capturing it in the cached model's value converter is safe.
    private readonly ITokenProtector _tokenProtector = tokenProtector ?? NullTokenProtector.Instance;

    // Web-default (camelCase) JSON for the jsonb Components column (Plan 004 — Templates).
    private static readonly JsonSerializerOptions ComponentsJsonOptions = new(JsonSerializerDefaults.Web);

    // ── Infrastructure tables ──────────────────────────────────────────────
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();
    public DbSet<WhatsAppWebhookEvent> WhatsAppWebhookEvents => Set<WhatsAppWebhookEvent>();

    // ── Feature tables ─────────────────────────────────────────────────────
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<WabaConnection> WabaConnections => Set<WabaConnection>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<ContactList> ContactLists => Set<ContactList>();
    public DbSet<ContactListMember> ContactListMembers => Set<ContactListMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageMedia> MessageMedia => Set<MessageMedia>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<QuickReply> QuickReplies => Set<QuickReply>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<MessagePackage> MessagePackages => Set<MessagePackage>();
    public DbSet<PackagePurchase> PackagePurchases => Set<PackagePurchase>();
    public DbSet<SubscriptionPurchase> SubscriptionPurchases => Set<SubscriptionPurchase>();
    public DbSet<PayHereOrder> PayHereOrders => Set<PayHereOrder>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<BillingConsent> BillingConsents => Set<BillingConsent>();
    public DbSet<ProcessedStripeEvent> ProcessedStripeEvents => Set<ProcessedStripeEvent>();
    public DbSet<Template> Templates => Set<Template>();
    public DbSet<TemplateMediaSample> TemplateMediaSamples => Set<TemplateMediaSample>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<CampaignContactList> CampaignContactLists => Set<CampaignContactList>();
    public DbSet<CampaignContact> CampaignContacts => Set<CampaignContact>();
    public DbSet<CampaignRecipient> CampaignRecipients => Set<CampaignRecipient>();
    public DbSet<Notification> Notifications => Set<Notification>();

    // ── Chatbot, calendar and clinic CRM (plan 005) ────────────────────────
    public DbSet<AutoReplyRule> AutoReplyRules => Set<AutoReplyRule>();
    public DbSet<BotProfile> BotProfiles => Set<BotProfile>();
    public DbSet<BotFaq> BotFaqs => Set<BotFaq>();
    public DbSet<BotLink> BotLinks => Set<BotLink>();
    public DbSet<AiReplyLog> AiReplyLogs => Set<AiReplyLog>();
    public DbSet<AppointmentType> AppointmentTypes => Set<AppointmentType>();
    public DbSet<BusinessHours> BusinessHours => Set<BusinessHours>();
    public DbSet<CalendarBlackout> CalendarBlackouts => Set<CalendarBlackout>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<ClinicCrmConnection> ClinicCrmConnections => Set<ClinicCrmConnection>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasIndex(x => x.ChangedAt);
            e.HasIndex(x => x.CorrelationId);
            e.HasIndex(x => x.CompanyId);
        });

        modelBuilder.Entity<IdempotencyKey>(e =>
        {
            e.HasKey(x => x.Key);
            e.HasIndex(x => x.ExpiresAt);
        });

        modelBuilder.Entity<WhatsAppWebhookEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.PhoneNumberId).HasMaxLength(64);
            e.Property(x => x.EventSignature).HasMaxLength(128);
            // Composite so the sweeper (Status IN … AND UpdatedAt < cutoff, ORDER BY UpdatedAt) and the
            // retention prune (Status = Processed AND UpdatedAt < cutoff) both index-seek instead of scanning.
            // Covers Status-only lookups too as its leftmost prefix, so a separate Status index is redundant.
            e.HasIndex(x => new { x.Status, x.UpdatedAt });
            e.HasIndex(x => x.PhoneNumberId);
            // Replay dedupe: a redelivered identical payload collides on its signature. Partial index
            // (nullable) so rows without a computed signature never conflict. The inbox is platform-level
            // (written before the company is known) — NO tenant query filter, like AuditLog/IdempotencyKey.
            e.HasIndex(x => x.EventSignature, "UX_WhatsAppWebhookEvents_EventSignature")
                .IsUnique()
                .HasFilter("\"EventSignature\" IS NOT NULL");
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).IsRequired().HasMaxLength(256);
            e.HasIndex(x => x.Email).IsUnique();        // email is the global login identity
            e.Property(x => x.PasswordHash).IsRequired();
            e.Property(x => x.FullName).IsRequired().HasMaxLength(200);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(50).IsRequired();
            e.Property(x => x.Permissions)              // capability grants — Postgres text[]
                .HasColumnType("text[]")
                .IsRequired()
                .HasDefaultValueSql("'{}'::text[]");
            e.HasIndex(x => x.CompanyId);               // null for SuperAdmin; set for tenant users
            e.HasOne(x => x.Company)                    // optional FK — SuperAdmin's CompanyId is null
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Token).IsRequired().HasMaxLength(128);
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => new { x.UserId, x.IsRevoked });
            e.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Company>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(200);
            e.HasIndex(x => x.Name).IsUnique();         // company name is platform-unique
            e.Property(x => x.Slug).HasMaxLength(120);
            e.HasIndex(x => x.Slug).IsUnique();         // unique when set (nulls allowed)
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(32);
            // IANA zone id ("Asia/Colombo"). Existing rows adopt UTC, which is always resolvable — the
            // calendar settings screen is where a company picks the one it actually operates in.
            e.Property(x => x.TimeZoneId).IsRequired().HasMaxLength(64).HasDefaultValue("UTC");
            // Stripe reverse-lookup: stripeCustomerId → Company. Indexed; null for manual-only companies.
            e.Property(x => x.StripeCustomerId).HasMaxLength(100);
            e.HasIndex(x => x.StripeCustomerId).IsUnique().HasFilter("\"StripeCustomerId\" IS NOT NULL");
        });

        // At-rest encryption for the two stored secrets (H3): the converter encrypts on write and decrypts on
        // read, so every call site keeps using plaintext. Empty stays empty (so "has a token?" checks still
        // work) and legacy plaintext rows read back unchanged until the startup backfill re-writes them.
        var secretConverter = new ValueConverter<string, string>(
            plaintext => _tokenProtector.Protect(plaintext),
            stored => _tokenProtector.Unprotect(stored));

        modelBuilder.Entity<WabaConnection>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.PhoneNumberId).IsRequired().HasMaxLength(64);
            e.HasIndex(x => x.PhoneNumberId).IsUnique();   // one connection per Meta phone-number id
            e.Property(x => x.WabaId).IsRequired().HasMaxLength(64);
            e.Property(x => x.DisplayPhoneNumber).HasMaxLength(32);
            e.Property(x => x.EncryptedAccessToken).IsRequired().HasMaxLength(2048).HasConversion(secretConverter);
            e.Property(x => x.AppSecret).HasConversion(secretConverter);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.MessagingTier).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.QualityRating).HasMaxLength(20);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired()
                .HasDefaultValue(WabaConnectionSource.Manual);
            e.Property(x => x.BusinessId).HasMaxLength(64);
            e.Property(x => x.RegistrationPin).HasMaxLength(256).HasConversion(secretConverter);
            e.Property(x => x.ContactsSyncStatus).HasConversion<string>().HasMaxLength(20).IsRequired()
                .HasDefaultValue(CoexistenceSyncStatus.NotStarted);
            e.Property(x => x.HistorySyncStatus).HasConversion<string>().HasMaxLength(20).IsRequired()
                .HasDefaultValue(CoexistenceSyncStatus.NotStarted);
            e.HasIndex(x => x.CompanyId);
            e.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // ── Phase 1.1/1.3 tenant isolation ──────────────────────────────
            // SuperAdmin bypasses the filter (cross-tenant plane); every other caller
            // sees only their own company's rows. The expression references the context
            // instance member, so EF re-evaluates it per request (set from JWT claims).
            // IsActive soft-delete is intentionally NOT folded in here so SuperAdmin
            // management pages keep seeing deactivated rows.
            e.HasQueryFilter(w => _tenant.IsSuperAdmin || w.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Contact>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Phone).IsRequired().HasMaxLength(20);
            e.Property(x => x.Name).IsRequired().HasMaxLength(200);
            // How opt-in consent was obtained — stored as a readable string, like other enums.
            e.Property(x => x.ConsentSource).HasConversion<string>().HasMaxLength(20).IsRequired();
            // Phone is unique PER COMPANY (composite), not globally — two companies can hold
            // the same number, one company cannot duplicate it (PRD §1.2). This composite
            // index also makes Excel re-import safe (upsert by CompanyId + Phone).
            e.HasIndex(x => new { x.CompanyId, x.Phone }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            // Team labels (text[]). GIN so "chats tagged X" stays an index lookup as contact counts grow.
            e.Property(x => x.Tags)
                .HasColumnType("text[]")
                .IsRequired()
                .HasDefaultValueSql("'{}'::text[]");
            e.HasIndex(x => x.Tags, "IX_Contacts_Tags").HasMethod("gin");
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // Tenant isolation (Phase 1.1/1.3): SuperAdmin bypasses; everyone else sees only
            // their own company. IsActive is intentionally left out so deactivated contacts
            // stay visible on management pages (mirrors WabaConnection).
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<ContactList>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(500);
            // List name is unique PER COMPANY, not globally.
            e.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<ContactListMember>(e =>
        {
            e.HasKey(x => x.Id);
            // One membership per (list, contact) — re-adding the same contact is a no-op.
            e.HasIndex(x => new { x.ContactListId, x.ContactId }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            // Hard-deleting a list or contact also clears its membership rows.
            e.HasOne<ContactList>()
                .WithMany()
                .HasForeignKey(x => x.ContactListId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Contact>()
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Message>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Body).IsRequired().HasMaxLength(4096);
            e.Property(x => x.Direction).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ExternalMessageId).HasMaxLength(128);
            e.Property(x => x.ErrorCode).HasMaxLength(32);
            e.Property(x => x.Category).HasMaxLength(32);
            e.Property(x => x.MetaCostUsd).HasPrecision(10, 6);
            // Inbound media metadata (bytes live in MessageMedia). All nullable — text messages leave them null.
            e.Property(x => x.MediaType).HasMaxLength(20);
            e.Property(x => x.MediaMimeType).HasMaxLength(128);
            e.Property(x => x.MediaFileName).HasMaxLength(512);
            e.Property(x => x.MetaMediaId).HasMaxLength(256);
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => x.ContactId);
            // Unique per wamid (filtered to non-null): fast status-webhook lookup AND a hard guard against
            // duplicate inbound rows — the app-level dedup is blind to a concurrent non-identical redelivery,
            // so the DB is the backstop (a losing insert fails the batch and the retry hits the idempotent
            // path). Every Meta wamid is globally unique, so this never rejects a legitimate message (M1).
            e.HasIndex(x => x.ExternalMessageId)
                .IsUnique()
                .HasFilter("\"ExternalMessageId\" IS NOT NULL");
            e.HasIndex(x => x.WabaConnectionId);
            e.HasIndex(x => x.ConversationId);      // thread history lookup
            e.HasIndex(x => x.CampaignId);          // campaign delivery rollup
            e.HasOne(x => x.Contact)
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.WabaConnection)
                .WithMany()
                .HasForeignKey(x => x.WabaConnectionId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Conversation)
                .WithMany()
                .HasForeignKey(x => x.ConversationId)
                .OnDelete(DeleteBehavior.Restrict);   // conversations are soft-deleted, never hard-removed
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<MessageMedia>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ContentType).IsRequired().HasMaxLength(128);
            e.Property(x => x.Data).IsRequired();
            e.Property(x => x.StoragePath).HasMaxLength(512);
            // Retention sweep scans by age.
            e.HasIndex(x => x.CreatedAt);
            // 1:1 with Message — one media blob per media message.
            e.HasIndex(x => x.MessageId).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasOne(x => x.Message)
                .WithOne(x => x.Media)
                .HasForeignKey<MessageMedia>(x => x.MessageId)
                .OnDelete(DeleteBehavior.Cascade);   // blob is a strict child of its message
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // Same tenant isolation as Message. The download job writes with CompanyId stamped explicitly +
            // IgnoreQueryFilters (it runs in the Hangfire scope with no tenant context).
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Conversation>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.LastMessageBody).HasMaxLength(512);
            e.Property(x => x.LastMessageDirection).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.BotState).HasConversion<string>().HasMaxLength(20).IsRequired();

            // The auto-resume job scans for due threads across every tenant, so it filters on
            // BotResumesAt alone — a partial index keeps it off the (much larger) set of active threads.
            e.HasIndex(x => x.BotResumesAt, "IX_Conversations_BotResumesAt")
                .HasFilter("\"BotResumesAt\" IS NOT NULL");

            // The same job also sweeps pauses with NO resume time, judging them by how long the thread
            // has been silent. Partial again: paused threads are a tiny slice of the table, so this stays
            // small however many conversations pile up.
            e.HasIndex(x => new { x.BotState, x.LastMessageAt }, "IX_Conversations_PausedIdle")
                .HasFilter("\"BotState\" = 'Paused'");

            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => x.ContactId);
            e.HasIndex(x => new { x.CompanyId, x.LastMessageAt });   // inbox sort within a tenant
            // "Mine" / "Unassigned" inbox filters, within a tenant.
            e.HasIndex(x => new { x.CompanyId, x.AssignedUserId }, "IX_Conversations_Assignee");
            e.Property(x => x.AdSourceType).HasMaxLength(20);
            e.Property(x => x.AdSourceId).HasMaxLength(64);
            e.Property(x => x.AdHeadline).HasMaxLength(300);
            e.Property(x => x.AdSourceUrl).HasMaxLength(1000);
            e.Property(x => x.AdCtwaClid).HasMaxLength(256);
            // "Chats from ads" filter and per-ad counts; partial, since most chats never came from an ad.
            e.HasIndex(x => new { x.CompanyId, x.AdSourceId }, "IX_Conversations_AdSource")
                .HasFilter("\"AdSourceId\" IS NOT NULL");
            e.Property(x => x.AiIntent).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.AiLead).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.AiNote).HasMaxLength(200);

            // One OPEN conversation per (company, contact, WABA number). Partial-unique mirrors the
            // Subscriptions "active" index: Status is stored as text, so the filter is on 'Open'.
            // Closed threads (a future feature) are excluded, so a contact can keep history plus one
            // live thread. FindOrCreate tolerates a concurrent insert on this index (catch + re-query).
            e.HasIndex(x => new { x.CompanyId, x.ContactId, x.WabaConnectionId }, "UX_Conversations_OpenThread")
                .IsUnique()
                .HasFilter("\"Status\" = 'Open'");

            e.HasOne(x => x.Contact)
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.WabaConnection)
                .WithMany()
                .HasForeignKey(x => x.WabaConnectionId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // Tenant isolation (Phase 1.1/1.3): SuperAdmin bypasses; everyone else sees only their own
            // company. The webhook writer sets CompanyId explicitly + IgnoreQueryFilters (it has no JWT).
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Plan>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(120);
            e.HasIndex(x => x.Name).IsUnique();          // plan name is platform-unique
            e.Property(x => x.Price).HasColumnType("numeric(12,2)");
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("USD");
            e.Property(x => x.FeatureFlags)               // capability grants — Postgres text[]
                .HasColumnType("text[]")
                .IsRequired()
                .HasDefaultValueSql("'{}'::text[]");
            // Legacy — checkout no longer needs it.
            e.Property(x => x.StripePriceId).HasMaxLength(100);
            e.Property(x => x.BillingInterval).HasConversion<string>().HasMaxLength(10).IsRequired()
                .HasDefaultValue(BillingInterval.Month).HasSentinel((BillingInterval)(-1));
            e.Property(x => x.BillingIntervalCount).HasDefaultValue(1);
            e.HasOne<Features.Companies.Company>()
                .WithMany()
                .HasForeignKey(x => x.OnlyForCompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            // Platform catalog — NO tenant query filter (shared across all companies, like Company).
        });

        modelBuilder.Entity<Subscription>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            // Stripe Subscription ID — null for manually-assigned rows. Unique when set.
            e.Property(x => x.StripeSubscriptionId).HasMaxLength(100);
            e.HasIndex(x => x.StripeSubscriptionId, "UX_Subscriptions_StripeSubscriptionId")
                .IsUnique()
                .HasFilter("\"StripeSubscriptionId\" IS NOT NULL");
            e.HasIndex(x => x.CompanyId);
            // One ACTIVE subscription per company — partial unique index. Cancelled/Inactive
            // rows are excluded, so historical subscriptions can coexist. The named overload
            // declares a SECOND, distinct index on CompanyId (a bare HasIndex(x => x.CompanyId)
            // would reuse the plain index builder above instead of adding a new one).
            e.HasIndex(x => x.CompanyId, "UX_Subscriptions_CompanyId_Active")
                .IsUnique()
                .HasFilter("\"Status\" = 'Active'");
            e.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Plan)
                .WithMany()
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Restrict);

            // Extra message credits from add-on packages — defaults to 0 for existing rows.
            e.Property(x => x.ExtraMessageCredits).HasDefaultValue(0);
            e.Ignore(x => x.AccessEndsAt);

            // Tenant isolation (Phase 1.1/1.3): SuperAdmin bypasses; everyone else sees only
            // their own company. IsActive is intentionally left out (mirrors WabaConnection).
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<MessagePackage>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(120);
            e.HasIndex(x => x.Name).IsUnique();          // package name is platform-unique
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Price).HasColumnType("numeric(12,2)");
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("USD");
            // Platform catalog — NO tenant query filter (shared across all companies, like Plan).
        });

        modelBuilder.Entity<PackagePurchase>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.PackageName).IsRequired().HasMaxLength(120);
            // One top-up per paid checkout, whatever Stripe redelivers.
            e.Property(x => x.StripeCheckoutSessionId).HasMaxLength(255);
            e.HasIndex(x => x.StripeCheckoutSessionId)
                .IsUnique()
                .HasFilter("\"StripeCheckoutSessionId\" IS NOT NULL");
            e.Property(x => x.Price).HasColumnType("numeric(12,2)");
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("USD");
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => new { x.CompanyId, x.CreatedAt });   // history list, newest first
            e.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Subscription)
                .WithMany()
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Package)
                .WithMany()
                .HasForeignKey(x => x.PackageId)
                .OnDelete(DeleteBehavior.Restrict);

            // Tenant-scoped audit history — same filter as Subscription.
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<SubscriptionPurchase>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.PlanName).IsRequired().HasMaxLength(120);
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16).IsRequired();
            // One granted period per paid invoice.
            e.Property(x => x.StripeInvoiceId).HasMaxLength(100);
            e.HasIndex(x => x.StripeInvoiceId)
                .IsUnique()
                .HasFilter("\"StripeInvoiceId\" IS NOT NULL");
            e.Property(x => x.Price).HasColumnType("numeric(12,2)");
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("USD");
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => new { x.CompanyId, x.CreatedAt });   // history list, newest first
            e.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Subscription)
                .WithMany()
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Plan)
                .WithMany()
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PayHereOrder)
                .WithMany()
                .HasForeignKey(x => x.PayHereOrderId)
                .OnDelete(DeleteBehavior.Restrict);

            // Tenant-scoped audit history — same filter as Subscription.
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<PayHereOrder>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasColumnType("numeric(12,2)");
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("USD");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
            e.Property(x => x.PayHerePaymentId).HasMaxLength(100);
            e.Property(x => x.StatusMessage).HasMaxLength(500);
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => new { x.CompanyId, x.CreatedAt });   // history list, newest first
            e.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Plan)
                .WithMany()
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Restrict);

            // Written by the webhook job (no HTTP tenant context) via IgnoreQueryFilters + explicit
            // CompanyId — same pattern as SubscriptionPurchase/Invoice.
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Template>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(512);
            e.Property(x => x.Language).IsRequired().HasMaxLength(20);
            e.Property(x => x.WabaId).IsRequired().HasMaxLength(64);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ParameterFormat).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.MetaTemplateId).HasMaxLength(128);
            e.Property(x => x.RejectionReason).HasMaxLength(2048);

            // The normalized component tree is stored as jsonb. A value converter handles
            // (de)serialization; the comparer lets EF detect edits to the object graph.
            var componentsConverter = new ValueConverter<TemplateComponents, string>(
                v => JsonSerializer.Serialize(v, ComponentsJsonOptions),
                v => JsonSerializer.Deserialize<TemplateComponents>(v, ComponentsJsonOptions) ?? new TemplateComponents());
            var componentsComparer = new ValueComparer<TemplateComponents>(
                (a, b) => JsonSerializer.Serialize(a, ComponentsJsonOptions) == JsonSerializer.Serialize(b, ComponentsJsonOptions),
                v => v == null ? 0 : JsonSerializer.Serialize(v, ComponentsJsonOptions).GetHashCode(),
                v => JsonSerializer.Deserialize<TemplateComponents>(JsonSerializer.Serialize(v, ComponentsJsonOptions), ComponentsJsonOptions)!);
            e.Property(x => x.Components)
                .HasColumnType("jsonb")
                .IsRequired()
                .HasConversion(componentsConverter, componentsComparer);

            // Uniqueness is per-company on (Name, Language) — same name + different language is a
            // separate variant (mirrors the (CompanyId, Phone) convention on Contact).
            e.HasIndex(x => new { x.CompanyId, x.Name, x.Language }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.MetaTemplateId);   // fast lookup by Meta id for the status webhook (5.2)
            e.HasOne(x => x.WabaConnection)
                .WithMany()
                .HasForeignKey(x => x.WabaConnectionId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // Tenant isolation (Phase 1.1/1.3): SuperAdmin bypasses; everyone else sees only their
            // own company. IsActive is intentionally left out (mirrors WabaConnection).
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<TemplateMediaSample>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ContentType).IsRequired().HasMaxLength(128);
            e.Property(x => x.FileName).HasMaxLength(512);
            e.Property(x => x.MetaHandle).HasMaxLength(2048);
            e.Property(x => x.Data).IsRequired();
            e.HasIndex(x => x.CompanyId);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // Same tenant isolation as Template.
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Campaign>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ScheduleType).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.VariableMapping).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.RecurrenceCron).HasMaxLength(120);
            e.Property(x => x.HangfireJobId).HasMaxLength(128);
            // ContactListId kept as nullable legacy column; use CampaignContactLists for actual targeting.
            e.Property(x => x.ContactListId).IsRequired(false);
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.ScheduledAt);
            e.HasOne(x => x.Template)
                .WithMany()
                .HasForeignKey(x => x.TemplateId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ContactList)
                .WithMany()
                .HasForeignKey(x => x.ContactListId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.ContactLists)
                .WithOne(x => x.Campaign)
                .HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.IndividualContacts)
                .WithOne(x => x.Campaign)
                .HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<CampaignContactList>(e =>
        {
            e.HasKey(x => x.Id);
            // One row per (campaign, list) — adding the same list twice is a no-op.
            e.HasIndex(x => new { x.CampaignId, x.ContactListId }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasOne(x => x.ContactList)
                .WithMany()
                .HasForeignKey(x => x.ContactListId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<CampaignContact>(e =>
        {
            e.HasKey(x => x.Id);
            // One row per (campaign, contact) — adding the same contact twice is a no-op.
            e.HasIndex(x => new { x.CampaignId, x.ContactId }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasOne(x => x.Contact)
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<CampaignRecipient>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ErrorCode).HasMaxLength(64);
            e.Property(x => x.ResolvedVariables).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.IdempotencyKey).IsRequired().HasMaxLength(256);
            // One row per (campaign, contact) — re-sending to the same contact is idempotent.
            e.HasIndex(x => new { x.CampaignId, x.ContactId }).IsUnique();
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.MessageId);
            e.HasOne(x => x.Campaign)
                .WithMany(c => c.Recipients)
                .HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contact)
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Message)
                .WithMany()
                .HasForeignKey(x => x.MessageId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(40).IsRequired();
            e.Property(x => x.Title).IsRequired().HasMaxLength(300);
            e.Property(x => x.Body).IsRequired().HasMaxLength(1000);
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => new { x.CompanyId, x.IsRead, x.CreatedAt });
            // One warning per type per campaign — makes the checker job idempotent.
            e.HasIndex(x => new { x.CampaignId, x.Type }, "UX_Notifications_CampaignId_Type")
                .IsUnique()
                .HasFilter("\"CampaignId\" IS NOT NULL");
            // One approval per type per template — makes the sync job idempotent.
            e.HasIndex(x => new { x.TemplateId, x.Type }, "UX_Notifications_TemplateId_Type")
                .IsUnique()
                .HasFilter("\"TemplateId\" IS NOT NULL");
            e.HasOne(x => x.Campaign)
                .WithMany()
                .HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Template)
                .WithMany()
                .HasForeignKey(x => x.TemplateId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<wa_api.Features.Companies.Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Invoice>(e =>
        {
            e.HasKey(x => x.Id);
            // StripeInvoiceId is the idempotency key — replayed invoice.paid events collide here.
            e.Property(x => x.StripeInvoiceId).IsRequired().HasMaxLength(100);
            e.HasIndex(x => x.StripeInvoiceId).IsUnique();
            e.Property(x => x.StripeSubscriptionId).HasMaxLength(100);
            e.HasIndex(x => x.StripeSubscriptionId);
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3);
            e.Property(x => x.Status).IsRequired().HasMaxLength(20);
            e.Property(x => x.HostedInvoiceUrl).HasMaxLength(2048);
            e.Property(x => x.InvoicePdfUrl).HasMaxLength(2048);
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => new { x.CompanyId, x.PaidAt });
            e.HasOne<Features.Companies.Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<BillingConsent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10).IsRequired();
            e.Property(x => x.ItemName).IsRequired().HasMaxLength(120);
            e.Property(x => x.Price).HasColumnType("numeric(12,2)");
            e.Property(x => x.Currency).IsRequired().HasMaxLength(3);
            e.Property(x => x.BillingInterval).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Wording).IsRequired().HasMaxLength(1000);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.Property(x => x.StripeCheckoutSessionId).HasMaxLength(255);
            e.HasIndex(x => new { x.CompanyId, x.AcceptedAt });
            e.HasOne<Features.Companies.Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<ProcessedStripeEvent>(e =>
        {
            // The Stripe event id is the natural dedup key — a redelivered event collides on the PK.
            e.HasKey(x => x.StripeEventId);
            e.Property(x => x.StripeEventId).HasMaxLength(255);
            e.Property(x => x.EventType).HasMaxLength(100);
            // No CompanyId / tenant filter: this is platform-plane billing plumbing written from the
            // webhook job (no HttpContext), mirroring how Stripe rows are handled with IgnoreQueryFilters.
        });

        modelBuilder.Entity<AutoReplyRule>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(120);
            e.Property(x => x.Trigger).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ReplyBody).IsRequired().HasMaxLength(4096);
            e.Property(x => x.Terms)                      // trigger terms — Postgres text[]
                .HasColumnType("text[]")
                .IsRequired()
                .HasDefaultValueSql("'{}'::text[]");

            // Rule name is unique PER COMPANY, not globally.
            e.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
            // The engine's fetch is (CompanyId, IsActive, IsEnabled) ordered by Priority — one index covers it.
            e.HasIndex(x => new { x.CompanyId, x.Priority });

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<BotProfile>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.BusinessName).IsRequired().HasMaxLength(200);
            e.Property(x => x.BusinessDescription).IsRequired().HasMaxLength(2000);
            e.Property(x => x.ToneNotes).HasMaxLength(500);
            e.Property(x => x.Location).HasMaxLength(500);
            e.Property(x => x.ContactNote).HasMaxLength(500);
            e.Property(x => x.BookingInstructions).HasMaxLength(1000);
            e.Property(x => x.ResumeBotAfterIdleHours).HasDefaultValue(24);
            e.Property(x => x.HandoffResumeMinutes).HasDefaultValue(0);
            e.Property(x => x.HumanReplyPauseMinutes).HasDefaultValue(BotProfile.DefaultHumanReplyPauseMinutes);
            e.Property(x => x.HandoffAlertPhones)
                .HasColumnType("text[]")
                .IsRequired()
                .HasDefaultValueSql("'{}'::text[]");
            // A short ordered list read and written whole with the profile — a table of its own would
            // add a join to every reply for no query that ever needs a single step.
            e.OwnsMany(x => x.FollowUpSteps, s => s.ToJson());
            e.Property(x => x.PreferredLanguage).HasMaxLength(60);
            e.Property(x => x.CurrencyLabel).HasMaxLength(10);
            e.Property(x => x.IndustryRules).HasMaxLength(2000);
            // No HasDefaultValue(true): EF would then skip an explicit false on insert (false is the CLR
            // default) and the database default would turn bookings back on. Existing rows get true from
            // the migration's column default instead.

            // Exactly one profile per company, enforced rather than assumed — the reply job reads it with
            // SingleOrDefault and a second row would make the bot's persona depend on insertion order.
            e.HasIndex(x => x.CompanyId).IsUnique();

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<BotFaq>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Question).IsRequired().HasMaxLength(500);
            e.Property(x => x.Answer).IsRequired().HasMaxLength(2000);

            // The prompt builder fetches a company's whole enabled set ordered by SortOrder.
            e.HasIndex(x => new { x.CompanyId, x.SortOrder });

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<BotLink>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).IsRequired().HasMaxLength(100);
            e.Property(x => x.Url).IsRequired().HasMaxLength(2000);
            e.Property(x => x.WhenToShare).HasMaxLength(500);
            e.Property(x => x.Message).HasMaxLength(300);

            e.HasIndex(x => new { x.CompanyId, x.SortOrder });

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<AiReplyLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Model).IsRequired().HasMaxLength(60);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Error).HasMaxLength(2000);
            e.Property(x => x.ToolCallsJson).HasColumnType("jsonb");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.CostUsd).HasPrecision(12, 6);

            // Two reads: the daily budget count (CompanyId + CreatedAt) and "what did the bot do on this
            // thread" when a reply needs explaining. One composite index serves the first, which is the
            // one on the hot path — it runs before every AI reply.
            e.HasIndex(x => new { x.CompanyId, x.CreatedAt });
            e.HasIndex(x => x.ConversationId);

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<AppointmentType>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Price).HasPrecision(18, 2);

            // Name is unique PER COMPANY, and only among live rows — retiring a type must not reserve
            // its name forever. Mirrors the partial-unique pattern used for open conversations.
            e.HasIndex(x => new { x.CompanyId, x.Name }, "UX_AppointmentTypes_Name")
                .IsUnique()
                .HasFilter("\"IsActive\" = TRUE");

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<BusinessHours>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.DayOfWeek).HasConversion<string>().HasMaxLength(20).IsRequired();

            // The availability calculator reads the whole weekly schedule for one company on every
            // query, so a plain tenant index is exactly the access pattern.
            e.HasIndex(x => new { x.CompanyId, x.DayOfWeek });

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<QuickReply>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Shortcut).IsRequired().HasMaxLength(32);
            e.Property(x => x.Body).IsRequired().HasMaxLength(4096);
            e.HasIndex(x => new { x.CompanyId, x.Shortcut }, "UX_QuickReplies_Shortcut").IsUnique();
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<CalendarBlackout>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).IsRequired().HasMaxLength(200);

            // Every read is "blackouts overlapping this window for this company".
            e.HasIndex(x => new { x.CompanyId, x.StartUtc });

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<Appointment>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.CancellationReason).HasMaxLength(500);
            e.Property(x => x.ExternalSyncStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ExternalSyncError).HasMaxLength(500);

            // The calendar grid's range scan, within a tenant.
            e.HasIndex(x => new { x.CompanyId, x.StartUtc });
            e.HasIndex(x => x.ContactId);
            e.HasIndex(x => x.ConversationId);
            // The hold sweeper's scan: expirable rows only, so the index stays tiny.
            e.HasIndex(x => x.HoldExpiresAt).HasFilter("\"HoldExpiresAt\" IS NOT NULL");

            e.HasOne(x => x.Contact)
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AppointmentType)
                .WithMany()
                .HasForeignKey(x => x.AppointmentTypeId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Conversation)
                .WithMany()
                .HasForeignKey(x => x.ConversationId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            // NOTE: the overlap guarantee is a Postgres EXCLUDE constraint that EF cannot express — it is
            // created by raw SQL in the migration. See Appointment's docs for why a read-then-write check
            // is not a substitute.
            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });

        modelBuilder.Entity<ClinicCrmConnection>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.BaseUrl).IsRequired().HasMaxLength(500);
            e.Property(x => x.ClientId).IsRequired().HasMaxLength(200);
            e.Property(x => x.ClientSecret).IsRequired().HasMaxLength(2048).HasConversion(secretConverter);
            e.Property(x => x.LastError).HasMaxLength(500);

            // One live connection per company — the bot must never have to choose between two CRMs.
            e.HasIndex(x => x.CompanyId, "UX_ClinicCrmConnections_Company")
                .IsUnique()
                .HasFilter("\"IsActive\" = TRUE");

            e.HasOne<Company>()
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => _tenant.IsSuperAdmin || x.CompanyId == _tenant.CompanyId);
        });
    }
}
