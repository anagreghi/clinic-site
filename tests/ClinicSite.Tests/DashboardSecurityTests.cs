using System.Net;
using System.Text;
using System.Text.Json;
using ClinicSite.Services;

namespace ClinicSite.Tests;

/// <summary>The dashboard client with passkeys, reauthentication and real sign-out.</summary>
public class DashboardSecurityTests
{
    private const string ReauthenticationProblem =
        """{"type":"reauthentication_required","title":"Please confirm it's you","status":401,"code":"reauthentication_required"}""";

    private sealed class FakeServer(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string? Auth, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), body));
            return respond(request, body ?? "");
        }
    }

    /// <summary>Stands in for the browser's navigator.credentials.</summary>
    private sealed class FakeWebAuthn : IWebAuthn
    {
        public List<string> Created { get; } = [];
        public List<string> Used { get; } = [];
        public bool Cancel { get; set; }

        public Task<bool> IsSupportedAsync() => Task.FromResult(true);

        public Task<string> CreateAsync(string optionsJson)
        {
            Created.Add(optionsJson);
            return Cancel ? throw new PasskeyNotUsedException("The passkey wasn't used.") : Task.FromResult("""{"made":"by-authenticator"}""");
        }

        public Task<string> GetAsync(string optionsJson)
        {
            Used.Add(optionsJson);
            return Cancel ? throw new PasskeyNotUsedException("The passkey wasn't used.") : Task.FromResult("""{"signed":"by-authenticator"}""");
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage Login() =>
        Json(HttpStatusCode.OK, """{"token":"tok","expiresAtUtc":"2026-12-24T20:00:00Z","professionalId":"marina"}""");

    private static HttpResponseMessage Options(string id) =>
        Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { id, options = """{"challenge":"abc","rpId":"anagreghi.github.io"}""" }));

    private static (DashboardApi Api, FakeServer Server, FakeWebAuthn Browser) Create(Func<HttpRequestMessage, string, HttpResponseMessage> respond)
    {
        var server = new FakeServer(respond);
        var browser = new FakeWebAuthn();
        return (new DashboardApi(new HttpClient(server) { BaseAddress = new Uri("https://api.test/") }, browser), server, browser);
    }

    private static Func<HttpRequestMessage, string, HttpResponseMessage> SignedIn(Func<HttpRequestMessage, string, HttpResponseMessage> then) =>
        (r, body) => r.RequestUri!.AbsolutePath == "/api/dashboard/login" ? Login() : then(r, body);

    [Fact]
    public async Task Signs_in_with_a_passkey_without_a_username()
    {
        var (api, server, browser) = Create((r, _) => r.RequestUri!.AbsolutePath switch
        {
            "/api/dashboard/passkeys/login/options" => Options("challenge-1"),
            "/api/dashboard/passkeys/login" => Login(),
            _ => Json(HttpStatusCode.NotFound, "{}"),
        });

        Assert.Null(await api.SignInWithPasskeyAsync());

        Assert.Equal(["/api/dashboard/passkeys/login/options", "/api/dashboard/passkeys/login"], server.Requests.Select(r => r.Path));
        Assert.Equal("""{"challenge":"abc","rpId":"anagreghi.github.io"}""", Assert.Single(browser.Used));
        using var sent = JsonDocument.Parse(server.Requests[1].Body!);
        Assert.Equal("challenge-1", sent.RootElement.GetProperty("id").GetString());
        Assert.Equal("""{"signed":"by-authenticator"}""", sent.RootElement.GetProperty("response").GetString());
        Assert.Equal("marina", api.Access!.ProfessionalId);
        Assert.Equal("tok", api.Access.Token);
    }

    [Fact]
    public async Task Cancelled_passkey_returns_a_message_and_sends_nothing_else()
    {
        var (api, server, browser) = Create((_, _) => Options("c"));
        browser.Cancel = true;

        Assert.Equal("The passkey wasn't used.", await api.SignInWithPasskeyAsync());
        Assert.Single(server.Requests);
        Assert.False(api.IsSignedIn);
    }

    [Fact]
    public async Task Refused_passkey_or_passkeys_off_return_a_message()
    {
        var (refused, _, _) = Create((r, _) => r.RequestUri!.AbsolutePath.EndsWith("/options")
            ? Options("c") : Json(HttpStatusCode.Unauthorized, "{}"));
        Assert.Equal("We couldn't sign you in with this passkey. Please try again or use your password.", await refused.SignInWithPasskeyAsync());
        Assert.False(refused.IsSignedIn);

        var (off, _, browser) = Create((_, _) => Json(HttpStatusCode.ServiceUnavailable,
            """{"detail":"Passkey sign-in isn't configured on this server yet. Please use your password."}"""));
        Assert.Equal("Passkey sign-in isn't configured on this server yet. Please use your password.", await off.SignInWithPasskeyAsync());
        Assert.Empty(browser.Used);
    }

    [Fact]
    public async Task Locked_password_sign_in_shows_the_api_message()
    {
        var (api, _, _) = Create((_, _) => Json(HttpStatusCode.TooManyRequests,
            """{"detail":"Too many wrong attempts. For safety, password sign-in for this account is paused for 15 minutes. If you have a passkey, you can use it."}"""));
        Assert.StartsWith("Too many wrong attempts.", await api.SignInAsync("admin", "wrong"));
    }

    [Fact]
    public async Task Reauthentication_request_keeps_the_session_and_the_action_works_after_confirming()
    {
        var confirmed = false;
        var (api, server, _) = Create(SignedIn((r, body) => r.RequestUri!.AbsolutePath switch
        {
            "/api/dashboard/reauthenticate" => (confirmed = body.Contains("right-password")) ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : Json(HttpStatusCode.BadRequest, """{"errors":{"password":["Incorrect password."]}}"""),
            _ when !confirmed => Json(HttpStatusCode.Unauthorized, ReauthenticationProblem),
            _ => Json(HttpStatusCode.OK, """
                {"protocol":"ACL-1","status":"Cancelled","service":"Individual therapy","professionalId":"marina",
                 "professional":"Marina Costa","start":"2026-12-16T14:00:00","end":"2026-12-16T14:50:00","mode":"Online",
                 "patientName":"Test Patient","email":"p@test.com","phone":"(43) 99999-9999","message":null}
                """),
        }));
        await api.SignInAsync("marina", "right-password");

        await Assert.ThrowsAsync<ReauthenticationRequiredException>(() => api.CancelAsync("ACL-1"));
        Assert.True(api.IsSignedIn);

        Assert.Equal("Incorrect password.", await api.ReauthenticateAsync("wrong-password"));
        Assert.True(api.IsSignedIn);
        Assert.Null(await api.ReauthenticateAsync("right-password"));

        Assert.Equal(AppointmentStatus.Cancelled, (await api.CancelAsync("ACL-1")).Status);
        Assert.All(server.Requests.Skip(1), r => Assert.Equal("Bearer tok", r.Auth));
    }

    [Fact]
    public async Task Confirms_the_identity_with_a_passkey()
    {
        var (api, server, browser) = Create(SignedIn((r, _) => r.RequestUri!.AbsolutePath switch
        {
            "/api/dashboard/passkeys/reauthenticate/options" => Options("re-1"),
            "/api/dashboard/passkeys/reauthenticate" => new HttpResponseMessage(HttpStatusCode.NoContent),
            _ => Json(HttpStatusCode.NotFound, "{}"),
        }));
        await api.SignInAsync("marina", "password");

        Assert.Null(await api.ReauthenticateWithPasskeyAsync());
        Assert.Single(browser.Used);
        Assert.Contains("re-1", server.Requests[^1].Body);
    }

    [Fact]
    public async Task Confirming_with_a_passkey_when_there_is_none_says_to_use_the_password()
    {
        var (api, _, browser) = Create(SignedIn((_, _) => Json(HttpStatusCode.Conflict,
            """{"detail":"You don't have a passkey yet. Please confirm with your password."}""")));
        await api.SignInAsync("marina", "password");

        Assert.Equal("You don't have a passkey yet. Please confirm with your password.", await api.ReauthenticateWithPasskeyAsync());
        Assert.Empty(browser.Used);
    }

    [Fact]
    public async Task Adds_a_passkey_created_by_the_browser()
    {
        var (api, server, browser) = Create(SignedIn((r, _) => r.RequestUri!.AbsolutePath switch
        {
            "/api/dashboard/passkeys/options" => Options("reg-1"),
            "/api/dashboard/passkeys" => Json(HttpStatusCode.Created,
                """{"id":3,"name":"work laptop","createdAtUtc":"2026-12-24T12:00:00Z","lastUsedAtUtc":null,"backedUp":true}"""),
            _ => Json(HttpStatusCode.NotFound, "{}"),
        }));
        await api.SignInAsync("marina", "password");

        var added = await api.AddPasskeyAsync("work laptop");

        Assert.Equal(3, added.Id);
        Assert.True(added.BackedUp);
        Assert.Single(browser.Created);
        using var sent = JsonDocument.Parse(server.Requests[^1].Body!);
        Assert.Equal("reg-1", sent.RootElement.GetProperty("id").GetString());
        Assert.Equal("work laptop", sent.RootElement.GetProperty("name").GetString());
        Assert.Equal("""{"made":"by-authenticator"}""", sent.RootElement.GetProperty("response").GetString());
    }

    [Fact]
    public async Task Adding_a_passkey_without_a_recent_authentication_asks_for_it_before_touching_the_browser()
    {
        var (api, _, browser) = Create(SignedIn((_, _) => Json(HttpStatusCode.Unauthorized, ReauthenticationProblem)));
        await api.SignInAsync("marina", "password");

        await Assert.ThrowsAsync<ReauthenticationRequiredException>(() => api.AddPasskeyAsync("phone"));
        Assert.Empty(browser.Created);
        Assert.True(api.IsSignedIn);
    }

    [Fact]
    public async Task Lists_and_removes_passkeys()
    {
        var (api, server, _) = Create(SignedIn((r, _) => r.Method == HttpMethod.Delete
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : Json(HttpStatusCode.OK, """[{"id":3,"name":"phone","createdAtUtc":"2026-12-24T12:00:00Z","lastUsedAtUtc":"2026-12-24T13:00:00Z","backedUp":false}]""")));
        await api.SignInAsync("marina", "password");

        var passkey = Assert.Single(await api.ListPasskeysAsync());
        Assert.Equal("phone", passkey.Name);
        await api.RemovePasskeyAsync(passkey.Id);
        Assert.Equal((HttpMethod.Delete, "/api/dashboard/passkeys/3"), (server.Requests[^1].Method, server.Requests[^1].Path));
    }

    [Fact]
    public async Task Sign_out_ends_the_session_on_the_api_and_forgets_the_token()
    {
        var (api, server, _) = Create(SignedIn((_, _) => new HttpResponseMessage(HttpStatusCode.NoContent)));
        await api.SignInAsync("marina", "password");

        await api.SignOutAsync();

        Assert.False(api.IsSignedIn);
        Assert.Equal((HttpMethod.Post, "/api/dashboard/logout", "Bearer tok"),
            (server.Requests[^1].Method, server.Requests[^1].Path, server.Requests[^1].Auth));
    }

    [Fact]
    public async Task Sign_out_still_forgets_the_token_when_the_api_is_unreachable()
    {
        var (api, _, _) = Create(SignedIn((_, _) => throw new HttpRequestException("offline")));
        await api.SignInAsync("marina", "password");
        await api.SignOutAsync();
        Assert.False(api.IsSignedIn);
    }

    [Fact]
    public async Task Sign_out_of_all_devices()
    {
        var (api, server, _) = Create(SignedIn((_, _) => new HttpResponseMessage(HttpStatusCode.NoContent)));
        await api.SignInAsync("marina", "password");

        await api.SignOutEverywhereAsync();

        Assert.False(api.IsSignedIn);
        Assert.Equal("/api/dashboard/logout-all", server.Requests[^1].Path);
    }

    [Fact]
    public async Task Sign_out_of_all_devices_can_ask_for_a_confirmation_first()
    {
        var (api, _, _) = Create(SignedIn((_, _) => Json(HttpStatusCode.Unauthorized, ReauthenticationProblem)));
        await api.SignInAsync("marina", "password");

        await Assert.ThrowsAsync<ReauthenticationRequiredException>(api.SignOutEverywhereAsync);
        Assert.True(api.IsSignedIn);
    }

    [Fact]
    public async Task Ended_session_signs_out_instead_of_asking_for_a_confirmation()
    {
        var (api, _, _) = Create(SignedIn((_, _) => Json(HttpStatusCode.Unauthorized, """{"title":"Unauthorized","detail":"Please sign in again."}""")));
        await api.SignInAsync("marina", "password");

        await Assert.ThrowsAsync<AccessDeniedException>(() => api.CancelAsync("ACL-1"));
        Assert.False(api.IsSignedIn);
    }
}
