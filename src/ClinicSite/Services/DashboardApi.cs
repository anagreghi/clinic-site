using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClinicSite.Models;

namespace ClinicSite.Services;

public enum AppointmentStatus
{
    Confirmed,
    Cancelled,
}

/// <summary>A session as the clinic staff see it, with the patient's details.</summary>
public sealed record DashboardSession(
    string Protocol, AppointmentStatus Status, string Service, string ProfessionalId, string Professional,
    DateTime Start, DateTime End, AppointmentMode Mode,
    string PatientName, string Email, string Phone, string? Message);

/// <summary>A period when the professional is unavailable. Without times, it's the whole day.</summary>
public sealed record TimeOff(int Id, string ProfessionalId, DateOnly From, DateOnly To, TimeOnly? StartTime, TimeOnly? EndTime);

public sealed record NewTimeOff(string ProfessionalId, DateOnly From, DateOnly To, TimeOnly? StartTime, TimeOnly? EndTime);

public sealed record TimeOffCreated(TimeOff TimeOff, int BookedSessions);

/// <summary>The API rejected the data; the message says what to fix.</summary>
public sealed class DataRejectedException(string message) : Exception(message);

/// <summary>Who signed in. Without a professional it's the admin, who sees everyone's schedule.</summary>
public sealed record StaffAccess(string Token, string? ProfessionalId)
{
    public bool IsAdmin => ProfessionalId is null;
}

/// <summary>The access expired or doesn't exist: the user has to sign in again.</summary>
public sealed class AccessDeniedException() : Exception("Your session has expired. Please sign in again.");

/// <summary>Staff routes of clinic-api. The token is kept in memory only: reloading the page asks for the password.</summary>
public sealed class DashboardApi(HttpClient? http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>False when the site has no API (simulated schedule).</summary>
    public bool IsAvailable => http is not null;
    public bool IsSignedIn => Access is not null;
    public StaffAccess? Access { get; private set; }

    /// <returns>An error message, or null if signed in.</returns>
    public async Task<string?> SignInAsync(string username, string password)
    {
        try
        {
            using var response = await http!.PostAsJsonAsync("api/dashboard/login", new { username, password }, Json);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return "Too many attempts. Please wait a minute.";
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
                return "Incorrect username or password.";
            response.EnsureSuccessStatusCode();
            Access = await response.Content.ReadFromJsonAsync<StaffAccess>(Json);
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            return "We couldn't reach the API. Please try again.";
        }
    }

    public void SignOut() => Access = null;

    public async Task<IReadOnlyList<DashboardSession>> ListAsync() =>
        await SendAsync<List<DashboardSession>>(HttpMethod.Get, "api/dashboard/appointments");

    public Task<DashboardSession> CancelAsync(string protocol) =>
        SendAsync<DashboardSession>(HttpMethod.Post, $"api/dashboard/appointments/{Uri.EscapeDataString(protocol)}/cancel");

    public async Task<IReadOnlyList<TimeOff>> ListTimeOffAsync() =>
        await SendAsync<List<TimeOff>>(HttpMethod.Get, "api/dashboard/time-off");

    public Task<TimeOffCreated> AddTimeOffAsync(NewTimeOff timeOff) =>
        SendAsync<TimeOffCreated>(HttpMethod.Post, "api/dashboard/time-off", timeOff);

    public Task RemoveTimeOffAsync(int id) => SendAsync<object?>(HttpMethod.Delete, $"api/dashboard/time-off/{id}");

    private async Task<T> SendAsync<T>(HttpMethod method, string route, object? body = null)
    {
        var access = Access;
        try
        {
            using var request = new HttpRequestMessage(method, route);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access?.Token);
            if (body is not null)
                request.Content = JsonContent.Create(body, options: Json);
            using var response = await http!.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                if (Access == access) // someone else may have signed in while the response was on its way
                    SignOut();
                throw new AccessDeniedException();
            }
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var problem = await response.Content.ReadFromJsonAsync<ProblemDto>(Json);
                throw new DataRejectedException(
                    problem?.Errors?.Values.SelectMany(e => e).FirstOrDefault() ?? "Please check the details and try again.");
            }
            // a time-off period that no longer exists: the requested outcome is the same
            if (response.StatusCode == HttpStatusCode.NoContent || (method == HttpMethod.Delete && response.StatusCode == HttpStatusCode.NotFound))
                return default!;
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<T>(Json))!;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw new ScheduleUnavailableException("We couldn't reach the API. Please try again.", e);
        }
    }

    private sealed record ProblemDto(Dictionary<string, string[]>? Errors);
}
