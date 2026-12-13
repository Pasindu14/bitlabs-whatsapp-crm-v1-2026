using wa_api.Features.Templates;
using wa_api.Features.Templates.Entities;
using Xunit;

namespace wa_api.Tests.Templates;

public class TemplateStatusMapperTests
{
    [Fact]
    public void Apply_takes_the_category_Meta_assigned()
    {
        var t = new Template { Category = TemplateCategory.Utility, Status = TemplateStatus.Pending };

        TemplateStatusMapper.Apply(t, new MetaTemplateStatus("APPROVED", "MARKETING", null), DateTime.UtcNow);

        Assert.Equal(TemplateCategory.Marketing, t.Category);
        Assert.Equal(TemplateStatus.Approved, t.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("AUTHENTICATION")]
    public void Apply_keeps_the_category_when_Meta_sends_none_we_model(string? metaCategory)
    {
        var t = new Template { Category = TemplateCategory.Utility, Status = TemplateStatus.Pending };

        TemplateStatusMapper.Apply(t, new MetaTemplateStatus("APPROVED", metaCategory, null), DateTime.UtcNow);

        Assert.Equal(TemplateCategory.Utility, t.Category);
    }

    [Fact]
    public void A_rejection_without_a_reason_keeps_the_one_already_captured()
    {
        var t = new Template { Status = TemplateStatus.Rejected, RejectionReason = "Your template has incorrect parameters." };
        TemplateStatusMapper.Apply(t, new MetaTemplateStatus("REJECTED", null, null), DateTime.UtcNow);
        Assert.Equal("Your template has incorrect parameters.", t.RejectionReason);
    }

    [Fact]
    public void Webhook_reason_prefers_Metas_plain_words_over_the_code()
    {
        var v = new wa_api.Features.Webhooks.Payloads.WebhookValue
        {
            Event = "REJECTED",
            Reason = "INVALID_FORMAT",
            RejectionInfo = new() { Reason = "Your template has incorrect parameters.", Recommendation = "Use {{1}}." },
        };
        Assert.Equal("Your template has incorrect parameters. Use {{1}}.",
            wa_api.Features.Webhooks.Handlers.TemplateStatusWebhookHandler.ReasonOf(v));

        Assert.Equal("INVALID_FORMAT", wa_api.Features.Webhooks.Handlers.TemplateStatusWebhookHandler.ReasonOf(
            new() { Event = "REJECTED", Reason = "INVALID_FORMAT" }));
        Assert.Null(wa_api.Features.Webhooks.Handlers.TemplateStatusWebhookHandler.ReasonOf(
            new() { Event = "REJECTED", Reason = "NONE" }));
    }
}
