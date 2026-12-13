using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using wa_api.Common.Tenancy;
using wa_api.Features.Bot.Ai;
using wa_api.Features.Bot.Ai.Tools;
using wa_api.Features.Bot.Entities;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.Conversations.Dtos;
using wa_api.Features.Conversations.Entities;
using wa_api.Features.Conversations.Insights;
using wa_api.Features.Conversations.Realtime;
using wa_api.Features.Messages.Dtos;
using wa_api.Features.Messages.Entities;
using wa_api.Features.WhatsApp.Entities;
using wa_api.Infrastructure.Persistence;
using Xunit;

namespace wa_api.Tests.Conversations;

public class ConversationInsightJobTests
{
    private sealed class Tenant : ITenantContext
    {
        public Guid? CompanyId => null;
        public bool IsSuperAdmin => false;
    }

    private sealed class FakePlanner(string? answer) : IAiReplyPlanner
    {
        public int Calls { get; private set; }
        public string? LastQuestion { get; private set; }
        public bool IsConfigured => true;
        public string Model => "claude-haiku-4-5";
        public Task<AiReplyPlan> PlanAsync(AiTurnContext ctx, IBotToolExecutor tools, int maxToolIterations, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<AiAskResult> AskAsync(string system, string question, int maxTokens, CancellationToken ct = default)
        {
            Calls++;
            LastQuestion = question;
            return Task.FromResult(new AiAskResult(answer, new AiUsage(200, 30, 0, 0)));
        }
    }

    private sealed class UsageLog : IAiUsageLogger
    {
        public List<AiUsageEntry> Entries { get; } = [];
        public Task LogAsync(AiUsageEntry entry, CancellationToken ct = default) { Entries.Add(entry); return Task.CompletedTask; }
    }

    private sealed class Notifier : IChatNotifier
    {
        public List<ConversationResponse> Updates { get; } = [];
        public Task MessageAsync(Guid companyId, ConversationResponse conversation, ConversationMessageResponse message, CancellationToken ct = default) => Task.CompletedTask;
        public Task MessageDeletedAsync(Guid companyId, Guid conversationId, Guid messageId, ConversationResponse conversation, CancellationToken ct = default) => Task.CompletedTask;
        public Task BotStateChangedAsync(Guid companyId, ConversationResponse conversation, CancellationToken ct = default) => Task.CompletedTask;
        public Task ConversationUpdatedAsync(Guid companyId, ConversationResponse conversation, CancellationToken ct = default)
        { Updates.Add(conversation); return Task.CompletedTask; }
        public Task BotTypingAsync(Guid companyId, Guid conversationId, bool isTyping, CancellationToken ct = default) => Task.CompletedTask;
        public Task MessageStatusAsync(Guid companyId, Guid conversationId, Guid messageId, MessageStatus status, DateTime? statusAt, string? errorMessage, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static async Task<(AppDbContext Db, Conversation Conversation)> SetupAsync(params (MessageDirection Dir, string Body)[] messages)
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"insight-{Guid.NewGuid()}").Options, new Tenant());
        var companyId = Guid.NewGuid();
        var waba = new WabaConnection
        {
            CompanyId = companyId, PhoneNumberId = "pn", WabaId = "waba", DisplayPhoneNumber = "+94 77 000 0000",
            EncryptedAccessToken = "t",
        };
        var contact = new Contact { CompanyId = companyId, Phone = "94770000001", Name = "Nimal" };
        var conversation = new Conversation { CompanyId = companyId, Contact = contact, WabaConnection = waba, LastMessageAt = DateTime.UtcNow };
        db.Conversations.Add(conversation);

        var at = DateTime.UtcNow.AddMinutes(-10);
        foreach (var (dir, body) in messages)
        {
            at = at.AddMinutes(1);
            db.Messages.Add(new Message
            {
                CompanyId = companyId, Conversation = conversation, Direction = dir, Body = body, CreatedAt = at,
            });
        }
        await db.SaveChangesAsync();
        return (db, conversation);
    }

