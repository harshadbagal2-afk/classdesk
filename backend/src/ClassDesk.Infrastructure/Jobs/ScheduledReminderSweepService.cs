using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Jobs;

/// <summary>
/// Periodically dispatches deduplicated homework (due in 24h) and fee payment reminders (7d before / due / overdue).
/// Runs per active tenant so every query and write stays strictly isolated.
/// </summary>
public sealed class ScheduledReminderSweepService(
    IServiceScopeFactory scopeFactory,
    IOptions<BackgroundJobsOptions> options,
    ILogger<ScheduledReminderSweepService> logger) : BackgroundService
{
    private readonly BackgroundJobsOptions _opts = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opts.Enabled) return;

        var hours = Math.Max(1, _opts.ReminderSweepIntervalHours);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(hours));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
                var currentTenant = scope.ServiceProvider.GetRequiredService<ICurrentTenant>();
                var svc = scope.ServiceProvider.GetRequiredService<INotificationCenterService>();

                var tenantIds = await db.Tenants
                    .AsNoTracking()
                    .Where(t => t.IsActive && !t.IsDeleted)
                    .Select(t => t.Id)
                    .ToListAsync(stoppingToken);

                var totalSent = 0;
                foreach (var tenantId in tenantIds)
                {
                    using var tenantScope = currentTenant.BeginScope(tenantId, bypass: false);
                    totalSent += await svc.RunScheduledRemindersAsync(stoppingToken);
                }

                if (totalSent > 0)
                    logger.LogInformation("Dispatched {Count} scheduled homework/fee reminder(s) across {TenantCount} tenant(s).", totalSent, tenantIds.Count);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Error during scheduled reminder sweep.");
            }
        }
    }
}
