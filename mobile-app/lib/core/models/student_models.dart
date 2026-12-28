/// Exact Dart models for Student (and reused by Parent in M5) academic & finance endpoints.

class AttendanceCalendarEntry {
  const AttendanceCalendarEntry({
    required this.date,
    required this.status,
    this.subjectName,
    required this.mode,
  });

  final String date;
  final String status;
  final String? subjectName;
  final String mode;

  factory AttendanceCalendarEntry.fromJson(Map<String, dynamic> json) => AttendanceCalendarEntry(
        date: json['date'] as String? ?? '',
        status: json['status']?.toString() ?? '',
        subjectName: json['subjectName'] as String?,
        mode: json['mode']?.toString() ?? '',
      );
}

class SubjectAttendanceDto {
  const SubjectAttendanceDto({
    required this.subjectId,
    required this.subjectName,
    required this.present,
    required this.late,
    required this.absent,
    required this.leave,
    required this.total,
    required this.percentage,
  });

  final String subjectId;
  final String subjectName;
  final int present;
  final int late;
  final int absent;
  final int leave;
  final int total;
  final double percentage;

  factory SubjectAttendanceDto.fromJson(Map<String, dynamic> json) => SubjectAttendanceDto(
        subjectId: json['subjectId'] as String? ?? '',
        subjectName: json['subjectName'] as String? ?? '',
        present: (json['present'] as num?)?.toInt() ?? 0,
        late: (json['late'] as num?)?.toInt() ?? 0,
        absent: (json['absent'] as num?)?.toInt() ?? 0,
        leave: (json['leave'] as num?)?.toInt() ?? 0,
        total: (json['total'] as num?)?.toInt() ?? 0,
        percentage: (json['percentage'] as num?)?.toDouble() ?? 0,
      );
}

class StudentAttendanceSummaryDto {
  const StudentAttendanceSummaryDto({
    required this.studentId,
    required this.studentName,
    required this.presentCount,
    required this.lateCount,
    required this.absentCount,
    required this.leaveCount,
    required this.totalCount,
    required this.percentage,
    required this.isLowAttendance,
    required this.thresholdPercent,
    required this.calendar,
    required this.subjectBreakdown,
  });

  final String studentId;
  final String studentName;
  final int presentCount;
  final int lateCount;
  final int absentCount;
  final int leaveCount;
  final int totalCount;
  final double percentage;
  final bool isLowAttendance;
  final double thresholdPercent;
  final List<AttendanceCalendarEntry> calendar;
  final List<SubjectAttendanceDto> subjectBreakdown;

