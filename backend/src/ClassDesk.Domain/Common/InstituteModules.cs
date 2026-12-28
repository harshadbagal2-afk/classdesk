using System.Text.Json;

namespace ClassDesk.Domain.Common;

/// <summary>A feature the platform owner can switch on or off for one institute.</summary>
public sealed record InstituteModuleInfo(string Code, string Name, bool OnByDefault);

/// <summary>
/// Features the platform owner (super admin) can switch on or off for each school or coaching class.
/// Core features — classes, students, teachers, settings — are always on.
///
/// An institute stores only the switches that were saved (Tenant.ModuleSettings, JSON
/// such as <c>{"FEES":false,"ONLINE_CLASSES":true}</c>). A feature that was never saved uses its default, so a
/// feature added later starts in its default state everywhere without touching existing institutes.
/// </summary>
public static class InstituteModules
{
    public const string Attendance = "ATTENDANCE";
    public const string Timetable = "TIMETABLE";
    public const string Homework = "HOMEWORK";
    public const string Leaves = "LEAVES";
    public const string Notices = "NOTICES";
    public const string Materials = "MATERIALS";
    public const string Marks = "MARKS";
    public const string Exams = "EXAMS";
    public const string Fees = "FEES";
    public const string ParentMeetings = "PARENT_MEETINGS";
    public const string OnlineClasses = "ONLINE_CLASSES";

    /// <summary>Every switchable feature, in the order the super admin sees them.</summary>
    public static readonly IReadOnlyList<InstituteModuleInfo> All =
    [
        new(Attendance, "Attendance", true),
        new(Timetable, "Timetable", true),
        new(Homework, "Homework", true),
        new(Leaves, "Leave requests", true),
        new(Notices, "Notices", true),
        new(Materials, "Study material", true),
        new(Marks, "Marks and results", true),
        new(Exams, "Online exams", true),
        new(Fees, "Fees and payments", true),
        // Live video is paid for per use, so the platform owner turns these on only for the institutes that want them.
        new(ParentMeetings, "Parent-teacher meetings", false),
        new(OnlineClasses, "Online classes", false),
    ];

    public static bool IsKnown(string? code) => code is not null && All.Any(m => m.Code == code);

    /// <summary>"FEES" → "Fees and payments".</summary>
    public static string NameOf(string code) => All.FirstOrDefault(m => m.Code == code)?.Name ?? code;

    /// <summary>The saved switches (unknown or broken settings count as "nothing saved").</summary>
    public static Dictionary<string, bool> Parse(string? savedJson)
    {
        if (string.IsNullOrWhiteSpace(savedJson)) return new Dictionary<string, bool>();
        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, bool>>(savedJson);
            return saved is null
                ? new Dictionary<string, bool>()
                : saved.Where(kv => IsKnown(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        }
        catch (JsonException)
        {
            return new Dictionary<string, bool>();
        }
    }

    public static string Serialize(IReadOnlyDictionary<string, bool> switches) =>
        JsonSerializer.Serialize(switches.Where(kv => IsKnown(kv.Key)).OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value));

    /// <summary>Is the feature on, given the institute's saved switches?</summary>
    public static bool IsEnabled(IReadOnlyDictionary<string, bool> saved, string code) =>
        saved.TryGetValue(code, out var on) ? on : All.FirstOrDefault(m => m.Code == code)?.OnByDefault ?? true;

    /// <summary>The features that are on for an institute, in display order.</summary>
    public static IReadOnlyList<string> Enabled(string? savedJson)
    {
        var saved = Parse(savedJson);
        return All.Where(m => IsEnabled(saved, m.Code)).Select(m => m.Code).ToArray();
    }
}
