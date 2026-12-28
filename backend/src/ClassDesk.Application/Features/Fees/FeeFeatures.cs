using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Fees;

public sealed record FeeHeadDto(Guid Id, string Code, string Name, bool IsRecurring, bool IsActive);
public sealed record SaveFeeHeadRequest(string Code, string Name, bool IsRecurring = true, bool IsActive = true);

public sealed record FeeInstalmentDto(Guid Id, Guid FeeHeadId, string FeeHeadName, string Label, long AmountMinor, DateOnly DueDate, int SortOrder);
public sealed record FeeInstalmentInput(Guid FeeHeadId, string Label, long AmountMinor, DateOnly DueDate, int SortOrder);
public sealed record FeeStructureDto(Guid Id, Guid AcademicYearId, Guid ClassRoomId, string ClassRoomName, string CurrencyCode, FeeFrequency Frequency, bool IsActive, long TotalMinor, IReadOnlyList<FeeInstalmentDto> Instalments);
public sealed record CreateFeeStructureRequest(Guid AcademicYearId, Guid ClassRoomId, FeeFrequency Frequency, IReadOnlyList<FeeInstalmentInput> Instalments);

public sealed record DiscountDto(
    Guid Id, Guid AcademicYearId, Guid StudentId, string StudentName, Guid? FeeHeadId, string? FeeHeadName,
    DiscountKind Kind, DiscountValueType ValueType, long FixedAmountMinor, decimal PercentValue, string Reason,
    ApprovalStatus ApprovalStatus, string RequestedByName, string? ApprovedByName, DateTime? ApprovedAtUtc);
public sealed record CreateDiscountRequest(
    Guid AcademicYearId, Guid StudentId, Guid? FeeHeadId, DiscountKind Kind, DiscountValueType ValueType,
    long FixedAmountMinor, decimal PercentValue, string Reason);
public sealed record ReviewApprovalRequest(bool Approve, string? Note = null);

public sealed record InvoiceItemDto(Guid Id, Guid? FeeHeadId, string Description, long AmountMinor, long DiscountMinor, InvoiceItemType ItemType);
public sealed record InvoiceDto(
    Guid Id, string InvoiceNumber, Guid AcademicYearId, Guid StudentId, string StudentName, string AdmissionNumber,
    string ClassRoomName, string SectionName, string CurrencyCode, DateOnly IssueDate, DateOnly DueDate,
    long SubtotalMinor, long DiscountMinor, long LateFeeMinor, long TotalMinor, long PaidMinor, long DueMinor,
    InvoiceStatus Status, int DaysOverdue, IReadOnlyList<InvoiceItemDto> Items);

public sealed record GenerateInvoicesRequest(Guid AcademicYearId, Guid ClassRoomId, DateOnly? IssueDate = null);
public sealed record GenerateInvoicesResult(int GeneratedCount, int SkippedCount, long TotalBilledMinor);

public sealed record PaymentDto(
    Guid Id, Guid StudentId, string StudentName, PaymentMode Mode, long AmountMinor, long UnallocatedAdvanceMinor,
    string CurrencyCode, PaymentStatus Status, string? GatewayOrderId, string? GatewayPaymentId,
    string? ReferenceNumber, string? ReceiptNumber, DateTime? PaidAtUtc);

public sealed record RecordOfflinePaymentRequest(
    Guid StudentId, PaymentMode Mode, long AmountMinor, IReadOnlyList<Guid>? InvoiceIds,
    string? ReferenceNumber, string? IdempotencyKey, string? Notes, DateTime? PaidAtUtc = null);

public sealed record CreateRazorpayOrderRequest(IReadOnlyList<Guid> InvoiceIds, long? PartialAmountMinor = null);
public sealed record RazorpayOrderResponse(Guid PaymentId, string GatewayOrderId, string KeyId, long AmountMinor, string CurrencyCode, string Provider);
public sealed record VerifyRazorpayPaymentRequest(string GatewayOrderId, string GatewayPaymentId, string Signature);

public sealed record RefundDto(
    Guid Id, Guid PaymentId, string StudentName, string? ReceiptNumber, long AmountMinor, string Reason,
    RefundStatus Status, string InitiatedByName, string? ApprovedByName, DateTime? ProcessedAtUtc);
public sealed record CreateRefundRequest(Guid PaymentId, long AmountMinor, string Reason);

public sealed record StudentFeeLedgerDto(
    Guid StudentId, string StudentName, string AdmissionNumber, string CurrencyCode,
    long TotalExpectedMinor, long TotalPaidMinor, long TotalPendingMinor, long TotalOverdueMinor,
    long AdvanceCreditMinor, DateOnly? NextDueDate,
    IReadOnlyList<InvoiceDto> Invoices, IReadOnlyList<PaymentDto> Payments);

public sealed record DefaulterDto(
    Guid StudentId, string StudentName, string AdmissionNumber, string ClassRoomName, string SectionName,
    string? ParentPhone, int OverdueInvoiceCount, long OverdueAmountMinor, int MaxDaysOverdue, DateOnly OldestDueDate);

public sealed record MonthlyCollectionPoint(string Month, long CollectedMinor, int PaymentCount);
public sealed record ModeBreakdownPoint(string Mode, long CollectedMinor, int PaymentCount);
public sealed record ClassDuesPoint(string ClassRoomName, long ExpectedMinor, long CollectedMinor, long PendingMinor);
public sealed record FeeReportDto(
    string CurrencyCode, long ExpectedMinor, long CollectedMinor, long PendingMinor, long OverdueMinor,
    long DiscountsGivenMinor, long RefundsProcessedMinor,
    IReadOnlyList<MonthlyCollectionPoint> MonthlyCollections,
    IReadOnlyList<ModeBreakdownPoint> ByPaymentMode,
    IReadOnlyList<ClassDuesPoint> ByClass);

public sealed record FeeReceiptPdfModel(
    string SchoolName, string SchoolLocation, string ReceiptNumber, DateTime IssuedAtUtc,
    string StudentName, string AdmissionNumber, string ClassAndSection,
    string PaymentMode, string? ReferenceNumber, long AmountMinor, long AdvanceMinor, string CurrencyCode,
    IReadOnlyList<(string InvoiceNumber, string Description, long AllocatedMinor)> Allocations);

public interface IFeeReceiptPdfService
{
    byte[] GenerateReceipt(FeeReceiptPdfModel model);
    byte[] GenerateFeeReportPdf(string schoolName, FeeReportDto report);
    byte[] GenerateFeeReportExcel(FeeReportDto report);
}

public sealed class SaveFeeHeadValidator : AbstractValidator<SaveFeeHeadRequest>
{
    public SaveFeeHeadValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
    }
}

