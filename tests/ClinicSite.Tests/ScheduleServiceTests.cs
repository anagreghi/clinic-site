using ClinicSite.Data;
using ClinicSite.Models;
using ClinicSite.Services;

namespace ClinicSite.Tests;

public class ScheduleServiceTests
{
    // Thursday, Dec 10 2026, 9 AM
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static readonly Service Individual = new("individual", "Individual therapy", "", "", 50, 180m, true);
    private static readonly Service Child = new("child", "Child psychology", "", "", 50, 190m, false);
    private static readonly Service Couples = new("couples", "Couples therapy", "", "", 80, 260m, true);

    private static readonly Professional Ana = new("ana", "Ana Souza", "CRP", "CBT", "",
        ["individual", "child"],
        [new(DayOfWeek.Monday, new(8, 0), new(12, 0)), new(DayOfWeek.Friday, new(8, 0), new(12, 0))]);

    private static ScheduleService Create(IScheduleOccupancy? occupancy = null, DateTimeOffset? now = null) =>
        new(new FixedClock(now ?? Now), occupancy ?? new NoOccupancy(), [Individual, Child, Couples], [Ana]);

    private static BookingRequest Request(string service = "individual", DateOnly? date = null,
        TimeOnly? time = null, AppointmentMode mode = AppointmentMode.InPerson) => new()
    {
        ServiceId = service,
        ProfessionalId = "ana",
        Date = date ?? Monday,
        Time = time ?? new TimeOnly(8, 0),
        Mode = mode,
        Name = "  Test Patient ",
        Email = "p@test.com",
        Phone = "(43) 99999-9999",
        PrivacyConsent = true,
    };

    [Fact]
    public void Generates_slots_respecting_duration_and_buffer()
    {
        // 50 min + 10 min buffer, 8 AM to 12 PM → 8, 9, 10, 11 (11:00–11:50 fits)
        var slots = Create().FreeSlots("ana", "individual", Monday);
        Assert.Equal([new(8, 0), new(9, 0), new(10, 0), new(11, 0)], slots);
    }

    [Fact]
    public void No_slots_on_a_day_without_working_hours() =>
        Assert.Empty(Create().FreeSlots("ana", "individual", Monday.AddDays(1)));

    [Fact]
    public void No_slots_on_a_holiday() =>
        Assert.Empty(Create().FreeSlots("ana", "individual", new DateOnly(2026, 12, 25)));

    [Fact]
    public void Respects_the_minimum_notice()
    {
        // now: Friday Dec 11 at 7 AM → today's slots before 7 PM are blocked
        var schedule = Create(now: new DateTimeOffset(2026, 12, 11, 7, 0, 0, TimeSpan.Zero));
        Assert.Empty(schedule.FreeSlots("ana", "individual", new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public void Does_not_open_the_schedule_beyond_the_limit()
    {
        var limit = DateOnly.FromDateTime(Now.DateTime).AddDays(ScheduleService.DaysAhead + 7);
        while (limit.DayOfWeek != DayOfWeek.Monday) limit = limit.AddDays(1);
        Assert.Empty(Create().FreeSlots("ana", "individual", limit));
    }

    [Fact]
    public void Professional_does_not_offer_services_outside_their_list() =>
        Assert.Empty(Create().FreeSlots("ana", "couples", Monday));

    [Fact]
    public void A_taken_slot_is_not_shown()
    {
        var occupancy = new NoOccupancy();
        occupancy.Reserve("ana", Monday.ToDateTime(new TimeOnly(9, 0)));
        Assert.DoesNotContain(new TimeOnly(9, 0), Create(occupancy).FreeSlots("ana", "individual", Monday));
    }

    [Fact]
    public void Booking_confirms_and_reserves_the_slot()
    {
        var schedule = Create();
        var result = schedule.Book(Request());

        Assert.True(result.Success);
        Assert.Equal("Test Patient", result.Appointment!.PatientName);
        Assert.StartsWith("ACL-261214-", result.Appointment.Protocol);
        Assert.DoesNotContain(new TimeOnly(8, 0), schedule.FreeSlots("ana", "individual", Monday));
    }

    [Fact]
    public void Does_not_book_the_same_slot_twice()
    {
        var schedule = Create();
        Assert.True(schedule.Book(Request()).Success);

        var second = schedule.Book(Request());
        Assert.False(second.Success);
        Assert.Contains("no longer available", second.Errors.Single());
    }

    [Fact]
    public void Does_not_book_a_time_outside_the_grid() =>
        Assert.False(Create().Book(Request(time: new TimeOnly(8, 30))).Success);

    [Fact]
    public void In_person_only_service_rejects_online()
    {
        var result = Create().Book(Request("child", mode: AppointmentMode.Online));
        Assert.False(result.Success);
        Assert.Contains("only available in person", result.Errors.Single());
    }

    [Fact]
    public void Days_with_slots_lists_only_working_mondays_and_fridays()
    {
        var days = Create().DaysWithSlots("ana", "individual");
        Assert.NotEmpty(days);
        Assert.All(days, d => Assert.Contains(d.DayOfWeek, new[] { DayOfWeek.Monday, DayOfWeek.Friday }));
        Assert.DoesNotContain(new DateOnly(2026, 12, 25), days);
    }

    [Fact]
    public void Next_slot_is_the_first_free_one()
    {
        var next = Create().NextSlot("individual");
        Assert.NotNull(next);
        Assert.Equal(new DateTime(2026, 12, 11, 8, 0, 0), next.Value.Start);
    }

    [Fact]
    public void Offline_data_uses_the_same_ids_as_the_api_seed()
    {
        Assert.Equal(["individual", "couples", "child", "assessment"], ClinicData.Services.Select(s => s.Id));
        Assert.Equal(["marina", "rafael", "beatriz"], ClinicData.Professionals.Select(p => p.Id));
        Assert.All(ClinicData.Professionals.SelectMany(p => p.ServiceIds),
            id => Assert.Contains(ClinicData.Services, s => s.Id == id));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class NoOccupancy : IScheduleOccupancy
    {
        private readonly HashSet<(string, DateTime)> _bookings = [];
        public bool IsTaken(string professionalId, DateTime start) => _bookings.Contains((professionalId, start));
        public void Reserve(string professionalId, DateTime start) => _bookings.Add((professionalId, start));
    }
}
