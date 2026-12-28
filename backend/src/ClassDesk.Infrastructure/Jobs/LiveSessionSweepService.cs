using ClassDesk.Application.Features.Live;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Jobs;

/// <summary>
/// Every minute: closes video calls left running long past their booked end (so a forgotten call doesn't keep
/// costing money, and its attendance gets filled in) and reminds people of calls starting soon.
/// Skips DB polling when idle if OnlySweepWhenActive is enabled (Neon scale-to-zero friendly).
/// </summary>
public sealed class LiveSessionSweepService(
    IServiceScopeFactory scopeFactory,
    IOptions<BackgroundJobsOptions> options,
    ApiActivityTracker activity,
    ILogger<LiveSessionSweepService> logger) : BackgroundService
{
    private readonly BackgroundJobsOptions _opts = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opts.Enabled) return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (_opts.OnlySweepWhenActive && !activity.IsRecentlyActive(TimeSpan.FromMinutes(Math.Max(5, _opts.ActiveWindowMinutes))))
                continue;

            try
            {
                using var scope = scopeFactory.CreateScope();
                var closed = await scope.ServiceProvider.GetRequiredService<ILiveSessionService>().RunHousekeepingAsync(stoppingToken);
                if (closed > 0)
                    logger.LogInformation("Closed {Count} video call(s) that ran past their booked time.", closed);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Error during the video call clean-up.");
            }
        }
    }
}
