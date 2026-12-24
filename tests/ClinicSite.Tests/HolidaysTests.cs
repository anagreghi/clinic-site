using ClinicSite.Services;

namespace ClinicSite.Tests;

public class HolidaysTests
{
    [Theory]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    public void Easter_is_calculated_correctly(int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), Holidays.Easter(year));

    [Theory]
    [InlineData(2026, 12, 25, "Christmas Day")]
    [InlineData(2026, 11, 20, "Black Consciousness Day")]
    [InlineData(2027, 2, 8, "Carnival")]
    [InlineData(2027, 2, 9, "Carnival")]
    [InlineData(2027, 3, 26, "Good Friday")]
    [InlineData(2027, 5, 27, "Corpus Christi")]
    public void Recognises_fixed_and_movable_holidays(int year, int month, int day, string name) =>
        Assert.Equal(name, Holidays.Name(new DateOnly(year, month, day)));

    [Fact]
    public void An_ordinary_day_is_not_a_holiday() =>
        Assert.False(Holidays.IsHoliday(new DateOnly(2026, 12, 16)));
}
