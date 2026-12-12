using System.ComponentModel.DataAnnotations;

namespace wa_api.Features.WhatsApp.EmbeddedSignup;

/// <summary>
/// What the browser hands back after Meta's Embedded Signup popup: the one-time <see cref="Code"/> from the
/// <c>FB.login</c> callback, plus the asset ids from the <c>WA_EMBEDDED_SIGNUP</c> message event.
/// </summary>
public sealed record CompleteEmbeddedSignupRequest(
    [Required, StringLength(2048, MinimumLength = 10)] string Code,
    [Required, RegularExpression(@"^\d{5,32}$")] string WabaId,
    [Required, RegularExpression(@"^\d{5,32}$")] string PhoneNumberId,
    [RegularExpression(@"^\d{5,32}$")] string? BusinessId,
    bool IsCoexistence,
    /// <summary>Only for a SuperAdmin onboarding on a company's behalf; ignored for CompanyAdmin (taken from the JWT).</summary>
    Guid? CompanyId);

/// <summary>What the web app needs to launch the popup. <see cref="Enabled"/> false hides the button.</summary>
public sealed record EmbeddedSignupConfigResponse(bool Enabled, string? AppId, string? ConfigId, string GraphApiVersion);

/// <summary>The subset of <c>GET /{phone-number-id}</c> used during onboarding.</summary>
public sealed record MetaPhoneNumberInfo(
    string? DisplayPhoneNumber,
    string? VerifiedName,
    string? QualityRating,
    bool? IsOnBizApp,
    string? PlatformType);
