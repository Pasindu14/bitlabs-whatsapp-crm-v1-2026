using wa_api.Common.Errors;
using wa_api.Features.Templates;
using wa_api.Features.Templates.Entities;
using Xunit;

namespace wa_api.Tests.Templates;

/// <summary>
/// Meta rejects a body that uses a named variable like {{Name}} on our positional templates, or that opens or
/// closes with a variable (INVALID_FORMAT). We stop both before submitting.
/// </summary>
public class TemplateBodyVariableTests
{
    private static TemplateComponents Body(string text, params string[] examples) => new()
    {
        Body = new TemplateBody { Text = text, Examples = [.. examples] },
    };

    private static string BodyError(string text, params string[] examples)
    {
        var ex = Assert.Throws<ValidationException>(() => TemplateService.Validate("variable_test", Body(text, examples)));
        return Assert.Single(ex.Fields["components.body.text"]);
    }

    [Fact]
    public void Numbered_variable_inside_the_text_passes()
        => TemplateService.Validate("variable_test", Body("Hi {{1}}, your order is ready for pickup.", "Nimal"));

    [Theory]
    [InlineData("Hi there! This is a sample template for testing. {{Name}} thanks", "{{Name}}")]
    [InlineData("Hi {{phone}}. Your order is confirmed today.", "{{phone}}")]
    public void Named_variable_is_rejected(string text, string named)
        => Assert.StartsWith($"{named} isn't a valid variable", BodyError(text));

    [Theory]
    [InlineData("{{1}} your order is ready for pickup today.")]
    [InlineData("Your order is ready for pickup today {{1}}")]
    public void Variable_at_the_start_or_end_is_rejected(string text)
        => Assert.Contains("can't start or end with a variable", BodyError(text, "Nimal"));
}
