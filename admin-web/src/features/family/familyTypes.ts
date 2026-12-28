/**
 * API shapes used by the student & parent home, timetable, attendance, notices and leave pages.
 * Field names match the server's camelCase JSON; enums arrive as their English names.
 */
import type { ParentChild } from './family';

/** System.DayOfWeek as sent by the server. */
export type WeekDay = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

/** `TimetableSlotDto` — times are "HH:mm:ss". */
export interface FamilySlot {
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
  dayOfWeek: WeekDay;
  periodNumber: number;
  startTime: string;
  endTime: string;
  room: string | null;
  substituteTeacherId: string | null;
  substituteTeacherName: string | null;
  isSubstituted: boolean;
  /** The school cancelled this period for `occursOn` (older servers leave it out). */
  isCancelled?: boolean;
  /** Why, in the school's words. */
  cancelReason?: string | null;
  /** The date the substitute / cancellation refers to ("yyyy-MM-dd"), when a date was asked for. */
  occursOn?: string | null;
}

/** `ExamSummaryDto` (the parts the home page shows). */
export interface FamilyExamSummary {
  id: string;
  examTypeName: string;
  subjectName: string;
  title: string;
  startsAtUtc: string;
  endsAtUtc: string;
  durationMinutes: number;
  totalMarks: number;
  questionCount: number;
  status: string;
  /** InProgress | Submitted | AutoSubmitted | Graded, or null when not attempted. */
  myAttemptStatus: string | null;
  myFinalScore: number | null;
}

interface HomeSummaryBase {
  studentId: string;
  fullName: string;
  classRoomName: string;
  sectionName: string;
  rollNumber: string;
  todayClasses: FamilySlot[];
  attendancePercent: number;
  isLowAttendance: boolean;
  pendingHomeworkCount: number;
  pendingFeesMinor: number;
  overdueFeesMinor: number;
  nextFeeDueDate: string | null;
}

export interface StudentHomeSummary extends HomeSummaryBase {
  nextExams: FamilyExamSummary[];
}

export interface ParentChildHome extends HomeSummaryBase {
  latestResultPercent: number | null;
}

/** `GET /mobile/home` */
export interface FamilyHome {
  activeRole: string;
  serverNowUtc: string;
  academicYearId: string | null;
  academicYearName: string | null;
  unreadNoticesCount: number;
  student: StudentHomeSummary | null;
  parent: {
    children: ParentChild[];
    selectedChildId: string | null;
    selectedChild: ParentChildHome | null;
  } | null;
}

export type AttendanceStatus = 'Present' | 'Absent' | 'Late' | 'Leave';

export interface AttendanceEntry {
  date: string;
  status: AttendanceStatus;
  subjectName: string | null;
  /** Daily | PeriodWise | Both */
  mode: string;
}

export interface SubjectAttendance {
  subjectId: string;
  subjectName: string;
  present: number;
  late: number;
  absent: number;
  leave: number;
  total: number;
  percentage: number;
}

/** `StudentAttendanceSummaryDto` */
export interface AttendanceSummary {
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
  /** Newest first. */
  calendar: AttendanceEntry[];
  subjectBreakdown: SubjectAttendance[];
}

/** `NoticeDto` */
export interface FamilyNotice {
  id: string;
  title: string;
  body: string;
  isPinned: boolean;
  publishedAtUtc: string;
  authorName: string;
  attachmentId: string | null;
  attachmentName: string | null;
  isRead: boolean;
}

/** `CalendarEventDto` — type is Holiday | Exam | Event. */
export interface FamilyCalendarEvent {
  id: string;
  title: string;
  description: string | null;
  type: string;
  startDate: string;
  endDate: string;
}

export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';

/** `LeaveRequestDto` */
export interface FamilyLeave {
  id: string;
  studentId: string;
  studentName: string;
  classRoomName: string;
  sectionName: string;
  fromDate: string;
  toDate: string;
  reason: string;
  status: LeaveStatus;
  requestedByName: string;
  reviewedByName: string | null;
  reviewedAtUtc: string | null;
  reviewNote: string | null;
  createdAtUtc: string;
}
