using ClosedXML.Excel;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Domain.Common;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ClassDesk.Infrastructure.Exports;

public sealed class QuestPdfFeeService : IFeeReceiptPdfService
{
    static QuestPdfFeeService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GenerateReceipt(FeeReceiptPdfModel model)
    {
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken3));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text(model.SchoolName).FontSize(18).Bold().FontColor(Colors.Indigo.Darken2);
                            left.Item().Text(model.SchoolLocation).FontSize(9).FontColor(Colors.Grey.Darken1);
                        });
                        row.ConstantItem(160).AlignRight().Column(right =>
                        {
                            right.Item().Text("FEE RECEIPT").FontSize(13).Bold().FontColor(Colors.Green.Darken2);
                            right.Item().Text($"Receipt #: {model.ReceiptNumber}").FontSize(9).SemiBold();
                            right.Item().Text($"Date: {model.IssuedAtUtc:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(Colors.Indigo.Medium);
                });

                page.Content().PaddingVertical(20).Column(col =>
                {
                    col.Spacing(14);
                    col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten4).Padding(12).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Received From: ").SemiBold(); t.Span(model.StudentName); });
                            c.Item().PaddingTop(3).Text(t => { t.Span("Admission #: ").SemiBold(); t.Span(model.AdmissionNumber); });
                        });
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Class / Section: ").SemiBold(); t.Span(model.ClassAndSection); });
                            c.Item().PaddingTop(3).Text(t => { t.Span("Payment Mode: ").SemiBold(); t.Span(model.PaymentMode); });
                            if (!string.IsNullOrWhiteSpace(model.ReferenceNumber))
                                c.Item().PaddingTop(3).Text(t => { t.Span("Reference: ").SemiBold(); t.Span(model.ReferenceNumber); });
                        });
                    });

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(2);
                            cols.RelativeColumn(3);
                            cols.ConstantColumn(120);
                        });
                        static IContainer H(IContainer c) => c.Background(Colors.Indigo.Lighten5).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(6);
                        static IContainer B(IContainer c) => c.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6);

                        table.Header(h =>
                        {
                            h.Cell().Element(H).Text("Invoice #").SemiBold();
                            h.Cell().Element(H).Text("Description").SemiBold();
                            h.Cell().Element(H).AlignRight().Text("Amount").SemiBold();
                        });

                        foreach (var a in model.Allocations)
                        {
                            table.Cell().Element(B).Text(a.InvoiceNumber);
                            table.Cell().Element(B).Text(a.Description);
                            table.Cell().Element(B).AlignRight().Text(Money.Format(a.AllocatedMinor, model.CurrencyCode));
                        }

                        if (model.AdvanceMinor > 0)
                        {
                            table.Cell().Element(B).Text("—");
                            table.Cell().Element(B).Text("Advance Credit Balance");
                            table.Cell().Element(B).AlignRight().Text(Money.Format(model.AdvanceMinor, model.CurrencyCode));
                        }
                    });

                    col.Item().AlignRight().Border(1).BorderColor(Colors.Green.Lighten2).Background(Colors.Green.Lighten5).Padding(12).Column(c =>
                    {
                        c.Item().Text("TOTAL RECEIVED").FontSize(8).FontColor(Colors.Green.Darken2);
                        c.Item().Text(Money.Format(model.AmountMinor, model.CurrencyCode)).FontSize(16).Bold().FontColor(Colors.Green.Darken3);
                    });

                    col.Item().PaddingTop(40).AlignRight().Column(c =>
                    {
                        c.Item().Width(160).LineHorizontal(0.8f).LineColor(Colors.Grey.Darken1);
                        c.Item().PaddingTop(4).AlignCenter().Text("Authorized Signatory").FontSize(9);
                    });
                });

                page.Footer().AlignCenter().Text("Computer-generated receipt by ClassDesk. No signature required if paid online.").FontSize(8).FontColor(Colors.Grey.Medium);
            });
        });

        return doc.GeneratePdf();
    }

    public byte[] GenerateFeeReportPdf(string schoolName, FeeReportDto report)
    {
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken3));

                page.Header().Column(col =>
                {
                    col.Item().Text($"{schoolName} — Fee Collection Report").FontSize(16).Bold().FontColor(Colors.Indigo.Darken2);
                    col.Item().Text($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Indigo.Medium);
                });

                page.Content().PaddingVertical(16).Column(col =>
                {
                    col.Spacing(14);
                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        Tile(row.RelativeItem(), "Expected", Money.Format(report.ExpectedMinor, report.CurrencyCode));
                        Tile(row.RelativeItem(), "Collected", Money.Format(report.CollectedMinor, report.CurrencyCode));
                        Tile(row.RelativeItem(), "Pending", Money.Format(report.PendingMinor, report.CurrencyCode));
                        Tile(row.RelativeItem(), "Overdue", Money.Format(report.OverdueMinor, report.CurrencyCode));
                    });

                    col.Item().Text("Class-wise Dues").FontSize(12).SemiBold();
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); });
                        static IContainer H(IContainer c) => c.Background(Colors.Indigo.Lighten5).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(5);
                        static IContainer B(IContainer c) => c.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5);
                        t.Header(h =>
                        {
                            h.Cell().Element(H).Text("Class").SemiBold();
                            h.Cell().Element(H).AlignRight().Text("Expected").SemiBold();
                            h.Cell().Element(H).AlignRight().Text("Collected").SemiBold();
                            h.Cell().Element(H).AlignRight().Text("Pending").SemiBold();
                        });
                        foreach (var row in report.ByClass)
                        {
                            t.Cell().Element(B).Text(row.ClassRoomName);
                            t.Cell().Element(B).AlignRight().Text(Money.Format(row.ExpectedMinor, report.CurrencyCode));
                            t.Cell().Element(B).AlignRight().Text(Money.Format(row.CollectedMinor, report.CurrencyCode));
                            t.Cell().Element(B).AlignRight().Text(Money.Format(row.PendingMinor, report.CurrencyCode));
                        }
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public byte[] GenerateFeeReportExcel(FeeReportDto report)
    {
        using var wb = new XLWorkbook();
        var summary = wb.Worksheets.Add("Summary");
        summary.Cell(1, 1).Value = "Metric";
        summary.Cell(1, 2).Value = "Amount (INR)";
        summary.Range(1, 1, 1, 2).Style.Font.Bold = true;
        summary.Cell(2, 1).Value = "Expected"; summary.Cell(2, 2).Value = Money.ToMajor(report.ExpectedMinor);
        summary.Cell(3, 1).Value = "Collected"; summary.Cell(3, 2).Value = Money.ToMajor(report.CollectedMinor);
        summary.Cell(4, 1).Value = "Pending"; summary.Cell(4, 2).Value = Money.ToMajor(report.PendingMinor);
        summary.Cell(5, 1).Value = "Overdue"; summary.Cell(5, 2).Value = Money.ToMajor(report.OverdueMinor);
        summary.Cell(6, 1).Value = "Discounts Given"; summary.Cell(6, 2).Value = Money.ToMajor(report.DiscountsGivenMinor);
        summary.Cell(7, 1).Value = "Refunds Processed"; summary.Cell(7, 2).Value = Money.ToMajor(report.RefundsProcessedMinor);
        summary.Columns().AdjustToContents();

        var classes = wb.Worksheets.Add("By Class");
        classes.Cell(1, 1).Value = "Class";
        classes.Cell(1, 2).Value = "Expected (INR)";
        classes.Cell(1, 3).Value = "Collected (INR)";
        classes.Cell(1, 4).Value = "Pending (INR)";
        classes.Range(1, 1, 1, 4).Style.Font.Bold = true;
        for (var i = 0; i < report.ByClass.Count; i++)
        {
            var r = report.ByClass[i];
            classes.Cell(i + 2, 1).Value = r.ClassRoomName;
            classes.Cell(i + 2, 2).Value = Money.ToMajor(r.ExpectedMinor);
            classes.Cell(i + 2, 3).Value = Money.ToMajor(r.CollectedMinor);
            classes.Cell(i + 2, 4).Value = Money.ToMajor(r.PendingMinor);
        }
        classes.Columns().AdjustToContents();

        var monthly = wb.Worksheets.Add("Monthly");
        monthly.Cell(1, 1).Value = "Month";
        monthly.Cell(1, 2).Value = "Collected (INR)";
        monthly.Cell(1, 3).Value = "Payments";
        monthly.Range(1, 1, 1, 3).Style.Font.Bold = true;
        for (var i = 0; i < report.MonthlyCollections.Count; i++)
        {
            var m = report.MonthlyCollections[i];
            monthly.Cell(i + 2, 1).Value = m.Month;
            monthly.Cell(i + 2, 2).Value = Money.ToMajor(m.CollectedMinor);
            monthly.Cell(i + 2, 3).Value = m.PaymentCount;
        }
        monthly.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Tile(IContainer c, string label, string value)
    {
        c.Border(1).BorderColor(Colors.Indigo.Lighten3).Background(Colors.Indigo.Lighten5).Padding(8).Column(col =>
        {
            col.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken1);
            col.Item().Text(value).FontSize(11).Bold().FontColor(Colors.Indigo.Darken2);
        });
    }
}
