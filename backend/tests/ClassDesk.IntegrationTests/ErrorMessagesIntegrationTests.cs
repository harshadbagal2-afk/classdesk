using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Teachers;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

/// <summary>Refused requests say exactly what is wrong, in words people can act on.</summary>
public sealed class ErrorMessagesIntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Validation_Error_Message_Carries_The_Reason_And_Names_The_Field()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var slot = await NewSlotAsync(admin, new TimeOnly(23, 30), new TimeOnly(12, 15));

        var res = await admin.PostAsJsonAsync("/api/v1/timetable/slots", slot);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadAsync(res);
        body.Message.Should().Be("End time must be after start time.");
        body.Errors.Should().ContainSingle(e => e.Code == "VALIDATION_ERROR" && e.Field == "EndTime" && e.Message == "End time must be after start time.");
    }

    [Fact]
    public async Task Default_Rules_Use_Form_Labels_And_Never_Echo_What_Was_Typed()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");

        var res = await admin.PostAsJsonAsync("/api/v1/academics/classes", new SaveClassRoomRequest("", 500));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadAsync(res);
        body.Errors!.Select(e => e.Message).Should().BeEquivalentTo("Name is required.", "Display order must be between 0 and 100.");
        body.Message.Should().Be("Name is required. Display order must be between 0 and 100.");
        body.Message.Should().NotContain("'").And.NotContain("You entered");
    }

    [Fact]
    public async Task Wrong_Format_Value_Gets_A_Plain_Reason_Instead_Of_A_Bare_400()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var slot = await NewSlotAsync(admin, new TimeOnly(8, 30), new TimeOnly(9, 15));
        // An empty time box sends "" — which isn't a time.
        var json = JsonSerializer.Serialize(slot, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })
            .Replace("\"startTime\":\"08:30:00\"", "\"startTime\":\"\"");

        var res = await admin.PostAsync("/api/v1/timetable/slots", new StringContent(json, Encoding.UTF8, "application/json"));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadAsync(res);
        body.Success.Should().BeFalse();
        body.Message.Should().Be("Start time is missing or not valid.");
        body.Errors.Should().ContainSingle(e => e.Code == "VALIDATION_ERROR" && e.Field == "startTime");
    }

    [Fact]
    public async Task Unreadable_Body_Gets_A_Plain_Reason()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");

        var res = await admin.PostAsync("/api/v1/timetable/slots", new StringContent("{ not json", Encoding.UTF8, "application/json"));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(res)).Message.Should().Be("The details sent could not be read. Refresh the page and try again.");
    }

    [Fact]
    public async Task Not_Allowed_Says_So_Instead_Of_An_Empty_403()
    {
        var teacher = await AuthenticatedClientAsync("teacher1@classdesk.school");

        var res = await teacher.PostAsJsonAsync("/api/v1/academics/classes", new SaveClassRoomRequest("Grade 99", 1));

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await ReadAsync(res);
        body.Message.Should().Be("You do not have permission to do this.");
        body.Errors.Should().ContainSingle(e => e.Code == "FORBIDDEN");
    }

    private static async Task<SaveTimetableSlotRequest> NewSlotAsync(HttpClient admin, TimeOnly start, TimeOnly end)
    {
        var year = (await GetDataAsync<List<AcademicYearDto>>(admin, "/api/v1/academics/years")).Single(y => y.IsActive);
        var section = (await GetDataAsync<List<ClassRoomDto>>(admin, "/api/v1/academics/classes")).First(c => c.Name == "Grade 9").Sections.First().Id;
        var subject = (await GetDataAsync<List<SubjectDto>>(admin, "/api/v1/academics/subjects")).First().Id;
        var teacher = (await GetDataAsync<PagedResult<TeacherListItemDto>>(admin, "/api/v1/teachers?pageSize=50")).Items.First().Id;
        return new SaveTimetableSlotRequest(year.Id, section, subject, teacher, DayOfWeek.Saturday, 9, start, end, "Lab 9");
    }

    private static async Task<ApiResponse<object>> ReadAsync(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOpts))!;

    private static async Task<T> GetDataAsync<T>(HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<ApiResponse<T>>(JsonOpts))!.Data!;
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