public sealed class RecordOfflinePaymentValidator : AbstractValidator<RecordOfflinePaymentRequest>
{
    public RecordOfflinePaymentValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.AmountMinor).GreaterThan(0).WithMessage("Payment amount must be greater than zero.");
        RuleFor(x => x.Mode).NotEqual(PaymentMode.Razorpay).WithMessage("Use Razorpay endpoint for online payments.");
    }
}

public static class FeeCalculator
{
    public static long ComputeDiscountMinor(long baseMinor, DiscountValueType valueType, long fixedAmountMinor, decimal percentValue)
    {
        if (baseMinor <= 0) return 0;
        var raw = valueType == DiscountValueType.Fixed
            ? Math.Max(0, fixedAmountMinor)
            : Money.ApplyPercentDiscount(baseMinor, percentValue);
        return Math.Min(raw, baseMinor);
    }

    public static long ComputeLateFineMinor(DateOnly dueDate, DateOnly asOfDate, long paidMinor, long invoiceTotalBeforeFineMinor, long perDayMinor)
    {
        if (perDayMinor <= 0 || asOfDate <= dueDate || paidMinor >= invoiceTotalBeforeFineMinor) return 0;
        var days = asOfDate.DayNumber - dueDate.DayNumber;
        return checked(days * perDayMinor);
    }

    public static InvoiceStatus ResolveStatus(long totalMinor, long paidMinor, DateOnly dueDate, DateOnly asOfDate)
    {
        if (totalMinor <= 0 || paidMinor >= totalMinor) return InvoiceStatus.Paid;
        if (paidMinor > 0) return asOfDate > dueDate ? InvoiceStatus.Overdue : InvoiceStatus.Partial;
        return asOfDate > dueDate ? InvoiceStatus.Overdue : InvoiceStatus.Unpaid;
    }
}

