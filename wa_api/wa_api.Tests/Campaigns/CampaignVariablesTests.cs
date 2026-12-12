using wa_api.Features.Campaigns;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.Templates.Entities;
using Xunit;

namespace wa_api.Tests.Campaigns;

/// <summary>
/// Pins the fix for Meta error 132000 ("number of parameters does not match"): a campaign saved with an
/// empty mapping sent a {{1}} template with no parameters, so every recipient failed at Meta.
/// </summary>
public class CampaignVariablesTests
{
    private static TemplateComponents Body(string text, TemplateHeader? header = null) =>
        new() { Body = new TemplateBody { Text = text }, Header = header };

    private static Contact Contact(string name = "Dermalyn", string phone = "94775875597") =>
        new() { Name = name, Phone = phone };

    [Fact]
    public void EmptyMapping_BodyOneDefaultsToContactName()
    {
        var result = CampaignVariables.Resolve(Body("HI {{1}}. This is a variable test"), CampaignVariables.ParseMapping("{}"), Contact());

        Assert.True(result.CanSend);
        Assert.Equal("Dermalyn", result.Values["body_1"]);
    }

    [Fact]
    public void BlankName_FallsBackToThere_NeverAnEmptyParameter()
    {
        var result = CampaignVariables.Resolve(Body("Hi {{1}}"), [], Contact(name: " "));

        Assert.Equal("there", result.Values["body_1"]);
    }

    [Fact]
    public void UnmappedSecondVariable_FailsLocally()
    {
        var components = Body("Hi {{1}}, your code is {{2}}");

        var result = CampaignVariables.Resolve(components, [], Contact());

        Assert.False(result.CanSend);
        Assert.Equal(["{{2}}"], CampaignVariables.Unfilled(components, []));
    }

    [Fact]
    public void MappedSources_PhoneAndFixedText_AndTextHeader()
    {
        var components = Body("Hi {{1}}, call {{2}} about {{3}}", new TemplateHeader { Type = "text", Text = "Hello {{1}}" });
        var mapping = CampaignVariables.ParseMapping(
            """{"header":{"1":"Name"},"body":{"1":"Name","2":"Phone","3":"text:your booking"}}""");

        var result = CampaignVariables.Resolve(components, mapping, Contact());

        Assert.True(result.CanSend);
        Assert.Equal(["header_1", "body_1", "body_2", "body_3"], result.Values.Keys);
        Assert.Equal("94775875597", result.Values["body_2"]);
        Assert.Equal("your booking", result.Values["body_3"]);
        Assert.Empty(CampaignVariables.Unfilled(components, mapping));
    }

    [Fact]
    public void NoPlaceholders_NeedsNothing()
    {
        Assert.Empty(CampaignVariables.Slots(Body("Plain text")));
    }
}
