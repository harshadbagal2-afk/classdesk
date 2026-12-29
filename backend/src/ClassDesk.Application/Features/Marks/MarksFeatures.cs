using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Marks;

public sealed record ExamTypeDto(Guid Id, Guid AcademicYearId, string Name, decimal WeightagePercent, int SortOrder);
public sealed record SaveExamTypeRequest(Guid AcademicYearId, string Name, decimal WeightagePercent, int SortOrder);

public sealed record GradeBandDto(Guid? Id, string Code, decimal MinPercent, decimal MaxPercent, string? Remark, bool IsPassing);
public sealed record GradeScaleDto(Guid Id, string Name, bool IsDefault, IReadOnlyList<GradeBandDto> Bands);
public sealed record UpdateGradeScaleRequest(string Name, IReadOnlyList<GradeBandDto> Bands);

public sealed record MarkSheetRowDto(
    Guid StudentId,
    string FullName,
    string AdmissionNumber,
    string RollNumber,
    decimal MarksObtained,
    decimal MaxMarks,
    string? GradeCode,
    bool IsAbsent,
    string? Remarks);

public sealed record MarkEntryInput(Guid StudentId, decimal MarksObtained, bool IsAbsent, string? Remarks = null);
public sealed record SaveMarkSheetRequest(
    Guid AcademicYearId,
    Guid ExamTypeId,
    Guid SectionId,
    Guid SubjectId,
    decimal MaxMarks,
    IReadOnlyList<MarkEntryInput> Entries);

public sealed record SubjectMarkSummaryDto(Guid SubjectId, string SubjectName, decimal MarksObtained, decimal MaxMarks, decimal Percentage, string GradeCode, bool IsAbsent, bool Passed, string? Remarks);

public sealed record SectionResultRowDto(
    Guid StudentId,
    string FullName,
    string AdmissionNumber,
    string RollNumber,
    decimal TotalObtained,
    decimal TotalMax,
    decimal Percentage,
    string OverallGrade,
    int Rank,
    bool Passed,
    IReadOnlyList<SubjectMarkSummaryDto> Subjects);

public sealed record ExamResultGroupDto(
    Guid ExamTypeId,
    string ExamTypeName,
    decimal TotalObtained,
    decimal TotalMax,
    decimal Percentage,
    string OverallGrade,
    bool Passed,
    IReadOnlyList<SubjectMarkSummaryDto> Subjects);

public sealed record StudentProgressDto(
    Guid StudentId,
    string StudentName,
    string AdmissionNumber,
    IReadOnlyList<ExamResultGroupDto> ExamResults);

public sealed record ReportCardPdfModel(
    string SchoolName,
    string SchoolLocation,
    string AcademicYearName,
    string ExamTypeName,
    string StudentName,
    string AdmissionNumber,
    string ClassAndSection,
    string RollNumber,
    decimal AttendancePercentage,
    decimal TotalObtained,
    decimal TotalMax,
    decimal Percentage,
    string OverallGrade,
    int Rank,
    bool Passed,
    IReadOnlyList<SubjectMarkSummaryDto> Subjects);

public interface IReportCardPdfService
{
    byte[] GenerateSingle(ReportCardPdfModel card);
    byte[] GenerateBatch(IReadOnlyList<ReportCardPdfModel> cards);
}

public sealed class SaveExamTypeValidator : AbstractValidator<SaveExamTypeRequest>
{
    public SaveExamTypeValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.WeightagePercent).InclusiveBetween(0, 100);
    }
}

public sealed class SaveMarkSheetValidator : AbstractValidator<SaveMarkSheetRequest>
{
    public SaveMarkSheetValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.ExamTypeId).NotEmpty();
        RuleFor(x => x.SectionId).NotEmpty();
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.MaxMarks).GreaterThan(0);
        RuleFor(x => x.Entries).NotEmpty().WithMessage("Enter marks for at least one student.");
    }
}

public static class GradeCalculator
{
    public static decimal ComputePercentage(decimal obtained, decimal max) =>
        max <= 0 ? 0m : Math.Round((obtained * 100m) / max, 2, MidpointRounding.AwayFromZero);

