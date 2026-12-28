using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Dashboard;
using ClassDesk.Application.Features.Mobile;
using ClassDesk.Application.Features.Modules;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.SuperAdmin;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

/// <summary>The platform owner switches features on or off per institute; the institute's website, app and API follow.</summary>
public sealed class InstituteModulesIntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Existing_Features_Stay_On_And_Paid_Video_Features_Start_Off()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = await TenantAsync(superAdmin, "CLASSDESK");

        var switches = await GetDataAsync<List<InstituteModuleDto>>(superAdmin, $"/api/v1/super-admin/tenants/{school.Id}/modules");

        switches.Should().HaveCount(11);
        switches.Where(m => m.Code is "PARENT_MEETINGS" or "ONLINE_CLASSES").Should().OnlyContain(m => !m.IsEnabled && !m.OnByDefault);
        switches.Where(m => m.Code is not ("PARENT_MEETINGS" or "ONLINE_CLASSES")).Should().OnlyContain(m => m.IsEnabled);
        switches.Single(m => m.Code == "FEES").Name.Should().Be("Fees and payments");

        var admin = await SignInAsync("admin@classdesk.school");
        var me = await GetDataAsync<UserSummaryDto>(admin, "/api/v1/auth/me");
        me.EnabledModules.Should().Contain(["FEES", "ATTENDANCE", "EXAMS"]).And.NotContain(["ONLINE_CLASSES", "PARENT_MEETINGS"]);
        school.EnabledModules.Should().BeEquivalentTo(me.EnabledModules);
    }

    [Fact]
    public async Task A_Switched_Off_Feature_Is_Refused_With_A_Plain_Reason_Until_Switched_Back_On()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = await TenantAsync(superAdmin, "CLASSDESK");
        var admin = await SignInAsync("admin@classdesk.school");
        var parent = await SignInAsync("parent1@classdesk.school");
        var child = (await GetDataAsync<List<ParentChildDto>>(parent, "/api/v1/parent/children")).First();
        var otherInstitute = await SignInAsync("admin@brightminds.school");

        var saved = await PutModulesAsync(superAdmin, school.Id, new() { ["FEES"] = false });
        saved.Single(m => m.Code == "FEES").IsEnabled.Should().BeFalse();

        foreach (var (client, url) in new[] { (admin, "/api/v1/fees/heads"), (parent, $"/api/v1/parent/children/{child.StudentId}/fees") })
        {
            var res = await client.GetAsync(url);
            res.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            var body = (await res.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOpts))!;
            body.Message.Should().Be("The Fees and payments feature is turned off for this institute.");
            body.Errors.Should().ContainSingle(e => e.Code == "MODULE_DISABLED");
        }

        // The rest of the institute, and other institutes, carry on as before.
        (await admin.GetAsync("/api/v1/notices/my")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await parent.GetAsync($"/api/v1/parent/children/{child.StudentId}/attendance")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await otherInstitute.GetAsync("/api/v1/fees/heads")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetDataAsync<UserSummaryDto>(admin, "/api/v1/auth/me")).EnabledModules.Should().NotContain("FEES").And.Contain("ATTENDANCE");

        await PutModulesAsync(superAdmin, school.Id, new() { ["FEES"] = true });
        (await admin.GetAsync("/api/v1/fees/heads")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetDataAsync<UserSummaryDto>(admin, "/api/v1/auth/me")).EnabledModules.Should().Contain("FEES");
    }

    [Fact]
    public async Task Switching_On_A_Paid_Feature_Shows_It_To_That_Institute_Only()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var coaching = await TenantAsync(superAdmin, "BRIGHT");

        await PutModulesAsync(superAdmin, coaching.Id, new() { ["ONLINE_CLASSES"] = true });

        (await GetDataAsync<UserSummaryDto>(await SignInAsync("admin@brightminds.school"), "/api/v1/auth/me"))
            .EnabledModules.Should().Contain("ONLINE_CLASSES");
        (await GetDataAsync<UserSummaryDto>(await SignInAsync("admin@classdesk.school"), "/api/v1/auth/me"))
            .EnabledModules.Should().NotContain("ONLINE_CLASSES");
        (await TenantAsync(superAdmin, "BRIGHT")).EnabledModules.Should().Contain("ONLINE_CLASSES");
    }

    [Fact]
    public async Task Super_Admin_Working_Inside_An_Institute_Gets_That_Institutes_Features()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = await TenantAsync(superAdmin, "CLASSDESK");

        (await GetDataAsync<UserSummaryDto>(superAdmin, "/api/v1/auth/me")).EnabledModules.Should().BeNull();

        var inside = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        inside.Headers.Add("X-Tenant-Id", school.Id.ToString());
        var res = await superAdmin.SendAsync(inside);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await res.Content.ReadFromJsonAsync<ApiResponse<UserSummaryDto>>(JsonOpts))!.Data!.EnabledModules.Should().Contain("FEES");
    }

    [Fact]
    public async Task Only_The_Super_Admin_Can_Change_Features_And_Unknown_Ones_Are_Refused()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = await TenantAsync(superAdmin, "CLASSDESK");
        var admin = await SignInAsync("admin@classdesk.school");

        var byAdmin = await admin.PutAsJsonAsync($"/api/v1/super-admin/tenants/{school.Id}/modules",
            new UpdateInstituteModulesRequest(new Dictionary<string, bool> { ["FEES"] = false }));
        byAdmin.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var unknown = await superAdmin.PutAsJsonAsync($"/api/v1/super-admin/tenants/{school.Id}/modules",
            new UpdateInstituteModulesRequest(new Dictionary<string, bool> { ["TRANSPORT"] = true }));
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await unknown.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOpts))!.Message
            .Should().Be("'TRANSPORT' is not a feature that can be turned on or off.");

        (await GetDataAsync<UserSummaryDto>(admin, "/api/v1/auth/me")).EnabledModules.Should().Contain("FEES");
    }

    [Fact]
    public async Task Badges_And_Search_Leave_Out_A_Switched_Off_Feature()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = await TenantAsync(superAdmin, "CLASSDESK");
        var admin = await SignInAsync("admin@classdesk.school");

        (await GetDataAsync<PendingApprovalsCountDto>(admin, "/api/v1/dashboard/pending-approvals-count")).PendingDiscounts.Should().BeGreaterThanOrEqualTo(1);
        (await GetDataAsync<GlobalSearchResultDto>(admin, "/api/v1/dashboard/search?q=INV-2026")).Invoices.Should().NotBeEmpty();

        await PutModulesAsync(superAdmin, school.Id, new() { ["FEES"] = false });
        try
        {
            var badge = await GetDataAsync<PendingApprovalsCountDto>(admin, "/api/v1/dashboard/pending-approvals-count");
            badge.PendingDiscounts.Should().Be(0);
            badge.PendingRefunds.Should().Be(0);
            badge.Total.Should().Be(badge.PendingExams + badge.PendingLeaves);
            (await GetDataAsync<MobileHomeResponse>(admin, "/api/v1/mobile/home")).Admin!.PendingApprovals.PendingDiscounts.Should().Be(0);
            (await GetDataAsync<GlobalSearchResultDto>(admin, "/api/v1/dashboard/search?q=INV-2026")).Invoices.Should().BeEmpty();
        }
        finally
        {
            await PutModulesAsync(superAdmin, school.Id, new() { ["FEES"] = true });
        }
    }

    [Fact]
    public async Task Exam_Types_Stay_Available_While_Marks_Or_Online_Exams_Is_On()
    {
        var superAdmin = await SignInAsync("superadmin@classdesk.school");
        var school = await TenantAsync(superAdmin, "CLASSDESK");
        var admin = await SignInAsync("admin@classdesk.school");

        await PutModulesAsync(superAdmin, school.Id, new() { ["MARKS"] = false });
        try
        {
            // Online exams still need the exam types; the rest of marks is closed.
            (await admin.GetAsync("/api/v1/marks/exam-types")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.GetAsync("/api/v1/marks/grade-scale")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            await PutModulesAsync(superAdmin, school.Id, new() { ["EXAMS"] = false });
            var res = await admin.GetAsync("/api/v1/marks/exam-types");
            res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await res.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOpts))!.Message
                .Should().Be("The Marks and results feature is turned off for this institute.");
        }
        finally
        {
            await PutModulesAsync(superAdmin, school.Id, new() { ["MARKS"] = true, ["EXAMS"] = true });
        }
    }

    private async Task<List<InstituteModuleDto>> PutModulesAsync(HttpClient superAdmin, Guid tenantId, Dictionary<string, bool> switches)
    {
        var res = await superAdmin.PutAsJsonAsync($"/api/v1/super-admin/tenants/{tenantId}/modules", new UpdateInstituteModulesRequest(switches));
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<ApiResponse<List<InstituteModuleDto>>>(JsonOpts))!.Data!;
    }

    private static async Task<TenantSummaryDto> TenantAsync(HttpClient superAdmin, string code) =>
        (await GetDataAsync<List<TenantSummaryDto>>(superAdmin, "/api/v1/super-admin/tenants")).Single(t => t.Code == code);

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
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts))!.Data!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
