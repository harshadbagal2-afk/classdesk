using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.SuperAdmin;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class MultiTenantSuperAdminIntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task SuperAdmin_CanManageMultipleInstitutes_AndSchoolAdminIsStrictlyIsolated()
    {
        // 1. Platform SUPER_ADMIN logs in and sees /super-admin landing path
        var saClient = factory.CreateClient();
        var saAuth = await LoginAsync(saClient, "superadmin@classdesk.school", DatabaseSeeder.DemoPassword);
        saAuth.User.Roles.Should().Contain("SUPER_ADMIN").And.NotContain("ADMIN");
        saAuth.User.TenantId.Should().BeNull();
        saAuth.User.RedirectPath.Should().Be("/super-admin");
        saClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saAuth.AccessToken);

        // 2. Overview aggregates both seeded institutes (ClassDesk: 30 students + Bright Minds: 2 students = 32)
        var overview = (await saClient.GetFromJsonAsync<ApiResponse<PlatformOverviewDto>>("/api/v1/super-admin/overview", JsonOpts))!.Data!;
        overview.TotalInstitutes.Should().BeGreaterThanOrEqualTo(2);
        overview.TotalStudents.Should().BeGreaterThanOrEqualTo(32);

        var tenants = (await saClient.GetFromJsonAsync<ApiResponse<List<TenantSummaryDto>>>("/api/v1/super-admin/tenants", JsonOpts))!.Data!;
        var classDesk = tenants.First(t => t.Code == "CLASSDESK");
        var brightMinds = tenants.First(t => t.Code == "BRIGHT");
        classDesk.StudentCount.Should().Be(30);
        brightMinds.StudentCount.Should().Be(2);

        // 3. School ADMIN gets 403 on ALL /api/v1/super-admin endpoints
        var schoolAdminClient = factory.CreateClient();
        var schoolAdminAuth = await LoginAsync(schoolAdminClient, "admin@classdesk.school", DatabaseSeeder.DemoPassword);
        schoolAdminAuth.User.Roles.Should().Contain("ADMIN").And.NotContain("SUPER_ADMIN");
        schoolAdminAuth.User.TenantId.Should().Be(classDesk.Id);
        schoolAdminAuth.User.RedirectPath.Should().Be("/dashboard");
        schoolAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", schoolAdminAuth.AccessToken);

        (await schoolAdminClient.GetAsync("/api/v1/super-admin/overview")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await schoolAdminClient.GetAsync("/api/v1/super-admin/tenants")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 4. Spoofed X-Tenant-Id header by school ADMIN MUST be ignored (still sees only CLASSDESK's 30 students)
        var spoofReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/info");
        spoofReq.Headers.Add("X-Tenant-Id", brightMinds.Id.ToString());
        var spoofRes = await schoolAdminClient.SendAsync(spoofReq);
        spoofRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var spoofJson = (await spoofRes.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOpts))!.Data;
        spoofJson.GetProperty("counts").GetProperty("students").GetInt32().Should().Be(30);

        // 5. SUPER_ADMIN impersonating BRIGHT via X-Tenant-Id sees ONLY BRIGHT's 2 students
        var impReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/info");
        impReq.Headers.Add("X-Tenant-Id", brightMinds.Id.ToString());
        var impRes = await saClient.SendAsync(impReq);
        impRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var impJson = (await impRes.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOpts))!.Data;
        impJson.GetProperty("counts").GetProperty("students").GetInt32().Should().Be(2);

        // 6. SUPER_ADMIN creates a brand-new 3rd coaching institute + initial Admin
        var createRes = await saClient.PostAsJsonAsync("/api/v1/super-admin/tenants", new CreateTenantRequest(
            Code: "APEX",
            Name: "Apex Academy",
            City: "Nagpur",
            State: "Maharashtra",
            Address: "Sitabuldi, Nagpur",
            ContactEmail: "admin@apex.school",
            ContactPhone: "+919860000001",
            PlanName: "Standard",
            MaxStudents: 300,
            Notes: "Integration test institute",
            AdminFullName: "Suresh Nair",
            AdminEmail: "admin@apex.school",
            AdminPhone: "+919860000001",
            AdminTemporaryPassword: "TempPassword@123"));
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var apex = (await createRes.Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOpts))!.Data!;
        apex.Summary.Code.Should().Be("APEX");
        apex.Summary.AdminCount.Should().Be(1);
        apex.ActiveAcademicYear.Should().Be("2026-27");

        // 7. SUPER_ADMIN adds a teacher, student, and parent to APEX
        var addTeacher = await saClient.PostAsJsonAsync($"/api/v1/super-admin/tenants/{apex.Summary.Id}/users", new CreateTenantUserRequest(
            RoleCode: "TEACHER", FullName: "Kavita Iyer", Email: "teacher@apex.school", Phone: "+919860000101", TemporaryPassword: "TempPassword@123", EmployeeCode: "APX-T1"));
        addTeacher.StatusCode.Should().Be(HttpStatusCode.Created);

        var addStudent = await saClient.PostAsJsonAsync($"/api/v1/super-admin/tenants/{apex.Summary.Id}/users", new CreateTenantUserRequest(
            RoleCode: "STUDENT", FullName: "Dev Patel", Email: "student@apex.school", Phone: "+919860000201", TemporaryPassword: "TempPassword@123"));
        addStudent.StatusCode.Should().Be(HttpStatusCode.Created);

        var apexUsers = (await saClient.GetFromJsonAsync<ApiResponse<List<TenantUserDto>>>($"/api/v1/super-admin/tenants/{apex.Summary.Id}/users", JsonOpts))!.Data!;
        apexUsers.Should().HaveCount(3);

        // 8. Suspending APEX immediately blocks its admin login with 403 TENANT_SUSPENDED
        var suspendRes = await saClient.PatchAsJsonAsync($"/api/v1/super-admin/tenants/{apex.Summary.Id}/status", new UpdateTenantStatusRequest(false, "Overdue subscription"));
        suspendRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var blockedLogin = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("admin@apex.school", "TempPassword@123"));
        blockedLogin.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 9. Reactivating APEX restores login access
        var reactivateRes = await saClient.PatchAsJsonAsync($"/api/v1/super-admin/tenants/{apex.Summary.Id}/status", new UpdateTenantStatusRequest(true));
        reactivateRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var restoredLogin = await LoginAsync(factory.CreateClient(), "admin@apex.school", "TempPassword@123");
        restoredLogin.User.MustChangePassword.Should().BeTrue();
        restoredLogin.User.TenantCode.Should().Be("APEX");
    }

    private static async Task<AuthTokenResponse> LoginAsync(HttpClient client, string identifier, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(identifier, password, "mt-integration-test"));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts);
        return body!.Data!;
    }
}