    public static GradeBandDto MatchBand(decimal percentage, IReadOnlyList<GradeBandDto> bands)
    {
        var ordered = bands.OrderByDescending(b => b.MinPercent).ToList();
        return ordered.FirstOrDefault(b => percentage >= b.MinPercent)
            ?? ordered.LastOrDefault()
            ?? new GradeBandDto(null, "F", 0, 100, "Needs Support", false);
    }

    /// <summary>Standard competition ranking (1, 1, 3) descending by percentage.</summary>
    public static Dictionary<Guid, int> ComputeRanks(IReadOnlyList<(Guid StudentId, decimal Percentage)> rows)
    {
        var sorted = rows.OrderByDescending(r => r.Percentage).ToList();
        var ranks = new Dictionary<Guid, int>();
        for (var i = 0; i < sorted.Count; i++)
        {
            if (i > 0 && sorted[i].Percentage == sorted[i - 1].Percentage)
                ranks[sorted[i].StudentId] = ranks[sorted[i - 1].StudentId];
            else
                ranks[sorted[i].StudentId] = i + 1;
        }
        return ranks;
    }
}

public interface IMarksService
{
    Task<IReadOnlyList<ExamTypeDto>> GetExamTypesAsync(Guid? academicYearId = null, CancellationToken ct = default);
    Task<ExamTypeDto> CreateExamTypeAsync(SaveExamTypeRequest request, CancellationToken ct = default);
    Task DeleteExamTypeAsync(Guid id, CancellationToken ct = default);

    Task<GradeScaleDto> GetGradeScaleAsync(CancellationToken ct = default);
    Task<GradeScaleDto> UpdateGradeScaleAsync(UpdateGradeScaleRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<MarkSheetRowDto>> GetMarkSheetAsync(Guid academicYearId, Guid examTypeId, Guid sectionId, Guid subjectId, CancellationToken ct = default);
    Task<IReadOnlyList<MarkSheetRowDto>> SaveMarkSheetAsync(SaveMarkSheetRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<SectionResultRowDto>> GetSectionResultsAsync(Guid academicYearId, Guid examTypeId, Guid sectionId, CancellationToken ct = default);
    Task<StudentProgressDto> GetStudentProgressAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default);
    Task<StudentProgressDto> GetMyResultsAsync(Guid? academicYearId = null, CancellationToken ct = default);

    Task<byte[]> GenerateStudentReportCardPdfAsync(Guid studentId, Guid academicYearId, Guid examTypeId, CancellationToken ct = default);
    Task<byte[]> GenerateMyReportCardPdfAsync(Guid? academicYearId, Guid examTypeId, CancellationToken ct = default);
    Task<byte[]> GenerateSectionReportCardsPdfAsync(Guid sectionId, Guid academicYearId, Guid examTypeId, CancellationToken ct = default);
}

public sealed class MarksService(
    IAppDbContext db,
    IReportCardPdfService pdfService,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IMarksService
{
    public async Task<IReadOnlyList<ExamTypeDto>> GetExamTypesAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = academicYearId
            ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "No active academic year configured.", 404);
        return await db.ExamTypes.AsNoTracking()
            .Where(e => e.AcademicYearId == yearId)
            .OrderBy(e => e.SortOrder).ThenBy(e => e.Name)
            .Select(e => new ExamTypeDto(e.Id, e.AcademicYearId, e.Name, e.WeightagePercent, e.SortOrder))
            .ToListAsync(ct);
    }

    public async Task<ExamTypeDto> CreateExamTypeAsync(SaveExamTypeRequest request, CancellationToken ct = default)
    {
        var name = request.Name.Trim();
        if (await db.ExamTypes.AnyAsync(e => e.AcademicYearId == request.AcademicYearId && e.Name == name, ct))
            throw new DomainException("EXAM_TYPE_EXISTS", $"Exam type '{name}' already exists in this academic year.", 409);

        var entity = new ExamType
        {
            AcademicYearId = request.AcademicYearId,
            Name = name,
            WeightagePercent = request.WeightagePercent,
            SortOrder = request.SortOrder
        };
        db.ExamTypes.Add(entity);
        await db.SaveChangesAsync(ct);
        return new ExamTypeDto(entity.Id, entity.AcademicYearId, entity.Name, entity.WeightagePercent, entity.SortOrder);
    }

