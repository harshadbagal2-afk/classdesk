using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Infrastructure.Auth;
using ClassDesk.Infrastructure.Exports;
using ClassDesk.Infrastructure.Jobs;
using ClassDesk.Infrastructure.Persistence;
using ClassDesk.Infrastructure.Persistence.Seeding;
using ClassDesk.Infrastructure.Services;
using ClassDesk.Infrastructure.Video;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClassDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));
        services.Configure<PaymentGatewayOptions>(configuration.GetSection(PaymentGatewayOptions.SectionName));

        var envDatabaseUrl = configuration["DATABASE_URL"]?.Trim();
        var configuredProvider = configuration["Database:Provider"]?.Trim();
        var configuredConn = configuration.GetConnectionString("DefaultConnection")?.Trim();

        // Auto-detect Neon/PostgreSQL when either ConnectionStrings:DefaultConnection or DATABASE_URL
        // contains a postgres:// or postgresql:// URI (while still letting tests force Sqlite explicitly).
        var connIsPgUri = PostgresConnectionStringHelper.IsPostgresUri(configuredConn);
        var envIsPgUri = PostgresConnectionStringHelper.IsPostgresUri(envDatabaseUrl);
        var explicitPg = string.Equals(configuredProvider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
            || string.Equals(configuredProvider, "Postgres", StringComparison.OrdinalIgnoreCase)
            || string.Equals(configuredProvider, "Neon", StringComparison.OrdinalIgnoreCase);

        string provider;
        string connectionString;
        if (connIsPgUri)
        {
            provider = "PostgreSql";
            connectionString = configuredConn!;
        }
        else if (explicitPg)
        {
            provider = "PostgreSql";
            connectionString = !string.IsNullOrWhiteSpace(configuredConn) && !configuredConn.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase)
                ? configuredConn
                : (envDatabaseUrl ?? configuredConn ?? string.Empty);
        }
        else if (envIsPgUri && (string.IsNullOrWhiteSpace(configuredProvider) || string.IsNullOrWhiteSpace(configuredConn) || configuredConn.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase)))
        {
            provider = "PostgreSql";
            connectionString = envDatabaseUrl!;
        }
        else
        {
            provider = string.IsNullOrWhiteSpace(configuredProvider) ? "Sqlite" : configuredProvider;
            connectionString = !string.IsNullOrWhiteSpace(configuredConn) ? configuredConn : "Data Source=classdesk_dev.db";
        }

        var isPostgres = provider.Equals("postgresql", StringComparison.OrdinalIgnoreCase)
            || provider.Equals("postgres", StringComparison.OrdinalIgnoreCase)
            || provider.Equals("neon", StringComparison.OrdinalIgnoreCase);

        services.AddDbContext<AppDbContext>(options =>
        {
            switch (provider.ToLowerInvariant())
            {
                case "sqlite":
                    options.UseSqlite(connectionString, sql =>
                        sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
                    break;

                case "postgresql":
                case "postgres":
                case "neon":
                    var normalizedPg = PostgresConnectionStringHelper.Normalize(connectionString);
                    options.UseNpgsql(normalizedPg, npgsql =>
                    {
                        npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                        // Automatically retry brief Neon cold-start wakeups after scale-to-zero sleep.
                        npgsql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorCodesToAdd: null);
                    });
                    break;

                case "sqlserver":
                    throw new NotSupportedException(
                        "SQL Server provider selected. Install 'Microsoft.EntityFrameworkCore.SqlServer' and uncomment UseSqlServer in DependencyInjection.cs.");

                case "mysql":
                    throw new NotSupportedException(
                        "MySQL provider selected. Install 'Pomelo.EntityFrameworkCore.MySql' and uncomment UseMySql in DependencyInjection.cs.");

                default:
                    throw new InvalidOperationException(
                        $"Unsupported Database:Provider '{provider}'. Supported values: Sqlite, PostgreSql, Neon, SqlServer, MySql.");
            }
        });

        services.Configure<BackgroundJobsOptions>(opts =>
        {
            // Defaults tailored for serverless Postgres (Neon free tier = 100 CU-hours/month)
            opts.OnlySweepWhenActive = isPostgres;
            opts.ReminderSweepIntervalHours = isPostgres ? 6 : 1;
            configuration.GetSection(BackgroundJobsOptions.SectionName).Bind(opts);
        });
        services.AddSingleton<ApiActivityTracker>();

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<DemoDataSeeder>();

        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.Configure<FileStorageOptions>(opts =>
        {
            configuration.GetSection(FileStorageOptions.SectionName).Bind(opts);
            opts.S3Endpoint ??= configuration["AWS_ENDPOINT_URL_S3"];
            opts.S3AccessKeyId ??= configuration["AWS_ACCESS_KEY_ID"];
            opts.S3SecretAccessKey ??= configuration["AWS_SECRET_ACCESS_KEY"];
            var envRegion = configuration["AWS_REGION"];
            if (!string.IsNullOrWhiteSpace(envRegion)) opts.S3Region = envRegion;
            var envBucket = configuration["STORAGE_S3_BUCKET"];
            if (!string.IsNullOrWhiteSpace(envBucket)) opts.S3Bucket = envBucket;
        });
        services.AddSingleton<IFileStorageService>(sp =>
        {
            var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<FileStorageOptions>>();
            if (opts.Value.ShouldUseS3())
            {
                return new S3FileStorageService(
                    opts,
                    sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<S3FileStorageService>>());
            }
            return new LocalFileStorageService(opts);
        });
        services.AddSingleton<IMediaUrlSigner, MediaUrlSigner>();
        services.AddSingleton<ISpreadsheetService, ClosedXmlSpreadsheetService>();
        services.AddSingleton<IReportCardPdfService, QuestPdfReportCardService>();
        services.AddSingleton<IFeeReceiptPdfService, QuestPdfFeeService>();
        services.AddScoped<IPaymentGatewayService, MockPaymentGatewayService>();
        services.AddScoped<INotificationSender, LoggingNotificationSender>();

        // Live video (parent–teacher meetings, online classes). Off until Video:Provider is "LiveKit" with keys.
        services.Configure<VideoOptions>(configuration.GetSection(VideoOptions.SectionName));
        services.AddSingleton<IVideoProvider, LiveKitVideoProvider>();

        services.AddHostedService<ExamAutoSubmitSweepService>();
        services.AddHostedService<ScheduledReminderSweepService>();
        services.AddHostedService<LiveSessionSweepService>();

        return services;
    }
}
