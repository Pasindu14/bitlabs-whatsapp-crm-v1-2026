using wa_api.Common.Errors;
using wa_api.Features.Templates;
using wa_api.Features.Templates.Entities;
using Xunit;

namespace wa_api.Tests.Templates;

/// <summary>Meta offers media card carousels as Marketing templates only.</summary>
public class TemplateCategoryRuleTests
{
    private static TemplateComponents Carousel() => new()
    {
        Body = new TemplateBody { Text = "New arrivals this week" },
        Carousel = new TemplateCarousel { Cards = [new TemplateCarouselCard(), new TemplateCarouselCard()] },
    };

    [Fact]
    public void A_utility_carousel_is_refused()
    {
        var ex = Assert.Throws<BusinessRuleException>(
            () => TemplateService.EnsureCategoryFits(TemplateCategory.Utility, Carousel()));
        Assert.Equal("TEMPLATE_CAROUSEL_MARKETING_ONLY", ex.ErrorCode);
    }

    [Fact]
    public void A_marketing_carousel_and_a_standard_utility_template_are_fine()
    {
        TemplateService.EnsureCategoryFits(TemplateCategory.Marketing, Carousel());
        TemplateService.EnsureCategoryFits(TemplateCategory.Utility, new TemplateComponents { Body = new TemplateBody { Text = "Your order is ready" } });
    }
}
