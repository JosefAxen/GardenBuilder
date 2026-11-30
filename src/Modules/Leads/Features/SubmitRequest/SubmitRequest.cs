using GardenBuilder.Contracts.Designs;
using GardenBuilder.Contracts.Identity;
using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Contracts.Scenes;
using GardenBuilder.Modules.Leads.Domain;
using GardenBuilder.Modules.Leads.Infrastructure;
using GardenBuilder.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GardenBuilder.Modules.Leads.Features.SubmitRequest;

/// <summary>
/// "Skicka förfrågan": the customer sends a design with contact details. The design is frozen as a version and priced
/// from that version, so version and price always belong together. A later request for the same design is an update to
/// the same case (docs/superpowers/specs/2026-11-25-quote-request-design.md).
/// </summary>
internal static class SubmitRequest
{
    /// <summary>At most this many requests per customer in 24 hours, until sub-project 13 brings real rate limiting.</summary>
    public const int DailyLimit = 5;

    /// <param name="Website">A field people never see or fill in; a robot fills in everything.</param>
    public sealed record SubmitBody(
        Guid? DesignId, string? Name, string? Email, string? Phone, string? Street, string? PostalCode, string? City,
        string? ContactBy, string? Message, string? Website);

    public sealed record SubmittedResponse(Guid CaseId, int Number, DateTimeOffset SubmittedAt);

    public sealed record CodeResponse(string Code);

    public sealed record FieldsResponse(string Code, IReadOnlyList<string> Fields);

    public sealed record MissingResponse(string Code, int Count);

    public static RouteGroupBuilder MapSubmitRequest(this RouteGroupBuilder group)
    {
        group.MapPost("/{gardenId:guid}/quote-requests", HandleAsync).WithName("SubmitQuoteRequest");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid gardenId, SubmitBody body, ICurrentCustomer customer, IDesignWorkingCopies designs, IDesignVersions versions,
        IPriceEstimates prices, ISceneCheck sceneCheck, LeadsDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        if (body.DesignId is not { } designId
            || await customer.FindAsync(cancellationToken) is not { } customerId
            || await designs.GetAsync(designId, cancellationToken) is not { } design
            || design.CustomerId != customerId || design.GardenId != gardenId)
        {
            return TypedResults.NotFound();
        }

        var now = time.GetUtcNow();
        if (!string.IsNullOrEmpty(body.Website))
        {
            // Looks fine to the robot, so it does not try again; nothing is stored.
            return TypedResults.Created((string?)null, new SubmittedResponse(Ids.New(), 1, now));
        }

        var contact = ContactDetails.Create(new ContactInput(
            body.Name, body.Email, body.Phone, body.Street, body.PostalCode, body.City, body.ContactBy, body.Message));
        if (contact.Value is not { } details)
        {
            return TypedResults.BadRequest(new FieldsResponse("invalid-contact", contact.Errors));
        }

        var dayAgo = now.AddDays(-1);
        var lately = await db.QuoteRequests
            .Join(db.QuoteCases, r => r.CaseId, c => c.Id, (r, c) => new { r.SubmittedAt, c.CustomerId })
            .CountAsync(x => x.CustomerId == customerId && x.SubmittedAt > dayAgo, cancellationToken);
        if (lately >= DailyLimit)
        {
            return TypedResults.Json(new CodeResponse("too-many-requests"), statusCode: StatusCodes.Status429TooManyRequests);
        }

        if (await RefusalAsync(db, designId, design.Revision, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (sceneCheck.Check(design.Scene).Count > 0)
        {
            return TypedResults.BadRequest(new CodeResponse("invalid-scene"));
        }

        if (await versions.CreateAsync(designId, DesignVersionReason.QuoteRequest, cancellationToken) is not { } version
            || await versions.GetAsync(version.Id, cancellationToken) is not { } frozen)
        {
            return TypedResults.NotFound();
        }

        // Priced from the frozen version, not the working copy, so the stored price is the price of what was sent.
        var price = await prices.SnapshotAsync(frozen, cancellationToken);
        if (price.MissingArticles > 0)
        {
            return TypedResults.Conflict(new MissingResponse("missing-articles", price.MissingArticles));
        }

        try
        {
            return TypedResults.Created((string?)null, await SaveAsync(db, customerId, gardenId, designId, details, version, design.Revision, price, now, cancellationToken));
        }
        catch (CaseClosedException)
        {
            return TypedResults.Conflict(new CodeResponse("case-closed"));
        }
        catch (DbUpdateException e) when (e is DbUpdateConcurrencyException
            || e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another request for the same design, or a staff change to the case, was saved at the same moment: try
            // once more against the fresh case, where this one is an update, or nothing, or refused as closed.
            db.ChangeTracker.Clear();
            if (await RefusalAsync(db, designId, design.Revision, cancellationToken) is { } second)
            {
                return second;
            }

            try
            {
                return TypedResults.Created((string?)null, await SaveAsync(db, customerId, gardenId, designId, details, version, design.Revision, price, now, cancellationToken));
            }
            catch (CaseClosedException)
            {
                return TypedResults.Conflict(new CodeResponse("case-closed"));
            }
        }
    }

    /// <summary>Why an existing case takes no request now: it is closed, or nothing changed since the last one.</summary>
    private static async Task<IResult?> RefusalAsync(LeadsDbContext db, Guid designId, int revision, CancellationToken cancellationToken)
    {
        var existing = await db.QuoteCases.AsNoTracking()
            .Where(c => c.DesignId == designId)
            .Select(c => new { c.Status, Revision = c.Requests.OrderByDescending(r => r.Number).Select(r => r.DesignRevision).First() })
            .SingleOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (existing.Status is CaseStatus.QuoteSent or CaseStatus.Won or CaseStatus.Lost)
        {
            return TypedResults.Conflict(new CodeResponse("case-closed"));
        }

        return existing.Revision >= revision ? TypedResults.Conflict(new CodeResponse("no-changes")) : null;
    }

    private static async Task<SubmittedResponse> SaveAsync(
        LeadsDbContext db, Guid customerId, Guid gardenId, Guid designId, ContactDetails contact, DesignVersionRef version, int revision,
        PriceSnapshot price, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var quote = await db.QuoteCases.SingleOrDefaultAsync(c => c.DesignId == designId, cancellationToken);
        if (quote is null)
        {
            quote = QuoteCase.Open(customerId, gardenId, designId, contact, version.Id, version.Number, revision, price, now);
            db.QuoteCases.Add(quote);
            await db.SaveChangesAsync(cancellationToken);
            return new SubmittedResponse(quote.Id, 1, now);
        }

        var latest = await db.QuoteRequests.Where(r => r.CaseId == quote.Id).MaxAsync(r => r.Number, cancellationToken);
        var request = quote.AddUpdate(contact, version.Id, version.Number, revision, price, now, latest);
        db.QuoteRequests.Add(request);
        db.QuoteCaseEvents.Add(quote.Events[^1]);
        await db.SaveChangesAsync(cancellationToken);
        return new SubmittedResponse(quote.Id, request.Number, now);
    }
}
