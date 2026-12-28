using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Infrastructure.Persistence;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClassDesk.IntegrationTests;

public sealed class ClassDeskApiFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly SqliteConnection _connection;

    public ClassDeskApiFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "1000");
        builder.UseSetting("Database:AutoMigrate", "true");
        builder.UseSetting("Jwt:SigningKey", "INTEGRATION-TEST-SIGNING-KEY-AT-LEAST-32-CHARACTERS!!");

        builder.ConfigureServices(services =>
        {
            var descriptors = services.Where(d =>
                d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                d.ServiceType == typeof(DbContextOptions) ||
                d.ServiceType == typeof(AppDbContext)).ToList();

            foreach (var d in descriptors)
                services.Remove(d);

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(_connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection.Dispose();
    }
}

public sealed class AuthAndRbacIntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Health_And_SeededInfo_WorkProperly()
    {
        var client = factory.CreateClient();
        var health = await client.GetAsync("/api/v1/system/health");
        health.StatusCode.Should().Be(HttpStatusCode.OK);

        var adminAuth = await LoginAsync(client, "admin@classdesk.school", DatabaseSeeder.DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);

        var info = await client.GetFromJsonAsync<ApiResponse<JsonElement>>("/api/v1/system/info", JsonOpts);
        info!.Success.Should().BeTrue();
        info.Data.GetProperty("counts").GetProperty("students").GetInt32().Should().Be(30);
        info.Data.GetProperty("counts").GetProperty("teachers").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Login_WorksWithEmailAndPhone_AndRejectsWrongPassword()
    {
        var client = factory.CreateClient();

        var byEmail = await LoginAsync(client, "teacher1@classdesk.school", DatabaseSeeder.DemoPassword);
        byEmail.User.RedirectPath.Should().Be("/teacher/home");

        var byPhone = await LoginAsync(client, "+919800000101", DatabaseSeeder.DemoPassword);
        byPhone.User.Id.Should().Be(byEmail.User.Id);

        var bad = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("teacher1@classdesk.school", "WrongPassword!"));
        bad.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RefreshToken_Rotates_AndDetectsReuseAttack()
    {
        var client = factory.CreateClient();
        var initial = await LoginAsync(client, "student1@classdesk.school", DatabaseSeeder.DemoPassword);

        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest(initial.RefreshToken));
        refreshRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = (await refreshRes.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts))!.Data!;
        rotated.RefreshToken.Should().NotBe(initial.RefreshToken);

        // Reusing the old rotated token must fail and revoke the whole chain
        var reuseRes = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest(initial.RefreshToken));
        reuseRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var afterRevokeRes = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest(rotated.RefreshToken));
        afterRevokeRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Rbac_EnforcesStrictRoleBoundaries()
    {
        var client = factory.CreateClient();

        // Unauthenticated
        (await client.GetAsync("/api/v1/system/admin-check")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Accountant: allowed fees, denied admin & teacher
        var accountant = await LoginAsync(client, "accountant@classdesk.school", DatabaseSeeder.DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accountant.AccessToken);
        (await client.GetAsync("/api/v1/system/fees-check")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/system/admin-check")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/api/v1/system/teacher-check")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Student: allowed student, denied fees & admin
        var student = await LoginAsync(client, "student2@classdesk.school", DatabaseSeeder.DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student.AccessToken);
        (await client.GetAsync("/api/v1/system/student-check")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/system/fees-check")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/api/v1/system/admin-check")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminCreatedUser_MustChangePassword_BeforeAccessingOtherEndpoints()
    {
        var adminClient = factory.CreateClient();
        var admin = await LoginAsync(adminClient, "admin@classdesk.school", DatabaseSeeder.DemoPassword);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);

        var createRes = await adminClient.PostAsJsonAsync("/api/v1/auth/users",
            new AdminCreateUserRequest("New Staff", "newstaff@classdesk.school", "+919899990001", "TempPass@123", ["TEACHER"]));
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var staffClient = factory.CreateClient();
        var login = await LoginAsync(staffClient, "newstaff@classdesk.school", "TempPass@123");
        login.User.MustChangePassword.Should().BeTrue();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        // Blocked on non-auth route until password changed
        var blocked = await staffClient.GetAsync("/api/v1/system/teacher-check");
        blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Change password succeeds
        var change = await staffClient.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest("TempPass@123", "MyNewPass@456"));
        change.StatusCode.Should().Be(HttpStatusCode.OK);

        // Login with new password clears MustChangePassword and unlocks routes
        var relogin = await LoginAsync(staffClient, "newstaff@classdesk.school", "MyNewPass@456");
        relogin.User.MustChangePassword.Should().BeFalse();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", relogin.AccessToken);
        (await staffClient.GetAsync("/api/v1/system/teacher-check")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ForgotAndResetPassword_WorksEndToEnd()
    {
        var client = factory.CreateClient();
        var forgotRes = await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("student3@classdesk.school"));
        forgotRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var forgotPayload = (await forgotRes.Content.ReadFromJsonAsync<ApiResponse<ForgotPasswordResponse>>(JsonOpts))!.Data!;
        forgotPayload.DevResetToken.Should().NotBeNullOrWhiteSpace();

        var resetRes = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetPasswordRequest(forgotPayload.DevResetToken!, "ResetPass@789"));
        resetRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginAfterReset = await LoginAsync(client, "student3@classdesk.school", "ResetPass@789");
        loginAfterReset.User.Email.Should().Be("student3@classdesk.school");
    }

    private static async Task<AuthTokenResponse> LoginAsync(HttpClient client, string identifier, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(identifier, password, "integration-test"));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts);
        return body!.Data!;
    }
}
