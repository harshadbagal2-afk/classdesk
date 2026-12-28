using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Finance;

/// <summary>Financial records are never hard-deleted. All money fields store integer minor units (INR paise).</summary>
public class FeeHead : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsRecurring { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

public class FeeStructure : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid ClassRoomId { get; set; }
    public ClassRoom ClassRoom { get; set; } = null!;

    public string CurrencyCode { get; set; } = Money.DefaultCurrency;
    public FeeFrequency Frequency { get; set; } = FeeFrequency.Quarterly;
    public bool IsActive { get; set; } = true;

    public ICollection<FeeInstalment> Instalments { get; set; } = new List<FeeInstalment>();
}

public class FeeInstalment : BaseEntity
{
    public Guid FeeStructureId { get; set; }
    public FeeStructure FeeStructure { get; set; } = null!;

    public Guid FeeHeadId { get; set; }
    public FeeHead FeeHead { get; set; } = null!;

    public string Label { get; set; } = string.Empty;
    public long AmountMinor { get; set; }
    public DateOnly DueDate { get; set; }
    public int SortOrder { get; set; }
}

public class Discount : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid? FeeHeadId { get; set; }
    public FeeHead? FeeHead { get; set; }

    public DiscountKind Kind { get; set; } = DiscountKind.Concession;
    public DiscountValueType ValueType { get; set; } = DiscountValueType.Fixed;
    public long FixedAmountMinor { get; set; }
    public decimal PercentValue { get; set; }
    public string Reason { get; set; } = string.Empty;

    // Maker-checker approval for large discounts/concessions
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.Pending;
    public Guid RequestedByUserId { get; set; }
    public User RequestedByUser { get; set; } = null!;
    public Guid? ApprovedByUserId { get; set; }
    public User? ApprovedByUser { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
}

public class Invoice : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;

    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public string CurrencyCode { get; set; } = Money.DefaultCurrency;
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }

    public long SubtotalMinor { get; set; }
    public long DiscountMinor { get; set; }
    public long LateFeeMinor { get; set; }
    public long TotalMinor { get; set; }
    public long PaidMinor { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;

    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
    public ICollection<PaymentAllocation> Allocations { get; set; } = new List<PaymentAllocation>();
}

public class InvoiceItem : BaseEntity
{
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;

    public Guid? FeeHeadId { get; set; }
    public FeeHead? FeeHead { get; set; }

    public Guid? DiscountId { get; set; }
    public Discount? Discount { get; set; }

    public string Description { get; set; } = string.Empty;
    public long AmountMinor { get; set; }
    public long DiscountMinor { get; set; }
    public InvoiceItemType ItemType { get; set; } = InvoiceItemType.Fee;
}

public class Payment : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public PaymentMode Mode { get; set; } = PaymentMode.Cash;
    public long AmountMinor { get; set; }
    public long UnallocatedAdvanceMinor { get; set; }
    public string CurrencyCode { get; set; } = Money.DefaultCurrency;
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;

    public string? GatewayOrderId { get; set; }
    public string? GatewayPaymentId { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? Notes { get; set; }
    public DateTime? PaidAtUtc { get; set; }

    public Guid? RecordedByUserId { get; set; }
    public User? RecordedByUser { get; set; }

    public Receipt? Receipt { get; set; }
    public ICollection<PaymentAllocation> Allocations { get; set; } = new List<PaymentAllocation>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}

public class PaymentAllocation : BaseEntity
{
    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;

    public long AllocatedMinor { get; set; }
    public DateTime AllocatedAtUtc { get; set; }
}

public class Receipt : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    public string ReceiptNumber { get; set; } = string.Empty;

    public Guid? PdfAttachmentId { get; set; }
    public Attachment? PdfAttachment { get; set; }

    public DateTime IssuedAtUtc { get; set; }
}

public class Refund : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    public long AmountMinor { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? GatewayRefundId { get; set; }

    // Maker-checker approval workflow
    public RefundStatus Status { get; set; } = RefundStatus.PendingApproval;
    public Guid InitiatedByUserId { get; set; }
    public User InitiatedByUser { get; set; } = null!;
    public Guid? ApprovedByUserId { get; set; }
    public User? ApprovedByUser { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? ProcessedAtUtc { get; set; }
}

public class WebhookEvent : BaseEntity
{
    public string Provider { get; set; } = "RAZORPAY";
    public string ProviderEventId { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public WebhookEventStatus Status { get; set; } = WebhookEventStatus.Received;
    public string? ErrorMessage { get; set; }
    public DateTime? ProcessedAtUtc { get; set; }
}
