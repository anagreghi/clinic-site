using System.Net;
using System.Text;
using System.Text.Json;
using ClinicSite.Data;
using ClinicSite.Models;
using ClinicSite.Services;

namespace ClinicSite.Tests;

public class ScheduleApiTests
{
    private sealed class FakeServer(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public string? Url { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Url = request.RequestUri!.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond(request);
        }
    }

    private static FakeServer Responds(HttpStatusCode status, string json = "") => new(_ => new HttpResponseMessage(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    });

    private static ScheduleApi Create(HttpMessageHandler server) => new(
        new HttpClient(server) { BaseAddress = new Uri("https://api.test/") },
        new ScheduleService(TimeProvider.System, new SimulatedOccupancy(), ClinicData.Services, ClinicData.Professionals));

    private static BookingRequest Request() => new()
    {
        ServiceId = "couples",
        ProfessionalId = "marina",
        Date = new DateOnly(2026, 12, 16),
        Time = new TimeOnly(14, 0),
        Mode = AppointmentMode.Online,
        Name = "Test Patient",
        Email = "p@test.com",
        Phone = "(43) 99999-9999",
        PrivacyConsent = true,
    };

    [Fact]
    public async Task Reads_availability_per_professional_and_day()
    {
        var server = Responds(HttpStatusCode.OK, """
            {"serviceId":"couples","durationMinutes":80,"days":[{"date":"2026-12-16","dayOfWeek":"Wednesday",
             "professionals":[{"professionalId":"marina","name":"Marina Costa","slots":["08:00","14:00"]}]}]}
            """);

        var day = Assert.Single(await Create(server).GetAvailabilityAsync("couples"));

        Assert.Equal("https://api.test/api/availability?serviceId=couples", server.Url);
        Assert.Equal("marina", day.ProfessionalId);
        Assert.Equal(new DateOnly(2026, 12, 16), day.Date);
        Assert.Equal([new(8, 0), new(14, 0)], day.Slots);
    }

    [Fact]
    public async Task Sends_the_request_and_returns_protocol_and_access_code()
    {
        var server = Responds(HttpStatusCode.Created, """
            {"appointment":{"protocol":"ACL-261216-AB2C","status":"Confirmed","professionalId":"marina",
             "start":"2026-12-16T14:00:00","mode":"Online","patientName":"Test Patient"},
             "accessCode":"ABCD2345","notice":""}
            """);

        var result = await Create(server).BookAsync(Request());

        Assert.Equal("https://api.test/api/appointments", server.Url);
        Assert.Equal("ACL-261216-AB2C", result.Appointment!.Protocol);
        Assert.Equal("ABCD2345", result.Appointment.AccessCode);
        Assert.Equal("Couples therapy", result.Appointment.Service.Name);

        using var body = JsonDocument.Parse(server.Body!);
        // no offset: the API treats it as the clinic's local time
        Assert.Equal("2026-12-16T14:00:00", body.RootElement.GetProperty("start").GetString());
        Assert.Equal("Online", body.RootElement.GetProperty("mode").GetString());
        Assert.Equal("couples", body.RootElement.GetProperty("serviceId").GetString());
        Assert.Equal("(43) 99999-9999", body.RootElement.GetProperty("phone").GetString());
        Assert.True(body.RootElement.GetProperty("privacyConsent").GetBoolean());
    }

    [Fact]
    public async Task Sends_in_person_mode_with_the_api_enum_name()
    {
        var server = Responds(HttpStatusCode.Conflict, "{}");
        var request = Request();
        request.Mode = AppointmentMode.InPerson;

        await Create(server).BookAsync(request);

        using var body = JsonDocument.Parse(server.Body!);
        Assert.Equal("InPerson", body.RootElement.GetProperty("mode").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "no longer available")]
    [InlineData(HttpStatusCode.TooManyRequests, "wait a minute")]
    [InlineData(HttpStatusCode.InternalServerError, "didn't receive the clinic's confirmation")]
    public async Task Translates_api_refusals(HttpStatusCode status, string excerpt)
    {
        var result = await Create(Responds(status, "{}")).BookAsync(Request());

        Assert.False(result.Success);
        Assert.Contains(excerpt, Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Shows_the_api_validation_errors()
    {
        var server = Responds(HttpStatusCode.BadRequest, """{"errors":{"Email":["Please enter a valid email address."]}}""");
        Assert.Equal(["Please enter a valid email address."], (await Create(server).BookAsync(Request())).Errors);
    }

    [Fact]
    public async Task Without_a_connection_does_not_fake_a_booking()
    {
        var schedule = Create(new FakeServer(_ => throw new HttpRequestException("no network")));

        await Assert.ThrowsAsync<ScheduleUnavailableException>(() => schedule.GetAvailabilityAsync("couples"));
        Assert.False((await schedule.BookAsync(Request())).Success);
    }
}
