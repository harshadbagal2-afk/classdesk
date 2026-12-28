using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Exams;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Jobs;

/// <summary>
/// Periodically auto-submits any in-progress online exam attempts whose server deadline has passed.
/// Runs per active tenant so every query and write stays strictly isolated.
/// Skips DB polling when idle if OnlySweepWhenActive is enabled (Neon scale-to-zero friendly).
/// </summary>
public sealed class ExamAutoSubmitSweepService(
    IServiceScopeFactory scopeFactory,
    IOptions<BackgroundJobsOptions> options,
    ApiActivityTracker activity,
    ILogger<ExamAutoSubmitSweepService> logger) : BackgroundService
{
    private readonly BackgroundJobsOptions _opts = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opts.Enabled) return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (_opts.OnlySweepWhenActive && !activity.IsRecentlyActive(TimeSpan.FromMinutes(Math.Max(5, _opts.ActiveWindowMinutes))))
                continue;

            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
                var currentTenant = scope.ServiceProvider.GetRequiredService<ICurrentTenant>();
                var examService = scope.ServiceProvider.GetRequiredService<IOnlineExamService>();

                var tenantIds = await db.Tenants
                    .AsNoTracking()
                    .Where(t => t.IsActive && !t.IsDeleted)
                    .Select(t => t.Id)
                    .ToListAsync(stoppingToken);

                var totalCount = 0;
                foreach (var tenantId in tenantIds)
                {
                    using var tenantScope = currentTenant.BeginScope(tenantId, bypass: false);
                    totalCount += await examService.AutoSubmitExpiredAttemptsAsync(stoppingToken);
                }

                if (totalCount > 0)
                    logger.LogInformation("Auto-submitted {Count} expired exam attempt(s) across {TenantCount} tenant(s).", totalCount, tenantIds.Count);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Error during expired exam attempt auto-submit sweep.");
            }
        }
    }
}
