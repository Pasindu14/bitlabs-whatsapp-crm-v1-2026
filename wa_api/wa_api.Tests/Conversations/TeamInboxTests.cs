using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using wa_api.Common.Audit;
using wa_api.Common.Errors;
using wa_api.Common.Tenancy;
using wa_api.Features.Auth;
using wa_api.Features.Contacts;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.Conversations;
using wa_api.Features.Conversations.Dtos;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Conversations.Realtime;
using wa_api.Features.Messages;
using wa_api.Features.Messages.Dtos;
using wa_api.Features.Messages.Entities;
using wa_api.Features.QuickReplies;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;
using Xunit;

namespace wa_api.Tests.Conversations;

/// <summary>
/// Team inbox: assigning chats, tagging contacts, the inbox filters, auto-claim on first reply, and quick
/// replies. Pins tenant scoping on the assignee check, since Users carry no query filter.
/// </summary>
public class TeamInboxTests
{
    private sealed class Tenant(Guid companyId) : ITenantContext
    {
        public Guid? CompanyId { get; } = companyId;
        public bool IsSuperAdmin => false;
    }

    private sealed class RecordingNotifier : IChatNotifier
    {
        public List<ConversationResponse> Updated { get; } = [];
        public Task MessageAsync(Guid companyId, ConversationResponse conversation, ConversationMessageResponse message,
            CancellationToken ct = default) => Task.CompletedTask;
        public Task MessageDeletedAsync(Guid companyId, Guid conversationId, Guid messageId,
            ConversationResponse conversation, CancellationToken ct = default) => Task.CompletedTask;
        public Task BotStateChangedAsync(Guid companyId, ConversationResponse conversation,
            CancellationToken ct = default) => Task.CompletedTask;
        public Task BotTypingAsync(Guid companyId, Guid conversationId, bool isTyping,
            CancellationToken ct = default) => Task.CompletedTask;
        public Task MessageStatusAsync(Guid companyId, Guid conversationId, Guid messageId, MessageStatus status,
            DateTime? statusAt, string? errorMessage, CancellationToken ct = default) => Task.CompletedTask;
        public Task ConversationUpdatedAsync(Guid companyId, ConversationResponse conversation,
            CancellationToken ct = default)
        {
            Updated.Add(conversation);
            return Task.CompletedTask;
        }
    }

    /// <summary>Persists a sent message like the real sender, without calling Meta.</summary>
    private sealed class FakeSender(AppDbContext db) : IWhatsAppMessageSender
    {
        public async Task<Message> SendAsync(Contact contact, WabaConnection waba, string body, Guid? conversationId,
            bool chargeCredit, CancellationToken ct = default)
        {
            var m = new Message
            {
                CompanyId = contact.CompanyId, ContactId = contact.Id, WabaConnectionId = waba.Id,
                ConversationId = conversationId, Body = body, Direction = MessageDirection.Outbound,
                Status = MessageStatus.Accepted, ExternalMessageId = "wamid-" + Guid.NewGuid(),
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
            };
            db.Messages.Add(m);
            await db.SaveChangesAsync(ct);
            return m;
        }

        public Task<Message> SendTemplateAsync(Contact contact, WabaConnection waba, string templateName, string language,
            IReadOnlyList<string> parameters, string renderedBody, Guid? conversationId, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private readonly Guid _companyId = Guid.NewGuid();
    private readonly Guid _otherCompanyId = Guid.NewGuid();
    private readonly AppDbContext _db;
    private readonly RecordingNotifier _notifier = new();
    private readonly User _me;
    private readonly User _colleague;
    private readonly User _outsider;
    private readonly User _leaver;
    private readonly WabaConnection _waba;

    public TeamInboxTests()
    {
        _db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"team-inbox-{Guid.NewGuid()}")
                .AddInterceptors(new AuditInterceptor(new HttpContextAccessor()))   // stamps CompanyId from the tenant, like production
                .Options,
            new Tenant(_companyId));

        _me = NewUser("Pasi", _companyId, UserRole.CompanyAdmin);
        _colleague = NewUser("Nimal", _companyId, UserRole.Agent);
        _outsider = NewUser("Other Co", _otherCompanyId, UserRole.Agent);
        _leaver = NewUser("Left", _companyId, UserRole.Agent, active: false);
        _waba = new WabaConnection
        {
            Id = Guid.NewGuid(), CompanyId = _companyId, PhoneNumberId = "pn-" + Guid.NewGuid(), WabaId = "waba-1",
            DisplayPhoneNumber = "+94 74 415 4100", EncryptedAccessToken = "token",
            Status = WabaConnectionStatus.Connected, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        _db.AddRange(_me, _colleague, _outsider, _leaver, _waba);
        _db.SaveChanges();
    }

