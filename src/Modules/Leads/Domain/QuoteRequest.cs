using GardenBuilder.Contracts.Pricing;
using GardenBuilder.SharedKernel;

namespace GardenBuilder.Modules.Leads.Domain;

/// <summary>
/// One sending of a design: the frozen version, the price as the customer saw it, and the contact details as they were
/// then. Never changes once saved.
/// </summary>
internal sealed class QuoteRequest
{
    private QuoteRequest()
    {
    }

    public Guid Id { get; private set; }

    public Guid CaseId { get; private set; }

    /// <summary>1 for the first request, 2 for the first update, and so on.</summary>
    public int Number { get; private set; }

    public Guid DesignVersionId { get; private set; }

    public int DesignVersionNumber { get; private set; }

    /// <summary>The working copy's revision when it was sent; a later save means the customer has changed something.</summary>
    public int DesignRevision { get; private set; }

    public PriceSnapshot Price { get; private set; } = null!;

    public ContactDetails Contact { get; private set; } = null!;

    public DateTimeOffset SubmittedAt { get; private set; }

    internal static QuoteRequest Create(
        Guid caseId, int number, Guid versionId, int versionNumber, int revision, PriceSnapshot price, ContactDetails contact, DateTimeOffset at) => new()
    {
        Id = Ids.New(),
        CaseId = caseId,
        Number = number,
        DesignVersionId = versionId,
        DesignVersionNumber = versionNumber,
        DesignRevision = revision,
        Price = price,
        Contact = contact,
        SubmittedAt = at,
    };
}