    public async Task DeleteExamTypeAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.ExamTypes.FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new DomainException("EXAM_TYPE_NOT_FOUND", "Exam type not found.", 404);
        if (await db.MarkEntries.AnyAsync(m => m.ExamTypeId == id, ct))
            throw new DomainException("EXAM_TYPE_IN_USE", "Cannot delete an exam type that already has marks recorded.", 409);
        db.ExamTypes.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<GradeScaleDto> GetGradeScaleAsync(CancellationToken ct = default)
    {
        var scale = await db.GradeScales.AsNoTracking()
            .Include(g => g.Bands)
            .FirstOrDefaultAsync(g => g.IsDefault, ct)
            ?? throw new DomainException("GRADE_SCALE_NOT_FOUND", "Default grade scale not configured.", 404);

        return new GradeScaleDto(
            scale.Id, scale.Name, scale.IsDefault,
            scale.Bands.OrderByDescending(b => b.MinPercent)
                .Select(b => new GradeBandDto(b.Id, b.Code, b.MinPercent, b.MaxPercent, b.Remark, b.IsPassing))
                .ToList());
    }

    public async Task<GradeScaleDto> UpdateGradeScaleAsync(UpdateGradeScaleRequest request, CancellationToken ct = default)
    {
        if (request.Bands.Count == 0)
            throw new DomainException("EMPTY_BANDS", "Add at least one grade band.", 400);

        var scale = await db.GradeScales.Include(g => g.Bands).FirstOrDefaultAsync(g => g.IsDefault, ct);
        if (scale is null)
        {
            scale = new GradeScale { Name = request.Name.Trim(), IsDefault = true };
            db.GradeScales.Add(scale);
        }
        else
        {
            scale.Name = request.Name.Trim();
            db.GradeBands.RemoveRange(scale.Bands);
        }

        foreach (var b in request.Bands)
        {
            db.GradeBands.Add(new GradeBand
            {
                GradeScaleId = scale.Id,
                Code = b.Code.Trim().ToUpperInvariant(),
                MinPercent = b.MinPercent,
                MaxPercent = b.MaxPercent,
                Remark = b.Remark?.Trim(),
                IsPassing = b.IsPassing
            });
        }

        Audit("GRADE_SCALE_UPDATED", nameof(GradeScale), scale.Id.ToString(), new { scale.Name, Bands = request.Bands.Count });
        await db.SaveChangesAsync(ct);
        return await GetGradeScaleAsync(ct);
    }

    public async Task<IReadOnlyList<MarkSheetRowDto>> GetMarkSheetAsync(
        Guid academicYearId, Guid examTypeId, Guid sectionId, Guid subjectId, CancellationToken ct = default)
    {
        await EnsureTeacherCanTeachAsync(academicYearId, sectionId, subjectId, ct);
        var enrollments = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Where(e => e.AcademicYearId == academicYearId && e.SectionId == sectionId && e.Status == EnrollmentStatus.Active)
            .OrderBy(e => e.RollNumber)
            .ToListAsync(ct);

        var studentIds = enrollments.Select(e => e.StudentId).ToList();
        var entries = await db.MarkEntries.AsNoTracking()
            .Where(m => m.AcademicYearId == academicYearId && m.ExamTypeId == examTypeId && m.SubjectId == subjectId && studentIds.Contains(m.StudentId))
            .ToDictionaryAsync(m => m.StudentId, ct);

        return enrollments.Select(e =>
        {
            entries.TryGetValue(e.StudentId, out var m);
            return new MarkSheetRowDto(
                e.StudentId, e.Student.FullName, e.Student.AdmissionNumber, e.RollNumber,
                m?.MarksObtained ?? 0m, m?.MaxMarks ?? 100m, m?.GradeCode, m?.IsAbsent ?? false, m?.Remarks);
        }).ToList();
    }

