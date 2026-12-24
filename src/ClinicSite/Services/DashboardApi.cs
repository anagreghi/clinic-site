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

/// <summary>One of the signed-in user's passkeys.</summary>
/// <param name="BackedUp">Synced to the vendor's cloud (iCloud, Google, a password manager).</param>
public sealed record StaffPasskey(int Id, string Name, DateTime CreatedAtUtc, DateTime? LastUsedAtUtc, bool BackedUp);

/// <summary>The access expired or doesn't exist: the user has to sign in again.</summary>
public sealed class AccessDeniedException(string message = "Your session has expired. Please sign in again.") : Exception(message);

/// <summary>
/// The API wants the user to confirm their identity (password or passkey) before this action. The session is still
/// valid: after the confirmation the action can simply be repeated.
/// </summary>
public sealed class ReauthenticationRequiredException() : Exception("Please confirm it's you to continue.");

/// <summary>
/// Staff routes of clinic-api. The token is kept in memory only (never in localStorage or sessionStorage):
/// reloading the page asks to sign in again.
/// </summary>
public sealed class DashboardApi(HttpClient? http, IWebAuthn? webAuthn = null)
{
    /// <summary>ProblemDetails type (and code) the API uses to ask for a recent authentication.</summary>
    public const string ReauthenticationRequired = "reauthentication_required";

    private const string Unreachable = "We couldn't reach the API. Please try again.";
    private const string TooManyAttempts = "Too many attempts. Please wait a minute.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>False when the site has no API (simulated schedule).</summary>
    public bool IsAvailable => http is not null;
    public bool IsSignedIn => Access is not null;
    public StaffAccess? Access { get; private set; }

    /// <summary>True when the browser can use passkeys.</summary>
    public async Task<bool> PasskeysSupportedAsync() => webAuthn is not null && await webAuthn.IsSupportedAsync();

    // ---- signing in and out ----

    /// <returns>An error message, or null if signed in.</returns>
    public async Task<string?> SignInAsync(string username, string password)
    {
        try
        {
            using var response = await http!.PostAsJsonAsync("api/dashboard/login", new { username, password }, Json);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return await DetailAsync(response) ?? TooManyAttempts;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
                return "Incorrect username or password.";
            response.EnsureSuccessStatusCode();
            Access = await response.Content.ReadFromJsonAsync<StaffAccess>(Json);
            return null;
        }
        catch (Exception e) when (IsCommunicationFailure(e))
        {
            return Unreachable;
        }
    }

    /// <summary>Signs in with a passkey: the browser offers the passkeys saved for this site, no username needed.</summary>
    /// <returns>An error message, or null if signed in.</returns>
    public async Task<string?> SignInWithPasskeyAsync()
    {
        try
        {
            using var challenge = await http!.PostAsync("api/dashboard/passkeys/login/options", null);
            if (await PasskeyProblemAsync(challenge) is { } problem)
                return problem;
            var options = (await challenge.Content.ReadFromJsonAsync<PasskeyOptions>(Json))!;
            var answer = await WebAuthn.GetAsync(options.Options);

            using var response = await http.PostAsJsonAsync("api/dashboard/passkeys/login", new { id = options.Id, response = answer }, Json);
            if (await PasskeyProblemAsync(response) is { } refused)
                return refused;
            Access = await response.Content.ReadFromJsonAsync<StaffAccess>(Json);
            return null;
        }
        catch (PasskeyNotUsedException e)
        {
            return e.Message;
        }
        catch (Exception e) when (IsCommunicationFailure(e))
        {
            return Unreachable;
        }
    }

