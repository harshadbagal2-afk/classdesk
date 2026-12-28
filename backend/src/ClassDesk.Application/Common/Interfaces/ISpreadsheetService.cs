namespace ClassDesk.Application.Common.Interfaces;

public sealed record StudentImportRow(
    int RowNumber,
    string? AdmissionNumber,
    string FullName,
    string? Email,
    string? Phone,
    string? Gender,
    string? DateOfBirth,
    string ClassName,
    string SectionName,
    string RollNumber,
    string? Address,
    string? ParentName,
    string? ParentPhone,
    string? ParentEmail,
    string? ParentRelation);

public sealed record StudentExportRow(
    string AdmissionNumber,
    string RollNumber,
    string FullName,
    string ClassName,
    string SectionName,
    string Gender,
    string? Email,
    string? Phone,
    string? ParentName,
    string? ParentPhone,
    bool IsActive);

public sealed record TeacherExportRow(
    string EmployeeCode,
    string FullName,
    string? Email,
    string? Phone,
    string? Qualification,
    DateOnly JoinedOn,
    int AssignedSubjectsCount,
    bool IsActive);

public interface ISpreadsheetService
{
    byte[] BuildStudentImportTemplate();
    IReadOnlyList<StudentImportRow> ParseStudentImport(Stream stream, string fileName);
    byte[] ExportStudents(IReadOnlyList<StudentExportRow> rows);
    byte[] ExportTeachers(IReadOnlyList<TeacherExportRow> rows);
}