    public async Task<IReadOnlyList<MarkSheetRowDto>> SaveMarkSheetAsync(SaveMarkSheetRequest request, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        await EnsureTeacherCanTeachAsync(request.AcademicYearId, request.SectionId, request.SubjectId, ct);
        var scale = await GetGradeScaleAsync(ct);

        var studentIds = request.Entries.Select(e => e.StudentId).Distinct().ToList();
        var existing = await db.MarkEntries
            .Where(m => m.AcademicYearId == request.AcademicYearId &&
                        m.ExamTypeId == request.ExamTypeId &&
                        m.SubjectId == request.SubjectId &&
                        studentIds.Contains(m.StudentId))
            .ToDictionaryAsync(m => m.StudentId, ct);

        foreach (var entry in request.Entries)
        {
            if (!entry.IsAbsent && (entry.MarksObtained < 0 || entry.MarksObtained > request.MaxMarks))
                throw new DomainException("INVALID_MARKS", $"Marks must be between 0 and {request.MaxMarks}.", 400);

            var obtained = entry.IsAbsent ? 0m : entry.MarksObtained;
            var pct = GradeCalculator.ComputePercentage(obtained, request.MaxMarks);
            var gradeCode = entry.IsAbsent ? "AB" : GradeCalculator.MatchBand(pct, scale.Bands).Code;

            if (existing.TryGetValue(entry.StudentId, out var m))
            {
                m.MarksObtained = obtained;
                m.MaxMarks = request.MaxMarks;
                m.GradeCode = gradeCode;
                m.IsAbsent = entry.IsAbsent;
                m.Remarks = entry.Remarks?.Trim();
                m.EnteredByUserId = uid;
            }
            else
            {
                db.MarkEntries.Add(new MarkEntry
                {
                    AcademicYearId = request.AcademicYearId,
                    ExamTypeId = request.ExamTypeId,
                    StudentId = entry.StudentId,
                    SubjectId = request.SubjectId,
                    MarksObtained = obtained,
                    MaxMarks = request.MaxMarks,
                    GradeCode = gradeCode,
                    IsAbsent = entry.IsAbsent,
                    Remarks = entry.Remarks?.Trim(),
                    EnteredByUserId = uid
                });
            }
        }

        Audit("MARKS_SAVED", nameof(MarkEntry), request.SectionId.ToString(),
            new { request.ExamTypeId, request.SubjectId, Count = request.Entries.Count });
        await db.SaveChangesAsync(ct);

        return await GetMarkSheetAsync(request.AcademicYearId, request.ExamTypeId, request.SectionId, request.SubjectId, ct);
    }

    public async Task<IReadOnlyList<SectionResultRowDto>> GetSectionResultsAsync(
        Guid academicYearId, Guid examTypeId, Guid sectionId, CancellationToken ct = default)
    {
        await EnsureTeacherCanAccessSectionAsync(academicYearId, sectionId, ct);
        var scale = await GetGradeScaleAsync(ct);
        var enrollments = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Where(e => e.AcademicYearId == academicYearId && e.SectionId == sectionId && e.Status == EnrollmentStatus.Active)
            .OrderBy(e => e.RollNumber)
            .ToListAsync(ct);

        var studentIds = enrollments.Select(e => e.StudentId).ToList();
        var marks = await db.MarkEntries.AsNoTracking()
            .Include(m => m.Subject)
            .Where(m => m.AcademicYearId == academicYearId && m.ExamTypeId == examTypeId && studentIds.Contains(m.StudentId))
            .ToListAsync(ct);

        var prelim = enrollments.Select(e =>
        {
            var sMarks = marks.Where(m => m.StudentId == e.StudentId).OrderBy(m => m.Subject.Name).ToList();
            var subjects = sMarks.Select(m =>
            {
                var pct = GradeCalculator.ComputePercentage(m.MarksObtained, m.MaxMarks);
                var band = GradeCalculator.MatchBand(pct, scale.Bands);
                return new SubjectMarkSummaryDto(m.SubjectId, m.Subject.Name, m.MarksObtained, m.MaxMarks, pct,
                    m.IsAbsent ? "AB" : band.Code, m.IsAbsent, !m.IsAbsent && band.IsPassing, m.Remarks);
            }).ToList();

            var totalObt = sMarks.Sum(x => x.MarksObtained);
            var totalMax = sMarks.Sum(x => x.MaxMarks);
            var overallPct = GradeCalculator.ComputePercentage(totalObt, totalMax);
            var overallBand = GradeCalculator.MatchBand(overallPct, scale.Bands);
            var passed = subjects.Count > 0 && subjects.All(s => s.Passed);

            return new { Enrollment = e, TotalObt = totalObt, TotalMax = totalMax, Pct = overallPct, Grade = overallBand.Code, Passed = passed, Subjects = subjects };
        }).ToList();

        var ranks = GradeCalculator.ComputeRanks(prelim.Select(p => (p.Enrollment.StudentId, p.Pct)).ToList());

        return prelim.Select(p => new SectionResultRowDto(
            p.Enrollment.StudentId, p.Enrollment.Student.FullName, p.Enrollment.Student.AdmissionNumber, p.Enrollment.RollNumber,
            p.TotalObt, p.TotalMax, p.Pct, p.Subjects.Count == 0 ? "—" : p.Grade,
            p.Subjects.Count == 0 ? 0 : ranks[p.Enrollment.StudentId],
            p.Passed, p.Subjects))
            .OrderBy(r => r.Rank == 0 ? int.MaxValue : r.Rank)
            .ThenBy(r => r.RollNumber)
            .ToList();
    }

