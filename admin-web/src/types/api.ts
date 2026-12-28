import type { ModuleCode } from '../lib/modules';
import type { InstituteType } from '../lib/terms';

export type { InstituteType, ModuleCode };

export interface ApiError {
  code: string;
  message: string;
  field?: string | null;
}

export interface ApiResponse<T> {
  success: boolean;
  data: T;
  message?: string | null;
  errors?: ApiError[] | null;
  correlationId?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface UserSummary {
  id: string;
  fullName: string;
  email: string | null;
  phone: string | null;
  roles: string[];
  mustChangePassword: boolean;
  preferredLanguage: string;
  redirectPath: string;
  studentId: string | null;
  teacherId: string | null;
  parentId: string | null;
  lastLoginAtUtc: string | null;
  tenantId?: string | null;
  tenantName?: string | null;
  tenantCode?: string | null;
  /** School or Coaching — null for platform super admins. Drives wording via useTerms(). */
  instituteType?: InstituteType | null;
  /**
   * Features switched on for the institute (see lib/modules.ts); the website hides the rest.
   * Null on the platform console. Missing from older servers — then everything counts as on.
   */
  enabledModules?: ModuleCode[] | null;
}

export interface AuthTokenResponse {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
  user: UserSummary;
}

export interface SystemInfo {
  databaseProvider: string;
  activeAcademicYear: { id: string; name: string; startDate: string; endDate: string } | null;
  counts: {
    users: number;
    students: number;
    teachers: number;
    classes: number;
    invoices: number;
    payments: number;
  };
}

export interface AcademicYear {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  isActive: boolean;
}

export interface SectionSummary {
  id: string;
  classRoomId: string;
  classRoomName: string;
  name: string;
  capacity: number;
  classTeacherId: string | null;
  classTeacherName: string | null;
  studentCount: number;
}

export interface ClassRoom {
  id: string;
  name: string;
  sortOrder: number;
  sections: SectionSummary[];
}

export interface Subject {
  id: string;
  code: string;
  name: string;
  isActive: boolean;
}

export interface ClassSubject {
  id: string;
  academicYearId: string;
  classRoomId: string;
  classRoomName: string;
  subjectId: string;
  subjectCode: string;
  subjectName: string;
  isElective: boolean;
  defaultMaxMarks: number;
  defaultPassMarks: number;
}

export interface TeacherAssignment {
  id: string;
  academicYearId: string;
  teacherId: string;
  teacherName: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  classSubjectId: string;
  subjectCode: string;
  subjectName: string;
}

export interface StudentListItem {
  id: string;
  userId: string;
  admissionNumber: string;
  fullName: string;
  email: string | null;
  phone: string | null;
  gender: 'Male' | 'Female' | 'Other' | 'Unspecified';
  classRoomId: string | null;
  classRoomName: string | null;
  sectionId: string | null;
  sectionName: string | null;
  rollNumber: string | null;
  primaryParentName: string | null;
  primaryParentPhone: string | null;
  hasPhoto: boolean;
  isActive: boolean;
}

export interface StudentDetail {
  id: string;
  userId: string;
  admissionNumber: string;
  fullName: string;
  email: string | null;
  phone: string | null;
  gender: 'Male' | 'Female' | 'Other' | 'Unspecified';
  dateOfBirth: string | null;
  address: string | null;
  emergencyContact: string | null;
  admittedOn: string;
  hasPhoto: boolean;
  isActive: boolean;
  mustChangePassword: boolean;
  enrollments: {
    id: string;
    academicYearId: string;
    academicYearName: string;
    classRoomId: string;
    classRoomName: string;
    sectionId: string;
    sectionName: string;
    rollNumber: string;
    status: string;
  }[];
  parents: {
    parentId: string;
    fullName: string;
    phone: string | null;
    email: string | null;
    relation: string | null;
    isPrimaryContact: boolean;
  }[];
}

export interface StudentImportResult {
  totalRows: number;
  importedCount: number;
  failedCount: number;
  dryRun: boolean;
  errors: { rowNumber: number; field: string; message: string }[];
}

export interface TeacherListItem {
  id: string;
  userId: string;
  employeeCode: string;
  fullName: string;
  email: string | null;
  phone: string | null;
  qualification: string | null;
  joinedOn: string;
  assignedSubjectsCount: number;
  classTeacherOf: string[];
  isActive: boolean;
}

export interface TimetableSlot {
  id: string;
  academicYearId: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  subjectId: string;
  subjectCode: string;
  subjectName: string;
  teacherId: string;
  teacherName: string;
  dayOfWeek: number | string;
  periodNumber: number;
  startTime: string;
  endTime: string;
  room: string | null;
  substituteTeacherId: string | null;
  substituteTeacherName: string | null;
  isSubstituted: boolean;
  /** An admin cancelled this period for `occursOn`. Older servers leave it out. */
  isCancelled?: boolean;
  /** The reason the admin gave; meant to be shown to students, parents and teachers. */
  cancelReason?: string | null;
  /** The date the substitute/cancellation details refer to (only when a date was asked for). */
  occursOn?: string | null;
}

/** 'Assigned' = a substitute teacher covers the period; 'Cancelled' = the period is called off. */
export type PeriodChangeStatus = 'Pending' | 'Assigned' | 'Cancelled';

export interface TimetableSubstitution {
  id: string;
  timetableSlotId: string;
  substitutionDate: string;
  dayOfWeek: number | string;
  periodNumber: number;
  startTime: string;
  endTime: string;
  classRoomName: string;
  sectionName: string;
  subjectName: string;
  originalTeacherId: string;
  originalTeacherName: string;
  substituteTeacherId: string | null;
  substituteTeacherName: string | null;
  reason: string | null;
  status: PeriodChangeStatus | string;
  /** Who made the change, and when (newer servers only). */
  changedByName?: string | null;
  changedAtUtc?: string | null;
}

export interface FreeTeacher {
  id: string;
  employeeCode: string;
  fullName: string;
}

export type AttendanceMode = 'Daily' | 'PeriodWise' | 'Both';
export type AttendanceStatus = 'Present' | 'Absent' | 'Late' | 'Leave';

export interface AttendanceStudentRow {
  studentId: string;
  fullName: string;
  admissionNumber: string;
  rollNumber: string;
  status: AttendanceStatus;
  remarks: string | null;
  markedViaLeave: boolean;
}

export interface AttendanceSessionDetail {
  sessionId: string | null;
  academicYearId: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  mode: AttendanceMode;
  attendanceDate: string;
  subjectId: string | null;
  subjectName: string | null;
  timetableSlotId: string | null;
  isLockedForTeacher: boolean;
  lockedAtUtc: string | null;
  qrExpiresAtUtc: string | null;
  students: AttendanceStudentRow[];
  /** Period-wise only: the class is cancelled for this date, so attendance can't be saved. */
  isCancelled?: boolean;
  cancelReason?: string | null;
}

export interface QrCodeResponse {
  sessionId: string;
  qrToken: string;
  expiresAtUtc: string;
  validSeconds: number;
}

export interface LowAttendanceStudent {
  studentId: string;
  fullName: string;
  admissionNumber: string;
  classRoomName: string;
  sectionName: string;
  presentCount: number;
  lateCount: number;
  absentCount: number;
  totalCount: number;
  percentage: number;
}

export interface SectionDailyTrend {
  date: string;
  present: number;
  late: number;
  absent: number;
  leave: number;
  percentage: number;
}

export interface StudentAttendanceSummary {
  studentId: string;
  studentName: string;
  presentCount: number;
  lateCount: number;
  absentCount: number;
  leaveCount: number;
  totalCount: number;
  percentage: number;
  isLowAttendance: boolean;
  thresholdPercent: number;
  calendar: { date: string; status: AttendanceStatus; subjectName: string | null; mode: AttendanceMode }[];
  subjectBreakdown: { subjectId: string; subjectName: string; present: number; late: number; absent: number; leave: number; total: number; percentage: number }[];
}

export interface AssignmentItem {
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
}

export interface SubmissionRosterItem {
  studentId: string;
  fullName: string;
  rollNumber: string;
  admissionNumber: string;
  submissionId: string | null;
  status: string;
  answerText: string | null;
  attachmentId: string | null;
  attachmentName: string | null;
  submittedAtUtc: string | null;
  marksObtained: number | null;
  feedback: string | null;
}

export interface NoticeItem {
  id: string;
  title: string;
  body: string;
  isPinned: boolean;
  publishedAtUtc: string;
  authorName: string;
  attachmentId: string | null;
  attachmentName: string | null;
  targets: { targetType: string; targetValue: string | null }[];
  readCount: number;
  isRead: boolean;
}

export interface CalendarEventItem {
  id: string;
  academicYearId: string;
  title: string;
  description: string | null;
  type: 'Holiday' | 'Exam' | 'Event';
  startDate: string;
  endDate: string;
}

export interface StudyMaterialItem {
  id: string;
  academicYearId: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  subjectId: string;
  subjectName: string;
  teacherName: string;
  title: string;
  description: string | null;
  /** Video = uploaded video file · Pdf · Document = other file · Note = notes (file or text) · VideoLink = web link */
  type: StudyMaterialType;
  attachmentId: string | null;
  attachmentName: string | null;
  externalUrl: string | null;
  createdAtUtc: string;
  /** Whether students/parents may download the file (staff always can). */
  allowDownload: boolean;
  attachmentSizeBytes: number | null;
  attachmentContentType: string | null;
}

export type StudyMaterialType = 'Pdf' | 'Note' | 'VideoLink' | 'Video' | 'Document';

/** Signed short-lived links from GET /materials/{id}/access — paths are relative to /api/v1. */
export interface MaterialAccess {
  streamPath: string;
  downloadPath: string | null;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  expiresAtUtc: string;
}

export interface LeaveRequestItem {
  id: string;
  studentId: string;
  studentName: string;
  classRoomName: string;
  sectionName: string;
  fromDate: string;
  toDate: string;
  reason: string;
  status: 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
  requestedByName: string;
  reviewedByName: string | null;
  reviewedAtUtc: string | null;
  reviewNote: string | null;
  createdAtUtc: string;
}

export interface ExamTypeItem {
  id: string;
  academicYearId: string;
  name: string;
  weightagePercent: number;
  sortOrder: number;
}

export interface GradeBandItem {
  id?: string | null;
  code: string;
  minPercent: number;
  maxPercent: number;
  remark: string | null;
  isPassing: boolean;
}

export interface GradeScaleItem {
  id: string;
  name: string;
  isDefault: boolean;
  bands: GradeBandItem[];
}

export interface MarkSheetRow {
  studentId: string;
  fullName: string;
  admissionNumber: string;
  rollNumber: string;
  marksObtained: number;
  maxMarks: number;
  gradeCode: string | null;
  isAbsent: boolean;
  remarks: string | null;
}

export interface SubjectMarkSummary {
  subjectId: string;
  subjectName: string;
  marksObtained: number;
  maxMarks: number;
  percentage: number;
  gradeCode: string;
  isAbsent: boolean;
  passed: boolean;
  remarks: string | null;
}

export interface SectionResultRow {
  studentId: string;
  fullName: string;
  admissionNumber: string;
  rollNumber: string;
  totalObtained: number;
  totalMax: number;
  percentage: number;
  overallGrade: string;
  rank: number;
  passed: boolean;
  subjects: SubjectMarkSummary[];
}

export interface StudentProgress {
  studentId: string;
  studentName: string;
  admissionNumber: string;
  examResults: {
    examTypeId: string;
    examTypeName: string;
    totalObtained: number;
    totalMax: number;
    percentage: number;
    overallGrade: string;
    passed: boolean;
    subjects: SubjectMarkSummary[];
  }[];
}

export type QuestionType = 'SingleChoice' | 'MultipleChoice' | 'TrueFalse' | 'ShortAnswer' | 'LongAnswer';

export interface QuestionBankItem {
  id: string;
  subjectId: string;
  subjectName: string;
  type: QuestionType;
  prompt: string;
  defaultMarks: number;
  defaultNegativeMarks: number;
  difficulty: string | null;
  imageAttachmentId: string | null;
  options: { id: string; text: string; isCorrect: boolean }[];
}

export interface ExamSummary {
  id: string;
  academicYearId: string;
  examTypeId: string;
  examTypeName: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  subjectId: string;
  subjectName: string;
  title: string;
  instructions: string | null;
  startsAtUtc: string;
  endsAtUtc: string;
  durationMinutes: number;
  totalMarks: number;
  passingMarks: number;
  negativeMarkingEnabled: boolean;
  questionCount: number;
  attemptCount: number;
  maxViolationsBeforeAutoSubmit: number;
  status: 'Draft' | 'PendingApproval' | 'Published' | 'Closed';
}

export interface ExamAttemptSummary {
  attemptId: string;
  studentId: string;
  studentName: string;
  admissionNumber: string;
  attemptNumber: number;
  status: string;
  startedAtUtc: string;
  serverDeadlineAtUtc: string;
  submittedAtUtc: string | null;
  violationCount: number;
  autoScore: number | null;
  manualScore: number | null;
  finalScore: number | null;
}

export interface AttemptReview {
  summary: ExamAttemptSummary;
  answers: {
    examQuestionId: string;
    type: QuestionType;
    prompt: string;
    maxMarks: number;
    options: { id: string; text: string; isCorrect: boolean }[];
    selectedOptionIds: string[];
    textAnswer: string | null;
    awardedMarks: number | null;
    teacherComment: string | null;
  }[];
  violations: { type: string; details: string | null; occurredAtUtc: string }[];
}

export interface ExamAnalytics {
  examId: string;
  title: string;
  attemptCount: number;
  gradedCount: number;
  averageScore: number;
  highestScore: number;
  lowestScore: number;
  passPercentage: number;
  questionStats: {
    examQuestionId: string;
    prompt: string;
    type: QuestionType;
    answeredCount: number;
    correctCount: number;
    correctPercent: number;
  }[];
}

export interface FeeHeadItem {
  id: string;
  code: string;
  name: string;
  isRecurring: boolean;
  isActive: boolean;
}

export interface FeeStructureItem {
  id: string;
  academicYearId: string;
  classRoomId: string;
  classRoomName: string;
  currencyCode: string;
  frequency: string;
  isActive: boolean;
  totalMinor: number;
  instalments: { id: string; feeHeadId: string; feeHeadName: string; label: string; amountMinor: number; dueDate: string; sortOrder: number }[];
}

export interface DiscountItem {
  id: string;
  studentId: string;
  studentName: string;
  feeHeadName: string | null;
  kind: string;
  valueType: 'Fixed' | 'Percent';
  fixedAmountMinor: number;
  percentValue: number;
  reason: string;
  approvalStatus: 'Pending' | 'Approved' | 'Rejected';
  requestedByName: string;
  approvedByName: string | null;
}

export interface InvoiceItem {
  id: string;
  invoiceNumber: string;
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
  status: string;
  daysOverdue: number;
}

export interface PaymentItem {
  id: string;
  studentId: string;
  studentName: string;
  mode: string;
  amountMinor: number;
  unallocatedAdvanceMinor: number;
  currencyCode: string;
  status: string;
  referenceNumber: string | null;
  receiptNumber: string | null;
  paidAtUtc: string | null;
}

export interface RefundItem {
  id: string;
  paymentId: string;
  studentName: string;
  receiptNumber: string | null;
  amountMinor: number;
  reason: string;
  status: string;
  initiatedByName: string;
  approvedByName: string | null;
  processedAtUtc: string | null;
}

export interface DefaulterItem {
  studentId: string;
  studentName: string;
  admissionNumber: string;
  classRoomName: string;
  sectionName: string;
  overdueInvoiceCount: number;
  overdueAmountMinor: number;
  maxDaysOverdue: number;
  oldestDueDate: string;
}

export interface FeeReport {
  currencyCode: string;
  expectedMinor: number;
  collectedMinor: number;
  pendingMinor: number;
  overdueMinor: number;
  discountsGivenMinor: number;
  refundsProcessedMinor: number;
  monthlyCollections: { month: string; collectedMinor: number; paymentCount: number }[];
  byPaymentMode: { mode: string; collectedMinor: number; paymentCount: number }[];
  byClass: { classRoomName: string; expectedMinor: number; collectedMinor: number; pendingMinor: number }[];
}

export interface StudentFeeLedgerDto {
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
  invoices: InvoiceItem[];
  payments: PaymentItem[];
}

export interface AdminDashboard {
  filter: { preset: string; fromDate: string; toDate: string; academicYearId: string };
  currencyCode: string;
  totalStudents: number;
  activeStudents: number;
  inactiveStudents: number;
  newAdmissions: number;
  studentsByClass: { className: string; students: number; capacity: number }[];
  overallAttendancePercent: number;
  attendanceTrend: { date: string; percentage: number; present: number; absent: number }[];
  lowestAttendanceStudents: LowAttendanceStudent[];
  feesExpectedMinor: number;
  feesCollectedMinor: number;
  feesPendingMinor: number;
  feesOverdueMinor: number;
  monthlyFeeCollections: { month: string; collectedMinor: number; paymentCount: number }[];
  feeByPaymentMode: { mode: string; collectedMinor: number; paymentCount: number }[];
  feeByClass: { classRoomName: string; expectedMinor: number; collectedMinor: number; pendingMinor: number }[];
  topDefaulters: DefaulterItem[];
  overallPassPercent: number;
  averageBySubject: { subjectName: string; averagePercent: number }[];
  topPerformers: { studentId: string; fullName: string; className: string; percentage: number }[];
  studentsNeedingSupport: { studentId: string; fullName: string; className: string; percentage: number }[];
  exams: { upcoming: number; running: number; completed: number; averageScorePercent: number };
  homework: { totalAssignments: number; totalSubmissions: number; expectedSubmissions: number; submissionRatePercent: number };
  teacherActivity: { teacherId: string; fullName: string; assignedSubjects: number; attendanceSessionsMarked: number; homeworkPosted: number }[];
}

export interface SearchHit {
  kind: string;
  id: string;
  title: string;
  subtitle: string;
  route: string;
}

export interface GlobalSearchResult {
  students: SearchHit[];
  teachers: SearchHit[];
  invoices: SearchHit[];
}

export interface SettingItem {
  id: string;
  key: string;
  valueJson: string;
  category: string;
  description: string | null;
}

export interface AuditLogItem {
  id: string;
  actorUserId: string | null;
  actorName: string;
  action: string;
  entityType: string;
  entityId: string;
  oldValuesJson: string | null;
  newValuesJson: string | null;
  ipAddress: string | null;
  correlationId: string | null;
  occurredAtUtc: string;
}

/* ---------- Multi-Tenant Super Admin ---------- */
export interface PlatformOverview {
  totalInstitutes: number;
  activeInstitutes: number;
  suspendedInstitutes: number;
  totalAdmins: number;
  totalAccountants: number;
  totalTeachers: number;
  totalStudents: number;
  totalParents: number;
  totalClasses: number;
  totalFeesCollectedMinor: number;
  totalFeesPendingMinor: number;
  schoolCount?: number;
  coachingCount?: number;
}

export interface TenantSummary {
  id: string;
  code: string;
  name: string;
  instituteType: InstituteType;
  city: string | null;
  state: string | null;
  address: string | null;
  contactEmail: string | null;
  contactPhone: string | null;
  planName: string;
  maxStudents: number;
  isActive: boolean;
  notes: string | null;
  createdAtUtc: string;
  adminCount: number;
  accountantCount: number;
  teacherCount: number;
  studentCount: number;
  parentCount: number;
  classCount: number;
  sectionCount: number;
  feesCollectedMinor: number;
  feesPendingMinor: number;
  /** Features switched on for this institute. */
  enabledModules?: ModuleCode[] | null;
}

/** One feature switch for an institute (`GET /super-admin/tenants/{id}/modules`). */
export interface InstituteModuleSwitch {
  code: ModuleCode;
  name: string;
  isEnabled: boolean;
  onByDefault: boolean;
}

export interface TenantSectionOverview {
  sectionId: string;
  name: string;
  capacity: number;
  classTeacherName: string | null;
  studentCount: number;
}

export interface TenantClassOverview {
  classRoomId: string;
  className: string;
  sortOrder: number;
  sections: TenantSectionOverview[];
}

export interface TenantDetail {
  summary: TenantSummary;
  activeAcademicYear: string | null;
  activeAcademicYearId: string | null;
  classes: TenantClassOverview[];
}

export interface TenantUser {
  id: string;
  tenantId: string | null;
  fullName: string;
  email: string | null;
  phone: string | null;
  roles: string[];
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginAtUtc: string | null;
  createdAtUtc: string;
  profileCode: string | null;
  classSectionLabel: string | null;
  linkedChildren: string[];
}
