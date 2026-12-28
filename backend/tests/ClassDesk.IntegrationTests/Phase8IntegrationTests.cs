using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Dashboard;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase8IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Dashboard_GlobalSearch_AuditLogs_And_Settings_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");

        // Dashboard across AcademicYear & ThisMonth
        var dash = (await admin.GetFromJsonAsync<ApiResponse<AdminDashboardDto>>("/api/v1/dashboard?preset=AcademicYear", JsonOpts))!.Data!;
        dash.TotalStudents.Should().BeGreaterThanOrEqualTo(30);
        dash.FeesExpectedMinor.Should().BeGreaterThan(0);
        dash.TeacherActivity.Should().NotBeEmpty();

        var monthDash = await admin.GetAsync("/api/v1/dashboard?preset=ThisMonth");
        monthDash.StatusCode.Should().Be(HttpStatusCode.OK);

        // Global Search finds student, teacher, and invoice
        var searchStu = (await admin.GetFromJsonAsync<ApiResponse<GlobalSearchResultDto>>("/api/v1/dashboard/search?q=Aarav", JsonOpts))!.Data!;
        searchStu.Students.Should().NotBeEmpty();

        var searchInv = (await admin.GetFromJsonAsync<ApiResponse<GlobalSearchResultDto>>("/api/v1/dashboard/search?q=INV-2026", JsonOpts))!.Data!;
        searchInv.Invoices.Should().NotBeEmpty();

        // Audit logs include actorName
        var audit = (await admin.GetFromJsonAsync<ApiResponse<PagedResult<JsonElement>>>("/api/v1/system/audit-logs?pageSize=10", JsonOpts))!.Data!;
        audit.Items.Should().NotBeEmpty();
        audit.Items[0].TryGetProperty("actorName", out _).Should().BeTrue();

        // Settings read/update + backup snapshot export
        var settings = (await admin.GetFromJsonAsync<ApiResponse<List<SettingItemDto>>>("/api/v1/settings", JsonOpts))!.Data!;
        settings.Should().Contain(s => s.Key == "attendance.lowThresholdPercent");

        var updateRes = await admin.PutAsJsonAsync("/api/v1/settings",
            new UpdateSettingsRequest([new UpdateSettingEntry("attendance.lowThresholdPercent", "80")]));
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var backupBytes = await admin.GetByteArrayAsync("/api/v1/settings/backup-export");
        backupBytes.Length.Should().BeGreaterThan(100);

        // Restore default threshold
        await admin.PutAsJsonAsync("/api/v1/settings",
            new UpdateSettingsRequest([new UpdateSettingEntry("attendance.lowThresholdPercent", "75")]));
    }

    private async Task<HttpClient> AuthenticatedClientAsync(string email)
    {
        var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, DatabaseSeeder.DemoPassword));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts))!.Data!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
