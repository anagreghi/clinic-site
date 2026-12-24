using ClinicSite.Models;

namespace ClinicSite.Services;

/// <summary>Booking rules: free time slots, available days and confirmation.</summary>
public sealed class ScheduleService(
    TimeProvider clock,
    IScheduleOccupancy occupancy,
    IReadOnlyList<Service> services,
    IReadOnlyList<Professional> professionals)
{
    /// <summary>Bookings need at least 12 hours' notice.</summary>
    public static readonly TimeSpan MinimumNotice = TimeSpan.FromHours(12);

    /// <summary>How many days ahead the schedule is open.</summary>
    public const int DaysAhead = 21;

    /// <summary>Break between the end of one session and the start of the next.</summary>
    public const int BufferMinutes = 10;

    private int _sequence;

    public IReadOnlyList<Service> Services => services;
    public IReadOnlyList<Professional> Professionals => professionals;

    public Service? FindService(string? id) => services.FirstOrDefault(s => s.Id == id);
    public Professional? FindProfessional(string? id) => professionals.FirstOrDefault(p => p.Id == id);

    public IReadOnlyList<Professional> ProfessionalsFor(string? serviceId) =>
        professionals.Where(p => serviceId is not null && p.Offers(serviceId)).ToList();

    private DateTime Now => clock.GetLocalNow().DateTime;

    public IReadOnlyList<TimeOnly> FreeSlots(string? professionalId, string? serviceId, DateOnly date)
    {
        var professional = FindProfessional(professionalId);
        var service = FindService(serviceId);
        if (professional is null || service is null || !professional.Offers(service.Id) || Holidays.IsHoliday(date))
            return [];

        var today = DateOnly.FromDateTime(Now);
        if (date > today.AddDays(DaysAhead))
            return [];

        var earliest = Now + MinimumNotice;
        var duration = TimeSpan.FromMinutes(service.DurationMinutes);
        var step = duration + TimeSpan.FromMinutes(BufferMinutes);
        var free = new List<TimeOnly>();

        foreach (var window in professional.WorkingHours.Where(w => w.Day == date.DayOfWeek))
        {
            for (var t = window.Start.ToTimeSpan(); t + duration <= window.End.ToTimeSpan(); t += step)
            {
                var slot = TimeOnly.FromTimeSpan(t);
                var start = date.ToDateTime(slot);
                if (start >= earliest && !occupancy.IsTaken(professional.Id, start))
                    free.Add(slot);
            }
        }

        free.Sort();
        return free;
    }

    public IReadOnlyList<DateOnly> DaysWithSlots(string? professionalId, string? serviceId)
    {
        var today = DateOnly.FromDateTime(Now);
        return Enumerable.Range(0, DaysAhead + 1)
            .Select(today.AddDays)
            .Where(day => FreeSlots(professionalId, serviceId, day).Count > 0)
            .ToList();
    }

    /// <summary>First free slot for a service with any professional who offers it.</summary>
    public (Professional Professional, DateTime Start)? NextSlot(string serviceId)
    {
        (Professional, DateTime)? best = null;
        foreach (var professional in ProfessionalsFor(serviceId))
        {
            var day = DaysWithSlots(professional.Id, serviceId).FirstOrDefault();
            if (day == default)
                continue;
            var start = day.ToDateTime(FreeSlots(professional.Id, serviceId, day)[0]);
            if (best is null || start < best.Value.Item2)
                best = (professional, start);
        }
        return best;
    }

    public BookingResult Book(BookingRequest request)
    {
        var errors = new List<string>();
        var service = FindService(request.ServiceId);
        var professional = FindProfessional(request.ProfessionalId);

        if (service is null)
            errors.Add("Please choose a valid service.");
        if (professional is null)
            errors.Add("Please choose a valid professional.");
        if (service is not null && professional is not null && !professional.Offers(service.Id))
            errors.Add($"{professional.Name} doesn't offer {service.Name}.");
        if (service is not null && request.Mode == AppointmentMode.Online && !service.AllowsOnline)
            errors.Add($"{service.Name} is only available in person.");
        if (errors.Count > 0)
            return BookingResult.Fail(errors);

        if (request.Date is not { } date || request.Time is not { } time ||
            !FreeSlots(professional!.Id, service!.Id, date).Contains(time))
            return BookingResult.Fail(["That time slot is no longer available. Please choose another one."]);

        var start = date.ToDateTime(time);
        occupancy.Reserve(professional.Id, start);
        var protocol = $"ACL-{start:yyMMdd}-{++_sequence:D4}";
        return BookingResult.Ok(
            new Appointment(protocol, service, professional, start, request.Mode, request.Name.Trim()));
    }
}
