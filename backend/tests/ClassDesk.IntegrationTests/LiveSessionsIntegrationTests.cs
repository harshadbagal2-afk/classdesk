using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Live;
using ClassDesk.Application.Features.Modules;
using ClassDesk.Application.Features.SuperAdmin;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClassDesk.IntegrationTests;

/// <summary>Stands in for LiveKit: records what ClassDesk asked for, never calls the internet.</summary>
public sealed class FakeVideoProvider : IVideoProvider
{
    public const string GoodSignature = "test-signature";

    public bool Configured { get; set; } = true;
    public bool IsConfigured => Configured;
    public string ServerUrl => "wss://video.test";
    public ConcurrentBag<string> CreatedRooms { get; } = new();
    public ConcurrentBag<string> ClosedRooms { get; } = new();
    public ConcurrentBag<string> RemovedIdentities { get; } = new();
    public ConcurrentDictionary<string, VideoJoinGrant> Grants { get; } = new();

    public string CreateJoinToken(string roomName, string identity, string displayName, string? metadata, VideoJoinGrant grant, TimeSpan validFor)
    {
        Grants[identity] = grant;
        return $"pass:{roomName}:{identity}";
    }

    public Task CreateRoomAsync(string roomName, VideoRoomOptions options, CancellationToken ct = default)
    {
        CreatedRooms.Add(roomName);
        return Task.CompletedTask;
    }

    public Task CloseRoomAsync(string roomName, CancellationToken ct = default)
    {
        ClosedRooms.Add(roomName);
        return Task.CompletedTask;
    }

    public Task RemoveParticipantAsync(string roomName, string identity, CancellationToken ct = default)
    {
        RemovedIdentities.Add(identity);
        return Task.CompletedTask;
    }

    public Task<int> MuteMicrophonesAsync(string roomName, string? identity, string? exceptIdentity, CancellationToken ct = default) =>
        Task.FromResult(identity is null ? 2 : 1);

    public VideoEvent? ReadWebhook(string body, string? authorizationHeader)
    {
        if (authorizationHeader != GoodSignature) return null;
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        return new VideoEvent(
            root.GetProperty("event").GetString()!,
            root.GetProperty("room").GetProperty("name").GetString()!,
            root.TryGetProperty("participant", out var p) ? p.GetProperty("identity").GetString() : null,
            DateTime.UtcNow,
            null);
    }
}

public sealed class VideoApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public FakeVideoProvider Video { get; } = new();

    public VideoApiFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "1000");
        builder.UseSetting("Database:AutoMigrate", "true");
        builder.UseSetting("Jwt:SigningKey", "INTEGRATION-TEST-SIGNING-KEY-AT-LEAST-32-CHARACTERS!!");

        builder.ConfigureServices(services =>
        {
            foreach (var d in services.Where(d =>
                         d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                         d.ServiceType == typeof(DbContextOptions) ||
                         d.ServiceType == typeof(AppDbContext)).ToList())
                services.Remove(d);
            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
        });
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IVideoProvider>();
            services.AddSingleton<IVideoProvider>(Video);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

