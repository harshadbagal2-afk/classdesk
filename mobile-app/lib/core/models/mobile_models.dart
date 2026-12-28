import 'package:intl/intl.dart';

/// Formats integer minor units (paise) strictly as INR without floating-point errors.
class MoneyFormat {
  MoneyFormat._();

  static final NumberFormat _inrWhole = NumberFormat('#,##,##0', 'en_IN');
  static final NumberFormat _inrDec = NumberFormat('#,##,##0.00', 'en_IN');

  static String formatPaise(int minorPaise) {
    final negative = minorPaise < 0;
    final abs = minorPaise.abs();
    final rupees = abs ~/ 100;
    final paise = abs % 100;
    final body = paise == 0
        ? _inrWhole.format(rupees)
        : _inrDec.format(abs / 100.0);
    return '${negative ? '-' : ''}₹$body';
  }
}

class TimetableSlotDto {
  const TimetableSlotDto({
    required this.id,
    required this.classRoomName,
    required this.sectionName,
    required this.subjectCode,
    required this.subjectName,
    required this.teacherName,
    required this.dayOfWeek,
    required this.periodNumber,
    required this.startTime,
    required this.endTime,
    this.room,
    this.substituteTeacherName,
    required this.isSubstituted,
    this.isCancelled = false,
    this.cancelReason,
  });

  final String id;
  final String classRoomName;
  final String sectionName;
  final String subjectCode;
  final String subjectName;
  final String teacherName;
  final String dayOfWeek;
  final int periodNumber;
  final String startTime;
  final String endTime;
  final String? room;
  final String? substituteTeacherName;
  final bool isSubstituted;

  /// The admin cancelled this period for the date, so the class does not take place.
  /// Older servers omit the field (treated as false).
  final bool isCancelled;

  /// The reason the admin gave when cancelling; shown to students, parents and teachers.
  final String? cancelReason;

  String get timeRange {
    String trimSec(String t) => t.length >= 5 ? t.substring(0, 5) : t;
    return '${trimSec(startTime)} – ${trimSec(endTime)}';
  }

  String get displayTeacher => isSubstituted && substituteTeacherName != null
      ? substituteTeacherName!
      : teacherName;

  factory TimetableSlotDto.fromJson(Map<String, dynamic> json) => TimetableSlotDto(
        id: json['id'] as String,
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        subjectCode: json['subjectCode'] as String? ?? '',
        subjectName: json['subjectName'] as String? ?? '',
        teacherName: json['teacherName'] as String? ?? '',
        dayOfWeek: json['dayOfWeek']?.toString() ?? '',
        periodNumber: (json['periodNumber'] as num?)?.toInt() ?? 0,
        startTime: json['startTime']?.toString() ?? '',
        endTime: json['endTime']?.toString() ?? '',
        room: json['room'] as String?,
        substituteTeacherName: json['substituteTeacherName'] as String?,
        isSubstituted: json['isSubstituted'] as bool? ?? false,
        isCancelled: json['isCancelled'] as bool? ?? false,
        cancelReason: _blankToNull(json['cancelReason'] as String?),
      );

  static String? _blankToNull(String? value) {
    final trimmed = value?.trim();
    return trimmed == null || trimmed.isEmpty ? null : trimmed;
  }
}

/// Dates for the weekly timetable.
///
/// Given a `date`, the timetable endpoints fill in substitutes and cancelled periods for the 7 days
/// starting that day: each weekday's periods refer to the next time that day comes round (today included).
/// The app sends its own local date, so the dates shown on screen match what the server used.
class TimetableWeek {
  TimetableWeek._();

  static const _days = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

  /// Today's local date as `yyyy-MM-dd`: the `date` query value for the timetable endpoints.
  static String todayParam() => DateFormat('yyyy-MM-dd').format(DateTime.now());

  /// The date a weekday's periods refer to (`dayName` is the English day name, e.g. "Monday").
  /// Returns null for an unknown name.
  static DateTime? dateFor(String dayName, {DateTime? now}) {
    final idx = _days.indexWhere((d) => d.toLowerCase() == dayName.trim().toLowerCase());
    if (idx < 0) return null;
    final n = now ?? DateTime.now();
    final daysAhead = (idx + 1 - n.weekday + 7) % 7;
    return DateTime(n.year, n.month, n.day + daysAhead);
  }

  static bool isToday(DateTime date) {
    final n = DateTime.now();
    return date.year == n.year && date.month == n.month && date.day == n.day;
  }

  /// Short date as used elsewhere in the app, e.g. "28 Dec".
  static String shortDate(DateTime date) => DateFormat('d MMM').format(date);
}