public interface IFeeService
{
    Task<IReadOnlyList<FeeHeadDto>> GetHeadsAsync(CancellationToken ct = default);
    Task<FeeHeadDto> CreateHeadAsync(SaveFeeHeadRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<FeeStructureDto>> GetStructuresAsync(Guid? academicYearId = null, CancellationToken ct = default);
    Task<FeeStructureDto> CreateStructureAsync(CreateFeeStructureRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<DiscountDto>> GetDiscountsAsync(Guid? academicYearId = null, ApprovalStatus? status = null, CancellationToken ct = default);
    Task<DiscountDto> CreateDiscountAsync(CreateDiscountRequest request, CancellationToken ct = default);
    Task<DiscountDto> ReviewDiscountAsync(Guid id, ReviewApprovalRequest request, CancellationToken ct = default);

    Task<GenerateInvoicesResult> GenerateInvoicesAsync(GenerateInvoicesRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<InvoiceDto>> GetInvoicesAsync(Guid? academicYearId = null, Guid? classRoomId = null, InvoiceStatus? status = null, string? search = null, bool overdueOnly = false, CancellationToken ct = default);
    Task<StudentFeeLedgerDto> GetStudentLedgerAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default);
    Task<StudentFeeLedgerDto> GetMyFeesAsync(Guid? academicYearId = null, CancellationToken ct = default);

    Task<PaymentDto> RecordOfflinePaymentAsync(RecordOfflinePaymentRequest request, CancellationToken ct = default);
    Task<RazorpayOrderResponse> CreateRazorpayOrderAsync(CreateRazorpayOrderRequest request, CancellationToken ct = default);
    Task<PaymentDto> VerifyRazorpayPaymentAsync(VerifyRazorpayPaymentRequest request, CancellationToken ct = default);
    Task<bool> ProcessRazorpayWebhookAsync(string rawPayload, string signatureHeader, string eventId, CancellationToken ct = default);

    Task<byte[]> GenerateReceiptPdfAsync(Guid paymentId, CancellationToken ct = default);

    Task<IReadOnlyList<RefundDto>> GetRefundsAsync(RefundStatus? status = null, CancellationToken ct = default);
    Task<RefundDto> CreateRefundAsync(CreateRefundRequest request, CancellationToken ct = default);
    Task<RefundDto> ReviewRefundAsync(Guid id, ReviewApprovalRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<DefaulterDto>> GetDefaultersAsync(Guid? academicYearId = null, Guid? classRoomId = null, long minAmountMinor = 0, int minDaysOverdue = 0, CancellationToken ct = default);
    Task<int> SendDefaulterRemindersAsync(Guid? academicYearId = null, Guid? classRoomId = null, CancellationToken ct = default);

    Task<FeeReportDto> GetReportAsync(Guid? academicYearId = null, CancellationToken ct = default);
    Task<byte[]> ExportReportExcelAsync(Guid? academicYearId = null, CancellationToken ct = default);
    Task<byte[]> ExportReportPdfAsync(Guid? academicYearId = null, CancellationToken ct = default);
}

public sealed class FeeService(
    IAppDbContext db,
    IPaymentGatewayService gateway,
    IFeeReceiptPdfService pdfService,
    INotificationSender notificationSender,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IFeeService
{
    public async Task<IReadOnlyList<FeeHeadDto>> GetHeadsAsync(CancellationToken ct = default) =>
        await db.FeeHeads.AsNoTracking().OrderBy(h => h.Name)
            .Select(h => new FeeHeadDto(h.Id, h.Code, h.Name, h.IsRecurring, h.IsActive)).ToListAsync(ct);

    public async Task<FeeHeadDto> CreateHeadAsync(SaveFeeHeadRequest request, CancellationToken ct = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.FeeHeads.AnyAsync(h => h.Code == code, ct))
            throw new DomainException("FEE_HEAD_EXISTS", $"Fee head '{code}' already exists.", 409);

        var entity = new FeeHead { Code = code, Name = request.Name.Trim(), IsRecurring = request.IsRecurring, IsActive = request.IsActive };
        db.FeeHeads.Add(entity);
        Audit("FEE_HEAD_CREATED", nameof(FeeHead), entity.Id.ToString(), null, entity);
        await db.SaveChangesAsync(ct);
        return new FeeHeadDto(entity.Id, entity.Code, entity.Name, entity.IsRecurring, entity.IsActive);
    }

    public async Task<IReadOnlyList<FeeStructureDto>> GetStructuresAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var list = await db.FeeStructures.AsNoTracking()
            .Include(fs => fs.ClassRoom)
            .Include(fs => fs.Instalments).ThenInclude(i => i.FeeHead)
            .Where(fs => fs.AcademicYearId == yearId)
            .OrderBy(fs => fs.ClassRoom.SortOrder)
            .ToListAsync(ct);

        return list.Select(fs => new FeeStructureDto(
            fs.Id, fs.AcademicYearId, fs.ClassRoomId, fs.ClassRoom.Name, fs.CurrencyCode, fs.Frequency, fs.IsActive,
            fs.Instalments.Sum(i => i.AmountMinor),
            fs.Instalments.OrderBy(i => i.SortOrder)
                .Select(i => new FeeInstalmentDto(i.Id, i.FeeHeadId, i.FeeHead.Name, i.Label, i.AmountMinor, i.DueDate, i.SortOrder)).ToList()))
            .ToList();
    }

    public async Task<FeeStructureDto> CreateStructureAsync(CreateFeeStructureRequest request, CancellationToken ct = default)
    {
        if (request.Instalments.Count == 0)
            throw new DomainException("INSTALMENTS_REQUIRED", "Add at least one instalment line.", 400);

        var fs = new FeeStructure
        {
            AcademicYearId = request.AcademicYearId,
            ClassRoomId = request.ClassRoomId,
            CurrencyCode = Money.DefaultCurrency,
            Frequency = request.Frequency,
            IsActive = true
        };
        foreach (var inst in request.Instalments)
        {
            if (inst.AmountMinor <= 0)
                throw new DomainException("INVALID_AMOUNT", "Instalment amount must be positive.", 400);
            fs.Instalments.Add(new FeeInstalment
            {
                FeeStructureId = fs.Id, FeeHeadId = inst.FeeHeadId, Label = inst.Label.Trim(),
                AmountMinor = inst.AmountMinor, DueDate = inst.DueDate, SortOrder = inst.SortOrder
            });
        }
        db.FeeStructures.Add(fs);
        Audit("FEE_STRUCTURE_CREATED", nameof(FeeStructure), fs.Id.ToString(), null, new { request.ClassRoomId, Lines = request.Instalments.Count });
        await db.SaveChangesAsync(ct);

        return (await GetStructuresAsync(fs.AcademicYearId, ct)).First(x => x.Id == fs.Id);
    }

    public async Task<IReadOnlyList<DiscountDto>> GetDiscountsAsync(Guid? academicYearId = null, ApprovalStatus? status = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var q = db.Discounts.AsNoTracking()
            .Include(d => d.Student)
            .Include(d => d.FeeHead)
            .Include(d => d.RequestedByUser)
            .Include(d => d.ApprovedByUser)
            .Where(d => d.AcademicYearId == yearId);

        if (status.HasValue) q = q.Where(d => d.ApprovalStatus == status.Value);

        return await q.OrderByDescending(d => d.CreatedAtUtc)
            .Select(d => new DiscountDto(
                d.Id, d.AcademicYearId, d.StudentId, d.Student.FullName, d.FeeHeadId, d.FeeHead != null ? d.FeeHead.Name : null,
                d.Kind, d.ValueType, d.FixedAmountMinor, d.PercentValue, d.Reason,
                d.ApprovalStatus, d.RequestedByUser.FullName, d.ApprovedByUser != null ? d.ApprovedByUser.FullName : null, d.ApprovedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<DiscountDto> CreateDiscountAsync(CreateDiscountRequest request, CancellationToken ct = default)
    {
        var uid = RequireUserId();
        var isAdmin = IsAdmin();
        var threshold = await GetLongSettingAsync("fees.makerCheckerDiscountThresholdMinor", 500_000L, ct);
        var needsApproval = !isAdmin && (
            (request.ValueType == DiscountValueType.Fixed && request.FixedAmountMinor >= threshold) ||
            (request.ValueType == DiscountValueType.Percent && request.PercentValue >= 10m));

        var discount = new Discount
        {
            AcademicYearId = request.AcademicYearId,
            StudentId = request.StudentId,
            FeeHeadId = request.FeeHeadId,
            Kind = request.Kind,
            ValueType = request.ValueType,
            FixedAmountMinor = Math.Max(0, request.FixedAmountMinor),
            PercentValue = Math.Clamp(request.PercentValue, 0m, 100m),
            Reason = request.Reason.Trim(),
            RequestedByUserId = uid,
            ApprovalStatus = needsApproval ? ApprovalStatus.Pending : ApprovalStatus.Approved,
            ApprovedByUserId = needsApproval ? null : uid,
            ApprovedAtUtc = needsApproval ? null : clock.UtcNow
        };
        db.Discounts.Add(discount);
        Audit("DISCOUNT_CREATED", nameof(Discount), discount.Id.ToString(), null,
            new { discount.StudentId, discount.Kind, discount.FixedAmountMinor, discount.PercentValue, discount.ApprovalStatus });
        await db.SaveChangesAsync(ct);

        return (await GetDiscountsAsync(discount.AcademicYearId, null, ct)).First(d => d.Id == discount.Id);
    }

    public async Task<DiscountDto> ReviewDiscountAsync(Guid id, ReviewApprovalRequest request, CancellationToken ct = default)
    {
        var discount = await db.Discounts.FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new DomainException("DISCOUNT_NOT_FOUND", "Discount request not found.", 404);
        if (discount.ApprovalStatus != ApprovalStatus.Pending)
            throw new DomainException("DISCOUNT_ALREADY_REVIEWED", discount.ApprovalStatus == ApprovalStatus.Rejected
                ? "This discount has already been rejected."
                : "This discount has already been approved.", 409);

        discount.ApprovalStatus = request.Approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        discount.ApprovedByUserId = RequireUserId();
        discount.ApprovedAtUtc = clock.UtcNow;

        Audit(request.Approve ? "DISCOUNT_APPROVED" : "DISCOUNT_REJECTED", nameof(Discount), discount.Id.ToString(), null, new { request.Note });
        await db.SaveChangesAsync(ct);
        return (await GetDiscountsAsync(discount.AcademicYearId, null, ct)).First(d => d.Id == discount.Id);
    }

    public async Task<GenerateInvoicesResult> GenerateInvoicesAsync(GenerateInvoicesRequest request, CancellationToken ct = default)
    {
        var structure = await db.FeeStructures
            .Include(fs => fs.Instalments).ThenInclude(i => i.FeeHead)
            .FirstOrDefaultAsync(fs => fs.AcademicYearId == request.AcademicYearId && fs.ClassRoomId == request.ClassRoomId && fs.IsActive, ct)
            ?? throw new DomainException("FEE_STRUCTURE_NOT_FOUND", "No active fee structure found for this class and academic year.", 404);

        var students = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.AcademicYearId == request.AcademicYearId && e.ClassRoomId == request.ClassRoomId && e.Status == EnrollmentStatus.Active)
            .Select(e => e.StudentId).Distinct().ToListAsync(ct);

        var approvedDiscounts = await db.Discounts.AsNoTracking()
            .Where(d => d.AcademicYearId == request.AcademicYearId && students.Contains(d.StudentId) && d.ApprovalStatus == ApprovalStatus.Approved)
            .ToListAsync(ct);

        var existingItemDescs = await db.InvoiceItems.AsNoTracking()
            .Where(i => i.Invoice.AcademicYearId == request.AcademicYearId && students.Contains(i.Invoice.StudentId))
            .Select(i => new { i.Invoice.StudentId, i.Description })
            .ToListAsync(ct);
        var billedKeys = existingItemDescs.Select(x => $"{x.StudentId}|{x.Description}").ToHashSet(StringComparer.OrdinalIgnoreCase);

        var issueDate = request.IssueDate ?? DateOnly.FromDateTime(clock.UtcNow);
        int generated = 0, skipped = 0;
        long totalBilled = 0;

        foreach (var studentId in students)
        {
            foreach (var inst in structure.Instalments.OrderBy(i => i.SortOrder))
            {
                var key = $"{studentId}|{inst.Label}";
                if (billedKeys.Contains(key)) { skipped++; continue; }

                var applicableDiscounts = approvedDiscounts
                    .Where(d => d.StudentId == studentId && (d.FeeHeadId == null || d.FeeHeadId == inst.FeeHeadId)).ToList();

                var discountMinor = 0L;
                Guid? usedDiscountId = null;
                foreach (var d in applicableDiscounts)
                {
                    var dAmt = FeeCalculator.ComputeDiscountMinor(inst.AmountMinor - discountMinor, d.ValueType, d.FixedAmountMinor, d.PercentValue);
                    discountMinor += dAmt;
                    usedDiscountId ??= d.Id;
                }

                var totalMinor = Math.Max(0, inst.AmountMinor - discountMinor);
                var invoiceNo = await NextSequenceAsync("INVOICE", "INV-2026-", ct);
                var inv = new Invoice
                {
                    InvoiceNumber = invoiceNo,
                    AcademicYearId = request.AcademicYearId,
                    StudentId = studentId,
                    CurrencyCode = structure.CurrencyCode,
                    IssueDate = issueDate,
                    DueDate = inst.DueDate,
                    SubtotalMinor = inst.AmountMinor,
                    DiscountMinor = discountMinor,
                    LateFeeMinor = 0,
                    TotalMinor = totalMinor,
                    PaidMinor = 0,
                    Status = FeeCalculator.ResolveStatus(totalMinor, 0, inst.DueDate, DateOnly.FromDateTime(clock.UtcNow))
                };
                inv.Items.Add(new InvoiceItem
                {
                    InvoiceId = inv.Id, FeeHeadId = inst.FeeHeadId, DiscountId = usedDiscountId,
                    Description = inst.Label, AmountMinor = inst.AmountMinor, DiscountMinor = discountMinor, ItemType = InvoiceItemType.Fee
                });
                db.Invoices.Add(inv);
                billedKeys.Add(key);
                generated++;
                totalBilled += totalMinor;
            }
        }

        if (generated > 0)
        {
            Audit("INVOICES_GENERATED", nameof(Invoice), request.ClassRoomId.ToString(), null, new { generated, skipped, totalBilled });
            await db.SaveChangesAsync(ct);
        }

        return new GenerateInvoicesResult(generated, skipped, totalBilled);
    }

    public async Task<IReadOnlyList<InvoiceDto>> GetInvoicesAsync(
        Guid? academicYearId = null, Guid? classRoomId = null, InvoiceStatus? status = null, string? search = null, bool overdueOnly = false, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var q = db.Invoices.AsNoTracking()
            .Include(i => i.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.ClassRoom)
            .Include(i => i.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.Section)
            .Include(i => i.Items)
            .Where(i => i.AcademicYearId == yearId);

        if (classRoomId.HasValue)
            q = q.Where(i => i.Student.Enrollments.Any(e => e.AcademicYearId == yearId && e.ClassRoomId == classRoomId.Value));
        if (status.HasValue) q = q.Where(i => i.Status == status.Value);
        if (overdueOnly) q = q.Where(i => i.DueDate < today && i.PaidMinor < i.TotalMinor && i.Status != InvoiceStatus.Cancelled);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(i => i.InvoiceNumber.ToLower().Contains(term) || i.Student.FullName.ToLower().Contains(term) || i.Student.AdmissionNumber.ToLower().Contains(term));
        }

        var list = await q.OrderByDescending(i => i.DueDate).ToListAsync(ct);
        return list.Select(i => MapInvoice(i, yearId, today)).ToList();
    }

    public async Task<StudentFeeLedgerDto> GetMyFeesAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var uid = RequireUserId();
        var studentId = await db.Students.Where(s => s.UserId == uid).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student profile required.", 404);
        return await GetStudentLedgerAsync(studentId, academicYearId, ct);
    }

    public async Task<StudentFeeLedgerDto> GetStudentLedgerAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        var invoices = await db.Invoices.AsNoTracking()
            .Include(i => i.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.ClassRoom)
            .Include(i => i.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.Section)
            .Include(i => i.Items)
            .Where(i => i.StudentId == studentId && i.AcademicYearId == yearId)
            .OrderBy(i => i.DueDate).ToListAsync(ct);

        var payments = await db.Payments.AsNoTracking()
            .Include(p => p.Student)
            .Include(p => p.Receipt)
            .Where(p => p.StudentId == studentId)
            .OrderByDescending(p => p.CreatedAtUtc).ToListAsync(ct);

        var invDtos = invoices.Select(i => MapInvoice(i, yearId, today)).ToList();
        var expected = invDtos.Sum(i => i.TotalMinor);
        var paid = invDtos.Sum(i => i.PaidMinor);
        var pending = invDtos.Sum(i => i.DueMinor);
        var overdue = invDtos.Where(i => i.DaysOverdue > 0 && i.DueMinor > 0).Sum(i => i.DueMinor);
        var advance = payments.Where(p => p.Status == PaymentStatus.Succeeded).Sum(p => p.UnallocatedAdvanceMinor);
        var nextDue = invDtos.Where(i => i.DueMinor > 0).OrderBy(i => i.DueDate).Select(i => (DateOnly?)i.DueDate).FirstOrDefault();

        return new StudentFeeLedgerDto(
            student.Id, student.FullName, student.AdmissionNumber, Money.DefaultCurrency,
            expected, paid, pending, overdue, advance, nextDue,
            invDtos, payments.Select(MapPayment).ToList());
    }

    public async Task<PaymentDto> RecordOfflinePaymentAsync(RecordOfflinePaymentRequest request, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var dup = await db.Payments.Include(p => p.Student).Include(p => p.Receipt)
                .FirstOrDefaultAsync(p => p.IdempotencyKey == request.IdempotencyKey, ct);
            if (dup is not null) return MapPayment(dup);
        }

        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == request.StudentId, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        var payment = new Payment
        {
            StudentId = student.Id,
            Mode = request.Mode,
            AmountMinor = request.AmountMinor,
            CurrencyCode = Money.DefaultCurrency,
            Status = PaymentStatus.Succeeded,
            ReferenceNumber = request.ReferenceNumber?.Trim(),
            IdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? $"off-{Guid.NewGuid():N}" : request.IdempotencyKey.Trim(),
            Notes = request.Notes?.Trim(),
            PaidAtUtc = request.PaidAtUtc ?? clock.UtcNow,
            RecordedByUserId = currentUser.UserId
        };
        db.Payments.Add(payment);

        await AllocatePaymentAsync(payment, request.InvoiceIds, ct);

        var receiptNo = await NextSequenceAsync("RECEIPT", "RCP-2026-", ct);
        db.Receipts.Add(new Receipt { PaymentId = payment.Id, ReceiptNumber = receiptNo, IssuedAtUtc = clock.UtcNow });

        await notificationSender.SendAsync(student.UserId, NotificationChannel.Push,
            "Fee Payment Received",
            $"Received {Money.Format(payment.AmountMinor)} via {payment.Mode}. Receipt: {receiptNo}.", ct: ct);

        Audit("OFFLINE_PAYMENT_RECORDED", nameof(Payment), payment.Id.ToString(), null,
            new { student.FullName, payment.Mode, payment.AmountMinor, payment.UnallocatedAdvanceMinor, receiptNo });
        await db.SaveChangesAsync(ct);

        return (await db.Payments.AsNoTracking().Include(p => p.Student).Include(p => p.Receipt)
            .FirstAsync(p => p.Id == payment.Id, ct)).Pipe(MapPayment);
    }

