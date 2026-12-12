using System.Text.Json;
using System.Text.Json.Serialization;

namespace wa_api.Features.Webhooks.Payloads;

/// <summary>
/// Reads a JSON string, number or boolean into a <see cref="string"/> property, and an unexpected object/array
/// as null instead of throwing. Meta sends some scalars (e.g. <c>timestamp</c>) as either type, and a webhook
/// batch must never fail over that.
/// </summary>
public sealed class LenientStringConverter : JsonConverter<string>
{
    public override bool HandleNull => false;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.Number:
                using (var doc = JsonDocument.ParseValue(ref reader))
                    return doc.RootElement.GetRawText();
            case JsonTokenType.True:
                return "true";
            case JsonTokenType.False:
                return "false";
            case JsonTokenType.StartObject:
            case JsonTokenType.StartArray:
                reader.Skip();
                return null;
            default:
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        => writer.WriteStringValue(value);
}
