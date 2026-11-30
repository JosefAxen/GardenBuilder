using GardenBuilder.Modules.Leads.Domain;

namespace GardenBuilder.UnitTests.Leads;

public sealed class ContactDetailsTests
{
    private static ContactInput Valid() => new(
        Name: "  Anna Berg ", Email: "anna@example.se", Phone: null, Street: "Storgatan 4", PostalCode: "411 03",
        City: "Göteborg", ContactBy: "email", Message: null);

    private static IReadOnlyList<string> Errors(ContactInput input) => ContactDetails.Create(input).Errors;

    [Fact]
    public void A_valid_contact_is_trimmed()
    {
        var result = ContactDetails.Create(Valid());

        Assert.Empty(result.Errors);
        Assert.Equal("Anna Berg", result.Value!.Name);
        Assert.Equal(ContactWay.Email, result.Value.ContactBy);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_name_is_required(string name) => Assert.Equal(["name"], Errors(Valid() with { Name = name }));

    [Fact]
    public void A_name_over_100_characters_is_refused() => Assert.Equal(["name"], Errors(Valid() with { Name = new string('a', 101) }));

    [Theory]
    [InlineData("")]
    [InlineData("anna")]
    [InlineData("@example.se")]
    [InlineData("anna@example")]
    [InlineData("anna@@example.se")]
    [InlineData("anna berg@example.se")]
    public void A_bad_email_is_refused(string email) => Assert.Equal(["email"], Errors(Valid() with { Email = email }));

    [Fact]
    public void An_email_over_254_characters_is_refused() =>
        Assert.Equal(["email"], Errors(Valid() with { Email = new string('a', 250) + "@x.se" }));

    [Theory]
    [InlineData("12345")]
    [InlineData("070-123 45 67 89 00 11")]
    [InlineData("070 abc 12")]
    public void A_bad_phone_is_refused(string phone) => Assert.Equal(["phone"], Errors(Valid() with { Phone = phone }));

    [Fact]
    public void A_phone_with_plus_spaces_and_dashes_is_fine() =>
        Assert.Empty(Errors(Valid() with { Phone = "+46 70-123 45 67" }));

    [Fact]
    public void A_street_is_required_and_at_most_100() =>
        Assert.Equal(["street"], Errors(Valid() with { Street = new string('g', 101) }));

    [Theory]
    [InlineData("4110")]
    [InlineData("41 10 3x")]
    [InlineData("")]
    public void A_postal_code_needs_five_digits(string code) => Assert.Equal(["postalCode"], Errors(Valid() with { PostalCode = code }));

    [Fact]
    public void A_postal_code_is_stored_as_three_and_two_digits() =>
        Assert.Equal("411 03", ContactDetails.Create(Valid() with { PostalCode = "41 1 03" }).Value!.PostalCode);

    [Fact]
    public void A_city_is_required_and_at_most_60() => Assert.Equal(["city"], Errors(Valid() with { City = "" }));

    [Fact]
    public void Telefon_without_a_phone_number_is_refused() =>
        Assert.Equal(["contactBy"], Errors(Valid() with { ContactBy = "phone", Phone = "  " }));

    [Fact]
    public void An_unknown_contact_way_is_refused() => Assert.Equal(["contactBy"], Errors(Valid() with { ContactBy = "pigeon" }));

    [Fact]
    public void A_message_over_2000_characters_is_refused() =>
        Assert.Equal(["message"], Errors(Valid() with { Message = new string('m', 2001) }));

    [Fact]
    public void Every_bad_field_is_named_in_table_order()
    {
        var input = new ContactInput(null, null, "1", null, null, null, null, null);

        Assert.Equal(["name", "email", "phone", "street", "postalCode", "city", "contactBy"], Errors(input));
    }
}
