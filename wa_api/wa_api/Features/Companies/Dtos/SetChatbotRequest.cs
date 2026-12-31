using System.ComponentModel.DataAnnotations;

namespace wa_api.Features.Companies.Dtos;

/// <summary>Payload for <c>PUT /api/v1/companies/{id}/chatbot</c> (SuperAdmin only).</summary>
/// <param name="Enabled">Nullable so a body without it is rejected instead of reading as "switch off".</param>
public record SetChatbotRequest([Required] bool? Enabled);
