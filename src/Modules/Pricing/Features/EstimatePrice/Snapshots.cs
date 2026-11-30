using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Modules.Pricing.Domain;

namespace GardenBuilder.Modules.Pricing.Features.EstimatePrice;

/// <summary>The one mapping from the calculator's estimate to the values clients see and quote requests store.</summary>
internal static class Snapshots
{
    public static PriceSnapshot From(PriceEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        return new(
            [.. estimate.Lines.Select(l => new PriceSnapshotLine(Key(l.Kind), l.Label, l.Quantity, l.Unit, Range(l.Amount)))],
            new PriceSnapshotSubtotals(
                Range(estimate.Subtotals[LineKind.Material]),
                Range(estimate.Subtotals[LineKind.Labor]),
                Range(estimate.Subtotals[LineKind.Removal]),
                Range(estimate.Subtotals[LineKind.Fixed])),
            Range(estimate.Total),
            Range(estimate.Vat),
            estimate.Confidence.ToString().ToLowerInvariant(),
            estimate.MissingArticles);
    }

    private static string Key(LineKind kind) => kind.ToString().ToLowerInvariant();

    private static PriceSnapshotRange Range(PriceRange range) => new(range.Low.Amount, range.High.Amount);
}
