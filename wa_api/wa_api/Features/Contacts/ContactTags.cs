using wa_api.Common.Errors;

namespace wa_api.Features.Contacts;

/// <summary>The one place tag input is cleaned, so the API and any future import agree on what a tag is.</summary>
public static class ContactTags
{
    public const int MaxTags = 10;
    public const int MaxLength = 32;

    /// <summary>
    /// Trims each tag, collapses inner whitespace, drops blanks and case-insensitive duplicates (the first
    /// spelling wins). Throws <c>TAG_TOO_LONG</c> / <c>TOO_MANY_TAGS</c> rather than silently truncating, so
    /// the person sees why a label didn't stick.
    /// </summary>
    public static List<string> Normalize(IEnumerable<string>? raw)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in raw ?? [])
        {
            if (string.IsNullOrWhiteSpace(item)) continue;
            var tag = string.Join(' ', item.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

            if (tag.Length > MaxLength)
                throw new BusinessRuleException("TAG_TOO_LONG", $"A tag can be up to {MaxLength} characters.");

            if (seen.Add(tag)) result.Add(tag);
        }

        if (result.Count > MaxTags)
            throw new BusinessRuleException("TOO_MANY_TAGS", $"A contact can have up to {MaxTags} tags.");

        return result;
    }
}
