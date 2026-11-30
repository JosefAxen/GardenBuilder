using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GardenBuilder.Contracts.Identity;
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

/// <summary>The staff side of quote cases: the list, one case, its frozen scene, and status changes.</summary>
public sealed class QuoteCaseAdminTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<LeadsDbContext>().QuoteCases.ExecuteDeleteAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static Uri Admin(string rest = "") => new($"/api/admin/quote-cases{rest}", UriKind.Relative);

    private async Task<StaffBrowser> SignedInAsync()
    {
        var (email, temporary) = await StaffBrowser.CreateStaffAsync(factory, StaffRole.Sales);
        var browser = new StaffBrowser(factory);
        await browser.FirstLoginAsync(email, temporary.Password);
        return browser;
    }

    private async Task<Guid> HedgeArticleAsync()
    {
        var article = Article.Create(new ArticleData(
            $"HA-{Ids.New():N}"[..20], "Tujahäck 60–80 cm", "Tuja Brabant", "Häckar och staket", ArticleUnit.Meter, Money.InSek(450m),
            StockStatus.InStock, TypeModel.Hedge, 1, "#3f7a3a", null, HardinessZone: 5, Height: 0.7, Width: 0.5,
            MatureHeight: 4, MatureWidth: 1, ClipHeight: 1.6, GrowthCmPerYear: 30, Light.Sun, LaborHours: 0.4m));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        db.Add(article);
        await db.SaveChangesAsync(Ct);
        return article.Id;
    }

    private static SceneDocument Scene(Guid articleId, double length) => new(SceneDocument.CurrentFormatVersion,
    [
        new PlotElement(Ids.New(), ElementStatus.ExistingKeep, MeasurementSource.Estimated,
            [new Point2(0, 0), new Point2(20, 0), new Point2(20, 20), new Point2(0, 20)], Sloped: false),
        new LineElement(Ids.New(), ElementStatus.New, MeasurementSource.Estimated, articleId, [new Point2(1, 1), new Point2(1 + length, 1)]),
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

    private static async Task SubmitAsync(HttpClient client, Guid gardenId, Guid designId, string name)
    {
        using var response = await client.PostAsJsonAsync(new Uri($"/api/gardens/{gardenId}/quote-requests", UriKind.Relative), new
        {
            designId, name, email = "kund@example.se", phone = "070-1234567", street = "Storgatan 4", postalCode = "41103",
            city = "Göteborg", contactBy = "phone",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>A customer who has sent a 10 m hedge once; the design is at revision 2.</summary>
    private async Task<(HttpClient Client, Guid GardenId, Guid DesignId, Guid ArticleId)> SentCaseAsync(string name = "Anna Berg")
    {
        var articleId = await HedgeArticleAsync();
        var (client, gardenId, designId) = await CustomerAsync(factory);
        await SaveAsync(client, designId, Scene(articleId, 10), 1);
        await SubmitAsync(client, gardenId, designId, name);
        return (client, gardenId, designId, articleId);
    }

    private async Task<Guid> CaseIdAsync(Guid designId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LeadsDbContext>().QuoteCases.Where(c => c.DesignId == designId).Select(c => c.Id).SingleAsync(Ct);
    }

    private async Task SetStatusInDatabaseAsync(Guid caseId, CaseStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LeadsDbContext>();
        var quote = await db.QuoteCases.Include(c => c.Events).SingleAsync(c => c.Id == caseId, Ct);
        quote.ChangeStatus(status, Ids.New(), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task The_list_shows_new_cases_first_with_the_unread_count()
    {
        await SentCaseAsync("Anna Berg");
        await SentCaseAsync("Per Ek");
        using var staff = await SignedInAsync();

        var list = await staff.Client.GetFromJsonAsync<JsonElement>(Admin(), Ct);

        Assert.Equal(2, list.GetProperty("total").GetInt32());
        Assert.Equal(2, list.GetProperty("unread").GetInt32());
        var items = list.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["Per Ek", "Anna Berg"], items.Select(i => i.GetProperty("name").GetString()).ToArray());
        var first = items[0];
        Assert.Equal("new", first.GetProperty("status").GetString());
        Assert.True(first.GetProperty("unread").GetBoolean());
        Assert.Equal("new", first.GetProperty("kind").GetString());
        Assert.Equal("Göteborg", first.GetProperty("city").GetString());
        Assert.True(first.GetProperty("low").GetDecimal() > 0);
        Assert.Equal("low", first.GetProperty("confidence").GetString());
    }

    [Fact]
    public async Task Open_hides_won_and_lost()
    {
        var (_, _, designId, _) = await SentCaseAsync("Vunnen kund");
        await SentCaseAsync("Öppen kund");
        await SetStatusInDatabaseAsync(await CaseIdAsync(designId), CaseStatus.Won);
        using var staff = await SignedInAsync();

        var open = await staff.Client.GetFromJsonAsync<JsonElement>(Admin("?status=open"), Ct);
        var all = await staff.Client.GetFromJsonAsync<JsonElement>(Admin("?status=all"), Ct);
        var won = await staff.Client.GetFromJsonAsync<JsonElement>(Admin("?status=won"), Ct);

        Assert.Equal(["Öppen kund"], open.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).ToArray());
        Assert.Equal(2, all.GetProperty("total").GetInt32());
        Assert.Equal(["Vunnen kund"], won.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).ToArray());
    }

    [Fact]
    public async Task Opening_marks_read_once_per_person_and_request()
    {
        var (_, _, designId, _) = await SentCaseAsync();
        var caseId = await CaseIdAsync(designId);
        using var staff = await SignedInAsync();

        var first = await staff.Client.GetFromJsonAsync<JsonElement>(Admin($"/{caseId}"), Ct);
        var second = await staff.Client.GetFromJsonAsync<JsonElement>(Admin($"/{caseId}"), Ct);

        Assert.Equal("Anna Berg", first.GetProperty("contact").GetProperty("name").GetString());
        Assert.Equal("phone", first.GetProperty("contact").GetProperty("contactBy").GetString());
        Assert.Single(first.GetProperty("requests").EnumerateArray());
        var opened = second.GetProperty("events").EnumerateArray().Where(e => e.GetProperty("type").GetString() == "opened").ToList();
        Assert.Single(opened);
        Assert.Equal("Test Person", opened[0].GetProperty("staffName").GetString());
        var list = await staff.Client.GetFromJsonAsync<JsonElement>(Admin(), Ct);
        Assert.Equal(0, list.GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task An_update_makes_it_unread_again()
    {
        var (client, gardenId, designId, articleId) = await SentCaseAsync();
        var caseId = await CaseIdAsync(designId);
        using var staff = await SignedInAsync();
        (await staff.Client.GetAsync(Admin($"/{caseId}"), Ct)).Dispose();

        await SaveAsync(client, designId, Scene(articleId, 14), 2);
        await SubmitAsync(client, gardenId, designId, "Anna Berg");

        var item = (await staff.Client.GetFromJsonAsync<JsonElement>(Admin(), Ct)).GetProperty("items")[0];
        Assert.True(item.GetProperty("unread").GetBoolean());
        Assert.Equal("updated", item.GetProperty("kind").GetString());
        Assert.Equal(2, item.GetProperty("requests").GetInt32());
    }

    [Fact]
    public async Task A_status_change_is_logged_with_the_staff_name()
    {
        var (_, _, designId, _) = await SentCaseAsync();
        var caseId = await CaseIdAsync(designId);
        using var staff = await SignedInAsync();

        using var changed = await staff.Client.PostAsJsonAsync(Admin($"/{caseId}/status"), new { status = "in-progress" }, Ct);
        using var same = await staff.Client.PostAsJsonAsync(Admin($"/{caseId}/status"), new { status = "in-progress" }, Ct);
        using var unknown = await staff.Client.PostAsJsonAsync(Admin($"/{caseId}/status"), new { status = "archived" }, Ct);
        using var missing = await staff.Client.PostAsJsonAsync(Admin($"/{Ids.New()}/status"), new { status = "won" }, Ct);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, same.StatusCode);
        Assert.Equal("same-status", await CodeAsync(same));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal("unknown-status", await CodeAsync(unknown));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var detail = await staff.Client.GetFromJsonAsync<JsonElement>(Admin($"/{caseId}"), Ct);
        Assert.Equal("in-progress", detail.GetProperty("status").GetString());
        var change = detail.GetProperty("events").EnumerateArray().Single(e => e.GetProperty("type").GetString() == "status-changed");
        Assert.Equal(("new", "in-progress", "Test Person"),
            (change.GetProperty("from").GetString(), change.GetProperty("to").GetString(), change.GetProperty("staffName").GetString()));
    }

    [Fact]
    public async Task The_scene_is_the_frozen_version_not_the_working_copy()
    {
        var (client, _, designId, articleId) = await SentCaseAsync();
        var caseId = await CaseIdAsync(designId);
        await SaveAsync(client, designId, Scene(articleId, 18), 2);
        using var staff = await SignedInAsync();

        using var response = await staff.Client.GetAsync(Admin($"/{caseId}/requests/1/scene"), Ct);
        using var none = await staff.Client.GetAsync(Admin($"/{caseId}/requests/9/scene"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var scene = SceneJson.Deserialize(await response.Content.ReadAsStringAsync(Ct));
        var hedge = scene.Elements.OfType<LineElement>().Single();
        Assert.Equal(11, hedge.Points[1].X);
        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
    }

    [Fact]
    public async Task A_customer_cookie_cannot_reach_admin()
    {
        var (client, _, designId, _) = await SentCaseAsync();
        var caseId = await CaseIdAsync(designId);

        using var list = await client.GetAsync(Admin(), Ct);
        using var detail = await client.GetAsync(Admin($"/{caseId}"), Ct);
        using var scene = await client.GetAsync(Admin($"/{caseId}/requests/1/scene"), Ct);
        using var status = await client.PostAsJsonAsync(Admin($"/{caseId}/status"), new { status = "won" }, Ct);

        Assert.All([list, detail, scene, status], r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden }));
        using var scope = factory.Services.CreateScope();
        Assert.Equal(CaseStatus.New, (await scope.ServiceProvider.GetRequiredService<LeadsDbContext>().QuoteCases.SingleAsync(c => c.Id == caseId, Ct)).Status);
    }

    [Fact]
    public async Task A_stale_copy_of_a_case_cannot_overwrite_a_newer_update()
    {
        // Staff open the case while the customer's update is being saved: the older copy must not mark it read.
        var (client, gardenId, designId, articleId) = await SentCaseAsync();
        var caseId = await CaseIdAsync(designId);
        using var staffScope = factory.Services.CreateScope();
        var staffDb = staffScope.ServiceProvider.GetRequiredService<LeadsDbContext>();
        var stale = await staffDb.QuoteCases.Include(c => c.Requests).Include(c => c.Events).SingleAsync(c => c.Id == caseId, Ct);

        await SaveAsync(client, designId, Scene(articleId, 14), 2);
        await SubmitAsync(client, gardenId, designId, "Anna Berg");

        stale.LogOpened(Ids.New(), DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staffDb.SaveChangesAsync(Ct));
    }
}
