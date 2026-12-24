using ClinicSite.Models;

namespace ClinicSite.Services;

/// <summary>A professional's free time slots on a given day.</summary>
public sealed record DaySlots(string ProfessionalId, DateOnly Date, IReadOnlyList<TimeOnly> Slots);

/// <summary>The schedule didn't respond, or responded with something unexpected.</summary>
public sealed class ScheduleUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Where the page reads the time slots from and where it sends the bookings.</summary>
public interface IOnlineSchedule
{
    /// <summary>True when nothing is actually saved (no API configured).</summary>
    bool IsSimulated { get; }

    /// <exception cref="ScheduleUnavailableException">The schedule could not be loaded.</exception>
    Task<IReadOnlyList<DaySlots>> GetAvailabilityAsync(string serviceId, CancellationToken ct = default);

    /// <summary>Network and rule failures come back as errors in the result, without exceptions.</summary>
    Task<BookingResult> BookAsync(BookingRequest request, CancellationToken ct = default);
}

/// <summary>Demo schedule, kept only in the browser's memory. Used when no API is configured.</summary>
public sealed class SimulatedSchedule(ScheduleService schedule) : IOnlineSchedule
{
    public bool IsSimulated => true;

    public Task<IReadOnlyList<DaySlots>> GetAvailabilityAsync(string serviceId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DaySlots>>(
            [.. from p in schedule.ProfessionalsFor(serviceId)
                from day in schedule.DaysWithSlots(p.Id, serviceId)
                select new DaySlots(p.Id, day, schedule.FreeSlots(p.Id, serviceId, day))]);

    public Task<BookingResult> BookAsync(BookingRequest request, CancellationToken ct = default) =>
        Task.FromResult(schedule.Book(request));
}
