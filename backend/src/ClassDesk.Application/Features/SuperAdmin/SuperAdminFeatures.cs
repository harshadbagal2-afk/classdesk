using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Platform;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.SuperAdmin;

public sealed record PlatformOverviewDto(
    int TotalInstitutes,
    int ActiveInstitutes,
    int SuspendedInstitutes,
    int TotalAdmins,
    int TotalAccountants,
    int TotalTeachers,
    int TotalStudents,
    int TotalParents,
    int TotalClasses,
    long TotalFeesCollectedMinor,
    long TotalFeesPendingMinor,
    int SchoolCount = 0,
    int CoachingCount = 0);

public sealed record TenantSummaryDto(
    Guid Id,
    string Code,
    string Name,
    InstituteType InstituteType,
    string? City,
    string? State,
    string? Address,
    string? ContactEmail,
    string? ContactPhone,
    string PlanName,
    int MaxStudents,
    bool IsActive,
    string? Notes,
    DateTime CreatedAtUtc,
    int AdminCount,
    int AccountantCount,
    int TeacherCount,
    int StudentCount,
    int ParentCount,
    int ClassCount,
    int SectionCount,
    long FeesCollectedMinor,
    long FeesPendingMinor,
    // Features switched on for this institute (InstituteModules codes).
    IReadOnlyList<string>? EnabledModules = null);

public sealed record TenantClassOverviewDto(
    Guid ClassRoomId,
    string ClassName,
    int SortOrder,
    IReadOnlyList<TenantSectionOverviewDto> Sections);

public sealed record TenantSectionOverviewDto(
    Guid SectionId,
    string Name,
    int Capacity,
    string? ClassTeacherName,
    int StudentCount);

public sealed record TenantDetailDto(
    TenantSummaryDto Summary,
    string? ActiveAcademicYear,
    Guid? ActiveAcademicYearId,
    IReadOnlyList<TenantClassOverviewDto> Classes);

public sealed record CreateTenantRequest(
    string Code,
    string Name,
    string? City,
    string? State,
    string? Address,
    string? ContactEmail,
    string? ContactPhone,
    string PlanName,
    int MaxStudents,
    string? Notes,
    string AdminFullName,
    string AdminEmail,
    string? AdminPhone,
    string AdminTemporaryPassword,
    string? AcademicYearName = "2026-27",
    InstituteType InstituteType = InstituteType.School);

public sealed record UpdateTenantRequest(
    string Name,
    string? City,
    string? State,
    string? Address,
    string? ContactEmail,
    string? ContactPhone,
    string PlanName,
    int MaxStudents,
    string? Notes,
    InstituteType? InstituteType = null);

public sealed record UpdateTenantStatusRequest(bool IsActive, string? Reason = null);

public sealed record TenantUserDto(
    Guid Id,
    Guid? TenantId,
    string FullName,
    string? Email,
    string? Phone,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool MustChangePassword,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc,
    string? ProfileCode,
    string? ClassSectionLabel,
    IReadOnlyList<string> LinkedChildren);

public sealed record CreateTenantUserRequest(
    string RoleCode,
    string FullName,
    string? Email,
    string? Phone,
    string TemporaryPassword,
    string? EmployeeCode = null,
    string? Qualification = null,
    string? AdmissionNumber = null,
    Guid? SectionId = null,
    string? RollNumber = null,
    string? Occupation = null,
    string? Relation = null,
    IReadOnlyList<Guid>? LinkedStudentIds = null);

public sealed record UpdateTenantUserStatusRequest(bool IsActive);

public sealed record ResetTenantUserPasswordRequest(string TemporaryPassword, bool MustChangePassword = true);

