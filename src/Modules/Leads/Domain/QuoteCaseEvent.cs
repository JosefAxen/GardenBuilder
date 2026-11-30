using GardenBuilder.SharedKernel;

namespace GardenBuilder.Modules.Leads.Domain;

/// <summary>Something that happened to a case: who did what and when. Never changes once saved.</summary>
internal sealed class QuoteCaseEvent
{
    public const string Submitted = "submitted";
    public const string Updated = "updated";
    public const string StatusChanged = "status-changed";
    public const string Opened = "opened";

    private QuoteCaseEvent()
    {
    }

    public Guid Id { get; private set; }

    public Guid CaseId { get; private set; }

    public DateTimeOffset At { get; private set; }

    /// <summary><see cref="Submitted"/>, <see cref="Updated"/>, <see cref="StatusChanged"/> or <see cref="Opened"/>.</summary>
    public string Type { get; private set; } = string.Empty;

    /// <summary>The staff member, or null when the customer did it.</summary>
    public Guid? StaffId { get; private set; }

    public int? RequestNumber { get; private set; }

    public CaseStatus? From { get; private set; }

    public CaseStatus? To { get; private set; }

    internal static QuoteCaseEvent Create(
        Guid caseId, DateTimeOffset at, string type, Guid? staffId = null, int? requestNumber = null, CaseStatus? from = null, CaseStatus? to = null) => new()
    {
        Id = Ids.New(),
        CaseId = caseId,
        At = at,
        Type = type,
        StaffId = staffId,
        RequestNumber = requestNumber,
        From = from,
        To = to,
    };
}
