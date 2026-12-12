namespace wa_api.Features.WhatsApp.EmbeddedSignup;

/// <summary>
/// Platform-level Meta app settings (section <c>Meta</c>). These belong to OUR Tech Provider app, not to a
/// company. Bound from env vars such as <c>Meta__AppId</c> / <c>Meta__ConfigId</c> on the VPS.
/// </summary>
public sealed class MetaOptions
{
    public const string SectionName = "Meta";

    /// <summary>Tech Provider app id (also used for the JS SDK <c>FB.init</c>).</summary>
    public string? AppId { get; set; }

    /// <summary>Tech Provider app secret: code exchange + webhook signatures of Embedded Signup numbers.</summary>
    public string? AppSecret { get; set; }

    /// <summary>Facebook Login for Business configuration id of the "WhatsApp Embedded Signup" config.</summary>
    public string? ConfigId { get; set; }

    /// <summary>Graph API version for Embedded Signup calls and the browser SDK.</summary>
    public string GraphApiVersion { get; set; } = "v23.0";

    /// <summary>True when everything the self-serve flow needs is set; the UI hides the button otherwise.</summary>
    public bool IsEmbeddedSignupConfigured =>
        !string.IsNullOrWhiteSpace(AppId) && !string.IsNullOrWhiteSpace(AppSecret) && !string.IsNullOrWhiteSpace(ConfigId);
}
