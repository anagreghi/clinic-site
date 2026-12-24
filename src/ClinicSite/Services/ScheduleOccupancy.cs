namespace ClinicSite.Services;

/// <summary>Tells which time slots are already taken and records new bookings.</summary>
public interface IScheduleOccupancy
{
    bool IsTaken(string professionalId, DateTime start);
    void Reserve(string professionalId, DateTime start);
}

/// <summary>
/// Demo schedule: with no database, some slots show as taken in a deterministic way
/// (always the same ones for the same day) and bookings are kept in memory only.
/// </summary>
public sealed class SimulatedOccupancy(int percentTaken = 35) : IScheduleOccupancy
{
    private readonly HashSet<(string, DateTime)> _bookings = [];

    public bool IsTaken(string professionalId, DateTime start) =>
        _bookings.Contains((professionalId, start)) ||
        StableHash($"{professionalId}|{start:yyyyMMddHHmm}") % 100 < percentTaken;

    public void Reserve(string professionalId, DateTime start) => _bookings.Add((professionalId, start));

    // string.GetHashCode changes on every run; FNV-1a always gives the same result.
    private static uint StableHash(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
            hash = (hash ^ c) * 16777619u;
        return hash;
    }
}