    private static User NewUser(string name, Guid companyId, UserRole role, bool active = true) => new()
    {
        Id = Guid.NewGuid(), Email = $"{Guid.NewGuid()}@x.lk", PasswordHash = "x", FullName = name, Role = role,
        CompanyId = companyId, IsActive = active, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
    };

    private ConversationService Service(Guid? actingUser = null)
    {
        var http = new HttpContextAccessor();
        if (actingUser is { } id)
            http.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", id.ToString())], "test")),
            };
        return new ConversationService(_db, new FakeSender(_db), _notifier, http);
    }

    private Conversation AddConversation(string phone, List<string>? tags = null, bool windowOpen = true)
    {
        var contact = new Contact
        {
            Id = Guid.NewGuid(), CompanyId = _companyId, Phone = phone, Name = "C " + phone, Tags = tags ?? [],
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        var conversation = new Conversation
        {
            Id = Guid.NewGuid(), CompanyId = _companyId, Contact = contact, WabaConnectionId = _waba.Id,
            LastMessageAt = DateTime.UtcNow, WindowExpiresAt = windowOpen ? DateTime.UtcNow.AddHours(5) : null,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        _db.AddRange(contact, conversation);
        _db.SaveChanges();
        return conversation;
    }

    // ── Assignment ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Assign_to_teammate_sets_owner_and_pushes_update()
    {
        var c = AddConversation("94770000001");

        var result = await Service(_me.Id).AssignAsync(c.Id, _colleague.Id);

        Assert.Equal(_colleague.Id, result.AssignedUserId);
        Assert.NotNull((await _db.Conversations.FindAsync(c.Id))!.AssignedAt);
        Assert.Single(_notifier.Updated);
    }

    [Fact]
    public async Task Assign_to_user_of_another_company_is_refused()
    {
        var c = AddConversation("94770000002");

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service(_me.Id).AssignAsync(c.Id, _outsider.Id));
        Assert.Equal("ASSIGNEE_INVALID", ex.ErrorCode);
    }

    [Fact]
    public async Task Assign_to_deactivated_member_is_refused()
    {
        var c = AddConversation("94770000003");

        await Assert.ThrowsAsync<BusinessRuleException>(() => Service(_me.Id).AssignAsync(c.Id, _leaver.Id));
    }

    [Fact]
    public async Task Unassign_clears_owner()
    {
        var c = AddConversation("94770000004");
        await Service(_me.Id).AssignAsync(c.Id, _colleague.Id);

        var result = await Service(_me.Id).AssignAsync(c.Id, null);

        Assert.Null(result.AssignedUserId);
        Assert.Null((await _db.Conversations.FindAsync(c.Id))!.AssignedAt);
    }

    [Fact]
    public async Task First_reply_claims_an_unassigned_chat()
    {
        var c = AddConversation("94770000005");

        await Service(_me.Id).SendMessageAsync(c.Id, "Hi!");

        Assert.Equal(_me.Id, (await _db.Conversations.FindAsync(c.Id))!.AssignedUserId);
    }

    [Fact]
    public async Task Reply_never_steals_a_chat_someone_else_owns()
    {
        var c = AddConversation("94770000006");
        await Service(_me.Id).AssignAsync(c.Id, _colleague.Id);

        await Service(_me.Id).SendMessageAsync(c.Id, "Covering for Nimal");

        Assert.Equal(_colleague.Id, (await _db.Conversations.FindAsync(c.Id))!.AssignedUserId);
    }

    [Fact]
    public async Task Assignees_lists_only_this_company_and_flags_inactive()
    {
        var list = await Service(_me.Id).GetAssigneesAsync();

        Assert.Equal(3, list.Count);
        Assert.DoesNotContain(list, a => a.Id == _outsider.Id);
        Assert.False(list.Single(a => a.Id == _leaver.Id).IsActive);
    }

    // ── Filters ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Filters_mine_unassigned_tag_and_ads()
    {
        var mine = AddConversation("94770000010", ["Lead"]);
        var theirs = AddConversation("94770000011", ["Paid"]);
        var open = AddConversation("94770000012");
        var fromAd = AddConversation("94770000013");
        mine.AssignedUserId = _me.Id;
        theirs.AssignedUserId = _colleague.Id;
        fromAd.AdSourceId = "120210000000";
        fromAd.AdHeadline = "Free consultation";
        await _db.SaveChangesAsync();
        var svc = Service(_me.Id);

        var (m, _) = await svc.GetPagedAsync(1, 50, null, new ConversationListFilter(Assigned: "me"));
        var (u, _) = await svc.GetPagedAsync(1, 50, null, new ConversationListFilter(Assigned: "unassigned"));
        var (t, _) = await svc.GetPagedAsync(1, 50, null, new ConversationListFilter(Tag: "Paid"));
        var (a, _) = await svc.GetPagedAsync(1, 50, null, new ConversationListFilter(FromAds: true));

        Assert.Equal([mine.Id], m.Select(x => x.Id));
        Assert.Equal(new[] { open.Id, fromAd.Id }.OrderBy(x => x), u.Select(x => x.Id).OrderBy(x => x));
        Assert.Equal([theirs.Id], t.Select(x => x.Id));
        var ad = Assert.Single(a);
        Assert.Equal("Free consultation", ad.Ad?.Headline);
    }

    [Fact]
    public async Task Mine_without_a_user_is_empty_not_everything()
    {
        var c = AddConversation("94770000014");
        c.AssignedUserId = _me.Id;
        await _db.SaveChangesAsync();

        var (items, _) = await Service(actingUser: null).GetPagedAsync(1, 50, null, new ConversationListFilter(Assigned: "me"));

        Assert.Empty(items);
    }

    // ── Tags ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SetTags_folds_spelling_onto_existing_company_tag()
    {
        AddConversation("94770000020", ["Lead"]);
        var c = AddConversation("94770000021");

        var result = await Service(_me.Id).SetTagsAsync(c.Id, ["  lead ", "VIP", "vip"]);

        Assert.Equal(["Lead", "VIP"], result.Tags);
        Assert.Single(_notifier.Updated);
    }

    [Fact]
    public void Normalize_trims_dedupes_and_enforces_limits()
    {
        Assert.Equal(["Follow up", "Paid"], ContactTags.Normalize(["  Follow   up ", "", "Paid", "PAID"]));
        Assert.Throws<BusinessRuleException>(() => ContactTags.Normalize([new string('x', ContactTags.MaxLength + 1)]));
        Assert.Throws<BusinessRuleException>(() =>
            ContactTags.Normalize(Enumerable.Range(0, ContactTags.MaxTags + 1).Select(i => "t" + i)));
    }

    [Fact]
    public void Tag_queries_translate_for_postgres()
    {
        // The in-memory provider can't prove these translate for Npgsql (the first draft didn't).
        using var pg = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost;Database=x").Options,
            new Tenant(_companyId));

        var tagsSql = ConversationService.TaggedContactsQuery(pg).ToQueryString();
        var filterSql = pg.Conversations.Where(c => c.Contact.Tags.Contains("Lead")).ToQueryString();

        Assert.Contains("cardinality", tagsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Tags\" @> ARRAY", filterSql);   // containment: the GIN index can serve it
    }

    // ── Quick replies ───────────────────────────────────────────────────────

    [Fact]
    public async Task QuickReply_normalises_shortcut_and_rejects_duplicates()
    {
        var svc = new QuickReplyService(_db);

        var created = await svc.CreateAsync(new SaveQuickReplyRequest("/Price", "Our price is LKR 5,000, {{name}}."));
        Assert.Equal("price", created.Shortcut);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => svc.CreateAsync(new SaveQuickReplyRequest("price", "dup")));
        Assert.Equal("QUICK_REPLY_DUPLICATE", ex.ErrorCode);

        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.CreateAsync(new SaveQuickReplyRequest("has space", "x")));
    }

    [Fact]
    public async Task QuickReply_update_and_delete()
    {
        var svc = new QuickReplyService(_db);
        var created = await svc.CreateAsync(new SaveQuickReplyRequest("hours", "9 to 5"));

        var updated = await svc.UpdateAsync(created.Id, new SaveQuickReplyRequest("hours", "8 to 6"));
        Assert.Equal("8 to 6", updated.Body);

        await svc.DeleteAsync(created.Id);
        await svc.DeleteAsync(created.Id);   // idempotent
        Assert.Empty(await svc.GetAllAsync());
    }
}
