/**
 * Online exam types for the student side (`/me/exams`). They mirror the backend JSON
 * (`OnlineExamFeatures.cs`): camelCase properties, enums as strings, dates as UTC ISO strings.
 */

export type ExamQuestionType = 'SingleChoice' | 'MultipleChoice' | 'TrueFalse' | 'ShortAnswer' | 'LongAnswer';
export type ExamPublishStatus = 'Draft' | 'PendingApproval' | 'Published' | 'Closed';
export type ExamAttemptStatus = 'InProgress' | 'Submitted' | 'AutoSubmitted' | 'Graded';
/** Backend `ViolationType`. The website reports `AppBackground` (tab hidden) and `FocusLost` (window lost focus). */
export type ExamViolationType = 'AppBackground' | 'Screenshot' | 'ScreenRecording' | 'FocusLost';

/** `GET /exams/my` item (`ExamSummaryDto` with the student's latest attempt). */
export interface MyExam {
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
  status: ExamPublishStatus;
  /** Status of the student's latest attempt, null when never started. */
  myAttemptStatus: ExamAttemptStatus | null;
  /** Set once the attempt is fully marked (objective-only exams are marked on submit). */
  myFinalScore: number | null;
}

export interface ExamOption {
  id: string;
  text: string;
}

/** A question as the student sees it (never includes the correct answer). */
export interface ExamQuestion {
  examQuestionId: string;
  type: ExamQuestionType;
  prompt: string;
  marks: number;
  negativeMarks: number;
  imageAttachmentId: string | null;
  options: ExamOption[];
  savedSelectedOptionIds: string[];
  savedTextAnswer: string | null;
  markedForReview: boolean;
}

/** `POST /exams/{id}/start` — starts a new attempt or resumes the one in progress. */
export interface StartExamResponse {
  attemptId: string;
  examId: string;
  examTitle: string;
  serverNowUtc: string;
  serverDeadlineAtUtc: string;
  remainingSeconds: number;
  violationCount: number;
  maxViolationsBeforeAutoSubmit: number;
  resumed: boolean;
  questions: ExamQuestion[];
}

/** Body of `POST /exams/attempts/{attemptId}/answer` (and each item of `/sync`). */
export interface SaveAnswerPayload {
  examQuestionId: string;
  selectedOptionIds: string[];
  textAnswer: string | null;
  markedForReview: boolean;
}

/** `POST /exams/attempts/{attemptId}/violation` result. */
export interface ViolationResult {
  violationCount: number;
  maxAllowed: number;
  autoSubmitted: boolean;
}

/** `POST /exams/attempts/{attemptId}/submit` result. */
export interface SubmitResult {
  attemptId: string;
  status: ExamAttemptStatus;
  autoScore: number;
  manualScore: number | null;
  finalScore: number | null;
  totalMarks: number;
  /** True when short/long answers still have to be checked by the teacher. */
  awaitingManualGrading: boolean;
}

/** The student's answer to one question while taking the exam. */
export interface DraftAnswer {
  selectedOptionIds: string[];
  textAnswer: string | null;
}
