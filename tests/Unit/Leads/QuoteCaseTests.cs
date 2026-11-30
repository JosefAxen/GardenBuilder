using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Modules.Leads.Domain;
using GardenBuilder.SharedKernel;

namespace GardenBuilder.UnitTests.Leads;

public sealed class QuoteCaseTests
{
    private static readonly DateTimeOffset Monday = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private static readonly ContactDetails Anna = ContactDetails.Create(new ContactInput(
        "Anna Berg", "anna@example.se", null, "Storgatan 4", "41103", "Göteborg", "email", null)).Value!;

    private static readonly PriceSnapshotRange Range = new(84_000, 132_000);

    private static readonly PriceSnapshot Price = new([], new(Range, Range, Range, Range), Range, new(16_800, 26_400), "low", 0);

    private static QuoteCase Open() =>
        QuoteCase.Open(Ids.New(), Ids.New(), Ids.New(), Anna, Ids.New(), 1, 3, Price, Monday);

    [Fact]
    public void Opening_makes_a_new_case_with_request_1_and_a_submitted_event()
    {
        var quote = Open();

        Assert.Equal(CaseStatus.New, quote.Status);
        Assert.Equal(1, Assert.Single(quote.Requests).Number);
        Assert.Equal(QuoteCaseEvent.Submitted, Assert.Single(quote.Events).Type);
        Assert.Null(quote.SeenAt);
    }

    [Fact]
    public void An_update_keeps_the_status_and_makes_it_unread()
    {
        var quote = Open();
        quote.ChangeStatus(CaseStatus.SiteVisitBooked, Ids.New(), Monday.AddHours(1));
        quote.MarkSeen(Monday.AddHours(2));

        var request = quote.AddUpdate(Anna, Ids.New(), 2, 7, Price, Monday.AddDays(1));

        Assert.Equal(2, request.Number);
        Assert.Equal(CaseStatus.SiteVisitBooked, quote.Status);
        Assert.Null(quote.SeenAt);
        Assert.Equal(QuoteCaseEvent.Updated, quote.Events[^1].Type);
        Assert.Equal(Monday.AddDays(1), quote.UpdatedAt);
    }

    [Fact]
    public void Changing_to_the_same_status_throws()
    {
        var quote = Open();

        Assert.Throws<SameStatusException>(() => quote.ChangeStatus(CaseStatus.New, Ids.New(), Monday));
    }

    [Fact]
    public void Any_status_may_move_to_any_other_and_is_logged()
    {
        var quote = Open();
        var staff = Ids.New();

        quote.ChangeStatus(CaseStatus.Won, staff, Monday.AddHours(1));
        quote.ChangeStatus(CaseStatus.InProgress, staff, Monday.AddHours(2));

        var last = quote.Events[^1];
        Assert.Equal((QuoteCaseEvent.StatusChanged, staff, CaseStatus.Won, CaseStatus.InProgress), (last.Type, last.StaffId, last.From, last.To));
    }

    [Theory]
    [InlineData("quote-sent", true)]
    [InlineData("won", true)]
    [InlineData("lost", true)]
    [InlineData("site-visit-booked", false)]
    public void Closed_cases_are_quote_sent_won_or_lost(string code, bool closed)
    {
        var quote = Open();
        quote.ChangeStatus(CaseStatuses.Parse(code), Ids.New(), Monday);

        Assert.Equal(closed, quote.IsClosed);
    }

    [Fact]
    public void Status_codes_are_kebab_case_both_ways()
    {
        Assert.Equal("site-visit-booked", CaseStatuses.ToCode(CaseStatus.SiteVisitBooked));
        Assert.True(CaseStatuses.TryParse("quote-sent", out var status));
        Assert.Equal(CaseStatus.QuoteSent, status);
        Assert.False(CaseStatuses.TryParse("archived", out _));
    }

    [Fact]
    public void A_closed_case_takes_no_update()
    {
        var quote = Open();
        quote.ChangeStatus(CaseStatus.QuoteSent, Ids.New(), Monday);

        Assert.Throws<CaseClosedException>(() => quote.AddUpdate(Anna, Ids.New(), 2, 7, Price, Monday.AddDays(1)));
        Assert.Single(quote.Requests);
    }
}
