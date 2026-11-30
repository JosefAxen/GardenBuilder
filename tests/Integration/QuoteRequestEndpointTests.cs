using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GardenBuilder.Contracts.Scenes;
using GardenBuilder.Modules.Catalog.Domain;
using GardenBuilder.Modules.Catalog.Infrastructure;
using GardenBuilder.Modules.Leads.Domain;
using GardenBuilder.Modules.Leads.Infrastructure;
using GardenBuilder.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GardenBuilder.IntegrationTests.PhotoTestHelpers;

namespace GardenBuilder.IntegrationTests;

/// <summary>The customer's quote request: sending, updating, and reading back their own request.</summary>
public sealed class QuoteRequestEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri Requests(Guid gardenId) => new($"/api/gardens/{gardenId}/quote-requests", UriKind.Relative);

    private static object Body(Guid designId, string? website = null, string email = "anna@example.se") => new
    {
        designId,
        name = "Anna Berg",
        email,
        phone = "070-123 45 67",
        street = "Storgatan 4",
        postalCode = "41103",
        city = "Göteborg",
        contactBy = "email",
        message = "Vi vill ha en häck mot gatan.",
        website,
    };

    /// <summary>A new article in stock, with a unique number so tests sharing the database do not collide.</summary>
    private async Task<Article> HedgeArticleAsync(decimal price = 450m)
    {
        var article = Article.Create(new ArticleData(
            $"HA-{Ids.New():N}"[..20], "Tujahäck 60–80 cm", "Tuja Brabant", "Häckar och staket", ArticleUnit.Meter, Money.InSek(price),
            StockStatus.InStock, TypeModel.Hedge, 1, "#3f7a3a", null, HardinessZone: 5, Height: 0.7, Width: 0.5,
            MatureHeight: 4, MatureWidth: 1, ClipHeight: 1.6, GrowthCmPerYear: 30, Light.Sun, LaborHours: 0.4m));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        db.Add(article);
        await db.SaveChangesAsync(Ct);
        return article;
    }

    private static SceneDocument Scene(Guid articleId, double hedgeLength = 10) => new(SceneDocument.CurrentFormatVersion,
    [
        new PlotElement(Ids.New(), ElementStatus.ExistingKeep, MeasurementSource.Estimated,
            [new Point2(0, 0), new Point2(20, 0), new Point2(20, 20), new Point2(0, 20)], Sloped: false),
        new LineElement(Ids.New(), ElementStatus.New, MeasurementSource.Estimated, articleId, [new Point2(1, 1), new Point2(1 + hedgeLength, 1)]),
    ]);

    private static async Task SaveAsync(HttpClient client, Guid designId, SceneDocument scene, int revision)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri($"/api/designs/{designId}/working-copy", UriKind.Relative))
        {
            Content = new StringContent(SceneJson.Serialize(scene), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{revision}\"");
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>A customer whose design has a 10 m hedge of a new article, saved as revision 2.</summary>
    private async Task<(HttpClient Client, Guid GardenId, Guid DesignId, Article Hedge)> CustomerWithHedgeAsync()
    {
        var hedge = await HedgeArticleAsync();
        var (client, gardenId, designId) = await CustomerAsync(factory);
        await SaveAsync(client, designId, Scene(hedge.Id), revision: 1);
        return (client, gardenId, designId, hedge);
    }

    private static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, Guid gardenId, object body) =>
        await client.PostAsJsonAsync(Requests(gardenId), body, Ct);

    private async Task<QuoteCase?> CaseForAsync(Guid designId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LeadsDbContext>();
        return await db.QuoteCases.AsNoTracking().Include(c => c.Requests).Include(c => c.Events)
            .SingleOrDefaultAsync(c => c.DesignId == designId, Ct);
    }

    private async Task SetStatusAsync(Guid designId, CaseStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LeadsDbContext>();
        var quote = await db.QuoteCases.Include(c => c.Events).SingleAsync(c => c.DesignId == designId, Ct);
        quote.ChangeStatus(status, Ids.New(), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Submitting_opens_a_case_with_version_and_price()
    {
        var (client, gardenId, designId, _) = await CustomerWithHedgeAsync();

        using var response = await SubmitAsync(client, gardenId, Body(designId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(1, body.GetProperty("number").GetInt32());
        var quote = await CaseForAsync(designId);
        Assert.NotNull(quote);
        Assert.Equal(body.GetProperty("caseId").GetGuid(), quote.Id);
        Assert.Equal(CaseStatus.New, quote.Status);
        var request = Assert.Single(quote.Requests);
        Assert.Equal(2, request.DesignRevision);
        Assert.True(request.DesignVersionNumber >= 1);
        Assert.Contains(request.Price.Lines, l => l.Kind == "material" && l.Quantity == 10);
        Assert.True(request.Price.Total.Low > 0);
        Assert.Equal("Anna Berg", quote.Contact.Name);
        Assert.Equal("411 03", request.Contact.PostalCode);
    }

    [Fact]
    public async Task An_update_joins_the_same_case_and_keeps_its_status()
    {
        var (client, gardenId, designId, hedge) = await CustomerWithHedgeAsync();
        using (var first = await SubmitAsync(client, gardenId, Body(designId)))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        }

        await SetStatusAsync(designId, CaseStatus.SiteVisitBooked);
        await SaveAsync(client, designId, Scene(hedge.Id, hedgeLength: 14), revision: 2);

        using var second = await SubmitAsync(client, gardenId, Body(designId));

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(2, (await second.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("number").GetInt32());
        var quote = await CaseForAsync(designId);
        Assert.Equal(CaseStatus.SiteVisitBooked, quote!.Status);
        Assert.Equal(2, quote.Requests.Count);
        Assert.Null(quote.SeenAt);
        Assert.Contains(quote.Requests.Single(r => r.Number == 2).Price.Lines, l => l.Quantity == 14);
    }

    [Fact]
    public async Task No_changes_gives_409()
    {
        var (client, gardenId, designId, _) = await CustomerWithHedgeAsync();
        using (await SubmitAsync(client, gardenId, Body(designId)))
        {
        }

        using var again = await SubmitAsync(client, gardenId, Body(designId));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("no-changes", await CodeAsync(again));
    }

    [Fact]
    public async Task A_closed_case_refuses_updates()
    {
        var (client, gardenId, designId, hedge) = await CustomerWithHedgeAsync();
        using (await SubmitAsync(client, gardenId, Body(designId)))
        {
        }

        await SetStatusAsync(designId, CaseStatus.QuoteSent);
        await SaveAsync(client, designId, Scene(hedge.Id, hedgeLength: 12), revision: 2);

        using var response = await SubmitAsync(client, gardenId, Body(designId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("case-closed", await CodeAsync(response));
    }

    [Fact]
    public async Task Each_bad_contact_field_is_named()
    {
        var (client, gardenId, designId, _) = await CustomerWithHedgeAsync();

        using var response = await SubmitAsync(client, gardenId, new { designId, name = "", email = "anna", postalCode = "123", contactBy = "phone" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("invalid-contact", body.GetProperty("code").GetString());
        Assert.Equal(["name", "email", "street", "postalCode", "city", "contactBy"],
            body.GetProperty("fields").EnumerateArray().Select(f => f.GetString()).ToArray());
        Assert.Null(await CaseForAsync(designId));
    }

    [Fact]
    public async Task The_honeypot_saves_nothing_but_looks_fine()
    {
        var (client, gardenId, designId, _) = await CustomerWithHedgeAsync();

        using var response = await SubmitAsync(client, gardenId, Body(designId, website: "https://spam.example"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(await CaseForAsync(designId));
    }

    [Fact]
    public async Task The_sixth_request_in_a_day_gives_429()
    {
        var (client, gardenId, designId, hedge) = await CustomerWithHedgeAsync();
        for (var i = 0; i < 5; i++)
        {
            if (i > 0)
            {
                await SaveAsync(client, designId, Scene(hedge.Id, hedgeLength: 10 + i), revision: 1 + i);
            }

            using var ok = await SubmitAsync(client, gardenId, Body(designId));
            Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        }

        await SaveAsync(client, designId, Scene(hedge.Id, hedgeLength: 16), revision: 6);
        using var sixth = await SubmitAsync(client, gardenId, Body(designId));

        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.Equal("too-many-requests", await CodeAsync(sixth));
    }

    [Fact]
    public async Task Missing_articles_give_409_with_the_count()
    {
        var (client, gardenId, designId, hedge) = await CustomerWithHedgeAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await db.Set<Article>().SingleAsync(a => a.Id == hedge.Id, Ct)).Discontinue();
            await db.SaveChangesAsync(Ct);
        }

        using var response = await SubmitAsync(client, gardenId, Body(designId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("missing-articles", body.GetProperty("code").GetString());
        Assert.Equal(1, body.GetProperty("count").GetInt32());
        Assert.Null(await CaseForAsync(designId));
    }

    [Fact]
    public async Task A_catalog_price_change_does_not_change_the_case()
    {
        var (client, gardenId, designId, hedge) = await CustomerWithHedgeAsync();
        using (await SubmitAsync(client, gardenId, Body(designId)))
        {
        }

        var before = (await CaseForAsync(designId))!.Requests.Single().Price;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            var article = await db.Set<Article>().SingleAsync(a => a.Id == hedge.Id, Ct);
            article.Update(article.ToData() with { Price = Money.InSek(900m) });
            await db.SaveChangesAsync(Ct);
        }

        var after = (await CaseForAsync(designId))!.Requests.Single().Price;

        Assert.Equal(before.Total, after.Total);
        Assert.Equal(before.Lines, after.Lines);
    }

    [Fact]
    public async Task Two_requests_at_once_make_one_case()
    {
        var (client, gardenId, designId, _) = await CustomerWithHedgeAsync();

        var responses = await Task.WhenAll(SubmitAsync(client, gardenId, Body(designId)), SubmitAsync(client, gardenId, Body(designId)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LeadsDbContext>();
        Assert.Equal(1, await db.QuoteCases.CountAsync(c => c.DesignId == designId, Ct));
    }

    [Fact]
    public async Task Another_customers_garden_gives_404()
    {
        var (_, gardenId, designId, _) = await CustomerWithHedgeAsync();
        var (stranger, _, _) = await CustomerAsync(factory);

        using var submit = await SubmitAsync(stranger, gardenId, Body(designId));
        using var read = await stranger.GetAsync(Requests(gardenId), Ct);

        Assert.Equal(HttpStatusCode.NotFound, submit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Null(await CaseForAsync(designId));
    }

    [Fact]
    public async Task My_request_says_changed_after_a_save()
    {
        var (client, gardenId, designId, hedge) = await CustomerWithHedgeAsync();
        using (var none = await client.GetAsync(Requests(gardenId), Ct))
        {
            Assert.Equal(HttpStatusCode.NoContent, none.StatusCode);
        }

        using (await SubmitAsync(client, gardenId, Body(designId)))
        {
        }

        var sent = await client.GetFromJsonAsync<JsonElement>(Requests(gardenId), Ct);
        Assert.Equal("sent", sent.GetProperty("status").GetString());
        Assert.False(sent.GetProperty("changedSince").GetBoolean());
        Assert.Equal(1, sent.GetProperty("number").GetInt32());
        Assert.Equal("Anna Berg", sent.GetProperty("contact").GetProperty("name").GetString());
        Assert.Equal("email", sent.GetProperty("contact").GetProperty("contactBy").GetString());

        await SaveAsync(client, designId, Scene(hedge.Id, hedgeLength: 12), revision: 2);
        var changed = await client.GetFromJsonAsync<JsonElement>(Requests(gardenId), Ct);
        Assert.True(changed.GetProperty("changedSince").GetBoolean());

        await SetStatusAsync(designId, CaseStatus.Won);
        var closed = await client.GetFromJsonAsync<JsonElement>(Requests(gardenId), Ct);
        Assert.Equal("closed", closed.GetProperty("status").GetString());
    }
}