    public async Task<RazorpayOrderResponse> CreateRazorpayOrderAsync(CreateRazorpayOrderRequest request, CancellationToken ct = default)
    {
        if (request.InvoiceIds.Count == 0)
            throw new DomainException("INVOICES_REQUIRED", "Select at least one invoice to pay.", 400);

        // NEVER trust amount from client — always compute server-side from database balances!
        var invoices = await db.Invoices.Where(i => request.InvoiceIds.Contains(i.Id)).ToListAsync(ct);
        if (invoices.Count != request.InvoiceIds.Distinct().Count())
            throw new DomainException("INVOICE_NOT_FOUND", "One or more selected invoices were not found.", 404);

        var studentId = invoices.Select(i => i.StudentId).Distinct().ToList();
        if (studentId.Count != 1)
            throw new DomainException("MULTI_STUDENT_FORBIDDEN", "All selected invoices must belong to the same student.", 400);

        if (currentUser.IsInRole(RoleCodes.Student) && !IsAdmin())
        {
            var myStudentId = await db.Students.Where(s => s.UserId == currentUser.UserId).Select(s => s.Id).FirstOrDefaultAsync(ct);
            if (myStudentId != studentId[0])
                throw new DomainException("FORBIDDEN_INVOICE", "You can only pay your own invoices.", 403);
        }
        else if (currentUser.IsInRole(RoleCodes.Parent) && !IsAdmin())
        {
            var ownsChild = await db.ParentStudents.AnyAsync(ps => ps.Parent.UserId == currentUser.UserId && ps.StudentId == studentId[0], ct);
            if (!ownsChild)
                throw new DomainException("FORBIDDEN_INVOICE", "You can only pay invoices for your linked children.", 403);
        }

        var dueTotal = invoices.Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));
        if (dueTotal <= 0)
            throw new DomainException("ALREADY_PAID", "Selected invoices are already paid in full.", 400);

        var payableMinor = dueTotal;
        if (request.PartialAmountMinor.HasValue && request.PartialAmountMinor.Value != dueTotal)
        {
            var allowPartial = await GetBoolSettingAsync("fees.partialPaymentEnabled", true, ct);
            if (!allowPartial)
                throw new DomainException("PARTIAL_DISABLED", "Partial payments are currently disabled.", 400);
            if (request.PartialAmountMinor.Value <= 0 || request.PartialAmountMinor.Value > dueTotal)
                throw new DomainException("INVALID_PARTIAL_AMOUNT", $"Amount must be between 1 paise and {Money.Format(dueTotal)}.", 400);
            payableMinor = request.PartialAmountMinor.Value;
        }

        var receiptRef = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        var order = await gateway.CreateOrderAsync(new PaymentOrderRequest(payableMinor, Money.DefaultCurrency, receiptRef), ct);

        var payment = new Payment
        {
            StudentId = studentId[0],
            Mode = PaymentMode.Razorpay,
            AmountMinor = payableMinor,
            CurrencyCode = order.CurrencyCode,
            Status = PaymentStatus.Pending,
            GatewayOrderId = order.GatewayOrderId,
            IdempotencyKey = order.GatewayOrderId,
            Notes = JsonSerializer.Serialize(new { invoiceIds = request.InvoiceIds.Distinct().ToList() }),
            RecordedByUserId = currentUser.UserId
        };
        db.Payments.Add(payment);
        Audit("RAZORPAY_ORDER_CREATED", nameof(Payment), payment.Id.ToString(), null, new { order.GatewayOrderId, payableMinor });
        await db.SaveChangesAsync(ct);

        return new RazorpayOrderResponse(payment.Id, order.GatewayOrderId, order.KeyId, order.AmountMinor, order.CurrencyCode, gateway.ProviderName);
    }

    public async Task<PaymentDto> VerifyRazorpayPaymentAsync(VerifyRazorpayPaymentRequest request, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Student).Include(p => p.Receipt)
            .FirstOrDefaultAsync(p => p.GatewayOrderId == request.GatewayOrderId, ct)
            ?? throw new DomainException("PAYMENT_NOT_FOUND", "Payment order not found.", 404);

        // Idempotent: already succeeded -> return safely without double-crediting
        if (payment.Status == PaymentStatus.Succeeded)
            return MapPayment(payment);

        var valid = gateway.VerifyPaymentSignature(new PaymentVerificationRequest(request.GatewayOrderId, request.GatewayPaymentId, request.Signature));
        if (!valid)
        {
            payment.Status = PaymentStatus.Failed;
            Audit("RAZORPAY_SIGNATURE_FAILED", nameof(Payment), payment.Id.ToString(), null, new { request.GatewayOrderId });
            await db.SaveChangesAsync(ct);
            throw new DomainException("INVALID_SIGNATURE", "Payment signature verification failed.", 400);
        }

        await MarkOnlinePaymentSucceededAsync(payment, request.GatewayPaymentId, ct);
        return (await db.Payments.AsNoTracking().Include(p => p.Student).Include(p => p.Receipt).FirstAsync(p => p.Id == payment.Id, ct)).Pipe(MapPayment);
    }

    public async Task<bool> ProcessRazorpayWebhookAsync(string rawPayload, string signatureHeader, string eventId, CancellationToken ct = default)
    {
        if (!gateway.VerifyWebhookSignature(rawPayload, signatureHeader))
            throw new DomainException("INVALID_WEBHOOK_SIGNATURE", "Invalid webhook signature.", 400);

        if (await db.WebhookEvents.AnyAsync(w => w.Provider == "RAZORPAY" && w.ProviderEventId == eventId, ct))
            return false; // Already processed (idempotent)

        var wh = new WebhookEvent { Provider = "RAZORPAY", ProviderEventId = eventId, PayloadJson = rawPayload, Status = WebhookEventStatus.Received };
        db.WebhookEvents.Add(wh);

        try
        {
            using var doc = JsonDocument.Parse(rawPayload);
            var evt = doc.RootElement.TryGetProperty("event", out var evProp) ? evProp.GetString() : null;
            var orderId = doc.RootElement.TryGetProperty("orderId", out var oProp) ? oProp.GetString() : null;
            var paymentId = doc.RootElement.TryGetProperty("paymentId", out var pProp) ? pProp.GetString() : null;

            if (!string.IsNullOrWhiteSpace(orderId))
            {
                var payment = await db.Payments.Include(p => p.Student).FirstOrDefaultAsync(p => p.GatewayOrderId == orderId, ct);
                if (payment is not null && payment.Status != PaymentStatus.Succeeded)
                {
                    if (evt == "payment.captured" && !string.IsNullOrWhiteSpace(paymentId))
                        await MarkOnlinePaymentSucceededAsync(payment, paymentId, ct);
                    else if (evt == "payment.failed")
                        payment.Status = PaymentStatus.Failed;
                }
            }

            wh.Status = WebhookEventStatus.Processed;
            wh.ProcessedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex)
        {
            wh.Status = WebhookEventStatus.Failed;
            wh.ErrorMessage = ex.Message;
            await db.SaveChangesAsync(ct);
            throw;
        }
    }

    public async Task<byte[]> GenerateReceiptPdfAsync(Guid paymentId, CancellationToken ct = default)
    {
        var payment = await db.Payments.AsNoTracking()
            .Include(p => p.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.ClassRoom)
            .Include(p => p.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.Section)
            .Include(p => p.Receipt)
            .Include(p => p.Allocations).ThenInclude(a => a.Invoice)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new DomainException("PAYMENT_NOT_FOUND", "Payment not found.", 404);

        if (!IsAdmin() && !currentUser.IsInRole(RoleCodes.Accountant))
        {
            var uid = currentUser.UserId;
            var isOwnStudent = uid.HasValue && payment.Student.UserId == uid.Value;
            var isLinkedParent = uid.HasValue && currentUser.IsInRole(RoleCodes.Parent) &&
                await db.ParentStudents.AnyAsync(ps => ps.Parent.UserId == uid.Value && ps.StudentId == payment.StudentId, ct);
            if (!isOwnStudent && !isLinkedParent)
                throw new DomainException("FORBIDDEN_RECEIPT", "You can only download fee receipts for yourself or your linked children.", 403);
        }

        var (schoolName, schoolLoc) = await GetSchoolHeaderAsync(ct);
        var en = payment.Student.Enrollments.OrderByDescending(e => e.CreatedAtUtc).FirstOrDefault();
        var model = new FeeReceiptPdfModel(
            schoolName, schoolLoc,
            payment.Receipt?.ReceiptNumber ?? $"RCP-{payment.Id.ToString("N")[..8].ToUpperInvariant()}",
            payment.Receipt?.IssuedAtUtc ?? payment.PaidAtUtc ?? clock.UtcNow,
            payment.Student.FullName, payment.Student.AdmissionNumber,
            en is null ? "—" : $"{en.ClassRoom.Name} {en.Section.Name}",
            payment.Mode.ToString(), payment.GatewayPaymentId ?? payment.ReferenceNumber,
            payment.AmountMinor, payment.UnallocatedAdvanceMinor, payment.CurrencyCode,
            payment.Allocations.Select(a => (a.Invoice.InvoiceNumber, $"Allocated to {a.Invoice.InvoiceNumber}", a.AllocatedMinor)).ToList());

        return pdfService.GenerateReceipt(model);
    }

    public async Task<IReadOnlyList<RefundDto>> GetRefundsAsync(RefundStatus? status = null, CancellationToken ct = default)
    {
        var q = db.Refunds.AsNoTracking()
            .Include(r => r.Payment).ThenInclude(p => p.Student)
            .Include(r => r.Payment).ThenInclude(p => p.Receipt)
            .Include(r => r.InitiatedByUser)
            .Include(r => r.ApprovedByUser)
            .AsQueryable();
        if (status.HasValue) q = q.Where(r => r.Status == status.Value);

        return await q.OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new RefundDto(
                r.Id, r.PaymentId, r.Payment.Student.FullName, r.Payment.Receipt != null ? r.Payment.Receipt.ReceiptNumber : null,
                r.AmountMinor, r.Reason, r.Status, r.InitiatedByUser.FullName,
                r.ApprovedByUser != null ? r.ApprovedByUser.FullName : null, r.ProcessedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<RefundDto> CreateRefundAsync(CreateRefundRequest request, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Refunds).FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw new DomainException("PAYMENT_NOT_FOUND", "Payment not found.", 404);
        if (payment.Status != PaymentStatus.Succeeded)
            throw new DomainException("PAYMENT_NOT_REFUNDABLE", "Only succeeded payments can be refunded.", 400);

        var alreadyRefunded = payment.Refunds.Where(r => r.Status != RefundStatus.Rejected && r.Status != RefundStatus.Failed).Sum(r => r.AmountMinor);
        if (request.AmountMinor <= 0 || request.AmountMinor > payment.AmountMinor - alreadyRefunded)
            throw new DomainException("INVALID_REFUND_AMOUNT", "Refund amount exceeds remaining refundable balance.", 400);

        var isAdmin = IsAdmin();
        var uid = RequireUserId();
        var refund = new Refund
        {
            PaymentId = payment.Id,
            AmountMinor = request.AmountMinor,
            Reason = request.Reason.Trim(),
            Status = isAdmin ? RefundStatus.Approved : RefundStatus.PendingApproval,
            InitiatedByUserId = uid
        };
        db.Refunds.Add(refund);

        if (isAdmin)
            await ExecuteRefundReversalAsync(refund, payment, uid, ct);

        Audit("REFUND_CREATED", nameof(Refund), refund.Id.ToString(), null, new { refund.PaymentId, refund.AmountMinor, refund.Status, refund.Reason });
        await db.SaveChangesAsync(ct);
        return (await GetRefundsAsync(null, ct)).First(r => r.Id == refund.Id);
    }

    public async Task<RefundDto> ReviewRefundAsync(Guid id, ReviewApprovalRequest request, CancellationToken ct = default)
    {
        var refund = await db.Refunds.Include(r => r.Payment).ThenInclude(p => p.Allocations).ThenInclude(a => a.Invoice)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new DomainException("REFUND_NOT_FOUND", "Refund request not found.", 404);
        if (refund.Status != RefundStatus.PendingApproval)
            throw new DomainException("REFUND_ALREADY_REVIEWED", refund.Status switch
            {
                RefundStatus.Rejected => "This refund has already been rejected.",
                RefundStatus.Failed => "This refund was already tried and it failed.",
                _ => "This refund has already been approved.",
            }, 409);

        var uid = RequireUserId();
        if (!request.Approve)
        {
            refund.Status = RefundStatus.Rejected;
            refund.ApprovedByUserId = uid;
            refund.ApprovedAtUtc = clock.UtcNow;
            Audit("REFUND_REJECTED", nameof(Refund), refund.Id.ToString(), null, new { request.Note });
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await ExecuteRefundReversalAsync(refund, refund.Payment, uid, ct);
            Audit("REFUND_APPROVED_PROCESSED", nameof(Refund), refund.Id.ToString(), null, new { refund.AmountMinor, refund.Reason });
            await db.SaveChangesAsync(ct);
        }

        return (await GetRefundsAsync(null, ct)).First(r => r.Id == refund.Id);
    }

    public async Task<IReadOnlyList<DefaulterDto>> GetDefaultersAsync(Guid? academicYearId = null, Guid? classRoomId = null, long minAmountMinor = 0, int minDaysOverdue = 0, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var overdue = await GetInvoicesAsync(yearId, classRoomId, null, null, overdueOnly: true, ct);

        return overdue
            .GroupBy(i => i.StudentId)
            .Select(g => new
            {
                First = g.First(),
                Count = g.Count(),
                Amount = g.Sum(x => x.DueMinor),
                MaxDays = g.Max(x => x.DaysOverdue),
                Oldest = g.Min(x => x.DueDate)
            })
            .Where(x => x.Amount >= minAmountMinor && x.MaxDays >= minDaysOverdue)
            .Select(x => new DefaulterDto(
                x.First.StudentId, x.First.StudentName, x.First.AdmissionNumber,
                x.First.ClassRoomName, x.First.SectionName, null, x.Count, x.Amount, x.MaxDays, x.Oldest))
            .OrderByDescending(x => x.MaxDaysOverdue)
            .ThenByDescending(x => x.OverdueAmountMinor)
            .ToList();
    }

    public async Task<int> SendDefaulterRemindersAsync(Guid? academicYearId = null, Guid? classRoomId = null, CancellationToken ct = default)
    {
        var defaulters = await GetDefaultersAsync(academicYearId, classRoomId, ct: ct);
        if (defaulters.Count == 0) return 0;

        var studentIds = defaulters.Select(d => d.StudentId).ToList();
        var userMap = await db.Students.AsNoTracking()
            .Where(s => studentIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.UserId, ct);

        var today = DateOnly.FromDateTime(clock.UtcNow);
        var sent = 0;
        foreach (var d in defaulters)
        {
            if (!userMap.TryGetValue(d.StudentId, out var uid)) continue;
            var key = $"fee-rem:{d.StudentId}:{today:yyyyMMdd}";
            if (await db.NotificationLogs.AnyAsync(n => n.DedupKey == key, ct)) continue;

            await notificationSender.SendAsync(uid, NotificationChannel.Push,
                "Fee Payment Reminder",
                $"Pending overdue fees: {Money.Format(d.OverdueAmountMinor)} ({d.MaxDaysOverdue} days overdue). Please pay via ClassDesk.",
                dedupKey: key, ct: ct);
            sent++;
        }

        await db.SaveChangesAsync(ct);
        return sent;
    }

    public async Task<FeeReportDto> GetReportAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);

        var invAgg = await db.Invoices.AsNoTracking()
            .Where(i => i.AcademicYearId == yearId && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new
            {
                i.TotalMinor, i.PaidMinor, i.DiscountMinor, i.DueDate,
                ClassName = i.Student.Enrollments.Where(e => e.AcademicYearId == yearId).Select(e => e.ClassRoom.Name).FirstOrDefault() ?? "Unassigned"
            }).ToListAsync(ct);

        var expected = invAgg.Sum(i => i.TotalMinor);
        var collected = invAgg.Sum(i => i.PaidMinor);
        var pending = invAgg.Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));
        var overdue = invAgg.Where(i => i.DueDate < today).Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));
        var discountsGiven = invAgg.Sum(i => i.DiscountMinor);

        var refundsProcessed = await db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Processed).SumAsync(r => (long?)r.AmountMinor, ct) ?? 0L;

        var paidPayments = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Succeeded && p.PaidAtUtc.HasValue)
            .Select(p => new { p.Mode, p.AmountMinor, PaidAt = p.PaidAtUtc!.Value }).ToListAsync(ct);

        var monthly = paidPayments
            .GroupBy(p => p.PaidAt.ToString("yyyy-MM"))
            .OrderBy(g => g.Key)
            .Select(g => new MonthlyCollectionPoint(g.Key, g.Sum(x => x.AmountMinor), g.Count())).ToList();

        var byMode = paidPayments
            .GroupBy(p => p.Mode.ToString())
            .Select(g => new ModeBreakdownPoint(g.Key, g.Sum(x => x.AmountMinor), g.Count())).ToList();

        var byClass = invAgg
            .GroupBy(i => i.ClassName)
            .OrderBy(g => g.Key)
            .Select(g => new ClassDuesPoint(g.Key, g.Sum(x => x.TotalMinor), g.Sum(x => x.PaidMinor), g.Sum(x => Math.Max(0, x.TotalMinor - x.PaidMinor))))
            .ToList();

        return new FeeReportDto(Money.DefaultCurrency, expected, collected, pending, overdue, discountsGiven, refundsProcessed, monthly, byMode, byClass);
    }

    public async Task<byte[]> ExportReportExcelAsync(Guid? academicYearId = null, CancellationToken ct = default) =>
        pdfService.GenerateFeeReportExcel(await GetReportAsync(academicYearId, ct));

    public async Task<byte[]> ExportReportPdfAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var (name, _) = await GetSchoolHeaderAsync(ct);
        return pdfService.GenerateFeeReportPdf(name, await GetReportAsync(academicYearId, ct));
    }

    private async Task MarkOnlinePaymentSucceededAsync(Payment payment, string gatewayPaymentId, CancellationToken ct)
    {
        payment.GatewayPaymentId = gatewayPaymentId;
        payment.Status = PaymentStatus.Succeeded;
        payment.PaidAtUtc = clock.UtcNow;

        List<Guid>? invoiceIds = null;
        if (!string.IsNullOrWhiteSpace(payment.Notes))
        {
            try
            {
                using var doc = JsonDocument.Parse(payment.Notes);
                if (doc.RootElement.TryGetProperty("invoiceIds", out var arr))
                    invoiceIds = arr.EnumerateArray().Select(e => e.GetGuid()).ToList();
            }
            catch { }
        }

        await AllocatePaymentAsync(payment, invoiceIds, ct);

        if (!await db.Receipts.AnyAsync(r => r.PaymentId == payment.Id, ct))
        {
            var rcp = await NextSequenceAsync("RECEIPT", "RCP-2026-", ct);
            db.Receipts.Add(new Receipt { PaymentId = payment.Id, ReceiptNumber = rcp, IssuedAtUtc = clock.UtcNow });
        }

        Audit("RAZORPAY_PAYMENT_SUCCEEDED", nameof(Payment), payment.Id.ToString(), null, new { gatewayPaymentId, payment.AmountMinor });
        await db.SaveChangesAsync(ct);
    }

    private async Task AllocatePaymentAsync(Payment payment, IReadOnlyList<Guid>? requestedInvoiceIds, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var q = db.Invoices.Where(i => i.StudentId == payment.StudentId && i.PaidMinor < i.TotalMinor && i.Status != InvoiceStatus.Cancelled);
        if (requestedInvoiceIds is { Count: > 0 })
            q = q.Where(i => requestedInvoiceIds.Contains(i.Id));

        var invoices = await q.OrderBy(i => i.DueDate).ToListAsync(ct);
        var remaining = payment.AmountMinor;

        foreach (var inv in invoices)
        {
            if (remaining <= 0) break;
            var due = inv.TotalMinor - inv.PaidMinor;
            var take = Math.Min(due, remaining);
            inv.PaidMinor += take;
            inv.Status = FeeCalculator.ResolveStatus(inv.TotalMinor, inv.PaidMinor, inv.DueDate, today);
            remaining -= take;

            db.PaymentAllocations.Add(new PaymentAllocation
            {
                PaymentId = payment.Id, InvoiceId = inv.Id, AllocatedMinor = take, AllocatedAtUtc = clock.UtcNow
            });
        }

        payment.UnallocatedAdvanceMinor = remaining;
    }

    private async Task ExecuteRefundReversalAsync(Refund refund, Payment payment, Guid approverUserId, CancellationToken ct)
    {
        refund.Status = RefundStatus.Processed;
        refund.ApprovedByUserId = approverUserId;
        refund.ApprovedAtUtc = clock.UtcNow;
        refund.ProcessedAtUtc = clock.UtcNow;

        var allocations = await db.PaymentAllocations.Include(a => a.Invoice)
            .Where(a => a.PaymentId == payment.Id).OrderByDescending(a => a.AllocatedAtUtc).ToListAsync(ct);

        var remaining = refund.AmountMinor;
        var today = DateOnly.FromDateTime(clock.UtcNow);
        foreach (var alloc in allocations)
        {
            if (remaining <= 0) break;
            var revert = Math.Min(alloc.Invoice.PaidMinor, Math.Min(alloc.AllocatedMinor, remaining));
            alloc.Invoice.PaidMinor -= revert;
            alloc.Invoice.Status = FeeCalculator.ResolveStatus(alloc.Invoice.TotalMinor, alloc.Invoice.PaidMinor, alloc.Invoice.DueDate, today);
            remaining -= revert;
        }

        if (refund.AmountMinor >= payment.AmountMinor)
            payment.Status = PaymentStatus.Reversed;
    }

    private async Task<string> NextSequenceAsync(string key, string fallbackPrefix, CancellationToken ct)
    {
        var seq = await db.NumberSequences.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (seq is null)
        {
            seq = new NumberSequence { Key = key, Prefix = fallbackPrefix, NextValue = 1001 };
            db.NumberSequences.Add(seq);
        }

        // Guard against stale sequence counters on pre-existing dev databases
        while (true)
        {
            var candidate = $"{seq.Prefix}{seq.NextValue++}";
            var exists = key switch
            {
                "INVOICE" => await db.Invoices.AnyAsync(i => i.InvoiceNumber == candidate, ct),
                "RECEIPT" => await db.Receipts.AnyAsync(r => r.ReceiptNumber == candidate, ct),
                _ => false
            };
            if (!exists) return candidate;
        }
    }

    private static InvoiceDto MapInvoice(Invoice i, Guid yearId, DateOnly today)
    {
        var en = i.Student.Enrollments.FirstOrDefault(e => e.AcademicYearId == yearId) ?? i.Student.Enrollments.FirstOrDefault();
        var due = Math.Max(0, i.TotalMinor - i.PaidMinor);
        var daysOverdue = due > 0 && today > i.DueDate ? today.DayNumber - i.DueDate.DayNumber : 0;
        var status = FeeCalculator.ResolveStatus(i.TotalMinor, i.PaidMinor, i.DueDate, today);

        return new InvoiceDto(
            i.Id, i.InvoiceNumber, i.AcademicYearId, i.StudentId, i.Student.FullName, i.Student.AdmissionNumber,
            en?.ClassRoom.Name ?? "—", en?.Section.Name ?? "—", i.CurrencyCode, i.IssueDate, i.DueDate,
            i.SubtotalMinor, i.DiscountMinor, i.LateFeeMinor, i.TotalMinor, i.PaidMinor, due,
            status, daysOverdue,
            i.Items.Select(it => new InvoiceItemDto(it.Id, it.FeeHeadId, it.Description, it.AmountMinor, it.DiscountMinor, it.ItemType)).ToList());
    }

    private static PaymentDto MapPayment(Payment p) =>
        new(p.Id, p.StudentId, p.Student.FullName, p.Mode, p.AmountMinor, p.UnallocatedAdvanceMinor,
            p.CurrencyCode, p.Status, p.GatewayOrderId, p.GatewayPaymentId, p.ReferenceNumber, p.Receipt?.ReceiptNumber, p.PaidAtUtc);

    private async Task<(string Name, string Location)> GetSchoolHeaderAsync(CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == "school.profile").Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(raw)) return ("ClassDesk Public School", "India");
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return (doc.RootElement.TryGetProperty("name", out var n) ? n.GetString() ?? "ClassDesk Public School" : "ClassDesk Public School",
                doc.RootElement.TryGetProperty("city", out var c) ? c.GetString() ?? "India" : "India");
        }
        catch { return ("ClassDesk Public School", "India"); }
    }

    private async Task<long> GetLongSettingAsync(string key, long fallback, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return raw is not null && long.TryParse(raw.Trim('"'), out var v) ? v : fallback;
    }

    private async Task<bool> GetBoolSettingAsync(string key, bool fallback, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return raw is not null && bool.TryParse(raw.Trim('"'), out var v) ? v : fallback;
    }

    private async Task<Guid> ResolveYearIdAsync(Guid? yearId, CancellationToken ct) =>
        yearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);

    private Guid RequireUserId() => currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
    private bool IsAdmin() => currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin);

    private void Audit(string action, string entityType, string entityId, object? oldVal, object? newVal) =>
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId, Action = action, EntityType = entityType, EntityId = entityId,
            OldValuesJson = oldVal is null ? null : JsonSerializer.Serialize(oldVal),
            NewValuesJson = newVal is null ? null : JsonSerializer.Serialize(newVal),
            IpAddress = currentUser.IpAddress, CorrelationId = currentUser.CorrelationId, OccurredAtUtc = clock.UtcNow
        });
}

internal static class ObjectPipeExtensions
{
    public static TOut Pipe<TIn, TOut>(this TIn input, Func<TIn, TOut> map) => map(input);
}
