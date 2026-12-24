using System.ComponentModel.DataAnnotations;
using ClinicSite.Models;
using ClinicSite.Services;

namespace ClinicSite.Tests;

public class ValidationTests
{
    private static BookingRequest Valid() => new()
    {
        ServiceId = "individual",
        ProfessionalId = "ana",
        Date = new DateOnly(2026, 12, 14),
        Time = new TimeOnly(8, 0),
        Name = "Test Patient",
        Email = "p@test.com",
        Phone = "(43) 99999-9999",
        PrivacyConsent = true,
    };

    private static List<string> Errors(BookingRequest r)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(r, new ValidationContext(r), results, validateAllProperties: true);
        return results.SelectMany(x => x.MemberNames).ToList();
    }

    [Fact]
    public void A_complete_request_is_valid() => Assert.Empty(Errors(Valid()));

    [Theory]
    [InlineData("(43) 99999-9999")]
    [InlineData("43999999999")]
    [InlineData("43 3333-4444")]
    public void Accepts_phone_numbers_with_area_code(string phone)
    {
        var r = Valid();
        r.Phone = phone;
        Assert.Empty(Errors(r));
    }

    [Theory]
    [InlineData("99999-9999")]
    [InlineData("abc")]
    public void Rejects_phone_numbers_without_area_code(string phone)
    {
        var r = Valid();
        r.Phone = phone;
        Assert.Contains(nameof(r.Phone), Errors(r));
    }

    [Fact]
    public void Requires_privacy_consent()
    {
        var r = Valid();
        r.PrivacyConsent = false;
        Assert.Contains(nameof(r.PrivacyConsent), Errors(r));
    }

    [Fact]
    public void Requires_a_valid_email()
    {
        var r = Valid();
        r.Email = "no-at-sign";
        Assert.Contains(nameof(r.Email), Errors(r));
    }

    [Fact]
    public void Formats_values_in_us_english()
    {
        Assert.Equal("R$ 1,234.50", Formats.Currency(1234.5m));
        Assert.Equal("R$ 180", Formats.Currency(180m));
        Assert.Equal("Monday, December 14 at 8:00 AM", Formats.LongDateTime(new DateTime(2026, 12, 14, 8, 0, 0)));
        Assert.Equal("Mon", Formats.ShortWeekday(new DateOnly(2026, 12, 14)));
        Assert.Equal("Dec 14", Formats.MonthDay(new DateOnly(2026, 12, 14)));
        Assert.Equal("2:00 PM", Formats.Time(new TimeOnly(14, 0)));
        Assert.Equal("12:30 PM", Formats.Time(new TimeOnly(12, 30)));
    }

    [Fact]
    public void Formats_time_off_periods()
    {
        Assert.Equal("Sat, Jan 2 to Sun, Jan 10 · all day",
            Formats.Period(new(2027, 1, 2), new(2027, 1, 10), null, null));
        Assert.Equal("Wed, Jan 13 · 2:00 PM to 6:00 PM",
            Formats.Period(new(2027, 1, 13), new(2027, 1, 13), new(14, 0), new(18, 0)));
    }
}
