using System.ComponentModel.DataAnnotations;
using wa_api.Features.Plans.Entities;

namespace wa_api.Features.Billing.Dtos;

/// <summary>
/// Body for the two checkout endpoints. <paramref name="ConsentText"/> is the sentence the customer ticked,
/// sent back exactly as the API gave it. The web server passes on the customer's own address and browser,
/// because the API only sees the web server.
/// </summary>
public record CheckoutRequest(
    [Required] Guid ItemId,
    [Required, StringLength(1000, MinimumLength = 1)] string ConsentText,
    [StringLength(64)] string? ClientIp,
    [StringLength(512)] string? UserAgent);

public record CheckoutSessionResponse(string Url);

public record PortalSessionResponse(string Url);

/// <summary>Invoice DTO returned to clients. Money is in major currency units (e.g. dollars), not cents.</summary>
public record InvoiceResponse(
    Guid Id,
    string StripeInvoiceId,
    decimal AmountPaid,
    string Currency,
    string Status,
    DateTime? PaidAt,
    string? HostedInvoiceUrl,
    string? InvoicePdfUrl,
    DateTime CreatedAt);

/// <summary>A plan the calling company can buy by card, with the sentence it must agree to.</summary>
public record AvailablePlanResponse(
    Guid Id,
    string Name,
    int MonthlyMessageQuota,
    decimal Price,
    string Currency,
    BillingInterval BillingInterval,
    int BillingIntervalCount,
    string ConsentText);

/// <summary>A top-up the calling company can buy right now, with the date it stops being valid.</summary>
public record AvailableTopUpResponse(
    Guid Id,
    string Name,
    string? Description,
    int ExtraMessages,
    decimal Price,
    string Currency,
    DateTime ValidUntil,
    string ConsentText);