class ExamSummaryDto {
  const ExamSummaryDto({
    required this.id,
    required this.subjectName,
    required this.title,
    required this.startsAtUtc,
    required this.endsAtUtc,
    required this.durationMinutes,
    required this.totalMarks,
    required this.questionCount,
    required this.status,
    this.myAttemptStatus,
    this.myFinalScore,
  });

  final String id;
  final String subjectName;
  final String title;
  final DateTime startsAtUtc;
  final DateTime endsAtUtc;
  final int durationMinutes;
  final double totalMarks;
  final int questionCount;
  final String status;
  final String? myAttemptStatus;
  final double? myFinalScore;

  bool isRunning(DateTime serverNowUtc) =>
      status == 'Published' &&
      !serverNowUtc.isBefore(startsAtUtc) &&
      !serverNowUtc.isAfter(endsAtUtc);

  factory ExamSummaryDto.fromJson(Map<String, dynamic> json) => ExamSummaryDto(
        id: json['id'] as String,
        subjectName: json['subjectName'] as String? ?? '',
        title: json['title'] as String? ?? '',
        startsAtUtc: DateTime.parse(json['startsAtUtc'] as String),
        endsAtUtc: DateTime.parse(json['endsAtUtc'] as String),
        durationMinutes: (json['durationMinutes'] as num?)?.toInt() ?? 0,
        totalMarks: (json['totalMarks'] as num?)?.toDouble() ?? 0,
        questionCount: (json['questionCount'] as num?)?.toInt() ?? 0,
        status: json['status']?.toString() ?? '',
        myAttemptStatus: json['myAttemptStatus'] as String?,
        myFinalScore: (json['myFinalScore'] as num?)?.toDouble(),
      );
}

class ParentChildDto {
  const ParentChildDto({
    required this.studentId,
    required this.fullName,
    required this.admissionNumber,
    required this.classRoomName,
    required this.sectionName,
    required this.rollNumber,
    required this.isPrimaryContact,
    required this.isActive,
  });

  final String studentId;
  final String fullName;
  final String admissionNumber;
  final String classRoomName;
  final String sectionName;
  final String rollNumber;
  final bool isPrimaryContact;
  final bool isActive;

  factory ParentChildDto.fromJson(Map<String, dynamic> json) => ParentChildDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '—',
        sectionName: json['sectionName'] as String? ?? '—',
        rollNumber: json['rollNumber'] as String? ?? '—',
        isPrimaryContact: json['isPrimaryContact'] as bool? ?? false,
        isActive: json['isActive'] as bool? ?? true,
      );
}

class PendingApprovalsCountDto {
  const PendingApprovalsCountDto({
    required this.pendingDiscounts,
    required this.pendingRefunds,
    required this.pendingExams,
    required this.pendingLeaves,
    required this.total,
  });

  final int pendingDiscounts;
  final int pendingRefunds;
  final int pendingExams;
  final int pendingLeaves;
  final int total;

  factory PendingApprovalsCountDto.fromJson(Map<String, dynamic> json) =>
      PendingApprovalsCountDto(
        pendingDiscounts: (json['pendingDiscounts'] as num?)?.toInt() ?? 0,
        pendingRefunds: (json['pendingRefunds'] as num?)?.toInt() ?? 0,
        pendingExams: (json['pendingExams'] as num?)?.toInt() ?? 0,
        pendingLeaves: (json['pendingLeaves'] as num?)?.toInt() ?? 0,
        total: (json['total'] as num?)?.toInt() ?? 0,
      );
}

class StudentHomeSummaryDto {
  const StudentHomeSummaryDto({
    required this.studentId,
    required this.fullName,
    required this.classRoomName,
    required this.sectionName,
    required this.rollNumber,
    required this.todayClasses,
    required this.attendancePercent,
    required this.isLowAttendance,
    required this.pendingHomeworkCount,
    required this.nextExams,
    required this.pendingFeesMinor,
    required this.overdueFeesMinor,
    this.nextFeeDueDate,
  });

  final String studentId;
  final String fullName;
  final String classRoomName;
  final String sectionName;
  final String rollNumber;
  final List<TimetableSlotDto> todayClasses;
  final double attendancePercent;
  final bool isLowAttendance;
  final int pendingHomeworkCount;
  final List<ExamSummaryDto> nextExams;
  final int pendingFeesMinor;
  final int overdueFeesMinor;
  final String? nextFeeDueDate;

