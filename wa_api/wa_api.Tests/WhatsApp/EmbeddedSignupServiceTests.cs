using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using wa_api.Common.Errors;
using wa_api.Common.Tenancy;
using wa_api.Features.Companies;
using wa_api.Features.WhatsApp;
using wa_api.Features.WhatsApp.EmbeddedSignup;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;
using wa_api.Tests.ClinicCrm;
using Xunit;

namespace wa_api.Tests.WhatsApp;

/// <summary>
/// Pins the self-serve onboarding rules (PRD 4.2b): the company always comes from the JWT for a CompanyAdmin,
/// a number can't be taken from another company, coexistence numbers are never re-registered, and a
/// re-onboarding refreshes the existing row instead of duplicating it.
/// </summary>
public class EmbeddedSignupServiceTests
{
    private const string Waba = "100200300400";
    private const string Phone = "500600700800";

    private sealed class Tenant(Guid? companyId, bool superAdmin = false) : ITenantContext
    {
        public Guid? CompanyId { get; } = companyId;
        public bool IsSuperAdmin { get; } = superAdmin;
    }

    private sealed class FakeMeta : IEmbeddedSignupClient
    {
        public bool OnBizApp { get; init; }
        public string PlatformType { get; init; } = "NOT_APPLICABLE";
        public bool FailExchange { get; init; }
        public List<string> Calls { get; } = [];
        public string? RegisteredPin { get; private set; }

        public Task<string> ExchangeCodeAsync(string code, CancellationToken ct = default)
        {
            Calls.Add("exchange");
            return FailExchange
                ? throw new BusinessRuleException("ES_CODE_EXCHANGE_FAILED", "expired")
                : Task.FromResult("business-token");
        }

        public Task<MetaPhoneNumberInfo> GetPhoneNumberAsync(string phoneNumberId, string token, CancellationToken ct = default)
        {
            Calls.Add("phone");
            return Task.FromResult(new MetaPhoneNumberInfo("+94 77 123 4567", "Acme", "GREEN", OnBizApp, PlatformType));
        }

        public Task SubscribeAppAsync(string wabaId, string token, CancellationToken ct = default)
        {
            Calls.Add("subscribe");
            return Task.CompletedTask;
        }

        public Task RegisterAsync(string phoneNumberId, string pin, string token, CancellationToken ct = default)
        {
            Calls.Add("register");
            RegisteredPin = pin;
            return Task.CompletedTask;
        }

        public Task RequestSmbSyncAsync(string phoneNumberId, string syncType, string token, CancellationToken ct = default)
        {
            Calls.Add("sync:" + syncType);
            return Task.CompletedTask;
        }
    }

