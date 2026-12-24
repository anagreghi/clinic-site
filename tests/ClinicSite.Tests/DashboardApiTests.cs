using System.Net;
using System.Text;
using System.Text.Json;
using ClinicSite.Models;
using ClinicSite.Services;

namespace ClinicSite.Tests;

public class DashboardApiTests
{
    private sealed class FakeServer(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Auth, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            return respond(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static DashboardApi Create(FakeServer server) =>
        new(new HttpClient(server) { BaseAddress = new Uri("https://api.test/") });

    private static FakeServer SignedInServer(Func<HttpRequestMessage, HttpResponseMessage> afterLogin) => new(r =>
        r.RequestUri!.AbsolutePath == "/api/dashboard/login"
            ? Json(HttpStatusCode.OK, """{"token":"tok","expiresAtUtc":"2026-12-24T20:00:00Z","professionalId":null}""")
            : afterLogin(r));

    [Fact]
    public async Task Signs_in_with_username_and_password()
    {
        var server = SignedInServer(_ => Json(HttpStatusCode.OK, "[]"));
        var api = Create(server);

        Assert.Null(await api.SignInAsync("admin", "secret"));

        var login = Assert.Single(server.Requests);
        Assert.Equal("https://api.test/api/dashboard/login", login.Url);
        using var body = JsonDocument.Parse(login.Body!);
        Assert.Equal("admin", body.RootElement.GetProperty("username").GetString());
        Assert.Equal("secret", body.RootElement.GetProperty("password").GetString());
        Assert.True(api.Access!.IsAdmin);
    }

    [Fact]
    public async Task Wrong_password_returns_a_message()
    {
        var api = Create(new FakeServer(_ => Json(HttpStatusCode.Unauthorized, "{}")));
        Assert.Equal("Incorrect username or password.", await api.SignInAsync("admin", "wrong"));
        Assert.False(api.IsSignedIn);
    }

    [Fact]
    public async Task Lists_sessions_with_the_bearer_token()
    {
        var server = SignedInServer(_ => Json(HttpStatusCode.OK, """
            [{"protocol":"ACL-261216-AB2C","status":"Cancelled","service":"Couples therapy","professionalId":"marina",
              "professional":"Marina Costa","start":"2026-12-16T14:00:00","end":"2026-12-16T15:20:00","mode":"InPerson",
              "patientName":"Test Patient","email":"p@test.com","phone":"(43) 99999-9999","message":null}]
            """));
        var api = Create(server);
        await api.SignInAsync("admin", "secret");

        var session = Assert.Single(await api.ListAsync());

        Assert.Equal("https://api.test/api/dashboard/appointments", server.Requests[^1].Url);
        Assert.Equal("Bearer tok", server.Requests[^1].Auth);
        Assert.Equal(AppointmentStatus.Cancelled, session.Status);
        Assert.Equal(AppointmentMode.InPerson, session.Mode);
        Assert.Equal(new DateTime(2026, 12, 16, 15, 20, 0), session.End);
    }

    [Fact]
    public async Task Cancels_through_the_dashboard_route()
    {
        var server = SignedInServer(_ => Json(HttpStatusCode.OK, """
            {"protocol":"ACL-1","status":"Cancelled","service":"Individual therapy","professionalId":"rafael",
             "professional":"Rafael Lima","start":"2026-12-16T14:00:00","end":"2026-12-16T14:50:00","mode":"Online",
             "patientName":"Test Patient","email":"p@test.com","phone":"(43) 99999-9999","message":"hi"}
            """));
        var api = Create(server);
        await api.SignInAsync("admin", "secret");

        var session = await api.CancelAsync("ACL-1");

        Assert.Equal((HttpMethod.Post, "https://api.test/api/dashboard/appointments/ACL-1/cancel"),
            (server.Requests[^1].Method, server.Requests[^1].Url));
        Assert.Equal(AppointmentStatus.Cancelled, session.Status);
    }

    [Fact]
    public async Task Adds_time_off_with_the_api_field_names()
    {
        var server = SignedInServer(_ => Json(HttpStatusCode.OK, """
            {"timeOff":{"id":7,"professionalId":"beatriz","from":"2027-01-11","to":"2027-01-12","startTime":"14:00:00","endTime":"18:00:00"},
             "bookedSessions":2}
            """));
        var api = Create(server);
        await api.SignInAsync("admin", "secret");

        var created = await api.AddTimeOffAsync(new NewTimeOff("beatriz", new(2027, 1, 11), new(2027, 1, 12), new(14, 0), new(18, 0)));

        Assert.Equal("https://api.test/api/dashboard/time-off", server.Requests[^1].Url);
        using var body = JsonDocument.Parse(server.Requests[^1].Body!);
        Assert.Equal("beatriz", body.RootElement.GetProperty("professionalId").GetString());
        Assert.Equal("2027-01-11", body.RootElement.GetProperty("from").GetString());
        Assert.Equal("2027-01-12", body.RootElement.GetProperty("to").GetString());
        Assert.Equal("14:00:00", body.RootElement.GetProperty("startTime").GetString());
        Assert.Equal(7, created.TimeOff.Id);
        Assert.Equal(new TimeOnly(18, 0), created.TimeOff.EndTime);
        Assert.Equal(2, created.BookedSessions);
    }

    [Fact]
    public async Task Removing_time_off_that_is_already_gone_is_not_an_error()
    {
        var server = SignedInServer(_ => Json(HttpStatusCode.NotFound, "{}"));
        var api = Create(server);
        await api.SignInAsync("admin", "secret");

        await api.RemoveTimeOffAsync(7);

        Assert.Equal((HttpMethod.Delete, "https://api.test/api/dashboard/time-off/7"),
            (server.Requests[^1].Method, server.Requests[^1].Url));
    }

    [Fact]
    public async Task Rejected_data_shows_the_first_api_error()
    {
        var server = SignedInServer(_ => Json(HttpStatusCode.BadRequest,
            """{"errors":{"to":["This period is already in the past."]}}"""));
        var api = Create(server);
        await api.SignInAsync("admin", "secret");

        var e = await Assert.ThrowsAsync<DataRejectedException>(() =>
            api.AddTimeOffAsync(new NewTimeOff("marina", new(2020, 1, 1), new(2020, 1, 1), null, null)));
        Assert.Equal("This period is already in the past.", e.Message);
    }

    [Fact]
    public async Task Expired_token_signs_out()
    {
        var api = Create(SignedInServer(_ => Json(HttpStatusCode.Unauthorized, "{}")));
        await api.SignInAsync("admin", "secret");

        await Assert.ThrowsAsync<AccessDeniedException>(() => api.ListTimeOffAsync());
        Assert.False(api.IsSignedIn);
    }
}
