/// Exact Dart DTOs matching ClassDesk `.NET 11` Online Exam APIs.

class StudentOptionDto {
  const StudentOptionDto({required this.id, required this.text});

  final String id;
  final String text;

  factory StudentOptionDto.fromJson(Map<String, dynamic> json) => StudentOptionDto(
        id: json['id']?.toString() ?? '',
        text: json['text'] as String? ?? '',
      );
}

class StudentExamQuestionDto {
  const StudentExamQuestionDto({
    required this.examQuestionId,
    required this.type,
    required this.prompt,
    required this.marks,
    required this.negativeMarks,
    this.imageAttachmentId,
    required this.options,
    required this.savedSelectedOptionIds,
    this.savedTextAnswer,
    required this.markedForReview,
  });

  final String examQuestionId;
  final String type; // SingleChoice | MultipleChoice | TrueFalse | ShortAnswer | LongAnswer
  final String prompt;
  final double marks;
  final double negativeMarks;
  final String? imageAttachmentId;
  final List<StudentOptionDto> options;
  final List<String> savedSelectedOptionIds;
  final String? savedTextAnswer;
  final bool markedForReview;

  bool get isObjective =>
      type == 'SingleChoice' || type == 'MultipleChoice' || type == 'TrueFalse';

  factory StudentExamQuestionDto.fromJson(Map<String, dynamic> json) =>
      StudentExamQuestionDto(
        examQuestionId: json['examQuestionId'] as String,
        type: json['type']?.toString() ?? 'SingleChoice',
        prompt: json['prompt'] as String? ?? '',
        marks: (json['marks'] as num?)?.toDouble() ?? 1,
        negativeMarks: (json['negativeMarks'] as num?)?.toDouble() ?? 0,
        imageAttachmentId: json['imageAttachmentId'] as String?,
        options: (json['options'] as List<dynamic>? ?? const [])
            .map((e) => StudentOptionDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        savedSelectedOptionIds: (json['savedSelectedOptionIds'] as List<dynamic>? ?? const [])
            .map((e) => e.toString())
            .toList(),
        savedTextAnswer: json['savedTextAnswer'] as String?,
        markedForReview: json['markedForReview'] as bool? ?? false,
      );
}

class StartExamResponse {
  const StartExamResponse({
    required this.attemptId,
    required this.examId,
    required this.examTitle,
    required this.serverNowUtc,
    required this.serverDeadlineAtUtc,
    required this.remainingSeconds,
    required this.violationCount,
    required this.maxViolationsBeforeAutoSubmit,
    required this.resumed,
    required this.questions,
  });

  final String attemptId;
  final String examId;
  final String examTitle;
  final DateTime serverNowUtc;
  final DateTime serverDeadlineAtUtc;
  final int remainingSeconds;
  final int violationCount;
  final int maxViolationsBeforeAutoSubmit;
  final bool resumed;
  final List<StudentExamQuestionDto> questions;

  factory StartExamResponse.fromJson(Map<String, dynamic> json) => StartExamResponse(
        attemptId: json['attemptId'] as String,
        examId: json['examId'] as String,
        examTitle: json['examTitle'] as String? ?? 'Online Exam',
        serverNowUtc: DateTime.parse(json['serverNowUtc'] as String).toUtc(),
        serverDeadlineAtUtc: DateTime.parse(json['serverDeadlineAtUtc'] as String).toUtc(),
        remainingSeconds: (json['remainingSeconds'] as num?)?.toInt() ?? 0,
        violationCount: (json['violationCount'] as num?)?.toInt() ?? 0,
        maxViolationsBeforeAutoSubmit:
            (json['maxViolationsBeforeAutoSubmit'] as num?)?.toInt() ?? 3,
        resumed: json['resumed'] as bool? ?? false,
        questions: (json['questions'] as List<dynamic>? ?? const [])
            .map((e) => StudentExamQuestionDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class DraftAnswer {
  const DraftAnswer({
    required this.examQuestionId,
    required this.selectedOptionIds,
    this.textAnswer,
    required this.markedForReview,
  });

  final String examQuestionId;
  final List<String> selectedOptionIds;
  final String? textAnswer;
  final bool markedForReview;

  bool get hasAnswer =>
      selectedOptionIds.isNotEmpty || (textAnswer != null && textAnswer!.trim().isNotEmpty);

  DraftAnswer copyWith({
    List<String>? selectedOptionIds,
    String? textAnswer,
    bool? markedForReview,
    bool clearText = false,
  }) =>
      DraftAnswer(
        examQuestionId: examQuestionId,
        selectedOptionIds: selectedOptionIds ?? this.selectedOptionIds,
        textAnswer: clearText ? null : (textAnswer ?? this.textAnswer),
        markedForReview: markedForReview ?? this.markedForReview,
      );

  Map<String, dynamic> toJson() => {
        'examQuestionId': examQuestionId,
        'selectedOptionIds': selectedOptionIds,
        'textAnswer': textAnswer,
        'markedForReview': markedForReview,
      };

  factory DraftAnswer.fromJson(Map<String, dynamic> json) => DraftAnswer(
        examQuestionId: json['examQuestionId'] as String,
        selectedOptionIds: (json['selectedOptionIds'] as List<dynamic>? ?? const [])
            .map((e) => e.toString())
            .toList(),
        textAnswer: json['textAnswer'] as String?,
        markedForReview: json['markedForReview'] as bool? ?? false,
      );
}

class LogViolationResponse {
  const LogViolationResponse({
    required this.violationCount,
    required this.maxAllowed,
    required this.autoSubmitted,
  });

  final int violationCount;
  final int maxAllowed;
  final bool autoSubmitted;

  factory LogViolationResponse.fromJson(Map<String, dynamic> json) => LogViolationResponse(
        violationCount: (json['violationCount'] as num?)?.toInt() ?? 0,
        maxAllowed: (json['maxAllowed'] as num?)?.toInt() ?? 3,
        autoSubmitted: json['autoSubmitted'] as bool? ?? false,
      );
}

class AttemptSubmitResultDto {
  const AttemptSubmitResultDto({
    required this.attemptId,
    required this.status,
    required this.autoScore,
    this.manualScore,
    this.finalScore,
    required this.totalMarks,
    required this.awaitingManualGrading,
  });

  final String attemptId;
  final String status;
  final double autoScore;
  final double? manualScore;
  final double? finalScore;
  final double totalMarks;
  final bool awaitingManualGrading;

  factory AttemptSubmitResultDto.fromJson(Map<String, dynamic> json) => AttemptSubmitResultDto(
        attemptId: json['attemptId'] as String? ?? '',
        status: json['status']?.toString() ?? 'Submitted',
        autoScore: (json['autoScore'] as num?)?.toDouble() ?? 0,
        manualScore: (json['manualScore'] as num?)?.toDouble(),
        finalScore: (json['finalScore'] as num?)?.toDouble(),
        totalMarks: (json['totalMarks'] as num?)?.toDouble() ?? 0,
        awaitingManualGrading: json['awaitingManualGrading'] as bool? ?? false,
      );
}