    public async Task<StudentProgressDto> GetMyResultsAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var studentId = await db.Students.Where(s => s.UserId == uid).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student profile not found.", 404);
        return await GetStudentProgressAsync(studentId, academicYearId, ct);
    }

    public async Task<StudentProgressDto> GetStudentProgressAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = academicYearId
            ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "No active academic year configured.", 404);
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);
        await EnsureTeacherCanAccessStudentAsync(studentId, yearId, student.UserId, ct);
        var scale = await GetGradeScaleAsync(ct);

        var marks = await db.MarkEntries.AsNoTracking()
            .Include(m => m.ExamType)
            .Include(m => m.Subject)
            .Where(m => m.AcademicYearId == yearId && m.StudentId == studentId)
            .OrderBy(m => m.ExamType.SortOrder)
            .ThenBy(m => m.Subject.Name)
            .ToListAsync(ct);

        var groups = marks
            .GroupBy(m => new { m.ExamTypeId, m.ExamType.Name, m.ExamType.SortOrder })
            .OrderBy(g => g.Key.SortOrder)
            .Select(g =>
            {
                var subjects = g.Select(m =>
                {
                    var pct = GradeCalculator.ComputePercentage(m.MarksObtained, m.MaxMarks);
                    var band = GradeCalculator.MatchBand(pct, scale.Bands);
                    return new SubjectMarkSummaryDto(m.SubjectId, m.Subject.Name, m.MarksObtained, m.MaxMarks, pct,
                        m.IsAbsent ? "AB" : band.Code, m.IsAbsent, !m.IsAbsent && band.IsPassing, m.Remarks);
                }).ToList();
                var obt = g.Sum(x => x.MarksObtained);
                var max = g.Sum(x => x.MaxMarks);
                var pct = GradeCalculator.ComputePercentage(obt, max);
                return new ExamResultGroupDto(g.Key.ExamTypeId, g.Key.Name, obt, max, pct,
                    GradeCalculator.MatchBand(pct, scale.Bands).Code, subjects.All(s => s.Passed), subjects);
            }).ToList();

        return new StudentProgressDto(student.Id, student.FullName, student.AdmissionNumber, groups);
    }

    public async Task<byte[]> GenerateStudentReportCardPdfAsync(Guid studentId, Guid academicYearId, Guid examTypeId, CancellationToken ct = default)
    {
        var enrollment = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.ClassRoom).Include(e => e.Section)
            .FirstOrDefaultAsync(e => e.StudentId == studentId && e.AcademicYearId == academicYearId, ct)
            ?? throw new DomainException("ENROLLMENT_NOT_FOUND", "Student enrollment not found for this academic year.", 404);

        await EnsureTeacherCanAccessStudentAsync(studentId, academicYearId, enrollment.Student.UserId, ct);

        var results = await GetSectionResultsInternalAsync(academicYearId, examTypeId, enrollment.SectionId, ct);
        var row = results.FirstOrDefault(r => r.StudentId == studentId)
            ?? throw new DomainException("RESULT_NOT_FOUND", "No marks found for this student.", 404);

        var card = await BuildReportCardModelAsync(row, academicYearId, examTypeId, $"{enrollment.ClassRoom.Name} {enrollment.Section.Name}", ct);
        return pdfService.GenerateSingle(card);
    }

    public async Task<byte[]> GenerateMyReportCardPdfAsync(Guid? academicYearId, Guid examTypeId, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var studentId = await db.Students.Where(s => s.UserId == uid).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student profile not found.", 404);
        var yearId = academicYearId
            ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "No active academic year configured.", 404);
        return await GenerateStudentReportCardPdfAsync(studentId, yearId, examTypeId, ct);
    }

    public async Task<byte[]> GenerateSectionReportCardsPdfAsync(Guid sectionId, Guid academicYearId, Guid examTypeId, CancellationToken ct = default)
    {
        await EnsureTeacherCanAccessSectionAsync(academicYearId, sectionId, ct);
        var sec = await db.Sections.AsNoTracking().Include(s => s.ClassRoom).FirstOrDefaultAsync(s => s.Id == sectionId, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Section not found.", 404);

        var results = await GetSectionResultsInternalAsync(academicYearId, examTypeId, sectionId, ct);
        var withMarks = results.Where(r => r.Subjects.Count > 0).ToList();
        if (withMarks.Count == 0)
            throw new DomainException("NO_MARKS_FOUND", "No marks entered for this section and exam type yet.", 400);

        var cards = new List<ReportCardPdfModel>();
        foreach (var r in withMarks)
        {
            cards.Add(await BuildReportCardModelAsync(r, academicYearId, examTypeId, $"{sec.ClassRoom.Name} {sec.Name}", ct));
        }
        return pdfService.GenerateBatch(cards);
    }

    private async Task<ReportCardPdfModel> BuildReportCardModelAsync(
        SectionResultRowDto row, Guid academicYearId, Guid examTypeId, string classSection, CancellationToken ct)
    {
        var year = await db.AcademicYears.Where(y => y.Id == academicYearId).Select(y => y.Name).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "Academic year not found.", 404);
        var examType = await db.ExamTypes.Where(e => e.Id == examTypeId).Select(e => e.Name).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("EXAM_TYPE_NOT_FOUND", "Exam type not found.", 404);
        var (schoolName, schoolLoc) = await GetSchoolHeaderAsync(ct);

        var att = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.StudentId == row.StudentId && r.Session.AcademicYearId == academicYearId)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Present = g.Count(x => x.Status == AttendanceStatus.Present || x.Status == AttendanceStatus.Late) })
            .FirstOrDefaultAsync(ct);
        var attPct = att is null || att.Total == 0 ? 0m : Math.Round(att.Present * 100m / att.Total, 1);

        return new ReportCardPdfModel(
            schoolName, schoolLoc, year, examType,
            row.FullName, row.AdmissionNumber, classSection, row.RollNumber,
            attPct, row.TotalObtained, row.TotalMax, row.Percentage, row.OverallGrade,
            row.Rank, row.Passed, row.Subjects);
    }

    private async Task<(string Name, string Location)> GetSchoolHeaderAsync(CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == "school.profile").Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(raw)) return ("ClassDesk Public School", "India");
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var name = doc.RootElement.TryGetProperty("name", out var n) ? n.GetString() ?? "ClassDesk Public School" : "ClassDesk Public School";
            var city = doc.RootElement.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "";
            var state = doc.RootElement.TryGetProperty("state", out var st) ? st.GetString() ?? "" : "";
            var loc = string.Join(", ", new[] { city, state }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return (name, string.IsNullOrWhiteSpace(loc) ? "India" : loc);
        }
        catch { return ("ClassDesk Public School", "India"); }
    }

    private async Task<IReadOnlyList<SectionResultRowDto>> GetSectionResultsInternalAsync(
        Guid academicYearId, Guid examTypeId, Guid sectionId, CancellationToken ct)
    {
        var scale = await GetGradeScaleAsync(ct);
        var enrollments = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Where(e => e.AcademicYearId == academicYearId && e.SectionId == sectionId && e.Status == EnrollmentStatus.Active)
            .OrderBy(e => e.RollNumber)
            .ToListAsync(ct);

        var studentIds = enrollments.Select(e => e.StudentId).ToList();
        var marks = await db.MarkEntries.AsNoTracking()
            .Include(m => m.Subject)
            .Where(m => m.AcademicYearId == academicYearId && m.ExamTypeId == examTypeId && studentIds.Contains(m.StudentId))
            .ToListAsync(ct);

        var prelim = enrollments.Select(e =>
        {
            var sMarks = marks.Where(m => m.StudentId == e.StudentId).OrderBy(m => m.Subject.Name).ToList();
            var subjects = sMarks.Select(m =>
            {
                var pct = GradeCalculator.ComputePercentage(m.MarksObtained, m.MaxMarks);
                var band = GradeCalculator.MatchBand(pct, scale.Bands);
                return new SubjectMarkSummaryDto(m.SubjectId, m.Subject.Name, m.MarksObtained, m.MaxMarks, pct,
                    m.IsAbsent ? "AB" : band.Code, m.IsAbsent, !m.IsAbsent && band.IsPassing, m.Remarks);
            }).ToList();

            var totalObt = sMarks.Sum(x => x.MarksObtained);
            var totalMax = sMarks.Sum(x => x.MaxMarks);
            var overallPct = GradeCalculator.ComputePercentage(totalObt, totalMax);
            var overallBand = GradeCalculator.MatchBand(overallPct, scale.Bands);
            var passed = subjects.Count > 0 && subjects.All(s => s.Passed);

            return new { Enrollment = e, TotalObt = totalObt, TotalMax = totalMax, Pct = overallPct, Grade = overallBand.Code, Passed = passed, Subjects = subjects };
        }).ToList();

        var ranks = GradeCalculator.ComputeRanks(prelim.Select(p => (p.Enrollment.StudentId, p.Pct)).ToList());

        return prelim.Select(p => new SectionResultRowDto(
            p.Enrollment.StudentId, p.Enrollment.Student.FullName, p.Enrollment.Student.AdmissionNumber, p.Enrollment.RollNumber,
            p.TotalObt, p.TotalMax, p.Pct, p.Subjects.Count == 0 ? "—" : p.Grade,
            p.Subjects.Count == 0 ? 0 : ranks[p.Enrollment.StudentId],
            p.Passed, p.Subjects))
            .OrderBy(r => r.Rank == 0 ? int.MaxValue : r.Rank)
            .ThenBy(r => r.RollNumber)
            .ToList();
    }

    private async Task EnsureTeacherCanTeachAsync(Guid academicYearId, Guid sectionId, Guid subjectId, CancellationToken ct)
    {
        if (!TeacherScopeHelper.IsScopedTeacher(currentUser)) return;
        var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, academicYearId, ct);
        if (!scope.CanTeachSubjectInSection(sectionId, subjectId))
            throw new DomainException("MARKS_SCOPE_DENIED", "You can only access or enter marks for your assigned subjects and sections.", 403);
    }

    private async Task EnsureTeacherCanAccessSectionAsync(Guid academicYearId, Guid sectionId, CancellationToken ct)
    {
        if (!TeacherScopeHelper.IsScopedTeacher(currentUser)) return;
        var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, academicYearId, ct);
        if (!scope.CanAccessSection(sectionId))
            throw new DomainException("MARKS_SCOPE_DENIED", "You can only view results for your assigned sections.", 403);
    }

    private async Task EnsureTeacherCanAccessStudentAsync(Guid studentId, Guid academicYearId, Guid studentUserId, CancellationToken ct)
    {
        if (!TeacherScopeHelper.IsScopedTeacher(currentUser)) return;
        if (currentUser.UserId == studentUserId) return;
        if (currentUser.IsInRole(RoleCodes.Parent) &&
            await db.ParentStudents.AnyAsync(ps => ps.Parent.UserId == currentUser.UserId && ps.StudentId == studentId, ct))
            return;

        var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, academicYearId, ct);
        var secList = scope.SectionIds.ToList();
        var allowed = await db.StudentEnrollments.AnyAsync(
            e => e.StudentId == studentId && e.AcademicYearId == academicYearId && secList.Contains(e.SectionId), ct);
        if (!allowed)
            throw new DomainException("MARKS_SCOPE_DENIED", "You can only view marks or report cards for students in your assigned sections.", 403);
    }

    private void Audit(string action, string entityType, string entityId, object data) =>
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            NewValuesJson = JsonSerializer.Serialize(data),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
}
