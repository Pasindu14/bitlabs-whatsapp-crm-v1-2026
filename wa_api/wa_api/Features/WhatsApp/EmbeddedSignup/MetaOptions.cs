namespace wa_api.Features.WhatsApp.EmbeddedSignup;

/// <summary>
/// Our approved Tech Provider app, used for Embedded Signup (section <c>Meta:EmbeddedSignup</c>, env vars
/// <c>Meta__EmbeddedSignup__AppId</c> / <c>__AppSecret</c> / <c>__ConfigId</c>). Kept apart from the legacy
/// <c>Meta:AppId</c>/<c>Meta:AppSecret</c> app, which manually connected numbers and their template uploads
/// still use — the two apps differ.
/// </summary>
public sealed class MetaOptions
{
    public const string SectionName = "Meta:EmbeddedSignup";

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
