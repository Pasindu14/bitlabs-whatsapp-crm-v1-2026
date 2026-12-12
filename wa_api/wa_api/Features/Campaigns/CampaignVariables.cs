using System.Text.Json;
using System.Text.RegularExpressions;
using wa_api.Features.Contacts.Entities;
using wa_api.Features.Templates;
using wa_api.Features.Templates.Entities;

namespace wa_api.Features.Campaigns;

/// <summary>Values for one recipient's send, or why it can't be sent.</summary>
/// <param name="Values">Slot key ("body_1", "header_1") → parameter text, one per slot the template needs.</param>
/// <param name="Problem">Why the send can't happen, or null when every slot has a value.</param>
public sealed record CampaignVariablesResult(Dictionary<string, string> Values, string? Problem)
{
    public bool CanSend => Problem is null;
}

/// <summary>
/// Fills a campaign template's <c>{{n}}</c> placeholders for one contact.
/// <para>
/// Meta rejects a send whose parameter count differs from the template's (error 132000), so the count
/// comes from the template itself, never from whatever the stored mapping happens to contain. A slot the
/// mapping leaves out falls back to a default where one is safe (<c>{{1}}</c> of the body is the customer's
/// name by convention, as in <see cref="TemplateFill"/>); otherwise the recipient fails locally rather than
/// spending a send permit on a request Meta will refuse.
/// </para>
/// Mapping sources: <c>Name</c>, <c>Phone</c>, or <c>text:&lt;fixed value&gt;</c>.
/// </summary>
public static partial class CampaignVariables
{
    public const string NameSource = "Name";
    public const string PhoneSource = "Phone";
    public const string TextPrefix = "text:";

    /// <summary>Error code stored on a recipient whose variables couldn't be filled.</summary>
    public const string MissingErrorCode = "VARIABLE_MISSING";

    [GeneratedRegex(@"\{\{(\d+)\}\}")]
    private static partial Regex PlaceholderRegex();

    /// <summary>Every slot key the template needs filled, header first, in send order.</summary>
    public static IReadOnlyList<string> Slots(TemplateComponents? components)
    {
        var slots = new List<string>();
        if (components is null) return slots;

        if (components.Header is { Type: "text", Text: { } headerText }
            && PlaceholderRegex().IsMatch(headerText))
            slots.Add("header_1");

        var bodyCount = MaxIndex(components.Body?.Text);
        for (var i = 1; i <= bodyCount; i++)
            slots.Add($"body_{i}");

        return slots;
    }

    /// <summary>Parse the stored mapping JSON (<c>{"body":{"1":"Name"}}</c>) into "body_1" → "Name".</summary>
    public static Dictionary<string, string> ParseMapping(string? json)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var section in doc.RootElement.EnumerateObject())
            {
                if (section.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var kv in section.Value.EnumerateObject())
                {
                    if (kv.Value.ValueKind == JsonValueKind.String)
                        result[$"{section.Name}_{kv.Name}"] = kv.Value.GetString() ?? string.Empty;
                }
            }
        }
        catch (JsonException) { /* malformed → empty; slots then use defaults or fail locally */ }
        return result;
    }

    /// <summary>
    /// Slots that have neither a usable mapping nor a default, as "{{n}}" labels — empty when the
    /// mapping is complete. Used to refuse a campaign at save time instead of at send time.
    /// </summary>
    public static IReadOnlyList<string> Unfilled(TemplateComponents? components, Dictionary<string, string> mapping) =>
        Slots(components)
            .Where(slot => SourceFor(slot, mapping) is not { } source || !IsKnownSource(source))
            .Select(Label)
            .ToList();

    /// <summary>Resolve every slot for one contact.</summary>
    public static CampaignVariablesResult Resolve(
        TemplateComponents? components, Dictionary<string, string> mapping, Contact contact)
    {
        var values = new Dictionary<string, string>();
        foreach (var slot in Slots(components))
        {
            var source = SourceFor(slot, mapping);
            if (source is null)
                return new(values, $"No value chosen for {Label(slot)}");

            string? raw = source switch
            {
                // "there" keeps "Hi {{1}}" natural when a contact has no name; Meta rejects a blank parameter.
                NameSource => string.IsNullOrWhiteSpace(contact.Name) ? "there" : contact.Name,
                PhoneSource => contact.Phone,
                _ when source.StartsWith(TextPrefix, StringComparison.Ordinal) => source[TextPrefix.Length..],
                _ => null,
            };

            var value = TemplateFill.Sanitize(raw);
            if (value is null)
                return new(values, $"No usable value for {Label(slot)}");

            values[slot] = value;
        }
        return new(values, null);
    }

    private static string? SourceFor(string slot, Dictionary<string, string> mapping)
    {
        if (mapping.TryGetValue(slot, out var mapped) && !string.IsNullOrWhiteSpace(mapped))
            return mapped;
        // Starter-library convention: body {{1}} is the customer's name. Campaigns created before the
        // form had a mapping step stored "{}", so this keeps them sendable.
        return slot == "body_1" ? NameSource : null;
    }

    private static bool IsKnownSource(string source) =>
        source is NameSource or PhoneSource
        || (source.StartsWith(TextPrefix, StringComparison.Ordinal) && TemplateFill.Sanitize(source[TextPrefix.Length..]) is not null);

    private static string Label(string slot)
    {
        var parts = slot.Split('_');
        return parts[0] == "header" ? $"header {{{{{parts[1]}}}}}" : $"{{{{{parts[1]}}}}}";
    }

    private static int MaxIndex(string? text) =>
        string.IsNullOrEmpty(text)
            ? 0
            : PlaceholderRegex().Matches(text).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
}
