using ClosedXML.Excel;
using ClassDesk.Application.Common.Interfaces;

namespace ClassDesk.Infrastructure.Exports;

public sealed class ClosedXmlSpreadsheetService : ISpreadsheetService
{
    private static readonly string[] StudentImportHeaders =
    [
        "AdmissionNumber", "FullName", "Email", "Phone", "Gender", "DateOfBirth",
        "ClassName", "SectionName", "RollNumber", "Address",
        "ParentName", "ParentPhone", "ParentEmail", "ParentRelation"
    ];

    public byte[] BuildStudentImportTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Students");

        for (var i = 0; i < StudentImportHeaders.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = StudentImportHeaders[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
        }

        // Sample row showing expected format
        var sample = new[]
        {
            "", "Riya Verma", "riya.verma@classdesk.school", "+919850000101", "Female", "2012-05-14",
            "Grade 9", "A", "16", "FC Road, Pune",
            "Anil Verma", "+919850000201", "anil.verma@example.com", "Father"
        };
        for (var i = 0; i < sample.Length; i++)
            ws.Cell(2, i + 1).Value = sample[i];

        ws.Columns().AdjustToContents();

        var guide = wb.Worksheets.Add("Instructions");
        guide.Cell(1, 1).Value = "Column";
        guide.Cell(1, 2).Value = "Rules";
        guide.Range(1, 1, 1, 2).Style.Font.Bold = true;
        guide.Cell(2, 1).Value = "AdmissionNumber"; guide.Cell(2, 2).Value = "Optional. Leave blank to auto-generate.";
        guide.Cell(3, 1).Value = "FullName"; guide.Cell(3, 2).Value = "Required.";
        guide.Cell(4, 1).Value = "Email / Phone"; guide.Cell(4, 2).Value = "At least one is required for login.";
        guide.Cell(5, 1).Value = "Gender"; guide.Cell(5, 2).Value = "Male | Female | Other (optional).";
        guide.Cell(6, 1).Value = "DateOfBirth"; guide.Cell(6, 2).Value = "YYYY-MM-DD (optional).";
        guide.Cell(7, 1).Value = "ClassName / SectionName"; guide.Cell(7, 2).Value = "Must match an existing class & section (e.g. Grade 9, A).";
        guide.Cell(8, 1).Value = "RollNumber"; guide.Cell(8, 2).Value = "Required, unique inside the section.";
        guide.Cell(9, 1).Value = "Default password"; guide.Cell(9, 2).Value = "Imported students get Student@123 and must change it on first login.";
        guide.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public IReadOnlyList<StudentImportRow> ParseStudentImport(Stream stream, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext == ".csv" ? ParseCsv(stream) : ParseExcel(stream);
    }

    private static List<StudentImportRow> ParseExcel(Stream stream)
    {
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        var results = new List<StudentImportRow>();

        for (var r = 2; r <= lastRow; r++)
        {
            var values = new string[StudentImportHeaders.Length];
            var allBlank = true;
            for (var c = 0; c < StudentImportHeaders.Length; c++)
            {
                var text = ws.Cell(r, c + 1).GetFormattedString().Trim();
                values[c] = text;
                if (!string.IsNullOrEmpty(text)) allBlank = false;
            }
            if (allBlank) continue;

            results.Add(ToImportRow(r, values));
        }

        return results;
    }

    private static List<StudentImportRow> ParseCsv(Stream stream)
    {
        using var reader = new StreamReader(stream);
        var results = new List<StudentImportRow>();
        var rowNumber = 0;
        while (!reader.EndOfStream)
        {
            var line = reader.ReadLine();
            rowNumber++;
            if (rowNumber == 1 || string.IsNullOrWhiteSpace(line)) continue;
            var cols = SplitCsvLine(line);
            var padded = new string[StudentImportHeaders.Length];
            for (var i = 0; i < padded.Length; i++)
                padded[i] = i < cols.Count ? cols[i].Trim() : string.Empty;

            results.Add(ToImportRow(rowNumber, padded));
        }
        return results;
    }

    private static List<string> SplitCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new global::System.Text.StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (ch == ',' && !inQuotes)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }
        fields.Add(current.ToString());
        return fields;
    }

    private static StudentImportRow ToImportRow(int rowNumber, string[] v) =>
        new(
            rowNumber,
            NullIfEmpty(v[0]),
            v[1],
            NullIfEmpty(v[2]),
            NullIfEmpty(v[3]),
            NullIfEmpty(v[4]),
            NullIfEmpty(v[5]),
            v[6],
            v[7],
            v[8],
            NullIfEmpty(v[9]),
            NullIfEmpty(v[10]),
            NullIfEmpty(v[11]),
            NullIfEmpty(v[12]),
            NullIfEmpty(v[13]));

    public byte[] ExportStudents(IReadOnlyList<StudentExportRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Students");
        var headers = new[] { "Admission #", "Roll #", "Full Name", "Class", "Section", "Gender", "Email", "Phone", "Parent Name", "Parent Phone", "Status" };
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
        }
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            ws.Cell(r + 2, 1).Value = row.AdmissionNumber;
            ws.Cell(r + 2, 2).Value = row.RollNumber;
            ws.Cell(r + 2, 3).Value = row.FullName;
            ws.Cell(r + 2, 4).Value = row.ClassName;
            ws.Cell(r + 2, 5).Value = row.SectionName;
            ws.Cell(r + 2, 6).Value = row.Gender;
            ws.Cell(r + 2, 7).Value = row.Email ?? "";
            ws.Cell(r + 2, 8).Value = row.Phone ?? "";
            ws.Cell(r + 2, 9).Value = row.ParentName ?? "";
            ws.Cell(r + 2, 10).Value = row.ParentPhone ?? "";
            ws.Cell(r + 2, 11).Value = row.IsActive ? "Active" : "Inactive";
        }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] ExportTeachers(IReadOnlyList<TeacherExportRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Teachers");
        var headers = new[] { "Employee Code", "Full Name", "Email", "Phone", "Qualification", "Joined On", "Assigned Subjects", "Status" };
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
        }
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            ws.Cell(r + 2, 1).Value = row.EmployeeCode;
            ws.Cell(r + 2, 2).Value = row.FullName;
            ws.Cell(r + 2, 3).Value = row.Email ?? "";
            ws.Cell(r + 2, 4).Value = row.Phone ?? "";
            ws.Cell(r + 2, 5).Value = row.Qualification ?? "";
            ws.Cell(r + 2, 6).Value = row.JoinedOn.ToString("yyyy-MM-dd");
            ws.Cell(r + 2, 7).Value = row.AssignedSubjectsCount;
            ws.Cell(r + 2, 8).Value = row.IsActive ? "Active" : "Inactive";
        }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