    /// <summary>Ends this session on the API too, then forgets the token.</summary>
    public async Task SignOutAsync()
    {
        var access = Access;
        Forget();
        if (access is null || http is null)
            return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/dashboard/logout");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access.Token);
            using var _ = await http.SendAsync(request);
        }
        catch (Exception e) when (IsCommunicationFailure(e))
        {
            // the token is already gone from the page; the API ends the session after 15 minutes without use
        }
    }

    /// <summary>Ends every session of the user, on every device, including this one.</summary>
    public async Task SignOutEverywhereAsync()
    {
        await SendAsync<object?>(HttpMethod.Post, "api/dashboard/logout-all");
        Forget();
    }

    /// <summary>Forgets the token without calling the API (it has already ended the session).</summary>
    public void Forget() => Access = null;

    // ---- confirming the identity (reauthentication) ----

    /// <returns>An error message, or null if confirmed.</returns>
    public async Task<string?> ReauthenticateAsync(string password)
    {
        try
        {
            await SendAsync<object?>(HttpMethod.Post, "api/dashboard/reauthenticate", new { password });
            return null;
        }
        catch (DataRejectedException e)
        {
            return e.Message;
        }
    }

    /// <returns>An error message, or null if confirmed.</returns>
    public async Task<string?> ReauthenticateWithPasskeyAsync()
    {
        try
        {
            var options = await SendAsync<PasskeyOptions>(HttpMethod.Post, "api/dashboard/passkeys/reauthenticate/options");
            var answer = await WebAuthn.GetAsync(options.Options);
            await SendAsync<object?>(HttpMethod.Post, "api/dashboard/passkeys/reauthenticate", new { id = options.Id, response = answer });
            return null;
        }
        catch (Exception e) when (e is DataRejectedException or PasskeyNotUsedException)
        {
            return e.Message;
        }
    }

    // ---- passkeys ----

    public async Task<IReadOnlyList<StaffPasskey>> ListPasskeysAsync() =>
        await SendAsync<List<StaffPasskey>>(HttpMethod.Get, "api/dashboard/passkeys");

    /// <summary>Creates a passkey on this device and registers it. Needs a recent authentication.</summary>
    public async Task<StaffPasskey> AddPasskeyAsync(string name)
    {
        var options = await SendAsync<PasskeyOptions>(HttpMethod.Post, "api/dashboard/passkeys/options");
        var answer = await WebAuthn.CreateAsync(options.Options);
        return await SendAsync<StaffPasskey>(HttpMethod.Post, "api/dashboard/passkeys", new { id = options.Id, name, response = answer });
    }

    /// <summary>Needs a recent authentication.</summary>
    public Task RemovePasskeyAsync(int id) => SendAsync<object?>(HttpMethod.Delete, $"api/dashboard/passkeys/{id}");

    // ---- schedule ----

    public async Task<IReadOnlyList<DashboardSession>> ListAsync() =>
        await SendAsync<List<DashboardSession>>(HttpMethod.Get, "api/dashboard/appointments");

    /// <summary>Needs a recent authentication.</summary>
    public Task<DashboardSession> CancelAsync(string protocol) =>
        SendAsync<DashboardSession>(HttpMethod.Post, $"api/dashboard/appointments/{Uri.EscapeDataString(protocol)}/cancel");

    public async Task<IReadOnlyList<TimeOff>> ListTimeOffAsync() =>
        await SendAsync<List<TimeOff>>(HttpMethod.Get, "api/dashboard/time-off");

    public Task<TimeOffCreated> AddTimeOffAsync(NewTimeOff timeOff) =>
        SendAsync<TimeOffCreated>(HttpMethod.Post, "api/dashboard/time-off", timeOff);

    /// <summary>Needs a recent authentication.</summary>
    public Task RemoveTimeOffAsync(int id) => SendAsync<object?>(HttpMethod.Delete, $"api/dashboard/time-off/{id}");

    private IWebAuthn WebAuthn => webAuthn ?? throw new PasskeyNotUsedException("This browser can't use passkeys. Please use your password.");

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
                var problem = await ProblemAsync(response);
                if (problem?.Type == ReauthenticationRequired || problem?.Code == ReauthenticationRequired)
                    throw new ReauthenticationRequiredException();
                if (Access == access) // someone else may have signed in while the response was on its way
                    Forget();
                throw new AccessDeniedException();
            }
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var problem = await ProblemAsync(response);
                throw new DataRejectedException(
                    problem?.Errors?.Values.SelectMany(e => e).FirstOrDefault() ?? problem?.Detail ?? "Please check the details and try again.");
            }
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable
                or HttpStatusCode.Forbidden)
                throw new DataRejectedException(await DetailAsync(response)
                    ?? (response.StatusCode == HttpStatusCode.TooManyRequests ? TooManyAttempts : "This action isn't available right now."));
            // a time-off period or passkey that no longer exists: the requested outcome is the same
            if (response.StatusCode == HttpStatusCode.NoContent || (method == HttpMethod.Delete && response.StatusCode == HttpStatusCode.NotFound))
                return default!;
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<T>(Json))!;
        }
        catch (Exception e) when (IsCommunicationFailure(e))
        {
            throw new ScheduleUnavailableException(Unreachable, e);
        }
    }

    /// <returns>A message for the user when the passkey step failed on the API's side, or null if it worked.</returns>
    private static async Task<string?> PasskeyProblemAsync(HttpResponseMessage response) => response.StatusCode switch
    {
        HttpStatusCode.TooManyRequests => TooManyAttempts,
        HttpStatusCode.ServiceUnavailable => await DetailAsync(response) ?? "Passkeys aren't available right now. Please use your password.",
        HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest =>
            "We couldn't sign you in with this passkey. Please try again or use your password.",
        _ when !response.IsSuccessStatusCode => Unreachable,
        _ => null,
    };

    private static async Task<string?> DetailAsync(HttpResponseMessage response) => (await ProblemAsync(response))?.Detail;

    private static async Task<ProblemDto?> ProblemAsync(HttpResponseMessage response)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ProblemDto>(Json);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null; // not a Problem Details body
        }
    }

    private static bool IsCommunicationFailure(Exception e) =>
        e is HttpRequestException or OperationCanceledException or JsonException;

    private sealed record PasskeyOptions(string Id, string Options);

    private sealed record ProblemDto(string? Type, string? Code, string? Detail, Dictionary<string, string[]>? Errors);
}
