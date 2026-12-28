using ClassDesk.Application.Common.Validation;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Dashboard;
using ClassDesk.Application.Features.Exams;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Homework;
using ClassDesk.Application.Features.Leaves;
using ClassDesk.Application.Features.Live;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Application.Features.Materials;
using ClassDesk.Application.Features.Mobile;
using ClassDesk.Application.Features.Modules;
using ClassDesk.Application.Features.Notices;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.Students;
using ClassDesk.Application.Features.SuperAdmin;
using ClassDesk.Application.Features.Teachers;
using ClassDesk.Application.Features.Timetable;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace ClassDesk.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        FriendlyValidation.Configure();
        services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAcademicService, AcademicService>();
        services.AddScoped<IStudentService, StudentService>();
        services.AddScoped<ITeacherService, TeacherService>();
        services.AddScoped<ITimetableService, TimetableService>();
        services.AddScoped<IAttendanceService, AttendanceService>();
        services.AddScoped<IHomeworkService, HomeworkService>();
        services.AddScoped<INoticeService, NoticeService>();
        services.AddScoped<IStudyMaterialService, StudyMaterialService>();
        services.AddScoped<ILeaveService, LeaveService>();
        services.AddScoped<IMarksService, MarksService>();
        services.AddScoped<IOnlineExamService, OnlineExamService>();
        services.AddScoped<IFeeService, FeeService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<INotificationCenterService, NotificationCenterService>();
        services.AddScoped<IParentPortalService, ParentPortalService>();
        services.AddScoped<IMobileService, MobileService>();
        services.AddScoped<ISuperAdminService, SuperAdminService>();
        services.AddMemoryCache();
        services.AddScoped<IInstituteModuleService, InstituteModuleService>();
        services.AddScoped<ILiveSessionService, LiveSessionService>();
        return services;
    }
}
