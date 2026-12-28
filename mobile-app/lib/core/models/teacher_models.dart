/// Exact Dart DTOs for Teacher operational APIs (Attendance, QR, Homework Grading,
/// Marks Entry, Exam Attempts/Review/Analytics, Scoped Sections/Subjects).
library;

import '../../app/i18n.dart';
import '../../app/terms.dart';

class ScopedSubjectRef {
  const ScopedSubjectRef({required this.id, required this.code, required this.name});

  final String id;
  final String code;
  final String name;
}

class ScopedSectionRef {
  const ScopedSectionRef({
    required this.sectionId,
    required this.classRoomId,
    required this.classRoomName,
    required this.sectionName,
    required this.isClassTeacher,
    required this.subjects,
  });

  final String sectionId;
  final String classRoomId;
  final String classRoomName;
  final String sectionName;
  final bool isClassTeacher;
  final List<ScopedSubjectRef> subjects;

  /// Dropdown label, e.g. "Class 8 · Section A (class teacher)" / "JEE 2027 · Batch A (in-charge)".
  /// The marker follows the app language carried by [t] (e.g. "(कक्षा शिक्षक)" / "(प्रमुख)").
  String label(Terms t) =>
      '$classRoomName · ${t.sectionLabel(sectionName)}'
      '${isClassTeacher ? ' (${t.isCoaching ? trIn(t.lang, 'in-charge') : t.classTeacher})' : ''}';
}

class TeacherScopeBundle {
  const TeacherScopeBundle({
    required this.academicYearId,
    required this.academicYearName,
    required this.sections,
  });

  final String academicYearId;
  final String academicYearName;
  final List<ScopedSectionRef> sections;
}

class AttendanceStudentRowDto {
  const AttendanceStudentRowDto({
    required this.studentId,
    required this.fullName,
    required this.admissionNumber,
    required this.rollNumber,
    required this.status,
    this.remarks,
    required this.markedViaLeave,
  });

  final String studentId;
  final String fullName;
  final String admissionNumber;
  final String rollNumber;
  final String status; // Present | Absent | Late | Leave
  final String? remarks;
  final bool markedViaLeave;

  factory AttendanceStudentRowDto.fromJson(Map<String, dynamic> json) => AttendanceStudentRowDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        rollNumber: json['rollNumber'] as String? ?? '',
        status: json['status']?.toString() ?? 'Present',
        remarks: json['remarks'] as String?,
        markedViaLeave: json['markedViaLeave'] as bool? ?? false,
      );
}

class AttendanceSessionDetailDto {
  const AttendanceSessionDetailDto({
    this.sessionId,
    required this.academicYearId,
    required this.sectionId,
    required this.classRoomName,
    required this.sectionName,
    required this.mode,
    required this.attendanceDate,
    this.subjectId,
    this.subjectName,
    required this.isLockedForTeacher,
    required this.students,
    this.isCancelled = false,
    this.cancelReason,
  });

  final String? sessionId;
  final String academicYearId;
  final String sectionId;
  final String classRoomName;
  final String sectionName;
  final String mode;
  final String attendanceDate;
  final String? subjectId;
  final String? subjectName;
  final bool isLockedForTeacher;
  final List<AttendanceStudentRowDto> students;

  /// Period-wise only: every period of this subject for the class on this date was cancelled
  /// by the admin, so attendance cannot be saved (the server answers 409 PERIOD_CANCELLED).
  final bool isCancelled;

  /// The reason the admin gave for the cancellation, if any.
  final String? cancelReason;

