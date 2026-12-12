using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using wa_api.Common.Errors;

namespace wa_api.Features.WhatsApp.EmbeddedSignup;

/// <summary>Meta Graph calls used by Embedded Signup. Every failure surfaces as an <see cref="AppException"/>
/// with a step-specific code, so the UI can say which step broke.</summary>
public interface IEmbeddedSignupClient
{
    /// <summary>Swap the popup's one-time code (valid ~5 minutes) for the business integration token.</summary>
    Task<string> ExchangeCodeAsync(string code, CancellationToken ct = default);

    Task<MetaPhoneNumberInfo> GetPhoneNumberAsync(string phoneNumberId, string token, CancellationToken ct = default);

    /// <summary>Subscribe our app to the WABA's webhooks — without it no message ever reaches us.</summary>
    Task SubscribeAppAsync(string wabaId, string token, CancellationToken ct = default);

    /// <summary>Register the number with Cloud API using a 6-digit two-step-verification PIN.</summary>
    Task RegisterAsync(string phoneNumberId, string pin, string token, CancellationToken ct = default);

    /// <summary>Ask Meta to start a one-time coexistence sync (<c>smb_app_state_sync</c> or <c>history</c>).</summary>
    Task RequestSmbSyncAsync(string phoneNumberId, string syncType, string token, CancellationToken ct = default);
}

public sealed class EmbeddedSignupClient(
    IHttpClientFactory httpClientFactory,
    IOptions<MetaOptions> options,
    ILogger<EmbeddedSignupClient> logger) : IEmbeddedSignupClient
{
    private string Version => options.Value.GraphApiVersion;

    public async Task<string> ExchangeCodeAsync(string code, CancellationToken ct = default)
    {
        var o = options.Value;
        var url = $"{Version}/oauth/access_token" +
                  $"?client_id={Uri.EscapeDataString(o.AppId ?? "")}" +
                  $"&client_secret={Uri.EscapeDataString(o.AppSecret ?? "")}" +
                  $"&code={Uri.EscapeDataString(code)}";

        using var doc = await SendAsync(HttpMethod.Get, url, token: null, body: null, "ES_CODE_EXCHANGE_FAILED",
            "Meta didn't accept the sign-up code. Start the connection again", ct);

        return doc.RootElement.TryGetProperty("access_token", out var t) && t.GetString() is { Length: > 0 } token
            ? token
            : throw new BusinessRuleException("ES_CODE_EXCHANGE_FAILED", "Meta returned no access token for this sign-up.");
    }

    public async Task<MetaPhoneNumberInfo> GetPhoneNumberAsync(string phoneNumberId, string token, CancellationToken ct = default)
    {
        var url = $"{Version}/{phoneNumberId}?fields=display_phone_number,verified_name,quality_rating,is_on_biz_app,platform_type";
        using var doc = await SendAsync(HttpMethod.Get, url, token, body: null, "ES_PHONE_LOOKUP_FAILED",
            "Couldn't read the phone number from Meta", ct);
        var r = doc.RootElement;
        return new MetaPhoneNumberInfo(
            Str(r, "display_phone_number"), Str(r, "verified_name"), Str(r, "quality_rating"),
            r.TryGetProperty("is_on_biz_app", out var b) && b.ValueKind is JsonValueKind.True or JsonValueKind.False ? b.GetBoolean() : null,
            Str(r, "platform_type"));
    }

    public async Task SubscribeAppAsync(string wabaId, string token, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"{Version}/{wabaId}/subscribed_apps", token, body: null,
            "ES_SUBSCRIBE_FAILED", "Couldn't subscribe Growchat to this WhatsApp account's messages", ct);
    }

    public async Task RegisterAsync(string phoneNumberId, string pin, string token, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"{Version}/{phoneNumberId}/register", token,
            new { messaging_product = "whatsapp", pin }, "ES_REGISTER_FAILED",
            "Couldn't register the phone number with WhatsApp", ct);
    }

    public async Task RequestSmbSyncAsync(string phoneNumberId, string syncType, string token, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"{Version}/{phoneNumberId}/smb_app_data", token,
            new { messaging_product = "whatsapp", sync_type = syncType }, "ES_SYNC_FAILED",
            $"Couldn't start the WhatsApp Business app {syncType} sync", ct);
    }

    /// <summary>Sends one Graph request. Meta errors → <see cref="BusinessRuleException"/> (with Meta's message);
    /// network failures → <see cref="InfrastructureException"/>. Tokens and the app secret are never logged.</summary>
    private async Task<JsonDocument> SendAsync(
        HttpMethod method, string url, string? token, object? body, string errorCode, string what, CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient("MetaGraph");
        using var req = new HttpRequestMessage(method, url);
        if (token is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            req.Content = JsonContent.Create(body);

        HttpResponseMessage resp;
        string text;
        try
        {
            resp = await client.SendAsync(req, ct);
            text = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new InfrastructureException("META_API_UNAVAILABLE", $"Could not reach Meta: {ex.Message}");
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var (message, code) = ParseError(text);
                logger.LogWarning("Embedded Signup step {Step} failed: HTTP {Status}, Meta code {MetaCode}: {Message}",
                    errorCode, (int)resp.StatusCode, code, message);
                throw new BusinessRuleException(errorCode, $"{what}: {message ?? $"Meta returned HTTP {(int)resp.StatusCode}"}");
            }
        }

        try { return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text); }
        catch (JsonException) { return JsonDocument.Parse("{}"); }
    }

    private static (string? Message, int? Code) ParseError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e))
                return (Str(e, "error_user_msg") ?? Str(e, "message"),
                        e.TryGetProperty("code", out var c) && c.TryGetInt32(out var n) ? n : null);
        }
        catch (JsonException) { }
        return (null, null);
    }

    private static string? Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
