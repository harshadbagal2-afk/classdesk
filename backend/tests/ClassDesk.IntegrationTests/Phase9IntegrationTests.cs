using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.Students;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase9IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task ParentPortal_EnforcesMultiChildOwnership_And_Notifications_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var parent1 = await AuthenticatedClientAsync("parent1@classdesk.school");

        // Parent1 has 2 seeded siblings
        var children = (await parent1.GetFromJsonAsync<ApiResponse<List<ParentChildDto>>>("/api/v1/parent/children", JsonOpts))!.Data!;
        children.Should().HaveCount(2);
        var childId = children[0].StudentId;

        // Allowed to inspect own child's attendance, marks, and fees
        (await parent1.GetAsync($"/api/v1/parent/children/{childId}/attendance")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await parent1.GetAsync($"/api/v1/parent/children/{childId}/marks")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await parent1.GetAsync($"/api/v1/parent/children/{childId}/fees")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Forbidden from viewing an unrelated student!
        var allStudents = (await admin.GetFromJsonAsync<ApiResponse<PagedResult<StudentListItemDto>>>("/api/v1/students?pageSize=30", JsonOpts))!.Data!.Items;
        var unrelated = allStudents.First(s => children.All(c => c.StudentId != s.Id));
        (await parent1.GetAsync($"/api/v1/parent/children/{unrelated.Id}/fees")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Device token registration + unregister + notification inbox
        (await parent1.PostAsJsonAsync("/api/v1/notifications/device-tokens", new RegisterDeviceTokenRequest("fcm_token_test_123", "android")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await parent1.GetAsync("/api/v1/notifications/my")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Scheduled reminder sweep runs idempotently
        var run1 = (await (await admin.PostAsync("/api/v1/notifications/run-reminders", null))
            .Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOpts))!.Data;
        var run2 = (await (await admin.PostAsync("/api/v1/notifications/run-reminders", null))
            .Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOpts))!.Data;
        run2.GetProperty("sentCount").GetInt32().Should().Be(0); // Deduplicated same day!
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