  factory AttendanceSessionDetailDto.fromJson(Map<String, dynamic> json) =>
      AttendanceSessionDetailDto(
        sessionId: json['sessionId'] as String?,
        academicYearId: json['academicYearId'] as String? ?? '',
        sectionId: json['sectionId'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        mode: json['mode']?.toString() ?? 'Daily',
        attendanceDate: json['attendanceDate'] as String? ?? '',
        subjectId: json['subjectId'] as String?,
        subjectName: json['subjectName'] as String?,
        isLockedForTeacher: json['isLockedForTeacher'] as bool? ?? false,
        students: (json['students'] as List<dynamic>? ?? const [])
            .map((e) => AttendanceStudentRowDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        isCancelled: json['isCancelled'] as bool? ?? false,
        cancelReason: (json['cancelReason'] as String?)?.trim(),
      );
}

class QrCodeResponse {
  const QrCodeResponse({
    required this.sessionId,
    required this.qrToken,
    required this.expiresAtUtc,
    required this.validSeconds,
  });

  final String sessionId;
  final String qrToken;
  final DateTime expiresAtUtc;
  final int validSeconds;

  String get payloadString => '$sessionId|$qrToken';

  factory QrCodeResponse.fromJson(Map<String, dynamic> json) => QrCodeResponse(
        sessionId: json['sessionId'] as String,
        qrToken: json['qrToken'] as String,
        expiresAtUtc: DateTime.parse(json['expiresAtUtc'] as String).toUtc(),
        validSeconds: (json['validSeconds'] as num?)?.toInt() ?? 60,
      );
}

class SubmissionRosterItemDto {
  const SubmissionRosterItemDto({
    required this.studentId,
    required this.fullName,
    required this.rollNumber,
    required this.admissionNumber,
    this.submissionId,
    required this.status,
    this.answerText,
    this.attachmentId,
    this.attachmentName,
    this.submittedAtUtc,
    this.marksObtained,
    this.feedback,
  });

  final String studentId;
  final String fullName;
  final String rollNumber;
  final String admissionNumber;
  final String? submissionId;
  final String status;
  final String? answerText;
  final String? attachmentId;
  final String? attachmentName;
  final DateTime? submittedAtUtc;
  final double? marksObtained;
  final String? feedback;

  factory SubmissionRosterItemDto.fromJson(Map<String, dynamic> json) => SubmissionRosterItemDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        rollNumber: json['rollNumber'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        submissionId: json['submissionId'] as String?,
        status: json['status']?.toString() ?? 'PENDING',
        answerText: json['answerText'] as String?,
        attachmentId: json['attachmentId'] as String?,
        attachmentName: json['attachmentName'] as String?,
        submittedAtUtc: json['submittedAtUtc'] != null
            ? DateTime.tryParse(json['submittedAtUtc'] as String)
            : null,
        marksObtained: (json['marksObtained'] as num?)?.toDouble(),
        feedback: json['feedback'] as String?,
      );
}

class ExamTypeDto {
  const ExamTypeDto({required this.id, required this.name, required this.sortOrder});

  final String id;
  final String name;
  final int sortOrder;

  factory ExamTypeDto.fromJson(Map<String, dynamic> json) => ExamTypeDto(
        id: json['id'] as String,
        name: json['name'] as String? ?? '',
        sortOrder: (json['sortOrder'] as num?)?.toInt() ?? 0,
      );
}

class MarkSheetRowDto {
  const MarkSheetRowDto({
    required this.studentId,
    required this.fullName,
    required this.admissionNumber,
    required this.rollNumber,
    required this.marksObtained,
    required this.maxMarks,
    this.gradeCode,
    required this.isAbsent,
    this.remarks,
  });

  final String studentId;
  final String fullName;
  final String admissionNumber;
  final String rollNumber;
  final double marksObtained;
  final double maxMarks;
  final String? gradeCode;
  final bool isAbsent;
  final String? remarks;

  factory MarkSheetRowDto.fromJson(Map<String, dynamic> json) => MarkSheetRowDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        rollNumber: json['rollNumber'] as String? ?? '',
        marksObtained: (json['marksObtained'] as num?)?.toDouble() ?? 0,
        maxMarks: (json['maxMarks'] as num?)?.toDouble() ?? 100,
        gradeCode: json['gradeCode'] as String?,
        isAbsent: json['isAbsent'] as bool? ?? false,
        remarks: json['remarks'] as String?,
      );
}

class ExamAttemptSummaryDto {
  const ExamAttemptSummaryDto({
    required this.attemptId,
    required this.studentId,
    required this.studentName,
    required this.admissionNumber,
    required this.attemptNumber,
    required this.status,
    required this.violationCount,
    this.autoScore,
    this.manualScore,
    this.finalScore,
  });

  final String attemptId;
  final String studentId;
  final String studentName;
  final String admissionNumber;
  final int attemptNumber;
  final String status;
  final int violationCount;
  final double? autoScore;
  final double? manualScore;
  final double? finalScore;

  factory ExamAttemptSummaryDto.fromJson(Map<String, dynamic> json) => ExamAttemptSummaryDto(
        attemptId: json['attemptId'] as String,
        studentId: json['studentId'] as String,
        studentName: json['studentName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        attemptNumber: (json['attemptNumber'] as num?)?.toInt() ?? 1,
        status: json['status']?.toString() ?? '',
        violationCount: (json['violationCount'] as num?)?.toInt() ?? 0,
        autoScore: (json['autoScore'] as num?)?.toDouble(),
        manualScore: (json['manualScore'] as num?)?.toDouble(),
        finalScore: (json['finalScore'] as num?)?.toDouble(),
      );
}

class AttemptAnswerReviewDto {
  const AttemptAnswerReviewDto({
    required this.examQuestionId,
    required this.type,
    required this.prompt,
    required this.maxMarks,
    this.textAnswer,
    this.awardedMarks,
    this.teacherComment,
  });

  final String examQuestionId;
  final String type;
  final String prompt;
  final double maxMarks;
  final String? textAnswer;
  final double? awardedMarks;
  final String? teacherComment;

  bool get isSubjective => type == 'ShortAnswer' || type == 'LongAnswer';

