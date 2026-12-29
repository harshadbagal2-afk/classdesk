using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ClassDesk.Api.Authorization;
using ClassDesk.Api.Hubs;
using ClassDesk.Api.Middleware;
using ClassDesk.Api.Services;
using ClassDesk.Application;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Infrastructure;
using ClassDesk.Infrastructure.Auth;
using ClassDesk.Infrastructure.Jobs;
using ClassDesk.Infrastructure.Persistence;
using ClassDesk.Infrastructure.Persistence.Seeding;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Serilog;

DotEnvLoader.LoadIfPresent();

var builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();

builder.Host.UseSerilog();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ICurrentTenant, CurrentTenant>();
builder.Services.AddScoped<IRealtimeNotifier, SignalRRealtimeNotifier>();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Features the platform owner switched off for an institute are refused with a plain reason.
builder.Services.AddControllers(opts => opts.Filters.Add<InstituteModuleFilter>(InstituteModuleFilter.RunOrder))
    .AddJsonOptions(opts =>
    {
        opts.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    })
    // Wrong-format or missing values get the standard error body with plain reasons (not a bare ProblemDetails).
    .ConfigureApiBehaviorOptions(opts => opts.InvalidModelStateResponseFactory = InvalidRequestResponses.FromModelState);
builder.Services.AddResponseCompression(opts =>
{
    opts.EnableForHttps = true;
});
builder.Services.AddSignalR();
builder.Services.AddOpenApi();

// JWT Authentication
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Allow SignalR clients to send JWT in ?access_token= for WebSocket handshakes
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },

            // Signed in but not allowed: say so plainly instead of an empty 403.
            OnForbidden = context =>
            {
                const string message = "You do not have permission to do this.";
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(
                    message,
                    [new ApiError("FORBIDDEN", message)],
                    context.HttpContext.Items["CorrelationId"]?.ToString()));
            }
        };
    });

builder.Services.AddAuthorization(Policies.Register);

// CORS (supports Cors:AllowedOrigins array, comma-separated CORS_ALLOWED_ORIGINS env var, and optional *.vercel.app origins)
var configuredOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://localhost:3000"];
var envOrigins = (builder.Configuration["CORS_ALLOWED_ORIGINS"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var allowedOrigins = configuredOrigins
    .Concat(envOrigins)
    .Select(o => o.TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToHashSet(StringComparer.OrdinalIgnoreCase);
var allowVercelOrigins = builder.Configuration.GetValue("Cors:AllowVercelOrigins", false);

builder.Services.AddCors(options =>
{
    options.AddPolicy("ClassDeskCors", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
            {
                var clean = origin.TrimEnd('/');
                if (allowedOrigins.Contains(clean)) return true;
                if (allowVercelOrigins && Uri.TryCreate(clean, UriKind.Absolute, out var uri) &&
                    uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                    uri.Host.EndsWith(".vercel.app", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                return false;
            })
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Rate limiting on auth and payment endpoints
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (ctx, token) =>
    {
        ctx.HttpContext.Response.ContentType = "application/json";
        var payload = ApiResponse<object>.Fail(
            "Too many requests. Please wait a moment and try again.",
            [new ApiError("RATE_LIMIT_EXCEEDED", "Request limit exceeded.")],
            ctx.HttpContext.Items["CorrelationId"]?.ToString());
        await ctx.HttpContext.Response.WriteAsJsonAsync(payload, token);
    };

    var authPermit = builder.Configuration.GetValue("RateLimiting:AuthPermitPerMinute", 20);
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authPermit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("payment", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.Use((ctx, next) =>
{
    ctx.RequestServices.GetRequiredService<ApiActivityTracker>().Touch();
    return next();
});
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseResponseCompression();
app.UseSerilogRequestLogging();

app.UseCors("ClassDeskCors");
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(opts =>
    {
        opts.Title = "ClassDesk API v1";
    });
}

app.UseAuthentication();
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ClassDeskHub>("/hubs/classdesk");

// Apply schema & seed data automatically when enabled (default true in Development)
if (app.Configuration.GetValue("Database:AutoMigrate", true))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.GetMigrations().Any())
        await db.Database.MigrateAsync();
    else
    {
        await db.Database.EnsureCreatedAsync();
        // EnsureCreated never alters an existing database — add newer columns (e.g. Tenants.InstituteType).
        await SchemaUpgrader.UpgradeAsync(db, app.Logger);
    }

    var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
    await seeder.SeedAsync();

    // Optional sales-demo data: a full year of activity for both demo institutes. Only when asked for
    // (start with --Database:DemoData=Full), and only on a fresh database that nobody has used yet.
    if (string.Equals(app.Configuration["Database:DemoData"], "Full", StringComparison.OrdinalIgnoreCase))
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
}

app.Run();

public partial class Program;
