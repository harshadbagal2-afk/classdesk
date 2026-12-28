using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Domain.Enums;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/fees")]
[Authorize]
[RequiresModule(InstituteModules.Fees)]
public sealed class FeesController(IFeeService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("heads")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FeeHeadDto>>>> GetHeads(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<FeeHeadDto>>.Ok(await service.GetHeadsAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPost("heads")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<FeeHeadDto>>> CreateHead(
        [FromBody] SaveFeeHeadRequest request, [FromServices] IValidator<SaveFeeHeadRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<FeeHeadDto>.Ok(await service.CreateHeadAsync(request, ct), "Fee head created.", currentUser.CorrelationId));
    }

    [HttpGet("structures")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FeeStructureDto>>>> GetStructures([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<FeeStructureDto>>.Ok(await service.GetStructuresAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("structures")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<FeeStructureDto>>> CreateStructure([FromBody] CreateFeeStructureRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            ApiResponse<FeeStructureDto>.Ok(await service.CreateStructureAsync(request, ct), "Fee structure saved.", currentUser.CorrelationId));

    // --- Maker-Checker Discounts ---
    [HttpGet("discounts")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DiscountDto>>>> GetDiscounts(
        [FromQuery] Guid? academicYearId, [FromQuery] ApprovalStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<DiscountDto>>.Ok(await service.GetDiscountsAsync(academicYearId, status, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("discounts")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<DiscountDto>>> CreateDiscount([FromBody] CreateDiscountRequest request, CancellationToken ct)
    {
        var created = await service.CreateDiscountAsync(request, ct);
        var msg = created.ApprovalStatus == ApprovalStatus.Pending
            ? "Discount submitted for Admin approval (above Maker-Checker threshold)."
            : "Discount approved and saved.";
        return StatusCode(StatusCodes.Status201Created, ApiResponse<DiscountDto>.Ok(created, msg, currentUser.CorrelationId));
    }

    [HttpPost("discounts/{id:guid}/review")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<DiscountDto>>> ReviewDiscount(Guid id, [FromBody] ReviewApprovalRequest request, CancellationToken ct) =>
        Ok(ApiResponse<DiscountDto>.Ok(await service.ReviewDiscountAsync(id, request, ct),
            request.Approve ? "Discount approved." : "Discount rejected.", currentUser.CorrelationId));

    // --- Invoices & Ledgers ---
    [HttpPost("invoices/generate")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<GenerateInvoicesResult>>> GenerateInvoices([FromBody] GenerateInvoicesRequest request, CancellationToken ct)
    {
        var result = await service.GenerateInvoicesAsync(request, ct);
        return Ok(ApiResponse<GenerateInvoicesResult>.Ok(result, $"Generated {result.GeneratedCount} invoice(s), skipped {result.SkippedCount}.", currentUser.CorrelationId));
    }

    [HttpGet("invoices")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InvoiceDto>>>> GetInvoices(
        [FromQuery] Guid? academicYearId,
        [FromQuery] Guid? classRoomId,
        [FromQuery] InvoiceStatus? status,
        [FromQuery] string? search,
        [FromQuery] bool overdueOnly = false,
        CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<InvoiceDto>>.Ok(
            await service.GetInvoicesAsync(academicYearId, classRoomId, status, search, overdueOnly, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("my-fees")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<StudentFeeLedgerDto>>> GetMyFees([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentFeeLedgerDto>.Ok(await service.GetMyFeesAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("student/{studentId:guid}")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<StudentFeeLedgerDto>>> GetStudentLedger(Guid studentId, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentFeeLedgerDto>.Ok(await service.GetStudentLedgerAsync(studentId, academicYearId, ct), correlationId: currentUser.CorrelationId));

    // --- Payments (Rate-limited, server-calculated amounts, idempotent!) ---
    [HttpPost("payments/offline")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    [EnableRateLimiting("payment")]
    public async Task<ActionResult<ApiResponse<PaymentDto>>> RecordOfflinePayment(
        [FromBody] RecordOfflinePaymentRequest request, [FromServices] IValidator<RecordOfflinePaymentRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<PaymentDto>.Ok(await service.RecordOfflinePaymentAsync(request, ct), "Offline payment recorded and receipt issued.", currentUser.CorrelationId));
    }

    [HttpPost("payments/razorpay/order")]
    [EnableRateLimiting("payment")]
    public async Task<ActionResult<ApiResponse<RazorpayOrderResponse>>> CreateRazorpayOrder([FromBody] CreateRazorpayOrderRequest request, CancellationToken ct) =>
        Ok(ApiResponse<RazorpayOrderResponse>.Ok(await service.CreateRazorpayOrderAsync(request, ct), "Payment order created.", currentUser.CorrelationId));

    [HttpPost("payments/razorpay/verify")]
    [EnableRateLimiting("payment")]
    public async Task<ActionResult<ApiResponse<PaymentDto>>> VerifyRazorpayPayment([FromBody] VerifyRazorpayPaymentRequest request, CancellationToken ct) =>
        Ok(ApiResponse<PaymentDto>.Ok(await service.VerifyRazorpayPaymentAsync(request, ct), "Payment verified and receipt generated.", currentUser.CorrelationId));

    [HttpPost("webhooks/razorpay")]
    [AllowAnonymous]
    [EnableRateLimiting("payment")]
    public async Task<IActionResult> RazorpayWebhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync(ct);
        var sig = Request.Headers["X-Razorpay-Signature"].FirstOrDefault() ?? string.Empty;
        var eventId = Request.Headers["X-Razorpay-Event-Id"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");

        var processed = await service.ProcessRazorpayWebhookAsync(raw, sig, eventId, ct);
        return Ok(new { ok = true, deduplicated = !processed });
    }

    [HttpGet("receipts/{paymentId:guid}/pdf")]
    public async Task<IActionResult> DownloadReceipt(Guid paymentId, CancellationToken ct)
    {
        var pdf = await service.GenerateReceiptPdfAsync(paymentId, ct);
        return File(pdf, "application/pdf", $"receipt-{paymentId:N}.pdf");
    }

    // --- Maker-Checker Refunds ---
    [HttpGet("refunds")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RefundDto>>>> GetRefunds([FromQuery] RefundStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<RefundDto>>.Ok(await service.GetRefundsAsync(status, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("refunds")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<RefundDto>>> CreateRefund([FromBody] CreateRefundRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            ApiResponse<RefundDto>.Ok(await service.CreateRefundAsync(request, ct), "Refund submitted.", currentUser.CorrelationId));

    [HttpPost("refunds/{id:guid}/review")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<RefundDto>>> ReviewRefund(Guid id, [FromBody] ReviewApprovalRequest request, CancellationToken ct) =>
        Ok(ApiResponse<RefundDto>.Ok(await service.ReviewRefundAsync(id, request, ct),
            request.Approve ? "Refund approved & reversed." : "Refund rejected.", currentUser.CorrelationId));

    // --- Defaulters & Reports ---
    [HttpGet("defaulters")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DefaulterDto>>>> GetDefaulters(
        [FromQuery] Guid? academicYearId, [FromQuery] Guid? classRoomId, [FromQuery] long minAmountMinor = 0, [FromQuery] int minDaysOverdue = 0, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<DefaulterDto>>.Ok(
            await service.GetDefaultersAsync(academicYearId, classRoomId, minAmountMinor, minDaysOverdue, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("defaulters/send-reminders")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<object>>> SendReminders([FromQuery] Guid? academicYearId, [FromQuery] Guid? classRoomId, CancellationToken ct)
    {
        var count = await service.SendDefaulterRemindersAsync(academicYearId, classRoomId, ct);
        return Ok(ApiResponse<object>.Ok(new { sentCount = count }, $"Sent {count} payment reminder(s).", currentUser.CorrelationId));
    }

    [HttpGet("reports")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<FeeReportDto>>> GetReport([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<FeeReportDto>.Ok(await service.GetReportAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("reports/export/excel")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<IActionResult> ExportExcel([FromQuery] Guid? academicYearId, CancellationToken ct)
    {
        var bytes = await service.ExportReportExcelAsync(academicYearId, ct);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "classdesk-fee-report.xlsx");
    }

    [HttpGet("reports/export/pdf")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<IActionResult> ExportPdf([FromQuery] Guid? academicYearId, CancellationToken ct)
    {
        var bytes = await service.ExportReportPdfAsync(academicYearId, ct);
        return File(bytes, "application/pdf", "classdesk-fee-report.pdf");
    }
}