  factory AttemptAnswerReviewDto.fromJson(Map<String, dynamic> json) => AttemptAnswerReviewDto(
        examQuestionId: json['examQuestionId'] as String,
        type: json['type']?.toString() ?? '',
        prompt: json['prompt'] as String? ?? '',
        maxMarks: (json['maxMarks'] as num?)?.toDouble() ?? 1,
        textAnswer: json['textAnswer'] as String?,
        awardedMarks: (json['awardedMarks'] as num?)?.toDouble(),
        teacherComment: json['teacherComment'] as String?,
      );
}

class AttemptViolationDto {
  const AttemptViolationDto({required this.type, this.details, required this.occurredAtUtc});

  final String type;
  final String? details;
  final DateTime occurredAtUtc;

  factory AttemptViolationDto.fromJson(Map<String, dynamic> json) => AttemptViolationDto(
        type: json['type']?.toString() ?? '',
        details: json['details'] as String?,
        occurredAtUtc: DateTime.parse(json['occurredAtUtc'] as String),
      );
}

class AttemptReviewDto {
  const AttemptReviewDto({
    required this.summary,
    required this.answers,
    required this.violations,
  });

  final ExamAttemptSummaryDto summary;
  final List<AttemptAnswerReviewDto> answers;
  final List<AttemptViolationDto> violations;

  factory AttemptReviewDto.fromJson(Map<String, dynamic> json) => AttemptReviewDto(
        summary: ExamAttemptSummaryDto.fromJson(json['summary'] as Map<String, dynamic>),
        answers: (json['answers'] as List<dynamic>? ?? const [])
            .map((e) => AttemptAnswerReviewDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        violations: (json['violations'] as List<dynamic>? ?? const [])
            .map((e) => AttemptViolationDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class QuestionAccuracyDto {
  const QuestionAccuracyDto({
    required this.prompt,
    required this.type,
    required this.answeredCount,
    required this.correctCount,
    required this.correctPercent,
  });

  final String prompt;
  final String type;
  final int answeredCount;
  final int correctCount;
  final double correctPercent;

  factory QuestionAccuracyDto.fromJson(Map<String, dynamic> json) => QuestionAccuracyDto(
        prompt: json['prompt'] as String? ?? '',
        type: json['type']?.toString() ?? '',
        answeredCount: (json['answeredCount'] as num?)?.toInt() ?? 0,
        correctCount: (json['correctCount'] as num?)?.toInt() ?? 0,
        correctPercent: (json['correctPercent'] as num?)?.toDouble() ?? 0,
      );
}

class ExamAnalyticsDto {
  const ExamAnalyticsDto({
    required this.examId,
    required this.title,
    required this.attemptCount,
    required this.gradedCount,
    required this.averageScore,
    required this.highestScore,
    required this.lowestScore,
    required this.passPercentage,
    required this.questionStats,
  });

  final String examId;
  final String title;
  final int attemptCount;
  final int gradedCount;
  final double averageScore;
  final double highestScore;
  final double lowestScore;
  final double passPercentage;
  final List<QuestionAccuracyDto> questionStats;

  factory ExamAnalyticsDto.fromJson(Map<String, dynamic> json) => ExamAnalyticsDto(
        examId: json['examId'] as String? ?? '',
        title: json['title'] as String? ?? '',
        attemptCount: (json['attemptCount'] as num?)?.toInt() ?? 0,
        gradedCount: (json['gradedCount'] as num?)?.toInt() ?? 0,
        averageScore: (json['averageScore'] as num?)?.toDouble() ?? 0,
        highestScore: (json['highestScore'] as num?)?.toDouble() ?? 0,
        lowestScore: (json['lowestScore'] as num?)?.toDouble() ?? 0,
        passPercentage: (json['passPercentage'] as num?)?.toDouble() ?? 0,
        questionStats: (json['questionStats'] as List<dynamic>? ?? const [])
            .map((e) => QuestionAccuracyDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class TeacherExamSummaryDto {
  const TeacherExamSummaryDto({
    required this.id,
    required this.classRoomName,
    required this.sectionName,
    required this.subjectName,
    required this.title,
    required this.durationMinutes,
    required this.totalMarks,
    required this.attemptCount,
    required this.status,
  });

  final String id;
  final String classRoomName;
  final String sectionName;
  final String subjectName;
  final String title;
  final int durationMinutes;
  final double totalMarks;
  final int attemptCount;
  final String status;

  factory TeacherExamSummaryDto.fromJson(Map<String, dynamic> json) => TeacherExamSummaryDto(
        id: json['id'] as String,
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        subjectName: json['subjectName'] as String? ?? '',
        title: json['title'] as String? ?? '',
        durationMinutes: (json['durationMinutes'] as num?)?.toInt() ?? 0,
        totalMarks: (json['totalMarks'] as num?)?.toDouble() ?? 0,
        attemptCount: (json['attemptCount'] as num?)?.toInt() ?? 0,
        status: json['status']?.toString() ?? '',
      );
}
