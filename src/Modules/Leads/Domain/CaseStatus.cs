namespace GardenBuilder.Modules.Leads.Domain;

/// <summary>Where a case is (docs/design.md, "Säljarens flöde i admin").</summary>
internal enum CaseStatus
{
    New,
    InProgress,
    SiteVisitBooked,
    QuoteSent,
    Won,
    Lost,
}

/// <summary>The status codes the API and the database use.</summary>
internal static class CaseStatuses
{
    private static readonly Dictionary<CaseStatus, string> Codes = new()
    {
        [CaseStatus.New] = "new",
        [CaseStatus.InProgress] = "in-progress",
        [CaseStatus.SiteVisitBooked] = "site-visit-booked",
        [CaseStatus.QuoteSent] = "quote-sent",
        [CaseStatus.Won] = "won",
        [CaseStatus.Lost] = "lost",
    };

    public static string ToCode(CaseStatus status) => Codes[status];

    public static bool TryParse(string? code, out CaseStatus status)
    {
        foreach (var (value, text) in Codes)
        {
            if (text == code)
            {
                status = value;
                return true;
            }
        }

        status = default;
        return false;
    }

    public static CaseStatus Parse(string code) =>
        TryParse(code, out var status) ? status : throw new InvalidOperationException($"Unknown case status '{code}'.");
}
