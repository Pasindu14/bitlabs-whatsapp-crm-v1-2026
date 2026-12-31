namespace wa_api.Infrastructure.Stripe;

public sealed class StripeOptions
{
    public string SecretKey { get; set; } = "";
    public string WebhookSecret { get; set; } = "";

    /// <summary>Public address of the website (not the API), e.g. <c>https://app.example.com</c>.</summary>
    public string WebUrl { get; set; } = "";
}