public interface ISuperAdminService
{
    Task<PlatformOverviewDto> GetOverviewAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TenantSummaryDto>> GetTenantsAsync(string? search = null, bool? isActive = null, CancellationToken ct = default);
    Task<TenantDetailDto> GetTenantDetailAsync(Guid tenantId, CancellationToken ct = default);
    Task<TenantDetailDto> CreateTenantAsync(CreateTenantRequest request, CancellationToken ct = default);
    Task<TenantSummaryDto> UpdateTenantAsync(Guid tenantId, UpdateTenantRequest request, CancellationToken ct = default);
    Task<TenantSummaryDto> SetTenantStatusAsync(Guid tenantId, UpdateTenantStatusRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<TenantUserDto>> GetTenantUsersAsync(Guid tenantId, string? role = null, string? search = null, CancellationToken ct = default);
    Task<TenantUserDto> CreateTenantUserAsync(Guid tenantId, CreateTenantUserRequest request, CancellationToken ct = default);
    Task<TenantUserDto> SetUserStatusAsync(Guid userId, UpdateTenantUserStatusRequest request, CancellationToken ct = default);
    Task ResetUserPasswordAsync(Guid userId, ResetTenantUserPasswordRequest request, CancellationToken ct = default);
}

public sealed class SuperAdminService(
    IAppDbContext db,
    ICurrentUser currentUser,
    ICurrentTenant currentTenant,
    IPasswordHasher passwordHasher,
    IDateTimeProvider clock) : ISuperAdminService
{
    private static readonly string[] AllowedTenantRoles =
    [
        RoleCodes.Admin,
        RoleCodes.Accountant,
        RoleCodes.Teacher,
        RoleCodes.Student,
        RoleCodes.Parent
    ];

    public async Task<PlatformOverviewDto> GetOverviewAsync(CancellationToken ct = default)
    {
        EnsureSuperAdmin();
        var tenants = await GetTenantsAsync(ct: ct);

        return new PlatformOverviewDto(
            TotalInstitutes: tenants.Count,
            ActiveInstitutes: tenants.Count(t => t.IsActive),
            SuspendedInstitutes: tenants.Count(t => !t.IsActive),
            TotalAdmins: tenants.Sum(t => t.AdminCount),
            TotalAccountants: tenants.Sum(t => t.AccountantCount),
            TotalTeachers: tenants.Sum(t => t.TeacherCount),
            TotalStudents: tenants.Sum(t => t.StudentCount),
            TotalParents: tenants.Sum(t => t.ParentCount),
            TotalClasses: tenants.Sum(t => t.ClassCount),
            TotalFeesCollectedMinor: tenants.Sum(t => t.FeesCollectedMinor),
            TotalFeesPendingMinor: tenants.Sum(t => t.FeesPendingMinor),
            SchoolCount: tenants.Count(t => t.InstituteType == InstituteType.School),
            CoachingCount: tenants.Count(t => t.InstituteType == InstituteType.Coaching));
    }

    public async Task<IReadOnlyList<TenantSummaryDto>> GetTenantsAsync(string? search = null, bool? isActive = null, CancellationToken ct = default)
    {
        EnsureSuperAdmin();

        var q = db.Tenants.AsNoTracking().Where(t => !t.IsDeleted);
        if (isActive.HasValue)
            q = q.Where(t => t.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            q = q.Where(t =>
                t.Name.ToLower().Contains(term) ||
                t.Code.ToLower().Contains(term) ||
                (t.City != null && t.City.ToLower().Contains(term)) ||
                (t.ContactEmail != null && t.ContactEmail.ToLower().Contains(term)));
        }

        var tenants = await q.OrderBy(t => t.Name).ToListAsync(ct);
        if (tenants.Count == 0) return [];

        var tenantIds = tenants.Select(t => t.Id).ToList();

        var rolePairs = await db.UserRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(ur => !ur.User.IsDeleted && ur.User.TenantId != null && tenantIds.Contains(ur.User.TenantId.Value))
            .Select(ur => new { TenantId = ur.User.TenantId!.Value, RoleCode = ur.Role.Code })
            .ToListAsync(ct);

        var classCounts = await db.ClassRooms
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => !c.IsDeleted && tenantIds.Contains(c.TenantId))
            .GroupBy(c => c.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var sectionCounts = await db.Sections
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s => !s.IsDeleted && tenantIds.Contains(s.TenantId))
            .GroupBy(s => s.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var invoiceRows = await db.Invoices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => tenantIds.Contains(i.TenantId) && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new { i.TenantId, i.PaidMinor, i.TotalMinor })
            .ToListAsync(ct);

        var feeAggs = invoiceRows
            .GroupBy(i => i.TenantId)
            .ToDictionary(g => g.Key, g => new { Collected = g.Sum(x => x.PaidMinor), Total = g.Sum(x => x.TotalMinor) });

        int CountRole(Guid tid, string role) =>
            rolePairs.Count(r => r.TenantId == tid && r.RoleCode == role);

        return tenants.Select(t =>
        {
            var fee = feeAggs.GetValueOrDefault(t.Id);
            var collected = fee?.Collected ?? 0L;
            var pending = fee is null ? 0L : Math.Max(0L, fee.Total - fee.Collected);
            return new TenantSummaryDto(
                Id: t.Id,
                Code: t.Code,
                Name: t.Name,
                InstituteType: t.InstituteType,
                City: t.City,
                State: t.State,
                Address: t.Address,
                ContactEmail: t.ContactEmail,
                ContactPhone: t.ContactPhone,
                PlanName: t.PlanName,
                MaxStudents: t.MaxStudents,
                IsActive: t.IsActive,
                Notes: t.Notes,
                CreatedAtUtc: t.CreatedAtUtc,
                AdminCount: CountRole(t.Id, RoleCodes.Admin),
                AccountantCount: CountRole(t.Id, RoleCodes.Accountant),
                TeacherCount: CountRole(t.Id, RoleCodes.Teacher),
                StudentCount: CountRole(t.Id, RoleCodes.Student),
                ParentCount: CountRole(t.Id, RoleCodes.Parent),
                ClassCount: classCounts.GetValueOrDefault(t.Id),
                SectionCount: sectionCounts.GetValueOrDefault(t.Id),
                FeesCollectedMinor: collected,
                FeesPendingMinor: pending,
                EnabledModules: InstituteModules.Enabled(t.ModuleSettings));
        }).ToList();
    }

