using GardenBuilder.Contracts.Catalog;
using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Contracts.Scenes;
using GardenBuilder.Modules.Pricing.Domain;
using GardenBuilder.Modules.Pricing.Infrastructure;

namespace GardenBuilder.Modules.Pricing.Features.EstimatePrice;

/// <summary>The editor's price calculation for other modules: same facts, same settings, same calculator.</summary>
internal sealed class PriceEstimates(ICatalogPrices catalogPrices, PriceSettingsStore settingsStore) : IPriceEstimates
{
    public async Task<PriceSpan> EstimateAsync(SceneDocument scene, CancellationToken cancellationToken)
    {
        var total = (await CalculateAsync(scene, cancellationToken)).Total;
        return new PriceSpan(total.Low, total.High);
    }

    public async Task<PriceSnapshot> SnapshotAsync(SceneDocument scene, CancellationToken cancellationToken) =>
        Snapshots.From(await CalculateAsync(scene, cancellationToken));

    private async Task<PriceEstimate> CalculateAsync(SceneDocument scene, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var facts = await catalogPrices.GetAsync(EstimatePrice.ArticleIds(scene), cancellationToken);
        var settings = await settingsStore.LoadAsync(cancellationToken);
        return PriceCalculator.Estimate(scene, facts.ToDictionary(f => f.Id), settings);
    }
}
