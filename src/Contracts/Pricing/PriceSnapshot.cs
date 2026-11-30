namespace GardenBuilder.Contracts.Pricing;

/// <summary>A low and a high amount in SEK including VAT.</summary>
public sealed record PriceSnapshotRange(decimal Low, decimal High);

/// <summary>One price row as the customer saw it.</summary>
/// <param name="Kind">"material", "labor", "removal" or "fixed".</param>
/// <param name="Unit">"piece", "meter", "square-meter" or "hour".</param>
public sealed record PriceSnapshotLine(string Kind, string Label, decimal Quantity, string Unit, PriceSnapshotRange Amount);

public sealed record PriceSnapshotSubtotals(
    PriceSnapshotRange Material, PriceSnapshotRange Labor, PriceSnapshotRange Removal, PriceSnapshotRange Fixed);

/// <summary>
/// A whole estimate, frozen with the prices that applied, so a quote request can show it again unchanged
/// (docs/design.md, "Prissättning och offertflöde"). The values are the same as the editor's price endpoint gives.
/// </summary>
/// <param name="Confidence">"low", "medium" or "high".</param>
/// <param name="MissingArticles">New parts whose article is unknown, discontinued or of the wrong unit.</param>
public sealed record PriceSnapshot(
    IReadOnlyList<PriceSnapshotLine> Lines,
    PriceSnapshotSubtotals Subtotals,
    PriceSnapshotRange Total,
    PriceSnapshotRange Vat,
    string Confidence,
    int MissingArticles);
