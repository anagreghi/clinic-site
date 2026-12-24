using System.Globalization;

namespace ClinicSite.Services;

/// <summary>
/// US English formatting that doesn't depend on the browser's culture data
/// (the app uses invariant globalization to download fewer files).
/// </summary>
public static class Formats
{
    private static readonly string[] ShortDays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] LongDays =
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    private static readonly string[] ShortMonths =
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] LongMonths =
        ["January", "February", "March", "April", "May", "June",
         "July", "August", "September", "October", "November", "December"];

    /// <summary>Prices are in Brazilian reais. E.g. "R$ 180" or "R$ 1,234.50".</summary>
    public static string Currency(decimal value) =>
        "R$ " + value.ToString(value % 1 == 0 ? "#,##0" : "#,##0.00", CultureInfo.InvariantCulture);

    public static string ShortWeekday(DateOnly date) => ShortDays[(int)date.DayOfWeek];

    /// <summary>E.g. "Dec 14".</summary>
    public static string MonthDay(DateOnly date) => $"{ShortMonths[date.Month - 1]} {date.Day}";

    /// <summary>E.g. "2:00 PM".</summary>
    public static string Time(TimeOnly time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>E.g. "Sat, Jan 2 to Sun, Jan 10 · all day" or "Wed, Jan 13 · 2:00 PM to 6:00 PM".</summary>
    public static string Period(DateOnly from, DateOnly to, TimeOnly? startTime, TimeOnly? endTime)
    {
        var days = ShortDate(from) + (to == from ? "" : $" to {ShortDate(to)}");
        return startTime is { } s && endTime is { } e ? $"{days} · {Time(s)} to {Time(e)}" : $"{days} · all day";
    }

    /// <summary>E.g. "Mon, Dec 14".</summary>
    public static string ShortDate(DateOnly date) => $"{ShortWeekday(date)}, {MonthDay(date)}";

    /// <summary>E.g. "Thursday, December 17 at 2:00 PM".</summary>
    public static string LongDateTime(DateTime moment) =>
        $"{LongDate(DateOnly.FromDateTime(moment))} at {Time(TimeOnly.FromDateTime(moment))}";

    /// <summary>E.g. "Thursday, December 17".</summary>
    public static string LongDate(DateOnly date) =>
        $"{LongDays[(int)date.DayOfWeek]}, {LongMonths[date.Month - 1]} {date.Day}";
}