  factory StudentHomeSummaryDto.fromJson(Map<String, dynamic> json) => StudentHomeSummaryDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '—',
        sectionName: json['sectionName'] as String? ?? '—',
        rollNumber: json['rollNumber'] as String? ?? '—',
        todayClasses: (json['todayClasses'] as List<dynamic>? ?? const [])
            .map((e) => TimetableSlotDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        attendancePercent: (json['attendancePercent'] as num?)?.toDouble() ?? 0,
        isLowAttendance: json['isLowAttendance'] as bool? ?? false,
        pendingHomeworkCount: (json['pendingHomeworkCount'] as num?)?.toInt() ?? 0,
        nextExams: (json['nextExams'] as List<dynamic>? ?? const [])
            .map((e) => ExamSummaryDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        pendingFeesMinor: (json['pendingFeesMinor'] as num?)?.toInt() ?? 0,
        overdueFeesMinor: (json['overdueFeesMinor'] as num?)?.toInt() ?? 0,
        nextFeeDueDate: json['nextFeeDueDate'] as String?,
      );
}

class TeacherHomeSummaryDto {
  const TeacherHomeSummaryDto({
    required this.teacherId,
    required this.fullName,
    required this.assignedSectionCount,
    required this.todayClasses,
    required this.unmarkedTodayCount,
    required this.pendingLeavesCount,
    required this.pendingHomeworkGradingCount,
    required this.pendingExamGradingCount,
  });

  final String teacherId;
  final String fullName;
  final int assignedSectionCount;
  final List<TimetableSlotDto> todayClasses;
  final int unmarkedTodayCount;
  final int pendingLeavesCount;
  final int pendingHomeworkGradingCount;
  final int pendingExamGradingCount;

  factory TeacherHomeSummaryDto.fromJson(Map<String, dynamic> json) => TeacherHomeSummaryDto(
        teacherId: json['teacherId'] as String,
        fullName: json['fullName'] as String? ?? '',
        assignedSectionCount: (json['assignedSectionCount'] as num?)?.toInt() ?? 0,
        todayClasses: (json['todayClasses'] as List<dynamic>? ?? const [])
            .map((e) => TimetableSlotDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        unmarkedTodayCount: (json['unmarkedTodayCount'] as num?)?.toInt() ?? 0,
        pendingLeavesCount: (json['pendingLeavesCount'] as num?)?.toInt() ?? 0,
        pendingHomeworkGradingCount:
            (json['pendingHomeworkGradingCount'] as num?)?.toInt() ?? 0,
        pendingExamGradingCount: (json['pendingExamGradingCount'] as num?)?.toInt() ?? 0,
      );
}

class ParentSelectedChildHomeDto {
  const ParentSelectedChildHomeDto({
    required this.studentId,
    required this.fullName,
    required this.classRoomName,
    required this.sectionName,
    required this.rollNumber,
    required this.todayClasses,
    required this.attendancePercent,
    required this.isLowAttendance,
    required this.pendingHomeworkCount,
    required this.pendingFeesMinor,
    required this.overdueFeesMinor,
    this.nextFeeDueDate,
    this.latestResultPercent,
  });

  final String studentId;
  final String fullName;
  final String classRoomName;
  final String sectionName;
  final String rollNumber;
  final List<TimetableSlotDto> todayClasses;
  final double attendancePercent;
  final bool isLowAttendance;
  final int pendingHomeworkCount;
  final int pendingFeesMinor;
  final int overdueFeesMinor;
  final String? nextFeeDueDate;
  final double? latestResultPercent;

  factory ParentSelectedChildHomeDto.fromJson(Map<String, dynamic> json) =>
      ParentSelectedChildHomeDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '—',
        sectionName: json['sectionName'] as String? ?? '—',
        rollNumber: json['rollNumber'] as String? ?? '—',
        todayClasses: (json['todayClasses'] as List<dynamic>? ?? const [])
            .map((e) => TimetableSlotDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        attendancePercent: (json['attendancePercent'] as num?)?.toDouble() ?? 0,
        isLowAttendance: json['isLowAttendance'] as bool? ?? false,
        pendingHomeworkCount: (json['pendingHomeworkCount'] as num?)?.toInt() ?? 0,
        pendingFeesMinor: (json['pendingFeesMinor'] as num?)?.toInt() ?? 0,
        overdueFeesMinor: (json['overdueFeesMinor'] as num?)?.toInt() ?? 0,
        nextFeeDueDate: json['nextFeeDueDate'] as String?,
        latestResultPercent: (json['latestResultPercent'] as num?)?.toDouble(),
      );
}

class ParentHomeSummaryDto {
  const ParentHomeSummaryDto({
    required this.children,
    this.selectedChildId,
    this.selectedChild,
  });

  final List<ParentChildDto> children;
  final String? selectedChildId;
  final ParentSelectedChildHomeDto? selectedChild;