  factory StudentAttendanceSummaryDto.fromJson(Map<String, dynamic> json) =>
      StudentAttendanceSummaryDto(
        studentId: json['studentId'] as String? ?? '',
        studentName: json['studentName'] as String? ?? '',
        presentCount: (json['presentCount'] as num?)?.toInt() ?? 0,
        lateCount: (json['lateCount'] as num?)?.toInt() ?? 0,
        absentCount: (json['absentCount'] as num?)?.toInt() ?? 0,
        leaveCount: (json['leaveCount'] as num?)?.toInt() ?? 0,
        totalCount: (json['totalCount'] as num?)?.toInt() ?? 0,
        percentage: (json['percentage'] as num?)?.toDouble() ?? 0,
        isLowAttendance: json['isLowAttendance'] as bool? ?? false,
        thresholdPercent: (json['thresholdPercent'] as num?)?.toDouble() ?? 75,
        calendar: (json['calendar'] as List<dynamic>? ?? const [])
            .map((e) => AttendanceCalendarEntry.fromJson(e as Map<String, dynamic>))
            .toList(),
        subjectBreakdown: (json['subjectBreakdown'] as List<dynamic>? ?? const [])
            .map((e) => SubjectAttendanceDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class AssignmentDto {
  const AssignmentDto({
    required this.id,
    required this.subjectName,
    required this.teacherName,
    required this.classRoomName,
    required this.sectionName,
    required this.title,
    required this.description,
    required this.dueAtUtc,
    this.maxMarks,
    this.attachmentId,
    this.attachmentName,
    this.myStatus,
    this.myMarks,
  });

  final String id;
  final String subjectName;
  final String teacherName;
  final String classRoomName;
  final String sectionName;
  final String title;
  final String description;
  final DateTime dueAtUtc;
  final double? maxMarks;
  final String? attachmentId;
  final String? attachmentName;
  final String? myStatus;
  final double? myMarks;

  factory AssignmentDto.fromJson(Map<String, dynamic> json) => AssignmentDto(
        id: json['id'] as String,
        subjectName: json['subjectName'] as String? ?? '',
        teacherName: json['teacherName'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        title: json['title'] as String? ?? '',
        description: json['description'] as String? ?? '',
        dueAtUtc: DateTime.parse(json['dueAtUtc'] as String),
        maxMarks: (json['maxMarks'] as num?)?.toDouble(),
        attachmentId: json['attachmentId'] as String?,
        attachmentName: json['attachmentName'] as String?,
        myStatus: json['myStatus'] as String?,
        myMarks: (json['myMarks'] as num?)?.toDouble(),
      );
}

class SubjectMarkSummaryDto {
  const SubjectMarkSummaryDto({
    required this.subjectId,
    required this.subjectName,
    required this.marksObtained,
    required this.maxMarks,
    required this.percentage,
    required this.gradeCode,
    required this.isAbsent,
    required this.passed,
    this.remarks,
  });

  final String subjectId;
  final String subjectName;
  final double marksObtained;
  final double maxMarks;
  final double percentage;
  final String gradeCode;
  final bool isAbsent;
  final bool passed;
  final String? remarks;

  factory SubjectMarkSummaryDto.fromJson(Map<String, dynamic> json) => SubjectMarkSummaryDto(
        subjectId: json['subjectId'] as String? ?? '',
        subjectName: json['subjectName'] as String? ?? '',
        marksObtained: (json['marksObtained'] as num?)?.toDouble() ?? 0,
        maxMarks: (json['maxMarks'] as num?)?.toDouble() ?? 0,
        percentage: (json['percentage'] as num?)?.toDouble() ?? 0,
        gradeCode: json['gradeCode'] as String? ?? '—',
        isAbsent: json['isAbsent'] as bool? ?? false,
        passed: json['passed'] as bool? ?? false,
        remarks: json['remarks'] as String?,
      );
}

class ExamResultGroupDto {
  const ExamResultGroupDto({
    required this.examTypeId,
    required this.examTypeName,
    required this.totalObtained,
    required this.totalMax,
    required this.percentage,
    required this.overallGrade,
    required this.passed,
    required this.subjects,
  });

  final String examTypeId;
  final String examTypeName;
  final double totalObtained;
  final double totalMax;
  final double percentage;
  final String overallGrade;
  final bool passed;
  final List<SubjectMarkSummaryDto> subjects;

  factory ExamResultGroupDto.fromJson(Map<String, dynamic> json) => ExamResultGroupDto(
        examTypeId: json['examTypeId'] as String? ?? '',
        examTypeName: json['examTypeName'] as String? ?? '',
        totalObtained: (json['totalObtained'] as num?)?.toDouble() ?? 0,
        totalMax: (json['totalMax'] as num?)?.toDouble() ?? 0,
        percentage: (json['percentage'] as num?)?.toDouble() ?? 0,
        overallGrade: json['overallGrade'] as String? ?? '—',
        passed: json['passed'] as bool? ?? false,
        subjects: (json['subjects'] as List<dynamic>? ?? const [])
            .map((e) => SubjectMarkSummaryDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class StudentProgressDto {
  const StudentProgressDto({
    required this.studentId,
    required this.studentName,
    required this.admissionNumber,
    required this.examResults,
  });

  final String studentId;
  final String studentName;
  final String admissionNumber;
  final List<ExamResultGroupDto> examResults;

  factory StudentProgressDto.fromJson(Map<String, dynamic> json) => StudentProgressDto(
        studentId: json['studentId'] as String? ?? '',
        studentName: json['studentName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        examResults: (json['examResults'] as List<dynamic>? ?? const [])
            .map((e) => ExamResultGroupDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class InvoiceDto {
  const InvoiceDto({
    required this.id,
    required this.invoiceNumber,
    required this.dueDate,
    required this.totalMinor,
    required this.paidMinor,
    required this.dueMinor,
    required this.status,
    required this.daysOverdue,
  });

  final String id;
  final String invoiceNumber;
  final String dueDate;
  final int totalMinor;
  final int paidMinor;
  final int dueMinor;
  final String status;
  final int daysOverdue;

  factory InvoiceDto.fromJson(Map<String, dynamic> json) => InvoiceDto(
        id: json['id'] as String,
        invoiceNumber: json['invoiceNumber'] as String? ?? '',
        dueDate: json['dueDate'] as String? ?? '',
        totalMinor: (json['totalMinor'] as num?)?.toInt() ?? 0,
        paidMinor: (json['paidMinor'] as num?)?.toInt() ?? 0,
        dueMinor: (json['dueMinor'] as num?)?.toInt() ?? 0,
        status: json['status']?.toString() ?? '',
        daysOverdue: (json['daysOverdue'] as num?)?.toInt() ?? 0,
      );
}

class PaymentDto {
  const PaymentDto({
    required this.id,
    required this.mode,
    required this.amountMinor,
    required this.status,
    this.receiptNumber,
    this.paidAtUtc,
  });

  final String id;
  final String mode;
  final int amountMinor;
  final String status;
  final String? receiptNumber;
  final DateTime? paidAtUtc;

  factory PaymentDto.fromJson(Map<String, dynamic> json) => PaymentDto(
        id: json['id'] as String,
        mode: json['mode']?.toString() ?? '',
        amountMinor: (json['amountMinor'] as num?)?.toInt() ?? 0,
        status: json['status']?.toString() ?? '',
        receiptNumber: json['receiptNumber'] as String?,
        paidAtUtc: json['paidAtUtc'] != null
            ? DateTime.tryParse(json['paidAtUtc'] as String)
            : null,
      );
}

class StudentFeeLedgerDto {
  const StudentFeeLedgerDto({
    required this.studentId,
    required this.studentName,
    required this.admissionNumber,
    required this.totalExpectedMinor,
    required this.totalPaidMinor,
    required this.totalPendingMinor,
    required this.totalOverdueMinor,
    required this.advanceCreditMinor,
    this.nextDueDate,
    required this.invoices,
    required this.payments,
  });

  final String studentId;
  final String studentName;
  final String admissionNumber;
  final int totalExpectedMinor;
  final int totalPaidMinor;
  final int totalPendingMinor;
  final int totalOverdueMinor;
  final int advanceCreditMinor;
  final String? nextDueDate;
  final List<InvoiceDto> invoices;
  final List<PaymentDto> payments;

  factory StudentFeeLedgerDto.fromJson(Map<String, dynamic> json) => StudentFeeLedgerDto(
        studentId: json['studentId'] as String? ?? '',
        studentName: json['studentName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        totalExpectedMinor: (json['totalExpectedMinor'] as num?)?.toInt() ?? 0,
        totalPaidMinor: (json['totalPaidMinor'] as num?)?.toInt() ?? 0,
        totalPendingMinor: (json['totalPendingMinor'] as num?)?.toInt() ?? 0,
        totalOverdueMinor: (json['totalOverdueMinor'] as num?)?.toInt() ?? 0,
        advanceCreditMinor: (json['advanceCreditMinor'] as num?)?.toInt() ?? 0,
        nextDueDate: json['nextDueDate'] as String?,
        invoices: (json['invoices'] as List<dynamic>? ?? const [])
            .map((e) => InvoiceDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        payments: (json['payments'] as List<dynamic>? ?? const [])
            .map((e) => PaymentDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class NoticeDto {
  const NoticeDto({
    required this.id,
    required this.title,
    required this.body,
    required this.isPinned,
    required this.publishedAtUtc,
    required this.authorName,
    this.attachmentId,
    this.attachmentName,
    required this.isRead,
  });

  final String id;
  final String title;
  final String body;
  final bool isPinned;
  final DateTime publishedAtUtc;
  final String authorName;
  final String? attachmentId;
  final String? attachmentName;
  final bool isRead;

  factory NoticeDto.fromJson(Map<String, dynamic> json) => NoticeDto(
        id: json['id'] as String,
        title: json['title'] as String? ?? '',
        body: json['body'] as String? ?? '',
        isPinned: json['isPinned'] as bool? ?? false,
        publishedAtUtc: DateTime.parse(json['publishedAtUtc'] as String),
        authorName: json['authorName'] as String? ?? '',
        attachmentId: json['attachmentId'] as String?,
        attachmentName: json['attachmentName'] as String?,
        isRead: json['isRead'] as bool? ?? false,
      );
}

class CalendarEventDto {
  const CalendarEventDto({
    required this.id,
    required this.title,
    this.description,
    required this.type,
    required this.startDate,
    required this.endDate,
  });

  final String id;
  final String title;
  final String? description;
  final String type;
  final String startDate;
  final String endDate;

  factory CalendarEventDto.fromJson(Map<String, dynamic> json) => CalendarEventDto(
        id: json['id'] as String,
        title: json['title'] as String? ?? '',
        description: json['description'] as String?,
        type: json['type']?.toString() ?? '',
        startDate: json['startDate'] as String? ?? '',
        endDate: json['endDate'] as String? ?? '',
      );
}

/// One study material item from `GET /materials`.
///
/// `type` is `Pdf | Note | VideoLink | Video | Document`. Older items may not carry the
/// newer fields — [allowDownload] then defaults to true and sizes/content types are null.
class StudyMaterialDto {
  const StudyMaterialDto({
    required this.id,
    required this.subjectName,
    required this.teacherName,
    required this.title,
    this.description,
    required this.type,
    this.attachmentId,
    this.attachmentName,
    this.externalUrl,
    required this.createdAtUtc,
    this.academicYearId = '',
    this.sectionId = '',
    this.classRoomName = '',
    this.sectionName = '',
    this.subjectId = '',
    this.allowDownload = true,
    this.attachmentSizeBytes,
    this.attachmentContentType,
  });

  final String id;
  final String subjectName;
  final String teacherName;
  final String title;
  final String? description;
  final String type;
  final String? attachmentId;
  final String? attachmentName;
  final String? externalUrl;
  final DateTime createdAtUtc;
  final String academicYearId;
  final String sectionId;
  final String classRoomName;
  final String sectionName;
  final String subjectId;

  /// False when the teacher turned downloads off (students can still view/stream in the app).
  final bool allowDownload;
  final int? attachmentSizeBytes;
  final String? attachmentContentType;

  factory StudyMaterialDto.fromJson(Map<String, dynamic> json) => StudyMaterialDto(
        id: json['id'] as String,
        subjectName: json['subjectName'] as String? ?? '',
        teacherName: json['teacherName'] as String? ?? '',
        title: json['title'] as String? ?? '',
        description: json['description'] as String?,
        type: json['type']?.toString() ?? '',
        attachmentId: json['attachmentId'] as String?,
        attachmentName: json['attachmentName'] as String?,
        externalUrl: json['externalUrl'] as String?,
        createdAtUtc: DateTime.parse(json['createdAtUtc'] as String),
        academicYearId: json['academicYearId']?.toString() ?? '',
        sectionId: json['sectionId']?.toString() ?? '',
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        subjectId: json['subjectId']?.toString() ?? '',
        allowDownload: json['allowDownload'] as bool? ?? true,
        attachmentSizeBytes: (json['attachmentSizeBytes'] as num?)?.toInt(),
        attachmentContentType: json['attachmentContentType'] as String?,
      );
}

class LeaveRequestDto {
  const LeaveRequestDto({
    required this.id,
    required this.studentId,
    required this.studentName,
    required this.classRoomName,
    required this.sectionName,
    required this.fromDate,
    required this.toDate,
    required this.reason,
    required this.status,
    this.reviewedByName,
    this.reviewNote,
    required this.createdAtUtc,
  });

  final String id;
  final String studentId;
  final String studentName;
  final String classRoomName;
  final String sectionName;
  final String fromDate;
  final String toDate;
  final String reason;
  final String status;
  final String? reviewedByName;
  final String? reviewNote;
  final DateTime createdAtUtc;

  factory LeaveRequestDto.fromJson(Map<String, dynamic> json) => LeaveRequestDto(
        id: json['id'] as String,
        studentId: json['studentId'] as String? ?? '',
        studentName: json['studentName'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        fromDate: json['fromDate'] as String? ?? '',
        toDate: json['toDate'] as String? ?? '',
        reason: json['reason'] as String? ?? '',
        status: json['status']?.toString() ?? 'Pending',
        reviewedByName: json['reviewedByName'] as String?,
        reviewNote: json['reviewNote'] as String?,
        createdAtUtc: DateTime.parse(json['createdAtUtc'] as String),
      );
}