    private static ConversationInsightJob Job(AppDbContext db, IAiReplyPlanner planner, UsageLog log, Notifier notifier)
        => new(db, planner, log, notifier, NullLogger<ConversationInsightJob>.Instance);

    [Theory]
    [InlineData("""{"intent":"booking","lead":"hot","note":"Wants Saturday 10am facial"}""", ConversationIntent.Booking, LeadTemperature.Hot, "Wants Saturday 10am facial")]
    [InlineData("```json\n{\"intent\":\"PRICE\",\"lead\":\"Warm\",\"note\":\"\"}\n```", ConversationIntent.Price, LeadTemperature.Warm, null)]
    public void Parse_reads_the_models_line(string text, ConversationIntent intent, LeadTemperature lead, string? note)
    {
        var parsed = ConversationInsightJob.Parse(text);
        Assert.NotNull(parsed);
        Assert.Equal(intent, parsed!.Value.Intent);
        Assert.Equal(lead, parsed.Value.Lead);
        Assert.Equal(note, parsed.Value.Note);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("I think they want a booking")]
    [InlineData("""{"intent":"refund","lead":"hot"}""")]
    [InlineData("""{"intent":"booking","lead":"boiling"}""")]
    public void Parse_rejects_anything_outside_the_allowed_values(string? text)
        => Assert.Null(ConversationInsightJob.Parse(text));

    [Fact]
    public void Parse_caps_a_long_note()
    {
        var parsed = ConversationInsightJob.Parse($$"""{"intent":"order","lead":"warm","note":"{{new string('a', 300)}}"}""");
        Assert.Equal(ConversationInsightJob.MaxNoteLength, parsed!.Value.Note!.Length);
    }

    [Fact]
    public async Task Tags_the_chat_logs_the_spend_and_pushes_the_update()
    {
        var (db, conversation) = await SetupAsync(
            (MessageDirection.Inbound, "Hi, how much is a facial?"),
            (MessageDirection.Outbound, "LKR 6,500 for the classic facial."),
            (MessageDirection.Inbound, "Can I come Saturday 10am?"));
        var planner = new FakePlanner("""{"intent":"booking","lead":"hot","note":"Wants a facial Saturday 10am"}""");
        var log = new UsageLog();
        var notifier = new Notifier();

        await Job(db, planner, log, notifier).RunAsync(conversation.Id);

        var saved = await db.Conversations.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(ConversationIntent.Booking, saved.AiIntent);
        Assert.Equal(LeadTemperature.Hot, saved.AiLead);
        Assert.Equal("Wants a facial Saturday 10am", saved.AiNote);
        Assert.NotNull(saved.AiInsightAt);
        Assert.Contains("Customer: Can I come Saturday 10am?", planner.LastQuestion);
        Assert.Contains("Business: LKR 6,500", planner.LastQuestion);
        Assert.Equal(AiCallKind.Insight, Assert.Single(log.Entries).Kind);
        Assert.Equal(LeadTemperature.Hot, Assert.Single(notifier.Updates).Insight!.Lead);
    }

    [Fact]
    public async Task Stands_down_when_an_earlier_run_already_read_the_latest_message()
    {
        var (db, conversation) = await SetupAsync((MessageDirection.Inbound, "Hi"));
        conversation.AiInsightAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var planner = new FakePlanner("""{"intent":"other","lead":"cold"}""");

        await Job(db, planner, new UsageLog(), new Notifier()).RunAsync(conversation.Id);

        Assert.Equal(0, planner.Calls);
    }

    [Fact]
    public async Task Keeps_the_old_tag_when_the_answer_is_unreadable()
    {
        var (db, conversation) = await SetupAsync((MessageDirection.Inbound, "Do you deliver to Kandy?"));
        var log = new UsageLog();

        await Job(db, new FakePlanner("not json"), log, new Notifier()).RunAsync(conversation.Id);

        var saved = await db.Conversations.IgnoreQueryFilters().SingleAsync();
        Assert.Null(saved.AiInsightAt);
        Assert.Equal(AiReplyOutcome.NoReply, Assert.Single(log.Entries).Outcome);   // tokens were still spent
    }
}