    private sealed class AcceptAllValidator : IMetaCredentialValidator
    {
        public Task ValidateAsync(string phoneNumberId, string wabaId, string accessToken, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private static readonly IOptions<MetaOptions> Configured =
        Options.Create(new MetaOptions { AppId = "app", AppSecret = "secret", ConfigId = "cfg" });

    private sealed record Harness(AppDbContext Db, EmbeddedSignupService Service, FakeMeta Meta, RecordingJobs Jobs);

    private static Harness Build(ITenantContext tenant, FakeMeta? meta = null, IOptions<MetaOptions>? options = null,
        string? dbName = null)
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName ?? $"es-{Guid.NewGuid()}").Options,
            tenant);
        meta ??= new FakeMeta();
        var jobs = new RecordingJobs();
        var service = new EmbeddedSignupService(db, tenant, meta, new AcceptAllValidator(), jobs,
            options ?? Configured, NullLogger<EmbeddedSignupService>.Instance);
        return new Harness(db, service, meta, jobs);
    }

    private static async Task<Guid> SeedCompanyAsync(AppDbContext db, string name = "Acme")
    {
        var company = new Company { Id = Guid.NewGuid(), Name = name, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsActive = true };
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        return company.Id;
    }

    private static CompleteEmbeddedSignupRequest Request(bool coexistence = false, Guid? companyId = null)
        => new("one-time-code-123", Waba, Phone, "900900900", coexistence, companyId);

    [Fact]
    public async Task New_number_is_registered_and_saved_for_the_callers_company()
    {
        var companyId = Guid.NewGuid();
        var h = Build(new Tenant(companyId));
        h.Db.Companies.Add(new Company { Id = companyId, Name = "Acme", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsActive = true });
        await h.Db.SaveChangesAsync();

        // A CompanyAdmin can't redirect the number to another company through the body.
        var result = await h.Service.CompleteAsync(Request(companyId: Guid.NewGuid()));

        Assert.Equal(companyId, result.CompanyId);
        Assert.Equal(["exchange", "phone", "subscribe", "register"], h.Meta.Calls);
        Assert.Matches(@"^\d{6}$", h.Meta.RegisteredPin);

        var conn = await h.Db.WabaConnections.SingleAsync();
        Assert.Equal(WabaConnectionSource.EmbeddedSignup, conn.Source);
        Assert.Equal("business-token", conn.EncryptedAccessToken);
        Assert.Equal("secret", conn.AppSecret);   // webhooks verified with the Tech Provider app's secret
        Assert.Equal("+94 77 123 4567", conn.DisplayPhoneNumber);
        Assert.Equal(h.Meta.RegisteredPin, conn.RegistrationPin);
        Assert.False(conn.IsCoexistence);
        Assert.Empty(h.Jobs.Created);
    }

    [Fact]
    public async Task Coexistence_number_skips_register_and_queues_the_sync()
    {
        var companyId = Guid.NewGuid();
        // Meta says the number is on the Business app even though the browser missed the coexistence event.
        var h = Build(new Tenant(companyId), new FakeMeta { OnBizApp = true });
        h.Db.Companies.Add(new Company { Id = companyId, Name = "Acme", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsActive = true });
        await h.Db.SaveChangesAsync();

        await h.Service.CompleteAsync(Request(coexistence: false));

        Assert.DoesNotContain("register", h.Meta.Calls);
        var conn = await h.Db.WabaConnections.SingleAsync();
        Assert.True(conn.IsCoexistence);
        Assert.Null(conn.RegistrationPin);
        var job = Assert.Single(h.Jobs.Created);
        Assert.Equal(typeof(CoexistenceSyncJob), job.Job.Type);
    }

    [Fact]
    public async Task Number_owned_by_another_company_is_rejected_before_any_meta_call()
    {
        var dbName = $"es-{Guid.NewGuid()}";
        var other = Build(new Tenant(null, superAdmin: true), dbName: dbName);
        var otherCompany = await SeedCompanyAsync(other.Db, "Other");
        var mine = await SeedCompanyAsync(other.Db, "Mine");
        other.Db.WabaConnections.Add(new WabaConnection
        {
            CompanyId = otherCompany, PhoneNumberId = Phone, WabaId = Waba, EncryptedAccessToken = "t", AppSecret = "s",
        });
        await other.Db.SaveChangesAsync();

        var h = Build(new Tenant(mine), dbName: dbName);
        var ex = await Assert.ThrowsAsync<ConflictException>(() => h.Service.CompleteAsync(Request()));

        Assert.Equal("WABA_PHONE_NUMBER_DUPLICATE", ex.ErrorCode);
        Assert.Empty(h.Meta.Calls);
    }

    [Fact]
    public async Task Reonboarding_refreshes_the_row_and_reuses_the_pin()
    {
        var dbName = $"es-{Guid.NewGuid()}";
        var seed = Build(new Tenant(null, superAdmin: true), dbName: dbName);
        var companyId = await SeedCompanyAsync(seed.Db);
        seed.Db.WabaConnections.Add(new WabaConnection
        {
            CompanyId = companyId, PhoneNumberId = Phone, WabaId = Waba, EncryptedAccessToken = "old-token",
            AppSecret = "company-own-app-secret", RegistrationPin = "123456",
            Status = WabaConnectionStatus.Invalid, IsActive = false,
        });
        await seed.Db.SaveChangesAsync();

        var h = Build(new Tenant(companyId), dbName: dbName);
        await h.Service.CompleteAsync(Request());

        Assert.Equal("123456", h.Meta.RegisteredPin);
        var conn = await h.Db.WabaConnections.SingleAsync();
        Assert.Equal("business-token", conn.EncryptedAccessToken);
        Assert.Equal("secret", conn.AppSecret);
        Assert.Equal(WabaConnectionStatus.Connected, conn.Status);
        Assert.True(conn.IsActive);
    }

    [Fact]
    public async Task Number_already_on_cloud_api_is_not_registered_again()
    {
        var companyId = Guid.NewGuid();
        var h = Build(new Tenant(companyId), new FakeMeta { PlatformType = "CLOUD_API" });
        h.Db.Companies.Add(new Company { Id = companyId, Name = "Acme", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsActive = true });
        await h.Db.SaveChangesAsync();

        await h.Service.CompleteAsync(Request());

        Assert.DoesNotContain("register", h.Meta.Calls);
        var conn = await h.Db.WabaConnections.SingleAsync();
        Assert.False(conn.IsCoexistence);
        Assert.Equal(WabaConnectionStatus.Connected, conn.Status);
    }

    [Fact]
    public async Task Superadmin_must_name_the_company()
    {
        var h = Build(new Tenant(null, superAdmin: true));
        await Assert.ThrowsAsync<ValidationException>(() => h.Service.CompleteAsync(Request()));
    }

    [Fact]
    public async Task Failed_code_exchange_saves_nothing()
    {
        var companyId = Guid.NewGuid();
        var h = Build(new Tenant(companyId), new FakeMeta { FailExchange = true });
        h.Db.Companies.Add(new Company { Id = companyId, Name = "Acme", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsActive = true });
        await h.Db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => h.Service.CompleteAsync(Request()));
        Assert.Equal("ES_CODE_EXCHANGE_FAILED", ex.ErrorCode);
        Assert.Empty(await h.Db.WabaConnections.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Not_configured_is_refused_and_config_hides_the_button()
    {
        var off = Options.Create(new MetaOptions { AppId = "app", AppSecret = "secret" });   // no ConfigId yet
        var h = Build(new Tenant(Guid.NewGuid()), options: off);

        Assert.False(h.Service.GetConfig().Enabled);
        Assert.Null(h.Service.GetConfig().AppId);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => h.Service.CompleteAsync(Request()));
        Assert.Equal("ES_NOT_CONFIGURED", ex.ErrorCode);
    }
}
