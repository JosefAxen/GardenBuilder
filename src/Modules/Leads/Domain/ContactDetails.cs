using System.Text.RegularExpressions;

namespace GardenBuilder.Modules.Leads.Domain;

/// <summary>How the customer wants to be contacted.</summary>
internal enum ContactWay
{
    Email,
    Phone,
}

/// <summary>The contact form as the customer filled it in; anything may be missing or wrong.</summary>
internal sealed record ContactInput(
    string? Name, string? Email, string? Phone, string? Street, string? PostalCode, string? City, string? ContactBy, string? Message);

/// <summary>Either valid contact details, or the names of the fields that are wrong (in the form's order).</summary>
internal sealed record ContactResult(ContactDetails? Value, IReadOnlyList<string> Errors);

/// <summary>
/// The customer's contact details for a quote request. Personal data: never logged
/// (docs/superpowers/specs/2026-11-25-quote-request-design.md, "Integritet och loggning").
/// </summary>
internal sealed partial record ContactDetails(
    string Name, string Email, string? Phone, string Street, string PostalCode, string City, ContactWay ContactBy, string? Message)
{
    public const int MaxName = 100;
    public const int MaxEmail = 254;
    public const int MaxStreet = 100;
    public const int MaxCity = 60;
    public const int MaxMessage = 2000;

    public static ContactResult Create(ContactInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<string>();

        var name = Trimmed(input.Name);
        if (name is null || name.Length > MaxName)
        {
            errors.Add("name");
        }

        var email = Trimmed(input.Email);
        if (email is null || email.Length > MaxEmail || !EmailShape().IsMatch(email))
        {
            errors.Add("email");
        }

        var phone = Trimmed(input.Phone);
        if (phone is not null && (phone.Length is < 6 or > 20 || !PhoneShape().IsMatch(phone)))
        {
            errors.Add("phone");
        }

        var street = Trimmed(input.Street);
        if (street is null || street.Length > MaxStreet)
        {
            errors.Add("street");
        }

        var digits = (input.PostalCode ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);
        var postalCode = digits.Length == 5 && digits.All(char.IsAsciiDigit) ? $"{digits[..3]} {digits[3..]}" : null;
        if (postalCode is null)
        {
            errors.Add("postalCode");
        }

        var city = Trimmed(input.City);
        if (city is null || city.Length > MaxCity)
        {
            errors.Add("city");
        }

        ContactWay? way = input.ContactBy switch
        {
            "email" => ContactWay.Email,
            "phone" when phone is not null => ContactWay.Phone,
            _ => null,
        };
        if (way is null)
        {
            errors.Add("contactBy");
        }

        var message = Trimmed(input.Message);
        if (message is { Length: > MaxMessage })
        {
            errors.Add("message");
        }

        return errors.Count > 0
            ? new ContactResult(null, errors)
            : new ContactResult(new ContactDetails(name!, email!, phone, street!, postalCode!, city!, way!.Value, message), []);
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>One "@" with text before it and a dot inside the part after it; no spaces.</summary>
    [GeneratedRegex(@"^[^@\s]+@[^@\s.]+(\.[^@\s.]+)+$")]
    private static partial Regex EmailShape();

    /// <summary>Digits, spaces, "+" and "-", with at least one digit.</summary>
    [GeneratedRegex(@"^(?=.*\d)[0-9 +\-]+$")]
    private static partial Regex PhoneShape();
}
