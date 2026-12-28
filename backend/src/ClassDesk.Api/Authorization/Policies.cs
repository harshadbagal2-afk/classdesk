using ClassDesk.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace ClassDesk.Api.Authorization;

public static class Policies
{
    public const string SuperAdminOnly = "SuperAdminOnly";
    public const string AdminOnly = "AdminOnly";
    public const string AdminOrAccountant = "AdminOrAccountant";
    public const string TeacherOrAdmin = "TeacherOrAdmin";
    public const string StudentOrAdmin = "StudentOrAdmin";
    public const string ParentOrAdmin = "ParentOrAdmin";
    public const string StaffOnly = "StaffOnly";

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(SuperAdminOnly, p => p.RequireRole(RoleCodes.SuperAdmin));
        options.AddPolicy(AdminOnly, p => p.RequireRole(RoleCodes.SuperAdmin, RoleCodes.Admin));
        options.AddPolicy(AdminOrAccountant, p => p.RequireRole(RoleCodes.SuperAdmin, RoleCodes.Admin, RoleCodes.Accountant));
        options.AddPolicy(TeacherOrAdmin, p => p.RequireRole(RoleCodes.SuperAdmin, RoleCodes.Admin, RoleCodes.Teacher));
        options.AddPolicy(StudentOrAdmin, p => p.RequireRole(RoleCodes.SuperAdmin, RoleCodes.Admin, RoleCodes.Student));
        options.AddPolicy(ParentOrAdmin, p => p.RequireRole(RoleCodes.SuperAdmin, RoleCodes.Admin, RoleCodes.Parent));
        options.AddPolicy(StaffOnly, p => p.RequireRole(RoleCodes.SuperAdmin, RoleCodes.Admin, RoleCodes.Accountant, RoleCodes.Teacher));
    }
}
