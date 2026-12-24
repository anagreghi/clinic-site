namespace ClinicSite.Models;

public enum AppointmentMode
{
    InPerson,
    Online,
}

public sealed record Service(
    string Id,
    string Name,
    string Description,
    string Icon,
    int DurationMinutes,
    decimal Price,
    bool AllowsOnline);

public sealed record WorkingHours(DayOfWeek Day, TimeOnly Start, TimeOnly End);

public sealed record Professional(
    string Id,
    string Name,
    string License,
    string Approach,
    string Bio,
    IReadOnlyList<string> ServiceIds,
    IReadOnlyList<WorkingHours> WorkingHours)
{
    public bool Offers(string serviceId) => ServiceIds.Contains(serviceId);

    public string Initials =>
        string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => p[0]));
}

public sealed record Appointment(
    string Protocol,
    Service Service,
    Professional Professional,
    DateTime Start,
    AppointmentMode Mode,
    string PatientName,
    string? AccessCode = null);

public sealed record BookingResult(Appointment? Appointment, IReadOnlyList<string> Errors)
{
    public bool Success => Appointment is not null;

    public static BookingResult Ok(Appointment appointment) => new(appointment, []);
    public static BookingResult Fail(IReadOnlyList<string> errors) => new(null, errors);
}
