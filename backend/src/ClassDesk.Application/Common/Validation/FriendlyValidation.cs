using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Resources;

namespace ClassDesk.Application.Common.Validation;

/// <summary>
/// Plain-language validation messages, so people can fix a problem themselves:
/// <list type="bullet">
/// <item>Fields are named the way the forms label them ("Academic year", not "AcademicYearId").</item>
/// <item>Messages never repeat what was typed, so each is a fixed sentence the apps can translate.</item>
/// </list>
/// Rules that set their own <c>WithMessage</c> keep that wording.
/// </summary>
public static partial class FriendlyValidation
{
    /// <summary>Names that differ from just splitting the property name into words.</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AcademicYearId"] = "Academic year",
        ["SourceAcademicYearId"] = "From academic year",
        ["TargetAcademicYearId"] = "To academic year",
        ["ClassRoomId"] = "Class",
        ["ClassSubjectId"] = "Subject",
        ["ExamTypeId"] = "Exam type",
        ["SessionId"] = "Attendance session",
        ["TimetableSlotId"] = "Period",
        ["SubstituteTeacherId"] = "Substitute teacher",
        ["QrToken"] = "QR code",
        ["Identifier"] = "Email or phone",
        ["SortOrder"] = "Display order",
        ["DurationMinutes"] = "Duration (min)",
        ["MaxViolationsBeforeAutoSubmit"] = "Warnings allowed",
        ["WeightagePercent"] = "Weightage",
        ["MaxMarks"] = "Maximum marks",
        ["DefaultMaxMarks"] = "Maximum marks",
        ["DefaultPassMarks"] = "Pass marks",
        ["AmountMinor"] = "Amount",
        ["StartsAtUtc"] = "Start time",
        ["EndsAtUtc"] = "End time",
        ["RoleCodes"] = "Roles",
        ["Targets"] = "Audience",
        ["Entries"] = "Marks",
        ["Items"] = "Students",
        ["Records"] = "Attendance",
    };

    private static int _configured;

    /// <summary>Applies the names and wording to every validator. Safe to call more than once.</summary>
    public static void Configure()
    {
        if (Interlocked.Exchange(ref _configured, 1) == 1) return;
        ValidatorOptions.Global.DisplayNameResolver = (_, member, _) => member is null ? null : DisplayName(member.Name);
        ValidatorOptions.Global.LanguageManager = new FriendlyLanguageManager();
    }

    /// <summary>"AcademicYearId" → "Academic year", "startTime" → "Start time", "QrToken" → "QR code".</summary>
    public static string DisplayName(string propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName)) return "This field";
        var name = propertyName.Trim();
        if (Names.TryGetValue(name, out var known)) return known;

        foreach (var suffix in new[] { "Ids", "Id", "Utc", "Minor" })
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            {
                name = name[..^suffix.Length];
                break;
            }
        }

        var words = WordBoundary().Split(name).Where(w => w.Length > 0).ToArray();
        if (words.Length == 0) return propertyName;
        return string.Join(' ', words.Select((w, i) =>
            w.Length > 1 && w.All(char.IsUpper) ? w // keep acronyms such as "QR"
            : i == 0 ? char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()
            : w.ToLowerInvariant()));
    }

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex WordBoundary();
}

/// <summary>English wording for the built-in rules (see <see cref="FriendlyValidation"/>).</summary>
internal sealed class FriendlyLanguageManager : LanguageManager
{
    private static readonly (string Key, string Message)[] Messages =
    [
        ("NotEmptyValidator", "{PropertyName} is required."),
        ("NotNullValidator", "{PropertyName} is required."),
        ("EmptyValidator", "{PropertyName} must be empty."),
        ("NullValidator", "{PropertyName} must be empty."),
        ("MaximumLengthValidator", "{PropertyName} can be at most {MaxLength} characters."),
        ("MinimumLengthValidator", "{PropertyName} must be at least {MinLength} characters."),
        ("LengthValidator", "{PropertyName} must be between {MinLength} and {MaxLength} characters."),
        ("ExactLengthValidator", "{PropertyName} must be exactly {MaxLength} characters."),
        ("MaximumLength_Simple", "{PropertyName} can be at most {MaxLength} characters."),
        ("MinimumLength_Simple", "{PropertyName} must be at least {MinLength} characters."),
        ("Length_Simple", "{PropertyName} must be between {MinLength} and {MaxLength} characters."),
        ("ExactLength_Simple", "{PropertyName} must be exactly {MaxLength} characters."),
        ("EmailValidator", "{PropertyName} must be a valid email address."),
        ("InclusiveBetweenValidator", "{PropertyName} must be between {From} and {To}."),
        ("InclusiveBetween_Simple", "{PropertyName} must be between {From} and {To}."),
        ("ExclusiveBetweenValidator", "{PropertyName} must be more than {From} and less than {To}."),
        ("ExclusiveBetween_Simple", "{PropertyName} must be more than {From} and less than {To}."),
        ("GreaterThanValidator", "{PropertyName} must be more than {ComparisonValue}."),
        ("GreaterThanOrEqualValidator", "{PropertyName} must be {ComparisonValue} or more."),
        ("LessThanValidator", "{PropertyName} must be less than {ComparisonValue}."),
        ("LessThanOrEqualValidator", "{PropertyName} must be {ComparisonValue} or less."),
        ("EqualValidator", "{PropertyName} must be {ComparisonValue}."),
        ("NotEqualValidator", "{PropertyName} cannot be {ComparisonValue}."),
        ("RegularExpressionValidator", "{PropertyName} is not in the right format."),
        ("EnumValidator", "{PropertyName} is not a valid option."),
        ("PredicateValidator", "{PropertyName} is not valid."),
        ("AsyncPredicateValidator", "{PropertyName} is not valid."),
        ("CreditCardValidator", "{PropertyName} is not a valid card number."),
        ("ScalePrecisionValidator", "{PropertyName} has too many digits."),
        ("PrecisionScaleValidator", "{PropertyName} has too many digits."),
    ];

    public FriendlyLanguageManager()
    {
        // The server's own culture must not change the wording.
        Culture = CultureInfo.GetCultureInfo("en");
        foreach (var culture in new[] { "en", "en-US", "en-GB" })
        {
            foreach (var (key, message) in Messages)
                AddTranslation(culture, key, message);
        }
    }
}
