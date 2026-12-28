namespace ClassDesk.Infrastructure.Jobs;

public sealed class BackgroundJobsOptions
{
    public const string SectionName = "BackgroundJobs";

    /// <summary>Master switch for background sweep services.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// When true (default for Neon/PostgreSQL), 1-minute exam and live-video sweeps only hit the DB
    /// while the API has recent HTTP activity, letting serverless PostgreSQL (Neon) auto-suspend overnight
    /// and save your free monthly compute hours.
    /// </summary>
    public bool OnlySweepWhenActive { get; set; }

    /// <summary>Minutes after the last HTTP request during which 1-minute sweeps stay active.</summary>
    public int ActiveWindowMinutes { get; set; } = 30;

    /// <summary>Interval in hours between scheduled homework/fee reminder sweeps.</summary>
    public int ReminderSweepIntervalHours { get; set; } = 1;
}

/// <summary>
/// Thread-safe tracker of recent API traffic so serverless databases (like Neon) aren't woken up
/// every minute overnight when nobody is using ClassDesk.
/// </summary>
public sealed class ApiActivityTracker
{
    private long _lastActivityUtcTicks = DateTime.UtcNow.Ticks;

    public void Touch() => Interlocked.Exchange(ref _lastActivityUtcTicks, DateTime.UtcNow.Ticks);

    public bool IsRecentlyActive(TimeSpan window)
    {
        var last = new DateTime(Interlocked.Read(ref _lastActivityUtcTicks), DateTimeKind.Utc);
        return DateTime.UtcNow - last <= window;
    }
}
