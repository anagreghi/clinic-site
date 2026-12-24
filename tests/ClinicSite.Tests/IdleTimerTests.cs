using ClinicSite.Services;

namespace ClinicSite.Tests;

public class IdleTimerTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Warns_one_minute_before_and_expires_after_15_minutes_without_activity()
    {
        var clock = new ManualClock();
        var idle = new IdleTimer(clock);

        clock.Now += TimeSpan.FromMinutes(13);
        Assert.Equal(IdleState.Active, idle.State);
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(IdleState.Warning, idle.State);
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(IdleState.Expired, idle.State);
    }

    [Fact]
    public void Activity_restarts_the_count()
    {
        var clock = new ManualClock();
        var idle = new IdleTimer(clock);

        clock.Now += TimeSpan.FromMinutes(14.5);
        Assert.Equal(IdleState.Warning, idle.State);
        idle.Touch();
        Assert.Equal(IdleState.Active, idle.State);
        clock.Now += TimeSpan.FromMinutes(14.5);
        Assert.Equal(IdleState.Warning, idle.State);
    }
}
