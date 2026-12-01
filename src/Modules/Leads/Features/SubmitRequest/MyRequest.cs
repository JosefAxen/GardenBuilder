using GardenBuilder.Contracts.Designs;
using GardenBuilder.Contracts.Identity;
using GardenBuilder.Modules.Leads.Domain;
using GardenBuilder.Modules.Leads.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace GardenBuilder.Modules.Leads.Features.SubmitRequest;

/// <summary>
/// The customer's own view of their request: when it was sent, whether the design has changed since, and the contact
/// details to fill the form with. The customer never sees staff events or the internal status.
/// </summary>
internal static class MyRequest
{
    public sealed record ContactResponse(
        string Name, string Email, string? Phone, string Street, string PostalCode, string City, string ContactBy, string? Message);

    /// <param name="Status">"sent" while staff work on it; "closed" once a quote is sent or the case is over.</param>
    public sealed record MyRequestResponse(
        Guid CaseId, int Number, DateTimeOffset SubmittedAt, string Status, bool ChangedSince, ContactResponse Contact);

    public static RouteGroupBuilder MapMyRequest(this RouteGroupBuilder group)
    {
        group.MapGet("/{gardenId:guid}/quote-requests", HandleAsync).WithName("MyQuoteRequest");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid gardenId, ICurrentCustomer customer, IDesignWorkingCopies designs, LeadsDbContext db, CancellationToken cancellationToken)
    {
        if (await customer.FindAsync(cancellationToken) is not { } customerId
            || await designs.LatestForGardenAsync(gardenId, cancellationToken) is not { } design
            || design.CustomerId != customerId)
        {
            return TypedResults.NotFound();
        }

        var quote = await db.QuoteCases.AsNoTracking()
            .Where(c => c.DesignId == design.DesignId && c.CustomerId == customerId)
            .Select(c => new { c.Id, c.Status, c.Contact, Latest = c.Requests.OrderByDescending(r => r.Number).First() })
            .SingleOrDefaultAsync(cancellationToken);
        if (quote is null)
        {
            return TypedResults.NoContent();
        }

        var closed = quote.Status is CaseStatus.QuoteSent or CaseStatus.Won or CaseStatus.Lost;
        return TypedResults.Ok(new MyRequestResponse(
            quote.Id,
            quote.Latest.Number,
            quote.Latest.SubmittedAt,
            closed ? "closed" : "sent",
            design.Revision > quote.Latest.DesignRevision,
            ToResponse(quote.Contact)));
    }

    public static ContactResponse ToResponse(ContactDetails contact) => new(
        contact.Name, contact.Email, contact.Phone, contact.Street, contact.PostalCode, contact.City,
        contact.ContactBy == ContactWay.Phone ? "phone" : "email", contact.Message);
}
