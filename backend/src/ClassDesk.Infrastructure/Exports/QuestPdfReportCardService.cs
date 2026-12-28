using ClassDesk.Application.Features.Marks;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ClassDesk.Infrastructure.Exports;

public sealed class QuestPdfReportCardService : IReportCardPdfService
{
    static QuestPdfReportCardService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GenerateSingle(ReportCardPdfModel card) => GenerateBatch([card]);

    public byte[] GenerateBatch(IReadOnlyList<ReportCardPdfModel> cards)
    {
        var doc = Document.Create(container =>
        {
            foreach (var card in cards)
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(36);
                    page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken3));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(left =>
                            {
                                left.Item().Text(card.SchoolName).FontSize(18).Bold().FontColor(Colors.Indigo.Darken2);
                                left.Item().Text(card.SchoolLocation).FontSize(9).FontColor(Colors.Grey.Darken1);
                            });
                            row.ConstantItem(150).AlignRight().Column(right =>
                            {
                                right.Item().Text("PROGRESS REPORT").FontSize(11).Bold().FontColor(Colors.Grey.Darken3);
                                right.Item().Text($"{card.ExamTypeName} · {card.AcademicYearName}").FontSize(9).FontColor(Colors.Grey.Darken1);
                            });
                        });
                        col.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(Colors.Indigo.Medium);
                    });

                    page.Content().PaddingVertical(16).Column(col =>
                    {
                        col.Spacing(14);

                        // Student details box
                        col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten4).Padding(12).Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text(t => { t.Span("Student: ").SemiBold(); t.Span(card.StudentName); });
                                c.Item().PaddingTop(3).Text(t => { t.Span("Admission #: ").SemiBold(); t.Span(card.AdmissionNumber); });
                            });
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text(t => { t.Span("Class / Section: ").SemiBold(); t.Span(card.ClassAndSection); });
                                c.Item().PaddingTop(3).Text(t => { t.Span("Roll #: ").SemiBold(); t.Span(card.RollNumber); });
                            });
                            row.ConstantItem(110).AlignRight().Column(c =>
                            {
                                c.Item().Text(t => { t.Span("Attendance: ").SemiBold(); t.Span($"{card.AttendancePercentage}%"); });
                                c.Item().PaddingTop(3).Text(t =>
                                {
                                    t.Span("Result: ").SemiBold();
                                    t.Span(card.Passed ? "PASS" : "FAIL")
                                        .Bold()
                                        .FontColor(card.Passed ? Colors.Green.Darken2 : Colors.Red.Darken2);
                                });
                            });
                        });

                        // Marks table
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(3);
                                columns.ConstantColumn(65);
                                columns.ConstantColumn(65);
                                columns.ConstantColumn(65);
                                columns.ConstantColumn(55);
                                columns.ConstantColumn(65);
                                columns.RelativeColumn(2);
                            });

                            static IContainer HeaderCell(IContainer c) =>
                                c.Background(Colors.Indigo.Lighten5).Border(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(6).PaddingHorizontal(6);
                            static IContainer BodyCell(IContainer c) =>
                                c.Border(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(6).PaddingHorizontal(6);

                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("Subject").SemiBold();
                                h.Cell().Element(HeaderCell).AlignRight().Text("Max").SemiBold();
                                h.Cell().Element(HeaderCell).AlignRight().Text("Obtained").SemiBold();
                                h.Cell().Element(HeaderCell).AlignRight().Text("%").SemiBold();
                                h.Cell().Element(HeaderCell).AlignCenter().Text("Grade").SemiBold();
                                h.Cell().Element(HeaderCell).AlignCenter().Text("Status").SemiBold();
                                h.Cell().Element(HeaderCell).Text("Remark").SemiBold();
                            });

                            foreach (var s in card.Subjects)
                            {
                                table.Cell().Element(BodyCell).Text(s.SubjectName);
                                table.Cell().Element(BodyCell).AlignRight().Text($"{s.MaxMarks:0.##}");
                                table.Cell().Element(BodyCell).AlignRight().Text(s.IsAbsent ? "AB" : $"{s.MarksObtained:0.##}");
                                table.Cell().Element(BodyCell).AlignRight().Text(s.IsAbsent ? "—" : $"{s.Percentage:0.##}%");
                                table.Cell().Element(BodyCell).AlignCenter().Text(s.GradeCode).Bold();
                                table.Cell().Element(BodyCell).AlignCenter().Text(s.Passed ? "Pass" : "Fail")
                                    .FontColor(s.Passed ? Colors.Green.Darken2 : Colors.Red.Darken2);
                                table.Cell().Element(BodyCell).Text(s.Remarks ?? "—").FontSize(9);
                            }
                        });

                        // Summary tiles
                        col.Item().Row(row =>
                        {
                            row.Spacing(10);
                            SummaryBox(row.RelativeItem(), "Total Marks", $"{card.TotalObtained:0.##} / {card.TotalMax:0.##}");
                            SummaryBox(row.RelativeItem(), "Percentage", $"{card.Percentage:0.##}%");
                            SummaryBox(row.RelativeItem(), "Overall Grade", card.OverallGrade);
                            SummaryBox(row.RelativeItem(), "Class Rank", card.Rank > 0 ? $"#{card.Rank}" : "—");
                        });

                        // Signatures
                        col.Item().PaddingTop(48).Row(row =>
                        {
                            row.RelativeItem().AlignCenter().Column(c =>
                            {
                                c.Item().Width(120).LineHorizontal(0.8f).LineColor(Colors.Grey.Darken1);
                                c.Item().PaddingTop(4).Text("Class Teacher").FontSize(9);
                            });
                            row.RelativeItem().AlignCenter().Column(c =>
                            {
                                c.Item().Width(120).LineHorizontal(0.8f).LineColor(Colors.Grey.Darken1);
                                c.Item().PaddingTop(4).Text("Principal").FontSize(9);
                            });
                            row.RelativeItem().AlignCenter().Column(c =>
                            {
                                c.Item().Width(120).LineHorizontal(0.8f).LineColor(Colors.Grey.Darken1);
                                c.Item().PaddingTop(4).Text("Parent / Guardian").FontSize(9);
                            });
                        });
                    });

                    page.Footer().AlignCenter().Text($"Generated by ClassDesk · {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor(Colors.Grey.Medium);
                });
            }
        });

        return doc.GeneratePdf();
    }

    private static void SummaryBox(IContainer container, string label, string value)
    {
        container.Border(1).BorderColor(Colors.Indigo.Lighten3).Background(Colors.Indigo.Lighten5).Padding(10).Column(c =>
        {
            c.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken1);
            c.Item().PaddingTop(2).Text(value).FontSize(13).Bold().FontColor(Colors.Indigo.Darken2);
        });
    }
}