    public async Task<TenantDetailDto> GetTenantDetailAsync(Guid tenantId, CancellationToken ct = default)
    {
        EnsureSuperAdmin();
        var summary = (await GetTenantsAsync(ct: ct)).FirstOrDefault(t => t.Id == tenantId)
            ?? throw new DomainException("TENANT_NOT_FOUND", "School or institute not found.", 404);

        using var scope = currentTenant.BeginScope(tenantId, bypass: false);

        var activeYear = await db.AcademicYears
            .AsNoTracking()
            .FirstOrDefaultAsync(y => y.IsActive, ct);

        var classes = await db.ClassRooms
            .AsNoTracking()
            .Include(c => c.Sections)
                .ThenInclude(s => s.ClassTeacher)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

        var enrollmentCounts = activeYear is null
            ? new Dictionary<Guid, int>()
            : await db.StudentEnrollments
                .AsNoTracking()
                .Where(e => e.AcademicYearId == activeYear.Id && e.Status == EnrollmentStatus.Active)
                .GroupBy(e => e.SectionId)
                .Select(g => new { SectionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SectionId, x => x.Count, ct);

        var classDtos = classes.Select(c => new TenantClassOverviewDto(
            c.Id,
            c.Name,
            c.SortOrder,
            c.Sections
                .Where(s => !s.IsDeleted)
                .OrderBy(s => s.Name)
                .Select(s => new TenantSectionOverviewDto(
                    s.Id,
                    s.Name,
                    s.Capacity,
                    s.ClassTeacher?.FullName,
                    enrollmentCounts.GetValueOrDefault(s.Id)))
                .ToList()))
            .ToList();

        return new TenantDetailDto(summary, activeYear?.Name, activeYear?.Id, classDtos);
    }

    public async Task<TenantDetailDto> CreateTenantAsync(CreateTenantRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();

        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (code.Length < 2 || code.Length > 20 || !code.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'))
            throw new DomainException("TENANT_INVALID_CODE", "Institute code must be 2–20 alphanumeric characters.", 400);

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainException("TENANT_NAME_REQUIRED", "Institute name is required.", 400);

        if (string.IsNullOrWhiteSpace(request.AdminFullName) || string.IsNullOrWhiteSpace(request.AdminEmail) || string.IsNullOrWhiteSpace(request.AdminTemporaryPassword))
            throw new DomainException("TENANT_ADMIN_REQUIRED", "Initial Admin name, email, and temporary password are required.", 400);

        if (request.AdminTemporaryPassword.Length < 8)
            throw new DomainException("WEAK_PASSWORD", "Temporary password must be at least 8 characters long.", 400);

        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Code == code && !t.IsDeleted, ct))
            throw new DomainException("TENANT_CODE_EXISTS", $"An institute with code '{code}' already exists.", 409);

        var adminEmail = request.AdminEmail.Trim().ToLowerInvariant();
        var adminPhone = NormalizePhone(request.AdminPhone);

        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == adminEmail && !u.IsDeleted, ct))
            throw new DomainException("USER_EMAIL_EXISTS", $"The email '{adminEmail}' is already registered.", 409);

        if (adminPhone is not null && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == adminPhone && !u.IsDeleted, ct))
            throw new DomainException("USER_PHONE_EXISTS", $"The phone number '{adminPhone}' is already registered.", 409);

        var adminRole = await db.Roles.FirstOrDefaultAsync(r => r.Code == RoleCodes.Admin, ct)
            ?? throw new DomainException("ROLE_NOT_FOUND", "ADMIN role not configured.", 500);

        var now = clock.UtcNow;
        var tenant = new Tenant
        {
            Code = code,
            Name = request.Name.Trim(),
            InstituteType = request.InstituteType,
            City = request.City?.Trim(),
            State = request.State?.Trim(),
            Address = request.Address?.Trim(),
            ContactEmail = string.IsNullOrWhiteSpace(request.ContactEmail) ? adminEmail : request.ContactEmail.Trim().ToLowerInvariant(),
            ContactPhone = string.IsNullOrWhiteSpace(request.ContactPhone) ? adminPhone : NormalizePhone(request.ContactPhone),
            PlanName = string.IsNullOrWhiteSpace(request.PlanName) ? "Standard" : request.PlanName.Trim(),
            MaxStudents = request.MaxStudents <= 0 ? 500 : request.MaxStudents,
            IsActive = true,
            Notes = request.Notes?.Trim()
        };
        db.Tenants.Add(tenant);

        using (currentTenant.BeginScope(tenant.Id, bypass: false))
        {
            // Auto-provision Academic Year, Sequences, Settings, Grade Scale, Exam Types & Fee Heads
            var yearName = string.IsNullOrWhiteSpace(request.AcademicYearName) ? "2026-27" : request.AcademicYearName.Trim();
            var year = new AcademicYear
            {
                TenantId = tenant.Id,
                Name = yearName,
                StartDate = new DateOnly(now.Year, 4, 1),
                EndDate = new DateOnly(now.Year + 1, 3, 31),
                IsActive = true
            };
            db.AcademicYears.Add(year);

            db.NumberSequences.AddRange(
                new NumberSequence { TenantId = tenant.Id, Key = "INVOICE", Prefix = $"{code}-INV-", NextValue = 1001 },
                new NumberSequence { TenantId = tenant.Id, Key = "RECEIPT", Prefix = $"{code}-RCP-", NextValue = 1001 },
                new NumberSequence { TenantId = tenant.Id, Key = "ADMISSION", Prefix = $"{code}-ADM-", NextValue = 1001 });

            var profileJson = global::System.Text.Json.JsonSerializer.Serialize(new
            {
                name = tenant.Name,
                city = tenant.City ?? "",
                state = tenant.State ?? "",
                country = "India",
                currency = "INR",
                supportedLanguages = new[] { "en", "hi", "mr" }
            });
            db.Settings.AddRange(
                new Setting { TenantId = tenant.Id, Key = "school.profile", Category = "SCHOOL", Description = "Institute branding details", ValueJson = profileJson },
                new Setting { TenantId = tenant.Id, Key = "attendance.mode", Category = "ATTENDANCE", ValueJson = "\"BOTH\"" },
                new Setting { TenantId = tenant.Id, Key = "attendance.lowThresholdPercent", Category = "ATTENDANCE", ValueJson = "75" },
                new Setting { TenantId = tenant.Id, Key = "attendance.teacherEditWindowHours", Category = "ATTENDANCE", ValueJson = "24" },
                new Setting { TenantId = tenant.Id, Key = "fees.partialPaymentEnabled", Category = "FEES", ValueJson = "true" },
                new Setting { TenantId = tenant.Id, Key = "fees.lateFinePerDayMinor", Category = "FEES", ValueJson = "5000" },
                new Setting { TenantId = tenant.Id, Key = "fees.makerCheckerDiscountThresholdMinor", Category = "FEES", ValueJson = "500000" },
                new Setting { TenantId = tenant.Id, Key = "exam.requireAdminApproval", Category = "EXAM", ValueJson = "true" });

            var scale = new GradeScale { TenantId = tenant.Id, Name = "Default Scale", IsDefault = true };
            db.GradeScales.Add(scale);
            db.GradeBands.AddRange(
                new GradeBand { GradeScaleId = scale.Id, Code = "A+", MinPercent = 90m, MaxPercent = 100m, Remark = "Outstanding", IsPassing = true },
                new GradeBand { GradeScaleId = scale.Id, Code = "A", MinPercent = 80m, MaxPercent = 89.99m, Remark = "Excellent", IsPassing = true },
                new GradeBand { GradeScaleId = scale.Id, Code = "B", MinPercent = 70m, MaxPercent = 79.99m, Remark = "Very Good", IsPassing = true },
                new GradeBand { GradeScaleId = scale.Id, Code = "C", MinPercent = 55m, MaxPercent = 69.99m, Remark = "Good", IsPassing = true },
                new GradeBand { GradeScaleId = scale.Id, Code = "D", MinPercent = 35m, MaxPercent = 54.99m, Remark = "Pass", IsPassing = true },
                new GradeBand { GradeScaleId = scale.Id, Code = "F", MinPercent = 0m, MaxPercent = 34.99m, Remark = "Needs Support", IsPassing = false });

            // Starting exam types and fee heads follow how Indian schools vs coaching classes usually work.
            // Admins can rename or add more later; nothing depends on these names.
            if (tenant.InstituteType == InstituteType.Coaching)
            {
                db.ExamTypes.AddRange(
                    new ExamType { TenantId = tenant.Id, AcademicYearId = year.Id, Name = "Weekly Test", WeightagePercent = 20m, SortOrder = 1 },
                    new ExamType { TenantId = tenant.Id, AcademicYearId = year.Id, Name = "Unit Test", WeightagePercent = 30m, SortOrder = 2 },
                    new ExamType { TenantId = tenant.Id, AcademicYearId = year.Id, Name = "Mock Test", WeightagePercent = 50m, SortOrder = 3 });

                db.FeeHeads.AddRange(
                    new FeeHead { TenantId = tenant.Id, Code = "TUITION", Name = "Course Fee", IsRecurring = true },
                    new FeeHead { TenantId = tenant.Id, Code = "ADMISSION", Name = "Registration Fee", IsRecurring = false },
                    new FeeHead { TenantId = tenant.Id, Code = "MATERIAL", Name = "Study Material Fee", IsRecurring = false },
                    new FeeHead { TenantId = tenant.Id, Code = "TESTSERIES", Name = "Test Series Fee", IsRecurring = false });
            }
            else
            {
                db.ExamTypes.AddRange(
                    new ExamType { TenantId = tenant.Id, AcademicYearId = year.Id, Name = "Unit Test", WeightagePercent = 20m, SortOrder = 1 },
                    new ExamType { TenantId = tenant.Id, AcademicYearId = year.Id, Name = "Mid-Term", WeightagePercent = 30m, SortOrder = 2 },
                    new ExamType { TenantId = tenant.Id, AcademicYearId = year.Id, Name = "Final", WeightagePercent = 50m, SortOrder = 3 });

                db.FeeHeads.AddRange(
                    new FeeHead { TenantId = tenant.Id, Code = "TUITION", Name = "Tuition Fee", IsRecurring = true },
                    new FeeHead { TenantId = tenant.Id, Code = "ADMISSION", Name = "Admission Fee", IsRecurring = false },
                    new FeeHead { TenantId = tenant.Id, Code = "EXAM", Name = "Exam Fee", IsRecurring = true },
                    new FeeHead { TenantId = tenant.Id, Code = "LAB", Name = "Lab Fee", IsRecurring = true },
                    new FeeHead { TenantId = tenant.Id, Code = "LIBRARY", Name = "Library Fee", IsRecurring = true },
                    new FeeHead { TenantId = tenant.Id, Code = "TRANSPORT", Name = "Transport Fee", IsRecurring = true });
            }

            var adminUser = new User
            {
                TenantId = tenant.Id,
                FullName = request.AdminFullName.Trim(),
                Email = adminEmail,
                Phone = adminPhone,
                PasswordHash = passwordHasher.Hash(request.AdminTemporaryPassword),
                MustChangePassword = true,
                IsActive = true,
                PreferredLanguage = "en"
            };
            adminUser.UserRoles.Add(new UserRole { UserId = adminUser.Id, RoleId = adminRole.Id, AssignedAtUtc = now });
            db.Users.Add(adminUser);

            AddAuditLog(tenant.Id, "TENANT_CREATED", nameof(Tenant), tenant.Id.ToString(), null,
                new { tenant.Code, tenant.Name, tenant.InstituteType, tenant.PlanName, tenant.MaxStudents, AdminEmail = adminEmail });

            await db.SaveChangesAsync(ct);
        }

        return await GetTenantDetailAsync(tenant.Id, ct);
    }

    public async Task<TenantSummaryDto> UpdateTenantAsync(Guid tenantId, UpdateTenantRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && !t.IsDeleted, ct)
            ?? throw new DomainException("TENANT_NOT_FOUND", "School or institute not found.", 404);

        var oldState = new { tenant.Name, tenant.InstituteType, tenant.City, tenant.State, tenant.PlanName, tenant.MaxStudents };

        tenant.Name = request.Name.Trim();
        if (request.InstituteType.HasValue) tenant.InstituteType = request.InstituteType.Value;
        tenant.City = request.City?.Trim();
        tenant.State = request.State?.Trim();
        tenant.Address = request.Address?.Trim();
        tenant.ContactEmail = request.ContactEmail?.Trim().ToLowerInvariant();
        tenant.ContactPhone = NormalizePhone(request.ContactPhone);
        tenant.PlanName = string.IsNullOrWhiteSpace(request.PlanName) ? tenant.PlanName : request.PlanName.Trim();
        tenant.MaxStudents = request.MaxStudents <= 0 ? tenant.MaxStudents : request.MaxStudents;
        tenant.Notes = request.Notes?.Trim();

        AddAuditLog(tenant.Id, "TENANT_UPDATED", nameof(Tenant), tenant.Id.ToString(), oldState,
            new { tenant.Name, tenant.InstituteType, tenant.City, tenant.State, tenant.PlanName, tenant.MaxStudents });

        await db.SaveChangesAsync(ct);
        return (await GetTenantsAsync(ct: ct)).First(t => t.Id == tenantId);
    }

    public async Task<TenantSummaryDto> SetTenantStatusAsync(Guid tenantId, UpdateTenantStatusRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && !t.IsDeleted, ct)
            ?? throw new DomainException("TENANT_NOT_FOUND", "School or institute not found.", 404);

        var oldActive = tenant.IsActive;
        tenant.IsActive = request.IsActive;

        // If suspending an institute, revoke all refresh tokens belonging to its users immediately
        if (!request.IsActive)
        {
            var now = clock.UtcNow;
            var activeTokens = await db.RefreshTokens
                .IgnoreQueryFilters()
                .Where(rt => rt.RevokedAtUtc == null && rt.User.TenantId == tenantId)
                .ToListAsync(ct);
            foreach (var rt in activeTokens)
            {
                rt.RevokedAtUtc = now;
                rt.RevokedReason = "TENANT_SUSPENDED";
            }
        }

        AddAuditLog(tenant.Id, "TENANT_STATUS_CHANGED", nameof(Tenant), tenant.Id.ToString(),
            new { isActive = oldActive }, new { isActive = tenant.IsActive, request.Reason });

        await db.SaveChangesAsync(ct);
        return (await GetTenantsAsync(ct: ct)).First(t => t.Id == tenantId);
    }

    public async Task<IReadOnlyList<TenantUserDto>> GetTenantUsersAsync(Guid tenantId, string? role = null, string? search = null, CancellationToken ct = default)
    {
        EnsureSuperAdmin();

        if (!await db.Tenants.AnyAsync(t => t.Id == tenantId && !t.IsDeleted, ct))
            throw new DomainException("TENANT_NOT_FOUND", "School or institute not found.", 404);

        var query = db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .Include(u => u.TeacherProfile)
            .Include(u => u.StudentProfile)
                .ThenInclude(s => s!.Enrollments)
                    .ThenInclude(e => e.ClassRoom)
            .Include(u => u.StudentProfile)
                .ThenInclude(s => s!.Enrollments)
                    .ThenInclude(e => e.Section)
            .Include(u => u.ParentProfile)
                .ThenInclude(p => p!.Children)
                    .ThenInclude(ps => ps.Student)
            .Where(u => !u.IsDeleted && u.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleCode = role.Trim().ToUpperInvariant();
            query = query.Where(u => u.UserRoles.Any(ur => ur.Role.Code == roleCode));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(term) ||
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                (u.Phone != null && u.Phone.ToLower().Contains(term)));
        }

        var users = await query.OrderBy(u => u.FullName).ToListAsync(ct);

        return users.Select(MapTenantUser).ToList();
    }

    public async Task<TenantUserDto> CreateTenantUserAsync(Guid tenantId, CreateTenantUserRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && !t.IsDeleted, ct)
            ?? throw new DomainException("TENANT_NOT_FOUND", "School or institute not found.", 404);

        var roleCode = (request.RoleCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!AllowedTenantRoles.Contains(roleCode))
            throw new DomainException("INVALID_ROLE", $"Role must be one of: {string.Join(", ", AllowedTenantRoles)}.", 400);

        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new DomainException("NAME_REQUIRED", "Full name is required.", 400);

        if (string.IsNullOrWhiteSpace(request.TemporaryPassword) || request.TemporaryPassword.Length < 8)
            throw new DomainException("WEAK_PASSWORD", "Temporary password must be at least 8 characters long.", 400);

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
        var phone = NormalizePhone(request.Phone);
        if (email is null && phone is null)
            throw new DomainException("CONTACT_REQUIRED", "Provide at least an email or phone number.", 400);

        if (email is not null && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email && !u.IsDeleted, ct))
            throw new DomainException("USER_EMAIL_EXISTS", "A user with this email already exists on the platform.", 409);

        if (phone is not null && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == phone && !u.IsDeleted, ct))
            throw new DomainException("USER_PHONE_EXISTS", "A user with this phone number already exists on the platform.", 409);

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == roleCode, ct)
            ?? throw new DomainException("ROLE_NOT_FOUND", "Requested role does not exist.", 400);

        var now = clock.UtcNow;
        User createdUser;

        using (currentTenant.BeginScope(tenantId, bypass: false))
        {
            createdUser = new User
            {
                TenantId = tenantId,
                FullName = request.FullName.Trim(),
                Email = email,
                Phone = phone,
                PasswordHash = passwordHasher.Hash(request.TemporaryPassword),
                MustChangePassword = true,
                IsActive = true,
                PreferredLanguage = "en"
            };
            createdUser.UserRoles.Add(new UserRole { UserId = createdUser.Id, RoleId = role.Id, AssignedAtUtc = now });
            db.Users.Add(createdUser);

            if (roleCode == RoleCodes.Teacher)
            {
                var empCode = string.IsNullOrWhiteSpace(request.EmployeeCode)
                    ? $"{tenant.Code}-T-{Random.Shared.Next(100, 9999)}"
                    : request.EmployeeCode.Trim().ToUpperInvariant();
                if (await db.Teachers.AnyAsync(t => t.EmployeeCode == empCode, ct))
                    throw new DomainException("DUPLICATE_EMPLOYEE_CODE", $"Employee code '{empCode}' already exists in this institute.", 409);

                var teacher = new Teacher
                {
                    TenantId = tenantId,
                    UserId = createdUser.Id,
                    EmployeeCode = empCode,
                    FullName = createdUser.FullName,
                    Qualification = request.Qualification?.Trim(),
                    JoinedOn = DateOnly.FromDateTime(now),
                    IsActive = true
                };
                db.Teachers.Add(teacher);
                createdUser.TeacherProfile = teacher;
            }
            else if (roleCode == RoleCodes.Student)
            {
                var admNo = string.IsNullOrWhiteSpace(request.AdmissionNumber)
                    ? await NextSequenceAsync("ADMISSION", $"{tenant.Code}-ADM-", ct)
                    : request.AdmissionNumber.Trim().ToUpperInvariant();
                if (await db.Students.AnyAsync(s => s.AdmissionNumber == admNo, ct))
                    throw new DomainException("DUPLICATE_ADMISSION_NO", $"Admission number '{admNo}' already exists in this institute.", 409);

                var student = new Student
                {
                    TenantId = tenantId,
                    UserId = createdUser.Id,
                    AdmissionNumber = admNo,
                    FullName = createdUser.FullName,
                    AdmittedOn = DateOnly.FromDateTime(now),
                    IsActive = true
                };
                db.Students.Add(student);
                createdUser.StudentProfile = student;

                if (request.SectionId.HasValue)
                {
                    var sec = await db.Sections.FirstOrDefaultAsync(s => s.Id == request.SectionId.Value, ct)
                        ?? throw new DomainException("SECTION_NOT_FOUND", "Selected section does not belong to this institute.", 400);
                    var year = await db.AcademicYears.FirstOrDefaultAsync(y => y.IsActive, ct)
                        ?? await db.AcademicYears.OrderByDescending(y => y.StartDate).FirstOrDefaultAsync(ct);
                    if (year is not null)
                    {
                        var roll = string.IsNullOrWhiteSpace(request.RollNumber)
                            ? ((await db.StudentEnrollments.CountAsync(e => e.AcademicYearId == year.Id && e.SectionId == sec.Id, ct)) + 1).ToString("D2")
                            : request.RollNumber.Trim();
                        db.StudentEnrollments.Add(new StudentEnrollment
                        {
                            StudentId = student.Id,
                            AcademicYearId = year.Id,
                            ClassRoomId = sec.ClassRoomId,
                            SectionId = sec.Id,
                            RollNumber = roll,
                            Status = EnrollmentStatus.Active
                        });
                    }
                }
            }
            else if (roleCode == RoleCodes.Parent)
            {
                var parent = new Parent
                {
                    TenantId = tenantId,
                    UserId = createdUser.Id,
                    FullName = createdUser.FullName,
                    Occupation = request.Occupation?.Trim(),
                    Relation = request.Relation?.Trim()
                };
                db.Parents.Add(parent);
                createdUser.ParentProfile = parent;

                if (request.LinkedStudentIds is { Count: > 0 })
                {
                    var validStudents = await db.Students
                        .Where(s => request.LinkedStudentIds.Contains(s.Id))
                        .Select(s => s.Id)
                        .ToListAsync(ct);
                    foreach (var sid in validStudents)
                    {
                        db.ParentStudents.Add(new ParentStudent { ParentId = parent.Id, StudentId = sid, IsPrimaryContact = true });
                    }
                }
            }

            AddAuditLog(tenantId, "TENANT_USER_CREATED", nameof(User), createdUser.Id.ToString(), null,
                new { createdUser.FullName, createdUser.Email, createdUser.Phone, Role = roleCode });

            await db.SaveChangesAsync(ct);
        }

        return (await GetTenantUsersAsync(tenantId, ct: ct)).First(u => u.Id == createdUser.Id);
    }

    public async Task<TenantUserDto> SetUserStatusAsync(Guid userId, UpdateTenantUserStatusRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();

        var user = await db.Users
            .IgnoreQueryFilters()
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct)
            ?? throw new DomainException("USER_NOT_FOUND", "User not found.", 404);

        if (user.UserRoles.Any(ur => ur.Role.Code == RoleCodes.SuperAdmin))
            throw new DomainException("FORBIDDEN_TARGET", "Platform SUPER_ADMIN status cannot be modified here.", 403);

        var oldActive = user.IsActive;
        user.IsActive = request.IsActive;

        if (!request.IsActive)
        {
            var now = clock.UtcNow;
            var tokens = await db.RefreshTokens
                .IgnoreQueryFilters()
                .Where(rt => rt.UserId == user.Id && rt.RevokedAtUtc == null)
                .ToListAsync(ct);
            foreach (var rt in tokens)
            {
                rt.RevokedAtUtc = now;
                rt.RevokedReason = "USER_DEACTIVATED_BY_SUPER_ADMIN";
            }
        }

        AddAuditLog(user.TenantId, "TENANT_USER_STATUS_CHANGED", nameof(User), user.Id.ToString(),
            new { isActive = oldActive }, new { isActive = user.IsActive });

        await db.SaveChangesAsync(ct);

        if (user.TenantId.HasValue)
            return (await GetTenantUsersAsync(user.TenantId.Value, ct: ct)).First(u => u.Id == user.Id);

        return MapTenantUser(user);
    }

    public async Task ResetUserPasswordAsync(Guid userId, ResetTenantUserPasswordRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();

        if (string.IsNullOrWhiteSpace(request.TemporaryPassword) || request.TemporaryPassword.Length < 8)
            throw new DomainException("WEAK_PASSWORD", "Temporary password must be at least 8 characters long.", 400);

        var user = await db.Users
            .IgnoreQueryFilters()
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct)
            ?? throw new DomainException("USER_NOT_FOUND", "User not found.", 404);

        if (user.UserRoles.Any(ur => ur.Role.Code == RoleCodes.SuperAdmin))
            throw new DomainException("FORBIDDEN_TARGET", "Use Change Password for platform SUPER_ADMIN accounts.", 403);

        user.PasswordHash = passwordHasher.Hash(request.TemporaryPassword);
        user.MustChangePassword = request.MustChangePassword;

        var now = clock.UtcNow;
        var tokens = await db.RefreshTokens
            .IgnoreQueryFilters()
            .Where(rt => rt.UserId == user.Id && rt.RevokedAtUtc == null)
            .ToListAsync(ct);
        foreach (var rt in tokens)
        {
            rt.RevokedAtUtc = now;
            rt.RevokedReason = "PASSWORD_RESET_BY_SUPER_ADMIN";
        }

        AddAuditLog(user.TenantId, "TENANT_USER_PASSWORD_RESET", nameof(User), user.Id.ToString(), null,
            new { user.MustChangePassword });

        await db.SaveChangesAsync(ct);
    }

    private async Task<string> NextSequenceAsync(string key, string fallbackPrefix, CancellationToken ct)
    {
        var seq = await db.NumberSequences.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (seq is null)
        {
            seq = new NumberSequence { Key = key, Prefix = fallbackPrefix, NextValue = 1001 };
            db.NumberSequences.Add(seq);
        }
        var value = $"{seq.Prefix}{seq.NextValue}";
        seq.NextValue++;
        return value;
    }

    private static TenantUserDto MapTenantUser(User u)
    {
        var roles = u.UserRoles.Select(ur => ur.Role.Code).Distinct().OrderBy(r => r).ToArray();
        string? profileCode = u.TeacherProfile?.EmployeeCode ?? u.StudentProfile?.AdmissionNumber;
        var activeEnroll = u.StudentProfile?.Enrollments.OrderByDescending(e => e.CreatedAtUtc).FirstOrDefault();
        var classSection = activeEnroll is null ? null : $"{activeEnroll.ClassRoom.Name} - {activeEnroll.Section.Name}";
        var linkedChildren = u.ParentProfile?.Children.Select(c => c.Student.FullName).OrderBy(n => n).ToArray() ?? [];

        return new TenantUserDto(
            Id: u.Id,
            TenantId: u.TenantId,
            FullName: u.FullName,
            Email: u.Email,
            Phone: u.Phone,
            Roles: roles,
            IsActive: u.IsActive,
            MustChangePassword: u.MustChangePassword,
            LastLoginAtUtc: u.LastLoginAtUtc,
            CreatedAtUtc: u.CreatedAtUtc,
            ProfileCode: profileCode,
            ClassSectionLabel: classSection,
            LinkedChildren: linkedChildren);
    }

    private void AddAuditLog(Guid? tenantId, string action, string entityType, string entityId, object? oldVal, object? newVal)
    {
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = oldVal is null ? null : global::System.Text.Json.JsonSerializer.Serialize(oldVal),
            NewValuesJson = newVal is null ? null : global::System.Text.Json.JsonSerializer.Serialize(newVal),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
    }

    private void EnsureSuperAdmin()
    {
        if (!currentUser.IsInRole(RoleCodes.SuperAdmin))
            throw new DomainException("FORBIDDEN", "Only the platform Super Admin can access this resource.", 403);
    }

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(c => char.IsDigit(c) || c == '+').ToArray());
        return string.IsNullOrEmpty(digits) ? null : digits;
    }
}
