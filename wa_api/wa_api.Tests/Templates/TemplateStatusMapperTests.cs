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
}
