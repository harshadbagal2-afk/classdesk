/**
 * API shapes used by the student & parent homework, results and fees pages (camelCase JSON from the
 * .NET backend; enums arrive as strings).
 */

/* ---------- Homework: GET /homework (student) · GET /parent/children/{id}/homework ---------- */

/** The student's own state for an assignment. */
export type HomeworkStatus = 'PENDING' | 'SUBMITTED' | 'LATE' | 'GRADED';

export interface FamilyAssignment {
  id: string;
  academicYearId: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  subjectId: string;
  subjectName: string;
  teacherId: string;
  teacherName: string;
  title: string;
  description: string;
  dueAtUtc: string;
  maxMarks: number | null;
  attachmentId: string | null;
  attachmentName: string | null;
  submittedCount: number;
  totalStudents: number;
  myStatus: HomeworkStatus | null;
  myMarks: number | null;
  /** Teacher's comment on the student's submission (once checked). */
  myFeedback?: string | null;
  /** When the student sent it. */
  mySubmittedAtUtc?: string | null;
  /** The typed answer the student sent, if any. */
  myAnswerText?: string | null;
}

/** POST /homework/{id}/submit response. */
export interface HomeworkSubmissionResult {
  studentId: string;
  submissionId: string | null;
  status: HomeworkStatus;
  answerText: string | null;
  attachmentId: string | null;
  attachmentName: string | null;
  submittedAtUtc: string | null;
  marksObtained: number | null;
  feedback: string | null;
}

/* ---------- Results: GET /marks/my-results · GET /parent/children/{id}/marks ---------- */

export interface SubjectMark {
  subjectId: string;
  subjectName: string;
  marksObtained: number;
  maxMarks: number;
  percentage: number;
  /** Grade code from the school's grade scale, or "AB" when absent. */
  gradeCode: string;
  isAbsent: boolean;
  passed: boolean;
  remarks: string | null;
}

export interface ExamResultGroup {
  examTypeId: string;
  examTypeName: string;
  totalObtained: number;
  totalMax: number;
  percentage: number;
  overallGrade: string;
  passed: boolean;
  subjects: SubjectMark[];
}

export interface StudentResults {
  studentId: string;
  studentName: string;
  admissionNumber: string;
  examResults: ExamResultGroup[];
}

/* ---------- Fees: GET /fees/my-fees · GET /parent/children/{id}/fees ---------- */

export type InvoiceStatus = 'Unpaid' | 'Partial' | 'Paid' | 'Overdue' | 'Cancelled';
export type InvoiceItemType = 'Fee' | 'LateFine' | 'Adjustment';
export type PaymentMode = 'Razorpay' | 'Cash' | 'Cheque' | 'BankTransfer' | 'Upi';
export type PaymentStatus = 'Pending' | 'Succeeded' | 'Failed' | 'Reversed';

export interface FeeInvoiceItem {
  id: string;
  feeHeadId: string | null;
  description: string;
  amountMinor: number;
  discountMinor: number;
  itemType: InvoiceItemType;
}

export interface FeeInvoice {
  id: string;
  invoiceNumber: string;
  academicYearId: string;
  studentId: string;
  studentName: string;
  admissionNumber: string;
  classRoomName: string;
  sectionName: string;
  currencyCode: string;
  issueDate: string;
  dueDate: string;
  subtotalMinor: number;
  discountMinor: number;
  lateFeeMinor: number;
  totalMinor: number;
  paidMinor: number;
  dueMinor: number;
  status: InvoiceStatus;
  daysOverdue: number;
  items: FeeInvoiceItem[];
}

export interface FeePayment {
  id: string;
  studentId: string;
  studentName: string;
  mode: PaymentMode;
  amountMinor: number;
  unallocatedAdvanceMinor: number;
  currencyCode: string;
  status: PaymentStatus;
  gatewayOrderId: string | null;
  gatewayPaymentId: string | null;
  referenceNumber: string | null;
  receiptNumber: string | null;
  paidAtUtc: string | null;
}

export interface FeeLedger {
  studentId: string;
  studentName: string;
  admissionNumber: string;
  currencyCode: string;
  totalExpectedMinor: number;
  totalPaidMinor: number;
  totalPendingMinor: number;
  totalOverdueMinor: number;
  advanceCreditMinor: number;
  nextDueDate: string | null;
  invoices: FeeInvoice[];
  payments: FeePayment[];
}
