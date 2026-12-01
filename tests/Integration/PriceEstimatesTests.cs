using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Contracts.Scenes;
using GardenBuilder.Modules.Catalog.Domain;
using GardenBuilder.Modules.Catalog.Infrastructure;
using GardenBuilder.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace GardenBuilder.IntegrationTests;

/// <summary>The price of a scene for other modules, with the same rules as the editor's price. Own database (own fixture).</summary>
public sealed class PriceEstimatesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Estimate_matches_the_editors_price()
    {
        var thuja = Article.Create(new ArticleData(
            "TU-SM-080", "Tuja Smaragd 80–100 cm", "Tuja Smaragd", "Träd", ArticleUnit.Piece, Money.InSek(395m),
            StockStatus.InStock, TypeModel.ConiferColumn, 1, "#3f7a3a", null, HardinessZone: 5, Height: 0.9, Width: null,
            MatureHeight: 4, MatureWidth: 1.2, ClipHeight: null, GrowthCmPerYear: 20, Light.Sun, LaborHours: 0.5m));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            db.Add(thuja);
            await db.SaveChangesAsync(Ct);
        }

        var scene = new SceneDocument(SceneDocument.CurrentFormatVersion,
        [
            new PlotElement(Ids.New(), ElementStatus.ExistingKeep, MeasurementSource.Estimated,
                [new Point2(0, 0), new Point2(20, 0), new Point2(20, 15), new Point2(0, 15)], Sloped: false),
            new PointElement(Ids.New(), ElementStatus.New, MeasurementSource.Estimated, thuja.Id, new Point2(5, 5), 0),
        ]);

        using var lookup = factory.Services.CreateScope();
        var price = await lookup.ServiceProvider.GetRequiredService<IPriceEstimates>().EstimateAsync(scene, Ct);

        // The same scene as EstimatePriceTests.Estimates_a_scene_with_one_thuja: 4 720 kr rounded outwards.
        Assert.Equal(Money.InSek(4700m), price.Low);
        Assert.Equal(Money.InSek(4800m), price.High);
        Assert.Equal(Money.InSek(4750m), price.Middle);
    }

    [Fact]
    public async Task Snapshot_matches_the_estimate_endpoint()
    {
        var hedge = Article.Create(new ArticleData(
            "HA-TU-060", "Tujahäck 60–80 cm", "Tuja Brabant", "Häckar och staket", ArticleUnit.Meter, Money.InSek(450m),
            StockStatus.InStock, TypeModel.Hedge, 1, "#3f7a3a", null, HardinessZone: 5, Height: 0.7, Width: 0.5,
            MatureHeight: 4, MatureWidth: 1, ClipHeight: 1.6, GrowthCmPerYear: 30, Light.Sun, LaborHours: 0.4m));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            db.Add(hedge);
            await db.SaveChangesAsync(Ct);
        }

        var scene = new SceneDocument(SceneDocument.CurrentFormatVersion,
        [
            new PlotElement(Ids.New(), ElementStatus.ExistingKeep, MeasurementSource.Estimated,
                [new Point2(0, 0), new Point2(20, 0), new Point2(20, 15), new Point2(0, 15)], Sloped: false),
            new LineElement(Ids.New(), ElementStatus.New, MeasurementSource.Customer, hedge.Id, [new Point2(1, 1), new Point2(11, 1)], Measured: 10),
            new SurfaceElement(Ids.New(), ElementStatus.ExistingRemove, MeasurementSource.Estimated, null,
                [new Point2(2, 3), new Point2(8, 3), new Point2(8, 9), new Point2(2, 9)], SurfaceMaterial.Grass),
        ]);

        using var lookup = factory.Services.CreateScope();
        var snapshot = await lookup.ServiceProvider.GetRequiredService<IPriceEstimates>().SnapshotAsync(scene, Ct);

        using var client = factory.CreateClient();
        using var response = await client.PostAsync(new Uri("/api/pricing/estimate", UriKind.Relative),
            new StringContent(SceneJson.Serialize(scene), Encoding.UTF8, "application/json"), Ct);
        response.EnsureSuccessStatusCode();
        var endpoint = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

        Assert.Equal(endpoint.GetProperty("total").GetProperty("low").GetDecimal(), snapshot.Total.Low);
        Assert.Equal(endpoint.GetProperty("total").GetProperty("high").GetDecimal(), snapshot.Total.High);
        Assert.Equal(endpoint.GetProperty("confidence").GetString(), snapshot.Confidence);
        Assert.Equal(endpoint.GetProperty("missingArticles").GetInt32(), snapshot.MissingArticles);
        var lines = endpoint.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(lines.Count, snapshot.Lines.Count);
        Assert.True(lines.Count >= 3);
        foreach (var (json, line) in lines.Zip(snapshot.Lines, (j, l) => (j, l)))
        {
            Assert.Equal(json.GetProperty("kind").GetString(), line.Kind);
            Assert.Equal(json.GetProperty("label").GetString(), line.Label);
            Assert.Equal(json.GetProperty("unit").GetString(), line.Unit);
            Assert.Equal(json.GetProperty("quantity").GetDecimal(), line.Quantity);
            Assert.Equal(json.GetProperty("low").GetDecimal(), line.Amount.Low);
            Assert.Equal(json.GetProperty("high").GetDecimal(), line.Amount.High);
        }

        Assert.Equal(endpoint.GetProperty("vat").GetProperty("high").GetDecimal(), snapshot.Vat.High);
        Assert.Equal(endpoint.GetProperty("subtotals").GetProperty("removal").GetProperty("low").GetDecimal(), snapshot.Subtotals.Removal.Low);
    }
}
