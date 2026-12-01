using System.Security.Claims;
using GardenBuilder.Contracts.Designs;
using GardenBuilder.Contracts.Identity;
using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Contracts.Scenes;
using GardenBuilder.Modules.Leads.Domain;
using GardenBuilder.Modules.Leads.Features.SubmitRequest;
using GardenBuilder.Modules.Leads.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace GardenBuilder.Modules.Leads.Features.Cases;

/// <summary>
/// "Förfrågningar" in admin: the case list, one case with its requests and history, the frozen scene of a request, and
/// status changes. Staff only (docs/superpowers/specs/2026-11-25-quote-request-design.md, "Säljarens endpoints").
/// </summary>
internal static class CaseEndpoints
{
    public const int PageSize = 50;

    public sealed record CodeResponse(string Code);

    /// <param name="Kind">"new" for a first request, "updated" when the customer has sent an update.</param>
    public sealed record CaseItem(
        Guid Id, string Status, string Name, string City, string Street, decimal Low, decimal High, string Confidence,
        DateTimeOffset UpdatedAt, bool Unread, string Kind, int Requests);

    public sealed record CaseList(IReadOnlyList<CaseItem> Items, int Total, int Unread);

    public sealed record RequestItem(int Number, DateTimeOffset SubmittedAt, int VersionNumber, PriceSnapshot Price);

    public sealed record EventItem(DateTimeOffset At, string Type, string? StaffName, string? From, string? To, int? RequestNumber);

    public sealed record CaseDetail(
        Guid Id, string Status, MyRequest.ContactResponse Contact, DateTimeOffset CreatedAt, IReadOnlyList<RequestItem> Requests, IReadOnlyList<EventItem> Events);

    public sealed record StatusBody(string? Status);

    public static RouteGroupBuilder MapCases(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync).WithName("ListQuoteCases");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetQuoteCase");
        group.MapGet("/{id:guid}/requests/{number:int}/scene", SceneAsync).WithName("QuoteCaseScene");
        group.MapPost("/{id:guid}/status", ChangeStatusAsync).WithName("ChangeQuoteCaseStatus");
        return group;
    }

    private static Guid? StaffId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static async Task<IResult> ListAsync(string? status, int? page, LeadsDbContext db, CancellationToken cancellationToken)
    {
        IQueryable<QuoteCase> cases = db.QuoteCases.AsNoTracking();
        if (status is null or "open")
        {
            cases = cases.Where(c => c.Status != CaseStatus.Won && c.Status != CaseStatus.Lost);
        }
        else if (status != "all")
        {
            if (!CaseStatuses.TryParse(status, out var only))
            {
                return TypedResults.BadRequest(new CodeResponse("unknown-status"));
            }

            cases = cases.Where(c => c.Status == only);
        }

        var total = await cases.CountAsync(cancellationToken);
        var unread = await db.QuoteCases.CountAsync(c => c.SeenAt == null && c.Status != CaseStatus.Won && c.Status != CaseStatus.Lost, cancellationToken);
        var skip = (Math.Max(page ?? 1, 1) - 1) * PageSize;
        var rows = await cases
            .OrderByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id)
            .Skip(skip).Take(PageSize)
            .Select(c => new
            {
                c.Id, c.Status, c.Contact, c.UpdatedAt, c.SeenAt,
                Requests = c.Requests.Count,
                Price = c.Requests.OrderByDescending(r => r.Number).Select(r => r.Price).First(),
            })
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new CaseList(
            [.. rows.Select(r => new CaseItem(
                r.Id, CaseStatuses.ToCode(r.Status), r.Contact.Name, r.Contact.City, r.Contact.Street, r.Price.Total.Low, r.Price.Total.High,
                r.Price.Confidence, r.UpdatedAt, r.SeenAt is null, r.Requests > 1 ? "updated" : "new", r.Requests))],
            total,
            unread));
    }

    private static async Task<IResult> GetAsync(
        Guid id, ClaimsPrincipal user, LeadsDbContext db, IStaffAccounts staff, TimeProvider time, CancellationToken cancellationToken)
    {
        var quote = await LoadAsync(db, id, cancellationToken);
        if (quote is null)
        {
            return TypedResults.NotFound();
        }

        if (StaffId(user) is { } staffId)
        {
            try
            {
                quote.LogOpened(staffId, time.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // The customer sent an update while this page loaded: show the fresh case, and that is what is read.
                db.ChangeTracker.Clear();
                quote = (await LoadAsync(db, id, cancellationToken))!;
                quote.LogOpened(staffId, time.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        var names = (await staff.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        return TypedResults.Ok(new CaseDetail(
            quote.Id,
            CaseStatuses.ToCode(quote.Status),
            MyRequest.ToResponse(quote.Contact),
            quote.CreatedAt,
            [.. quote.Requests.OrderBy(r => r.Number).Select(r => new RequestItem(r.Number, r.SubmittedAt, r.DesignVersionNumber, r.Price))],
            [.. quote.Events.OrderBy(e => e.At).ThenBy(e => e.Id).Select(e => new EventItem(
                e.At,
                e.Type,
                e.StaffId is { } who ? names.GetValueOrDefault(who) : null,
                e.From is { } from ? CaseStatuses.ToCode(from) : null,
                e.To is { } to ? CaseStatuses.ToCode(to) : null,
                e.RequestNumber))]));
    }

    private static Task<QuoteCase?> LoadAsync(LeadsDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.QuoteCases.Include(c => c.Requests).Include(c => c.Events).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    private static async Task<IResult> SceneAsync(
        Guid id, int number, LeadsDbContext db, IDesignVersions versions, CancellationToken cancellationToken)
    {
        var versionId = await db.QuoteRequests.AsNoTracking()
            .Where(r => r.CaseId == id && r.Number == number)
            .Select(r => (Guid?)r.DesignVersionId)
            .SingleOrDefaultAsync(cancellationToken);
        if (versionId is null || await versions.GetAsync(versionId.Value, cancellationToken) is not { } scene)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Text(SceneJson.Serialize(scene), "application/json");
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id, StatusBody body, ClaimsPrincipal user, LeadsDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        if (!CaseStatuses.TryParse(body.Status, out var status))
        {
            return TypedResults.BadRequest(new CodeResponse("unknown-status"));
        }

        var quote = await db.QuoteCases.Include(c => c.Events).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (quote is null || StaffId(user) is not { } staffId)
        {
            return TypedResults.NotFound();
        }

        try
        {
            quote.ChangeStatus(status, staffId, time.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (SameStatusException)
        {
            return TypedResults.Conflict(new CodeResponse("same-status"));
        }
        catch (DbUpdateConcurrencyException)
        {
            // The customer sent an update at the same moment: the status change still applies, to the fresh case.
            db.ChangeTracker.Clear();
            var fresh = await db.QuoteCases.Include(c => c.Events).SingleAsync(c => c.Id == id, cancellationToken);
            if (fresh.Status == status)
            {
                return TypedResults.Conflict(new CodeResponse("same-status"));
            }

            fresh.ChangeStatus(status, staffId, time.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }
}