  factory ParentHomeSummaryDto.fromJson(Map<String, dynamic> json) => ParentHomeSummaryDto(
        children: (json['children'] as List<dynamic>? ?? const [])
            .map((e) => ParentChildDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        selectedChildId: json['selectedChildId'] as String?,
        selectedChild: json['selectedChild'] != null
            ? ParentSelectedChildHomeDto.fromJson(json['selectedChild'] as Map<String, dynamic>)
            : null,
      );
}

class AdminHomeSummaryDto {
  const AdminHomeSummaryDto({
    required this.totalStudents,
    required this.activeStudents,
    required this.todayAttendancePercent,
    required this.feesCollectedMonthMinor,
    required this.feesPendingMinor,
    required this.feesOverdueMinor,
    required this.pendingApprovals,
    required this.lowAttendanceStudentCount,
    required this.todaySubstitutionsCount,
    this.todayCancelledPeriodsCount = 0,
  });

  final int totalStudents;
  final int activeStudents;
  final double todayAttendancePercent;
  final int feesCollectedMonthMinor;
  final int feesPendingMinor;
  final int feesOverdueMinor;
  final PendingApprovalsCountDto pendingApprovals;
  final int lowAttendanceStudentCount;

  /// Substitute teachers assigned today (cancelled periods are counted separately).
  final int todaySubstitutionsCount;

  /// Periods the admin cancelled for today; 0 when the server does not send it.
  final int todayCancelledPeriodsCount;

  factory AdminHomeSummaryDto.fromJson(Map<String, dynamic> json) => AdminHomeSummaryDto(
        totalStudents: (json['totalStudents'] as num?)?.toInt() ?? 0,
        activeStudents: (json['activeStudents'] as num?)?.toInt() ?? 0,
        todayAttendancePercent: (json['todayAttendancePercent'] as num?)?.toDouble() ?? 0,
        feesCollectedMonthMinor: (json['feesCollectedMonthMinor'] as num?)?.toInt() ?? 0,
        feesPendingMinor: (json['feesPendingMinor'] as num?)?.toInt() ?? 0,
        feesOverdueMinor: (json['feesOverdueMinor'] as num?)?.toInt() ?? 0,
        pendingApprovals: PendingApprovalsCountDto.fromJson(
          json['pendingApprovals'] as Map<String, dynamic>? ?? const {},
        ),
        lowAttendanceStudentCount: (json['lowAttendanceStudentCount'] as num?)?.toInt() ?? 0,
        todaySubstitutionsCount: (json['todaySubstitutionsCount'] as num?)?.toInt() ?? 0,
        todayCancelledPeriodsCount: (json['todayCancelledPeriodsCount'] as num?)?.toInt() ?? 0,
      );
}

class MobileHomeResponse {
  const MobileHomeResponse({
    required this.activeRole,
    required this.availableRoles,
    required this.serverNowUtc,
    required this.currencyCode,
    this.academicYearId,
    this.academicYearName,
    required this.unreadNoticesCount,
    this.student,
    this.teacher,
    this.parent,
    this.admin,
  });

  final String activeRole;
  final List<String> availableRoles;
  final DateTime serverNowUtc;
  final String currencyCode;
  final String? academicYearId;
  final String? academicYearName;
  final int unreadNoticesCount;
  final StudentHomeSummaryDto? student;
  final TeacherHomeSummaryDto? teacher;
  final ParentHomeSummaryDto? parent;
  final AdminHomeSummaryDto? admin;

  factory MobileHomeResponse.fromJson(Map<String, dynamic> json) => MobileHomeResponse(
        activeRole: json['activeRole'] as String? ?? '',
        availableRoles: (json['availableRoles'] as List<dynamic>? ?? const [])
            .map((e) => e.toString())
            .toList(),
        serverNowUtc: DateTime.parse(json['serverNowUtc'] as String),
        currencyCode: json['currencyCode'] as String? ?? 'INR',
        academicYearId: json['academicYearId'] as String?,
        academicYearName: json['academicYearName'] as String?,
        unreadNoticesCount: (json['unreadNoticesCount'] as num?)?.toInt() ?? 0,
        student: json['student'] != null
            ? StudentHomeSummaryDto.fromJson(json['student'] as Map<String, dynamic>)
            : null,
        teacher: json['teacher'] != null
            ? TeacherHomeSummaryDto.fromJson(json['teacher'] as Map<String, dynamic>)
            : null,
        parent: json['parent'] != null
            ? ParentHomeSummaryDto.fromJson(json['parent'] as Map<String, dynamic>)
            : null,
        admin: json['admin'] != null
            ? AdminHomeSummaryDto.fromJson(json['admin'] as Map<String, dynamic>)
            : null,
      );
}
