namespace ClinicSite.Services;

public enum IdleState
{
    Active,

    /// <summary>Less than a minute left before the automatic sign-out.</summary>
    Warning,

    Expired,
}

/// <summary>
/// Signs the dashboard out after 15 minutes without the user touching the page (clicks and keys), like the API does
/// with an unused session. The automatic refresh of the schedule doesn't count as activity.
/// </summary>
public sealed class IdleTimer(TimeProvider clock)
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan WarningBefore = TimeSpan.FromMinutes(1);

    private DateTimeOffset _lastActivity = clock.GetUtcNow();

    public void Touch() => _lastActivity = clock.GetUtcNow();

    public IdleState State
    {
        get
        {
            var idle = clock.GetUtcNow() - _lastActivity;
            return idle >= Timeout ? IdleState.Expired
                : idle >= Timeout - WarningBefore ? IdleState.Warning
                : IdleState.Active;
        }
    }
}
