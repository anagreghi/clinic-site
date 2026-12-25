using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClinicSite.Models;

namespace ClinicSite.Services;

/// <summary>Real schedule: reads from and writes to clinic-api (https://github.com/greghiapm/clinic-api).</summary>
public sealed class ScheduleApi(HttpClient http, ScheduleService catalog) : IOnlineSchedule
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public bool IsSimulated => false;

    public async Task<IReadOnlyList<DaySlots>> GetAvailabilityAsync(string serviceId, CancellationToken ct = default)
    {
        try
        {
            var response = await http.GetFromJsonAsync<AvailabilityDto>(
                $"api/availability?serviceId={Uri.EscapeDataString(serviceId)}", Json, ct);

            return [.. from day in response!.Days
                       from p in day.Professionals
                       select new DaySlots(p.ProfessionalId, day.Date, p.Slots)];
        }
        catch (Exception e) when (IsCommunicationFailure(e, ct))
        {
            throw new ScheduleUnavailableException("We couldn't load the available times.", e);
        }
    }

    public async Task<BookingResult> BookAsync(BookingRequest r, CancellationToken ct = default)
    {
        // clinic local time, without an offset: that's the format the API expects
        var body = new NewAppointmentDto(
            r.ServiceId!, r.ProfessionalId!, r.Date!.Value.ToDateTime(r.Time!.Value), r.Mode,
            r.Name, r.Email, r.Phone, r.Message, r.PrivacyConsent);

        try
        {
            using var response = await http.PostAsJsonAsync("api/appointments", body, Json, ct);
            switch (response.StatusCode)
            {
                case HttpStatusCode.Created:
                    var created = (await response.Content.ReadFromJsonAsync<CreatedDto>(Json, ct))!;
                    var a = created.Appointment;
                    return BookingResult.Ok(new Appointment(
                        a.Protocol, catalog.FindService(r.ServiceId)!, catalog.FindProfessional(a.ProfessionalId)!,
                        a.Start, a.Mode, a.PatientName, created.AccessCode));

                case HttpStatusCode.Conflict:
                    return BookingResult.Fail(["That time slot is no longer available. Please choose another one."]);

                case HttpStatusCode.TooManyRequests:
                    return BookingResult.Fail(["Too many attempts in a row. Please wait a minute and try again."]);

                case HttpStatusCode.BadRequest:
                    var problem = await response.Content.ReadFromJsonAsync<ProblemDto>(Json, ct);
                    var errors = problem?.Errors?.Values.SelectMany(e => e).ToList() ?? [];
                    return BookingResult.Fail(errors.Count > 0 ? errors : ["Please check your details and try again."]);

                default:
                    return NotConfirmed();
            }
        }
        catch (Exception e) when (IsCommunicationFailure(e, ct))
        {
            return NotConfirmed();
        }
    }

    // the booking may have been saved and only the response lost: don't claim it failed
    private static BookingResult NotConfirmed() => BookingResult.Fail(
        ["We didn't receive the clinic's confirmation. If the time slot has disappeared from the list, it may have been booked."]);

    // HttpClient reports a timeout with TaskCanceledException; a cancellation requested by the caller isn't a failure
    private static bool IsCommunicationFailure(Exception e, CancellationToken ct) =>
        e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested);

    // ---- API contracts (only the fields used here) ----
    private sealed record AvailabilityDto(IReadOnlyList<DayDto> Days);
    private sealed record DayDto(DateOnly Date, IReadOnlyList<ProfessionalDto> Professionals);
    private sealed record ProfessionalDto(string ProfessionalId, IReadOnlyList<TimeOnly> Slots);
    private sealed record NewAppointmentDto(
        string ServiceId, string ProfessionalId, DateTime Start, AppointmentMode Mode,
        string Name, string Email, string Phone, string? Message, bool PrivacyConsent);
    private sealed record CreatedDto(AppointmentDto Appointment, string AccessCode);
    private sealed record AppointmentDto(
        string Protocol, string ProfessionalId, DateTime Start, AppointmentMode Mode, string PatientName);
    private sealed record ProblemDto(Dictionary<string, string[]>? Errors);
}
