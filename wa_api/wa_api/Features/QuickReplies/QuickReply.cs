using wa_api.Common.Entities;
using wa_api.Common.Tenancy;

namespace wa_api.Features.QuickReplies;

/// <summary>
/// A saved answer an agent drops into the composer by typing <c>/shortcut</c>. Tenant-scoped like every other
/// company setting. Deleting one is a hard delete: nothing references it, and a sent message keeps its own copy
/// of the text.
/// </summary>
public class QuickReply : BaseEntity, ITenantEntity
{
    public Guid CompanyId { get; set; }

    /// <summary>What follows the slash, e.g. <c>price</c>. Lowercase letters, digits, '-' and '_'; unique per company.</summary>
    public string Shortcut { get; set; } = string.Empty;

    /// <summary>
    /// The text inserted into the composer. <c>{{name}}</c> is replaced with the contact's first name on
    /// insert, so the agent still sees (and can edit) the final text before sending.
    /// </summary>
    public string Body { get; set; } = string.Empty;
}