/// <summary>Parent–teacher video meetings and online classes with automatic attendance.</summary>
public sealed class LiveSessionsIntegrationTests(VideoApiFactory factory) : IClassFixture<VideoApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Video_Features_Start_Switched_Off()
    {
        var teacher = await SignInAsync("teacher1@classdesk.school");
        foreach (var url in new[] { "/api/v1/meetings", "/api/v1/online-classes" })
        {
            var res = await teacher.GetAsync(url);
            res.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await res.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOpts))!.Errors.Should().ContainSingle(e => e.Code == "MODULE_DISABLED");
        }
    }

    [Fact]
    public async Task Teacher_Books_A_Meeting_And_The_Parent_Joins_Once_It_Starts()
    {
        await SwitchAsync("PARENT_MEETINGS", true);
        try
        {
            var teacher = await SignInAsync("teacher1@classdesk.school");
            var parent = await SignInAsync("parent1@classdesk.school");
            var otherParent = await SignInAsync("parent2@classdesk.school");
            var student = await SignInAsync("student1@classdesk.school");

            var aarav = (await GetDataAsync<List<MeetingStudentDto>>(teacher, "/api/v1/meetings/students?search=aarav")).Single();
            aarav.FullName.Should().Be("Aarav Desai");
            aarav.ParentCount.Should().Be(1);

            var booked = await PostDataAsync<LiveSessionDto>(teacher, "/api/v1/meetings",
                new ScheduleMeetingRequest(aarav.StudentId, DateTime.UtcNow.AddMinutes(5), 20, null, "Maths progress"), HttpStatusCode.Created);
            booked.Status.Should().Be(LiveSessionStatus.Scheduled);
            booked.HostName.Should().Be("Priya Sharma");
            booked.StudentName.Should().Be("Aarav Desai");
            booked.CanStart.Should().BeTrue("the host may start up to 15 minutes early");

            var parentView = (await GetDataAsync<List<LiveSessionDto>>(parent, "/api/v1/meetings")).Single(m => m.Id == booked.Id);
            parentView.CanJoin.Should().BeFalse();
            parentView.CanManage.Should().BeFalse();
            (await GetDataAsync<List<LiveSessionDto>>(otherParent, "/api/v1/meetings")).Should().NotContain(m => m.Id == booked.Id);
            (await GetDataAsync<List<LiveSessionDto>>(student, "/api/v1/meetings")).Should().BeEmpty();

            await ExpectErrorAsync(parent, $"/api/v1/meetings/{booked.Id}/join", HttpStatusCode.Conflict, "LIVE_NOT_STARTED");
            await ExpectErrorAsync(otherParent, $"/api/v1/meetings/{booked.Id}/join", HttpStatusCode.Forbidden, "LIVE_NOT_INVITED");

            var hostPass = await PostDataAsync<LiveJoinDto>(teacher, $"/api/v1/meetings/{booked.Id}/join");
            hostPass.CanModerate.Should().BeTrue();
            hostPass.ServerUrl.Should().Be("wss://video.test");
            factory.Video.CreatedRooms.Should().Contain($"cd-{booked.Id:N}");

            (await GetDataAsync<List<LiveSessionDto>>(parent, "/api/v1/meetings")).Single(m => m.Id == booked.Id).CanJoin.Should().BeTrue();
            var parentPass = await PostDataAsync<LiveJoinDto>(parent, $"/api/v1/meetings/{booked.Id}/join");
            parentPass.CanModerate.Should().BeFalse();
            parentPass.DisplayName.Should().Be("Rajesh Desai");
            factory.Video.Grants[parentPass.Identity].ScreenShare.Should().BeTrue();

            // Only the host's side may end it.
            await ExpectErrorAsync(parent, $"/api/v1/meetings/{booked.Id}/end", HttpStatusCode.Forbidden, "FORBIDDEN");
            var ended = await PostDataAsync<LiveSessionDto>(teacher, $"/api/v1/meetings/{booked.Id}/end");
            ended.Status.Should().Be(LiveSessionStatus.Ended);
            ended.CanStart.Should().BeFalse("the host ended it");
            factory.Video.ClosedRooms.Should().Contain($"cd-{booked.Id:N}");
            await ExpectErrorAsync(parent, $"/api/v1/meetings/{booked.Id}/join", HttpStatusCode.Conflict, "LIVE_ENDED");

            var report = await GetDataAsync<LiveSessionReportDto>(teacher, $"/api/v1/meetings/{booked.Id}/attendees");
            report.Attendees.Should().Contain(a => a.Name == "Rajesh Desai" && a.RoleCode == "PARENT" && a.Joined);
        }
        finally
        {
            await SwitchAsync("PARENT_MEETINGS", false);
        }
    }

    [Fact]
    public async Task A_Meeting_Needs_A_Parent_Account_And_A_Student_From_The_Teachers_Classes()
    {
        await SwitchAsync("PARENT_MEETINGS", true);
        try
        {
            var teacher = await SignInAsync("teacher1@classdesk.school");
            var students = await GetDataAsync<List<MeetingStudentDto>>(teacher, "/api/v1/meetings/students");
            var withoutParent = students.First(s => s.ParentCount == 0);

            await ExpectErrorAsync(teacher, "/api/v1/meetings", HttpStatusCode.Conflict, "NO_PARENT_ACCOUNT",
                new ScheduleMeetingRequest(withoutParent.StudentId, DateTime.UtcNow.AddHours(2), 15));
            await ExpectErrorAsync(teacher, "/api/v1/meetings", HttpStatusCode.BadRequest, "LIVE_START_IN_PAST",
                new ScheduleMeetingRequest(students.First(s => s.ParentCount > 0).StudentId, DateTime.UtcNow.AddHours(-2), 15));

            var parent = await SignInAsync("parent1@classdesk.school");
            var res = await parent.PostAsJsonAsync("/api/v1/meetings", new ScheduleMeetingRequest(withoutParent.StudentId, DateTime.UtcNow.AddHours(2), 15));
            res.StatusCode.Should().Be(HttpStatusCode.Forbidden, "parents can't book meetings yet");
        }
        finally
        {
            await SwitchAsync("PARENT_MEETINGS", false);
        }
    }

    [Fact]
    public async Task Online_Class_Fills_Attendance_From_Who_Joined()
    {
        await SwitchAsync("ONLINE_CLASSES", true);
        try
        {
            var teacher = await SignInAsync("teacher1@classdesk.school");
            var aarav = await SignInAsync("student1@classdesk.school");
            var ananya = await SignInAsync("student2@classdesk.school");
            var grade10Student = await SignInAsync("student16@classdesk.school");

            var options = await GetDataAsync<LiveClassOptionsDto>(teacher, "/api/v1/online-classes/options");
            options.AttendanceOn.Should().BeTrue();
            var maths9A = options.Targets.Single(t => t.ClassRoomName == "Grade 9" && t.SubjectName == "Mathematics");
            maths9A.StudentCount.Should().Be(15);
            options.Targets.Should().Contain(t => t.ClassRoomName == "Grade 9" && t.SubjectName == "English", "the class teacher of 9-A may teach any 9-A subject");
            options.Targets.Should().NotContain(t => t.ClassRoomName == "Grade 10" && t.SubjectName == "English", "teacher1 doesn't teach English in 10-A");

            var booked = await PostDataAsync<LiveSessionDto>(teacher, "/api/v1/online-classes",
                new ScheduleOnlineClassRequest(SectionId: maths9A.SectionId, SubjectId: maths9A.SubjectId, DurationMinutes: 40), HttpStatusCode.Created);
            booked.Status.Should().Be(LiveSessionStatus.Scheduled);
            booked.CanStart.Should().BeTrue();

            (await GetDataAsync<List<LiveSessionDto>>(aarav, "/api/v1/online-classes")).Should().Contain(c => c.Id == booked.Id);
            (await GetDataAsync<List<LiveSessionDto>>(grade10Student, "/api/v1/online-classes")).Should().NotContain(c => c.Id == booked.Id);
            await ExpectErrorAsync(aarav, $"/api/v1/online-classes/{booked.Id}/join", HttpStatusCode.Conflict, "LIVE_NOT_STARTED");

            var teacherPass = await PostDataAsync<LiveJoinDto>(teacher, $"/api/v1/online-classes/{booked.Id}/join");
            var aaravPass = await PostDataAsync<LiveJoinDto>(aarav, $"/api/v1/online-classes/{booked.Id}/join");
            var ananyaPass = await PostDataAsync<LiveJoinDto>(ananya, $"/api/v1/online-classes/{booked.Id}/join");
            factory.Video.Grants[aaravPass.Identity].ScreenShare.Should().BeFalse("students don't share their screen");
            factory.Video.Grants[teacherPass.Identity].ScreenShare.Should().BeTrue();
            await ExpectErrorAsync(grade10Student, $"/api/v1/online-classes/{booked.Id}/join", HttpStatusCode.Forbidden, "LIVE_NOT_INVITED");

            // The video service reports who really connected: the teacher and Aarav. Ananya got a pass but never connected.
            var room = $"cd-{booked.Id:N}";
            (await WebhookAsync("room_started", room, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            await WebhookAsync("participant_joined", room, teacherPass.Identity);
            await WebhookAsync("participant_joined", room, aaravPass.Identity);
            (await WebhookAsync("participant_joined", room, aaravPass.Identity, signature: "forged")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var during = await GetDataAsync<LiveSessionReportDto>(teacher, $"/api/v1/online-classes/{booked.Id}/attendees");
            during.TimesAreExact.Should().BeTrue();
            during.Attendees.Single(a => a.Name == "Aarav Desai").IsOnline.Should().BeTrue();
            during.Attendees.Single(a => a.Name == "Ananya Kulkarni").Joined.Should().BeFalse();
            during.Session.JoinedCount.Should().Be(1);

            (await teacher.PostAsJsonAsync($"/api/v1/online-classes/{booked.Id}/mute", new MuteLiveParticipantsRequest())).StatusCode.Should().Be(HttpStatusCode.OK);
            await ExpectErrorAsync(aarav, $"/api/v1/online-classes/{booked.Id}/mute", HttpStatusCode.Forbidden, "FORBIDDEN", new MuteLiveParticipantsRequest());

            var ended = await PostDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{booked.Id}/end");
            ended.Status.Should().Be(LiveSessionStatus.Ended);
            ended.AttendanceFilled.Should().BeTrue();

            var after = await GetDataAsync<LiveSessionReportDto>(teacher, $"/api/v1/online-classes/{booked.Id}/attendees");
            var students = after.Attendees.Where(a => a.RoleCode == "STUDENT").ToList();
            students.Should().HaveCount(15);
            students.Single(a => a.Name == "Aarav Desai").Attendance.Should().Be(AttendanceStatus.Present);
            students.Single(a => a.Name == "Ananya Kulkarni").Attendance.Should().Be(AttendanceStatus.Absent);
            students.Where(a => a.Name != "Aarav Desai").Should().OnlyContain(a => a.Attendance == AttendanceStatus.Absent || a.Attendance == AttendanceStatus.Leave);
            after.Attendees.First().RoleCode.Should().Be("HOST");
        }
        finally
        {
            await SwitchAsync("ONLINE_CLASSES", false);
        }
    }

    [Fact]
    public async Task A_Class_That_Closed_When_Everyone_Dropped_Can_Be_Reopened_And_Removed_Students_Stay_Out()
    {
        await SwitchAsync("ONLINE_CLASSES", true);
        try
        {
            var teacher = await SignInAsync("teacher1@classdesk.school");
            var aarav = await SignInAsync("student1@classdesk.school");
            var options = await GetDataAsync<LiveClassOptionsDto>(teacher, "/api/v1/online-classes/options");
            var computers9A = options.Targets.Single(t => t.ClassRoomName == "Grade 9" && t.SubjectName == "Computer Science");

            var booked = await PostDataAsync<LiveSessionDto>(teacher, "/api/v1/online-classes",
                new ScheduleOnlineClassRequest(SectionId: computers9A.SectionId, SubjectId: computers9A.SubjectId, AutoAttendance: false), HttpStatusCode.Created);
            booked.DurationMinutes.Should().Be(LiveSessionRules.DefaultClassMinutes);
            await PostDataAsync<LiveJoinDto>(teacher, $"/api/v1/online-classes/{booked.Id}/join");
            var aaravPass = await PostDataAsync<LiveJoinDto>(aarav, $"/api/v1/online-classes/{booked.Id}/join");

            // Everyone's internet dropped: the video service closed the empty call.
            await WebhookAsync("room_finished", $"cd-{booked.Id:N}", null);
            var closed = await GetDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{booked.Id}");
            closed.Status.Should().Be(LiveSessionStatus.Ended);
            closed.CanStart.Should().BeTrue("it closed by itself within the booked time");
            (await GetDataAsync<List<LiveSessionDto>>(teacher, "/api/v1/online-classes")).Should()
                .Contain(c => c.Id == booked.Id, "the teacher can still restart it, so it stays on their upcoming list");
            (await GetDataAsync<List<LiveSessionDto>>(aarav, "/api/v1/online-classes")).Should()
                .NotContain(c => c.Id == booked.Id, "students see it again only once it is restarted");
            (await GetDataAsync<List<LiveSessionDto>>(aarav, "/api/v1/online-classes?scope=past")).Should().Contain(c => c.Id == booked.Id);
            closed.AttendanceFilled.Should().BeFalse("automatic attendance was turned off for this class");
            await ExpectErrorAsync(aarav, $"/api/v1/online-classes/{booked.Id}/join", HttpStatusCode.Conflict, "LIVE_ENDED");

            (await PostDataAsync<LiveJoinDto>(teacher, $"/api/v1/online-classes/{booked.Id}/join")).CanModerate.Should().BeTrue();
            (await GetDataAsync<LiveSessionDto>(aarav, $"/api/v1/online-classes/{booked.Id}")).Status.Should().Be(LiveSessionStatus.Live);

            (await teacher.PostAsync($"/api/v1/online-classes/{booked.Id}/participants/{Guid.ParseExact(aaravPass.Identity, "N")}/remove", null))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            factory.Video.RemovedIdentities.Should().Contain(aaravPass.Identity);
            await ExpectErrorAsync(aarav, $"/api/v1/online-classes/{booked.Id}/join", HttpStatusCode.Forbidden, "LIVE_REMOVED");

            await PostDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{booked.Id}/end");
        }
        finally
        {
            await SwitchAsync("ONLINE_CLASSES", false);
        }
    }

    [Fact]
    public async Task A_Class_Nobody_Got_Into_Leaves_Attendance_Alone()
    {
        await SwitchAsync("ONLINE_CLASSES", true);
        try
        {
            var teacher = await SignInAsync("teacher1@classdesk.school");
            var aarav = await SignInAsync("student1@classdesk.school");
            var options = await GetDataAsync<LiveClassOptionsDto>(teacher, "/api/v1/online-classes/options");
            var english9A = options.Targets.Single(t => t.ClassRoomName == "Grade 9" && t.SubjectName == "English");

            var booked = await PostDataAsync<LiveSessionDto>(teacher, "/api/v1/online-classes",
                new ScheduleOnlineClassRequest(SectionId: english9A.SectionId, SubjectId: english9A.SubjectId, DurationMinutes: 30), HttpStatusCode.Created);
            booked.AutoAttendance.Should().BeTrue();
            var room = $"cd-{booked.Id:N}";

            // The teacher pressed Start but never got into the call; the video service closed the empty room.
            var teacherPass = await PostDataAsync<LiveJoinDto>(teacher, $"/api/v1/online-classes/{booked.Id}/join");
            await WebhookAsync("room_started", room, null);
            await WebhookAsync("room_finished", room, null);
            var closed = await GetDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{booked.Id}");
            closed.Status.Should().Be(LiveSessionStatus.Ended);
            closed.AttendanceFilled.Should().BeFalse("nobody was in the call, so the class didn't happen");

            // Second try works: whoever joins counts.
            await PostDataAsync<LiveJoinDto>(teacher, $"/api/v1/online-classes/{booked.Id}/join");
            var aaravPass = await PostDataAsync<LiveJoinDto>(aarav, $"/api/v1/online-classes/{booked.Id}/join");
            await WebhookAsync("participant_joined", room, teacherPass.Identity);
            await WebhookAsync("participant_joined", room, aaravPass.Identity);
            var ended = await PostDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{booked.Id}/end");
            ended.AttendanceFilled.Should().BeTrue();
            var report = await GetDataAsync<LiveSessionReportDto>(teacher, $"/api/v1/online-classes/{booked.Id}/attendees");
            report.Attendees.Single(a => a.Name == "Aarav Desai").Attendance.Should().Be(AttendanceStatus.Present);
        }
        finally
        {
            await SwitchAsync("ONLINE_CLASSES", false);
        }
    }

    [Fact]
    public async Task Booked_Classes_Can_Be_Cancelled_And_Joining_Says_When_Video_Is_Not_Set_Up()
    {
        await SwitchAsync("ONLINE_CLASSES", true);
        try
        {
            var teacher = await SignInAsync("teacher1@classdesk.school");
            var options = await GetDataAsync<LiveClassOptionsDto>(teacher, "/api/v1/online-classes/options");
            var maths10A = options.Targets.Single(t => t.ClassRoomName == "Grade 10" && t.SubjectName == "Mathematics");

            var later = await PostDataAsync<LiveSessionDto>(teacher, "/api/v1/online-classes",
                new ScheduleOnlineClassRequest(SectionId: maths10A.SectionId, SubjectId: maths10A.SubjectId, StartsAtUtc: DateTime.UtcNow.AddDays(1), DurationMinutes: 30),
                HttpStatusCode.Created);
            later.CanStart.Should().BeFalse("it is tomorrow");
            await ExpectErrorAsync(teacher, $"/api/v1/online-classes/{later.Id}/join", HttpStatusCode.Conflict, "LIVE_TOO_EARLY");

            await ExpectErrorAsync(teacher, $"/api/v1/online-classes/{later.Id}/cancel", HttpStatusCode.BadRequest, "VALIDATION_ERROR",
                new CancelLiveSessionRequest(new string('x', 301)));
            (await GetDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{later.Id}")).Status.Should().Be(LiveSessionStatus.Scheduled, "a reason that is too long cancels nothing");

            var cancelled = await PostDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{later.Id}/cancel", new CancelLiveSessionRequest("School trip"));
            cancelled.Status.Should().Be(LiveSessionStatus.Cancelled);
            cancelled.CancelReason.Should().Be("School trip");
            (await GetDataAsync<List<LiveSessionDto>>(teacher, "/api/v1/online-classes?scope=past")).Should().Contain(c => c.Id == later.Id);
            (await GetDataAsync<List<LiveSessionDto>>(teacher, "/api/v1/online-classes")).Should().NotContain(c => c.Id == later.Id);

            var now = await PostDataAsync<LiveSessionDto>(teacher, "/api/v1/online-classes",
                new ScheduleOnlineClassRequest(SectionId: maths10A.SectionId, SubjectId: maths10A.SubjectId), HttpStatusCode.Created);
            factory.Video.Configured = false;
            try
            {
                await ExpectErrorAsync(teacher, $"/api/v1/online-classes/{now.Id}/join", (HttpStatusCode)503, "VIDEO_NOT_CONFIGURED");
                (await GetDataAsync<VideoStatusDto>(teacher, "/api/v1/video/status")).Configured.Should().BeFalse();
            }
            finally
            {
                factory.Video.Configured = true;
            }
            (await GetDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{now.Id}")).Status.Should().Be(LiveSessionStatus.Scheduled);
            await PostDataAsync<LiveSessionDto>(teacher, $"/api/v1/online-classes/{now.Id}/cancel");
        }
        finally
        {
            await SwitchAsync("ONLINE_CLASSES", false);
        }
    }

    private async Task<HttpResponseMessage> WebhookAsync(string type, string room, string? identity, string signature = FakeVideoProvider.GoodSignature)
    {
        var body = JsonSerializer.Serialize(identity is null
            ? (object)new { @event = type, room = new { name = room } }
            : new { @event = type, room = new { name = room }, participant = new { identity } });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/video/webhooks/livekit")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/webhook+json")
        };
        request.Headers.TryAddWithoutValidation("Authorization", signature);
        return await factory.CreateClient().SendAsync(request);
    }

    private async Task SwitchAsync(string module, bool on)
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = (await GetDataAsync<List<TenantSummaryDto>>(superAdmin, "/api/v1/super-admin/tenants")).Single(t => t.Code == "CLASSDESK");
        var res = await superAdmin.PutAsJsonAsync($"/api/v1/super-admin/tenants/{school.Id}/modules",
            new UpdateInstituteModulesRequest(new Dictionary<string, bool> { [module] = on }));
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
    }

    private static async Task ExpectErrorAsync(HttpClient client, string url, HttpStatusCode status, string code, object? body = null)
    {
        var res = body is null ? await client.PostAsync(url, null) : await client.PostAsJsonAsync(url, body);
        var text = await res.Content.ReadAsStringAsync();
        res.StatusCode.Should().Be(status, text);
        JsonSerializer.Deserialize<ApiResponse<object>>(text, JsonOpts)!.Errors.Should().Contain(e => e.Code == code, text);
    }

    private static async Task<T> PostDataAsync<T>(HttpClient client, string url, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var res = body is null ? await client.PostAsync(url, null) : await client.PostAsJsonAsync(url, body);
        res.StatusCode.Should().Be(expected, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<ApiResponse<T>>(JsonOpts))!.Data!;
    }

    private static async Task<T> GetDataAsync<T>(HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<ApiResponse<T>>(JsonOpts))!.Data!;
    }

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, DatabaseSeeder.DemoPassword));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK, email);
        var token = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts))!.Data!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
