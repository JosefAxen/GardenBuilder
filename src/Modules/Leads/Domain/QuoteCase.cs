using GardenBuilder.Contracts.Pricing;
using GardenBuilder.SharedKernel;

namespace GardenBuilder.Modules.Leads.Domain;

/// <summary>Thrown when the customer sends an update after the quote was sent or the case ended.</summary>
internal sealed class CaseClosedException() : Exception("The case is closed for updates.");

/// <summary>Thrown when staff set the status the case already has.</summary>
internal sealed class SameStatusException(CaseStatus status) : Exception($"The case already has status {status}.");

/// <summary>
/// A customer's quote case: one per design. The first request opens it; later requests are updates to the same case.
/// Staff move it through the statuses (docs/superpowers/specs/2026-11-25-quote-request-design.md).
/// </summary>
internal sealed class QuoteCase
{
    private readonly List<QuoteRequest> _requests = [];
    private readonly List<QuoteCaseEvent> _events = [];

    private QuoteCase()
    {
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid GardenId { get; private set; }

    public Guid DesignId { get; private set; }

    public CaseStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The contact details from the latest request.</summary>
    public ContactDetails Contact { get; private set; } = null!;

    /// <summary>When staff last opened the case after the latest request; null means unread.</summary>
    public DateTimeOffset? SeenAt { get; private set; }

    public IReadOnlyList<QuoteRequest> Requests => _requests;

    public IReadOnlyList<QuoteCaseEvent> Events => _events;

    /// <summary>A quote has gone out, or the case is over: the customer can no longer send updates.</summary>
    public bool IsClosed => Status is CaseStatus.QuoteSent or CaseStatus.Won or CaseStatus.Lost;

    public static QuoteCase Open(
        Guid customerId, Guid gardenId, Guid designId, ContactDetails contact, Guid versionId, int versionNumber, int revision, PriceSnapshot price, DateTimeOffset at)
    {
        var quote = new QuoteCase
        {
            Id = Ids.New(),
            CustomerId = customerId,
            GardenId = gardenId,
            DesignId = designId,
            Status = CaseStatus.New,
            CreatedAt = at,
            UpdatedAt = at,
            Contact = contact,
        };
        quote._requests.Add(QuoteRequest.Create(quote.Id, 1, versionId, versionNumber, revision, price, contact, at));
        quote._events.Add(QuoteCaseEvent.Create(quote.Id, at, QuoteCaseEvent.Submitted, requestNumber: 1));
        return quote;
    }

    /// <summary>
    /// The customer sends the design again. The status stays; the case becomes unread for staff.
    /// <paramref name="latestNumber"/> is the highest request number stored, since the requests may not be loaded.
    /// </summary>
    public QuoteRequest AddUpdate(
        ContactDetails contact, Guid versionId, int versionNumber, int revision, PriceSnapshot price, DateTimeOffset at, int? latestNumber = null)
    {
        if (IsClosed)
        {
            throw new CaseClosedException();
        }

        var number = (latestNumber ?? (_requests.Count == 0 ? 0 : _requests.Max(r => r.Number))) + 1;
        var request = QuoteRequest.Create(Id, number, versionId, versionNumber, revision, price, contact, at);
        _requests.Add(request);
        _events.Add(QuoteCaseEvent.Create(Id, at, QuoteCaseEvent.Updated, requestNumber: number));
        Contact = contact;
        UpdatedAt = at;
        SeenAt = null;
        return request;
    }

    /// <summary>Staff move the case. Any status may follow any other, so a mistake can be undone.</summary>
    public void ChangeStatus(CaseStatus to, Guid staffId, DateTimeOffset at)
    {
        if (to == Status)
        {
            throw new SameStatusException(to);
        }

        _events.Add(QuoteCaseEvent.Create(Id, at, QuoteCaseEvent.StatusChanged, staffId, from: Status, to: to));
        Status = to;
    }

    public void MarkSeen(DateTimeOffset at) => SeenAt = at;

    /// <summary>
    /// Staff opened the case: it is read, and the opening is logged once per person and request. The requests and
    /// events must be loaded.
    /// </summary>
    public void LogOpened(Guid staffId, DateTimeOffset at)
    {
        var latest = _requests.Max(r => r.Number);
        if (!_events.Any(e => e.Type == QuoteCaseEvent.Opened && e.StaffId == staffId && e.RequestNumber == latest))
        {
            _events.Add(QuoteCaseEvent.Create(Id, at, QuoteCaseEvent.Opened, staffId, latest));
        }

        SeenAt = at;
    }
}
