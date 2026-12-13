using System.Text.Json;
using System.Text.Json.Serialization;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using wa_api.Common.Tenancy;
using wa_api.Features.Bot.Entities;
using wa_api.Features.Conversations.Dtos;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Conversations.Realtime;
using wa_api.Features.Messages.Entities;
using wa_api.Features.Webhooks.Handlers.Coexistence;
using wa_api.Features.Webhooks.Payloads;
using wa_api.Features.Webhooks.Processing;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;
using Xunit;

namespace wa_api.Tests.Webhooks;

/// <summary>
/// Pins the coexistence webhooks (number shared with the WhatsApp Business app): phone-app replies show in the
/// inbox as outbound and pause the bot, chat history imports with its original times and directions without
/// duplicates, a declined history share is recorded, contacts import without overwriting names, and a partner
/// removal switches the account's numbers off.
/// </summary>
public class CoexistenceWebhookHandlerTests
{
    private const string Business = "94771234567";
    private const string Customer = "94770000001";

    private sealed class Tenant : ITenantContext
    {
        public Guid? CompanyId => null;
        public bool IsSuperAdmin => false;
    }

    private sealed class NoopNotifier : IChatNotifier
    {
        public int Count { get; private set; }
        public Task MessageAsync(Guid companyId, ConversationResponse conversation, ConversationMessageResponse message, CancellationToken ct = default)
        { Count++; return Task.CompletedTask; }
        public Task MessageDeletedAsync(Guid companyId, Guid conversationId, Guid messageId, ConversationResponse conversation, CancellationToken ct = default) => Task.CompletedTask;
        public Task BotStateChangedAsync(Guid companyId, ConversationResponse conversation, CancellationToken ct = default) => Task.CompletedTask;
        public Task BotTypingAsync(Guid companyId, Guid conversationId, bool isTyping, CancellationToken ct = default) => Task.CompletedTask;
        public Task MessageStatusAsync(Guid companyId, Guid conversationId, Guid messageId, MessageStatus status, DateTime? statusAt, string? errorMessage, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class Jobs : IBackgroundJobClient
    {
        public List<Job> Created { get; } = [];
        public string Create(Job job, IState state) { Created.Add(job); return Guid.NewGuid().ToString(); }
        public bool ChangeState(string jobId, IState state, string expectedState) => true;
    }

    private static async Task<(AppDbContext Db, WabaConnection Conn)> SetupAsync()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"coex-{Guid.NewGuid()}").Options, new Tenant());
        var conn = new WabaConnection
        {
            CompanyId = Guid.NewGuid(), PhoneNumberId = "pn-1", WabaId = "waba-1", DisplayPhoneNumber = "+94 77 123 4567",
            EncryptedAccessToken = "t", IsCoexistence = true, Source = WabaConnectionSource.EmbeddedSignup,
        };
        db.WabaConnections.Add(conn);
        await db.SaveChangesAsync();
        return (db, conn);
    }

    private static string Epoch(DateTime utc) => new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeSeconds().ToString();

    private static WebhookContext Ctx(WabaConnection conn, string field, WebhookValue value, string? entryId = null)
        => new() { Field = field, Connection = conn, EntryId = entryId, Change = new WebhookChange { Field = field, Value = value } };

    private static SmbMessageEchoesWebhookHandler EchoHandler(AppDbContext db, NoopNotifier n, WebhookPostCommitActions pc, Jobs j)
        => new(db, n, pc, j, NullLogger<SmbMessageEchoesWebhookHandler>.Instance);

    [Fact]
    public async Task Echo_is_stored_as_free_outbound_pauses_the_bot_and_keeps_the_window()
    {
        var (db, conn) = await SetupAsync();
        var sentAt = DateTime.UtcNow.AddMinutes(-3);
        var notifier = new NoopNotifier();
        var postCommit = new WebhookPostCommitActions(NullLogger<WebhookPostCommitActions>.Instance);

        await EchoHandler(db, notifier, postCommit, new Jobs()).HandleAsync(Ctx(conn, "smb_message_echoes", new WebhookValue
        {
            MessageEchoes = [new WebhookInboundMessage
            {
                From = Business, To = Customer, Id = "wamid.echo1", Timestamp = Epoch(sentAt), Type = "text",
                Text = new WebhookText { Body = "Your order is ready" },
            }],
            Contacts = [new WebhookContact { WaId = Customer, Profile = new WebhookContactProfile { Name = "Nimal" } }],
        }));
        await db.SaveChangesAsync();
        await postCommit.RunAsync();

        var msg = await db.Messages.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(MessageDirection.Outbound, msg.Direction);
        Assert.Equal("Your order is ready", msg.Body);
        Assert.False(msg.Billable);
        Assert.Null(msg.MeteredSubscriptionId);
        Assert.Equal(sentAt, msg.CreatedAt, TimeSpan.FromSeconds(1));

        var conversation = await db.Conversations.IgnoreQueryFilters().SingleAsync();
        Assert.Null(conversation.WindowExpiresAt);                 // phone-app messages don't open a window
        Assert.Equal(ConversationBotState.Paused, conversation.BotState);
        Assert.Equal("Nimal", (await db.Contacts.IgnoreQueryFilters().SingleAsync()).Name);
        Assert.Equal(1, notifier.Count);
    }

    private static async Task SendEchoAsync(AppDbContext db, WabaConnection conn, string wamid)
    {
        var postCommit = new WebhookPostCommitActions(NullLogger<WebhookPostCommitActions>.Instance);
        await EchoHandler(db, new NoopNotifier(), postCommit, new Jobs()).HandleAsync(Ctx(conn, "smb_message_echoes", new WebhookValue
        {
            MessageEchoes = [new WebhookInboundMessage
            {
                From = Business, To = Customer, Id = wamid, Timestamp = Epoch(DateTime.UtcNow), Type = "text",
                Text = new WebhookText { Body = "On my way" },
            }],
        }));
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(null, 60)]   // no bot profile yet: the default hour
    [InlineData(15, 15)]     // the company's own setting
    public async Task Echo_pauses_the_bot_for_the_companys_configured_minutes(int? configured, int expected)
    {
        var (db, conn) = await SetupAsync();
        if (configured is { } minutes)
        {
            db.BotProfiles.Add(new BotProfile { CompanyId = conn.CompanyId, BusinessName = "Shop", HumanReplyPauseMinutes = minutes });
            await db.SaveChangesAsync();
        }

        await SendEchoAsync(db, conn, "wamid.p1");

        var conversation = await db.Conversations.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(ConversationBotState.Paused, conversation.BotState);
        Assert.Equal(DateTime.UtcNow.AddMinutes(expected), conversation.BotResumesAt!.Value, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Echo_leaves_the_bot_on_when_the_company_turned_the_pause_off()
    {
        var (db, conn) = await SetupAsync();
        db.BotProfiles.Add(new BotProfile { CompanyId = conn.CompanyId, BusinessName = "Shop", HumanReplyPauseMinutes = 0 });
        await db.SaveChangesAsync();

        await SendEchoAsync(db, conn, "wamid.p2");

        var conversation = await db.Conversations.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(ConversationBotState.Active, conversation.BotState);
        Assert.Null(conversation.BotResumesAt);
    }

    [Fact]
    public async Task Echo_duplicate_is_ignored_and_revoke_deletes_the_original()
    {
        var (db, conn) = await SetupAsync();
        var handler = EchoHandler(db, new NoopNotifier(), new WebhookPostCommitActions(NullLogger<WebhookPostCommitActions>.Instance), new Jobs());
        var echo = new WebhookInboundMessage { From = Business, To = Customer, Id = "wamid.e1", Type = "text", Text = new WebhookText { Body = "hi" } };

        await handler.HandleAsync(Ctx(conn, "smb_message_echoes", new WebhookValue { MessageEchoes = [echo] }));
        await db.SaveChangesAsync();
        await handler.HandleAsync(Ctx(conn, "smb_message_echoes", new WebhookValue
        {
            MessageEchoes =
            [
                echo,
                new WebhookInboundMessage { From = Business, To = Customer, Id = "wamid.e2", Type = "revoke",
                    Revoke = new WebhookMessageRef { OriginalMessageId = "wamid.e1" } },
            ],
        }));
        await db.SaveChangesAsync();

        var msg = await db.Messages.IgnoreQueryFilters().SingleAsync();
        Assert.True(msg.IsDeleted);
    }

    [Fact]
    public async Task History_imports_both_directions_in_order_once_and_marks_done()
    {
        var (db, conn) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddDays(-30);
        WebhookValue Chunk(int progress) => new()
        {
            Metadata = new WebhookMetadata { DisplayPhoneNumber = Business, PhoneNumberId = "pn-1" },
            History = [new WebhookHistoryChunk
            {
                Metadata = new WebhookHistoryMetadata { Phase = 1, ChunkOrder = 1, Progress = progress },
                Threads = [new WebhookHistoryThread
                {
                    Id = Customer,
                    Messages =
                    [
                        // Out of order on purpose: the reply first.
                        new WebhookInboundMessage { From = Business, Id = "wamid.h2", Timestamp = Epoch(t0.AddMinutes(5)), Type = "text",
                            Text = new WebhookText { Body = "Yes, we're open" }, HistoryContext = new WebhookHistoryContext { Status = "READ" } },
                        new WebhookInboundMessage { From = Customer, FromUserId = "LK.123", Id = "wamid.h1", Timestamp = Epoch(t0), Type = "text",
                            Text = new WebhookText { Body = "Are you open?" } },
                    ],
                }],
            }],
        };

        var handler = new HistoryWebhookHandler(db, new Jobs(), NullLogger<HistoryWebhookHandler>.Instance);
        await handler.HandleAsync(Ctx(conn, "history", Chunk(40)));
        await db.SaveChangesAsync();
        Assert.Equal(CoexistenceSyncStatus.InProgress, (await db.WabaConnections.IgnoreQueryFilters().SingleAsync()).HistorySyncStatus);

        await handler.HandleAsync(Ctx(conn, "history", Chunk(100)));   // redelivery: no duplicates
        await db.SaveChangesAsync();

        var msgs = await db.Messages.IgnoreQueryFilters().OrderBy(m => m.CreatedAt).ToListAsync();
        Assert.Equal(2, msgs.Count);
        Assert.Equal(MessageDirection.Inbound, msgs[0].Direction);
        Assert.Equal(MessageDirection.Outbound, msgs[1].Direction);
        Assert.Equal(MessageStatus.Read, msgs[1].Status);
        Assert.Equal(t0, msgs[0].CreatedAt, TimeSpan.FromSeconds(1));

        var conversation = await db.Conversations.IgnoreQueryFilters().SingleAsync();
        Assert.Equal("Yes, we're open", conversation.LastMessageBody);
        Assert.Equal(0, conversation.UnreadCount);
        Assert.Null(conversation.WindowExpiresAt);
        Assert.Equal(CoexistenceSyncStatus.Done, (await db.WabaConnections.IgnoreQueryFilters().SingleAsync()).HistorySyncStatus);
    }

    [Fact]
    public async Task History_declined_is_recorded()
    {
        var (db, conn) = await SetupAsync();
        await new HistoryWebhookHandler(db, new Jobs(), NullLogger<HistoryWebhookHandler>.Instance).HandleAsync(Ctx(conn, "history", new WebhookValue
        {
            History = [new WebhookHistoryChunk { Errors = [new WebhookError { Code = 2593109, Title = "History sync is turned off" }] }],
        }));
        await db.SaveChangesAsync();

        Assert.Equal(CoexistenceSyncStatus.Declined, (await db.WabaConnections.IgnoreQueryFilters().SingleAsync()).HistorySyncStatus);
        Assert.Empty(await db.Messages.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Contacts_sync_adds_new_fills_missing_names_and_never_overwrites_or_deletes()
    {
        var (db, conn) = await SetupAsync();
        db.Contacts.Add(new() { CompanyId = conn.CompanyId, Phone = "94770000002", Name = "Kept Name" });
        db.Contacts.Add(new() { CompanyId = conn.CompanyId, Phone = "94770000003", Name = "94770000003" });
        await db.SaveChangesAsync();

        await new SmbAppStateSyncWebhookHandler(db, NullLogger<SmbAppStateSyncWebhookHandler>.Instance).HandleAsync(Ctx(conn, "smb_app_state_sync", new WebhookValue
        {
            StateSync =
            [
                new WebhookStateSyncItem { Type = "contact", Action = "add", Contact = new() { FullName = "Kamal Perera", PhoneNumber = "+94 77 000 0001" } },
                new WebhookStateSyncItem { Type = "contact", Action = "add", Contact = new() { FullName = "Phone Name", PhoneNumber = "94770000002" } },
                new WebhookStateSyncItem { Type = "contact", Action = "add", Contact = new() { FirstName = "Sunil", PhoneNumber = "94770000003" } },
                new WebhookStateSyncItem { Type = "contact", Action = "remove", Contact = new() { PhoneNumber = "94770000002" } },
            ],
        }));
        await db.SaveChangesAsync();

        var contacts = await db.Contacts.IgnoreQueryFilters().ToDictionaryAsync(c => c.Phone, c => c.Name);
        Assert.Equal(3, contacts.Count);
        Assert.Equal("Kamal Perera", contacts["94770000001"]);
        Assert.Equal("Kept Name", contacts["94770000002"]);
        Assert.Equal("Sunil", contacts["94770000003"]);
        Assert.Equal(CoexistenceSyncStatus.Done, (await db.WabaConnections.IgnoreQueryFilters().SingleAsync()).ContactsSyncStatus);
    }

    [Fact]
    public async Task Partner_removed_switches_the_accounts_numbers_off()
    {
        var (db, conn) = await SetupAsync();
        var handler = new AccountUpdateWebhookHandler(db, NullLogger<AccountUpdateWebhookHandler>.Instance);
        var value = new WebhookValue
        {
            Event = "PARTNER_REMOVED",
            WabaInfo = new WebhookWabaInfo { WabaId = "waba-1" },
            DisconnectionInfo = new WebhookDisconnectionInfo { Reason = "ACCOUNT_DISCONNECTED", InitiatedBy = "USER" },
        };
        Assert.True(handler.CanHandle("account_update", new WebhookChange { Value = value }));
        Assert.False(handler.CanHandle("account_update", new WebhookChange { Value = new WebhookValue { Event = "VERIFIED_ACCOUNT" } }));

        await handler.HandleAsync(Ctx(conn, "account_update", value, entryId: "partner-business-id"));
        await db.SaveChangesAsync();

        var saved = await db.WabaConnections.IgnoreQueryFilters().SingleAsync();
        Assert.False(saved.IsActive);
        Assert.Equal(WabaConnectionStatus.Disconnected, saved.Status);
        Assert.Contains("account disconnected", saved.HealthCheckErrorMessage);
    }

    [Fact]
    public void Numeric_timestamps_and_string_numbers_deserialize()
    {
        var opts = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            Converters = { new LenientStringConverter() },
        };
        const string json = """
            {"entry":[{"id":"1","changes":[{"field":"history","value":{
              "history":[{"metadata":{"phase":"0","chunk_order":1,"progress":"100"},
                "threads":[{"id":"94770000001","messages":[{"from":"94770000001","id":"w1","timestamp":1739321024,"type":"text","text":{"body":"hi"}}]}]}]}}]}]}
            """;

        var env = JsonSerializer.Deserialize<MetaWebhookEnvelope>(json, opts)!;
        var chunk = env.Entry[0].Changes[0].Value!.History![0];
        Assert.Equal(100, chunk.Metadata!.Progress);
        Assert.Equal("1739321024", chunk.Threads![0].Messages![0].Timestamp);
    }
}
