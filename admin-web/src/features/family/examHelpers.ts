/**
 * Helpers shared by the student exam list (`FamilyExamsPage`) and the exam runner (`FamilyExamTakePage`).
 * Every label is built with `tr()` when called, so call these during render (never at module level).
 */
import type { BadgeTone } from '../../components/ui';
import type { Terms } from '../../lib/terms';
import { ApiClientError } from '../../lib/api';
import { fmtDateTime } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import type { DraftAnswer, ExamAttemptStatus, ExamQuestionType, MyExam, SaveAnswerPayload } from './examTypes';

/** react-query key for `GET /exams/my` (the list page and the runner share it). */
export const MY_EXAMS_QUERY_KEY = ['family', 'my-exams'] as const;

/* ---------------------------------------------------------------- question types */

export const isChoiceQuestion = (type: ExamQuestionType) => type === 'SingleChoice' || type === 'MultipleChoice' || type === 'TrueFalse';
export const isWrittenQuestion = (type: ExamQuestionType) => type === 'ShortAnswer' || type === 'LongAnswer';

export function questionTypeLabel(type: ExamQuestionType | string): string {
  switch (type) {
    case 'SingleChoice': return tr('Single choice');
    case 'MultipleChoice': return tr('Multiple choice');
    case 'TrueFalse': return tr('True / false');
    case 'ShortAnswer': return tr('Short answer');
    case 'LongAnswer': return tr('Long answer');
    default: return type;
  }
}

/** One-line hint shown above the answer area. */
export function questionHint(type: ExamQuestionType): string {
  switch (type) {
    case 'SingleChoice': return tr('Choose one answer.');
    case 'MultipleChoice': return tr('Choose all the answers that are correct.');
    case 'TrueFalse': return tr('Choose true or false.');
    case 'ShortAnswer': return tr('Write a short answer.');
    case 'LongAnswer': return tr('Write your answer in detail.');
    default: return '';
  }
}

/** True/false options are created by the system as "True"/"False" — show them in the chosen language. */
export function optionText(type: ExamQuestionType, text: string): string {
  if (type !== 'TrueFalse') return text;
  const t = text.trim().toLowerCase();
  return t === 'true' ? tr('True') : t === 'false' ? tr('False') : text;
}

export function hasAnswer(a: DraftAnswer | undefined): boolean {
  return Boolean(a && (a.selectedOptionIds.length > 0 || (a.textAnswer ?? '').trim().length > 0));
}

/* ---------------------------------------------------------------- numbers & marks */

/** 12 → "12", 7.5 → "7.5", 2.333 → "2.33" */
export function fmtNum(n: number | null | undefined): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return String(Math.round(n * 100) / 100);
}

/** "1 mark" / "2 marks" (same keys as the staff exams page). */
export function marksText(n: number): string {
  return n === 1 ? tr('{n} mark', { n: fmtNum(n) }) : tr('{n} marks', { n: fmtNum(n) });
}

/* ---------------------------------------------------------------- time */

/** 3725 s → "1:02:05", 125 s → "02:05" */
export function fmtClock(totalSeconds: number): string {
  const s = Math.max(0, Math.floor(totalSeconds));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const sec = s % 60;
  const pad = (n: number) => String(n).padStart(2, '0');
  return h > 0 ? `${h}:${pad(m)}:${pad(sec)}` : `${pad(m)}:${pad(sec)}`;
}

/** "11:30 am" in the chosen language. */
export function fmtTime(value: string | Date): string {
  return new Date(value).toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

/** "24 Dec 2026, 10:00 am – 11:30 am" (end date repeated only when it is another day). */
export function fmtExamWindow(startUtc: string, endUtc: string): string {
  const s = new Date(startUtc);
  const e = new Date(endUtc);
  return s.toDateString() === e.toDateString() ? `${fmtDateTime(s)} – ${fmtTime(e)}` : `${fmtDateTime(s)} – ${fmtDateTime(e)}`;
}

/** "45 minutes" / "1 minute" */
export function minutesText(n: number): string {
  return n === 1 ? tr('1 minute') : tr('{n} minutes', { n });
}

/** Countdown to an upcoming exam: "Opens in 02:14:09", or "Opens in 3 days" when it is far away. */
export function opensInText(ms: number): string {
  if (ms >= 86_400_000) {
    const days = Math.floor(ms / 86_400_000);
    return days === 1 ? tr('Opens in 1 day') : tr('Opens in {n} days', { n: days });
  }
  return tr('Opens in {time}', { time: fmtClock(ms / 1000) });
}

/* ---------------------------------------------------------------- exam state for the list */

export type ExamPhase = 'live' | 'inProgress' | 'upcoming' | 'done' | 'missed' | 'closed';

const FINISHED: ExamAttemptStatus[] = ['Submitted', 'AutoSubmitted', 'Graded'];

/** Where an exam stands for this student at `now` (milliseconds). */
export function examPhase(ex: MyExam, now: number): ExamPhase {
  if (ex.myAttemptStatus && FINISHED.includes(ex.myAttemptStatus)) return 'done';
  const start = Date.parse(ex.startsAtUtc);
  const end = Date.parse(ex.endsAtUtc);
  if (ex.status === 'Closed') return ex.myAttemptStatus ? 'done' : 'closed';
  if (now >= end) return ex.myAttemptStatus ? 'done' : 'missed';
  if (ex.myAttemptStatus === 'InProgress') return 'inProgress';
  if (now < start) return 'upcoming';
  return 'live';
}

/** Badge for the student's attempt. */
export function attemptStatusBadge(status: ExamAttemptStatus | string): { label: string; tone: BadgeTone } {
  switch (status) {
    case 'InProgress': return { label: tr('In progress'), tone: 'info' };
    case 'Submitted': return { label: tr('Submitted'), tone: 'brand' };
    case 'AutoSubmitted': return { label: tr('Auto-submitted'), tone: 'warning' };
    case 'Graded': return { label: tr('Graded'), tone: 'success' };
    default: return { label: status, tone: 'neutral' };
  }
}

/* ---------------------------------------------------------------- errors */

export function errorCode(e: unknown): string | undefined {
  return e instanceof ApiClientError ? e.errors?.[0]?.code : undefined;
}

/** No answer from the server (offline, server restarting…): worth retrying later. */
export function isNetworkError(e: unknown): boolean {
  if (!(e instanceof ApiClientError)) return true;
  return e.status === 0 || e.status === 408 || e.status === 429 || e.status >= 500;
}

/** The attempt can no longer be changed (time over, or submitted elsewhere). */
export function isAttemptClosedError(e: unknown): boolean {
  const code = errorCode(e);
  return code === 'EXAM_TIME_EXPIRED' || code === 'ATTEMPT_ALREADY_CLOSED';
}

/** Friendly, translated text for an exam API error. */
export function examErrorMessage(e: unknown, T: Terms, exam?: MyExam | null): string {
  if (!(e instanceof ApiClientError)) return tr('Something went wrong. Please try again.');
  if (e.status === 0 || e.status === 408) return tr('Could not reach the server. Check your internet connection and try again.');
  const code = errorCode(e);
  switch (code) {
    case 'EXAM_NOT_STARTED':
      return exam
        ? tr('This exam has not started yet. It opens on {time}.', { time: fmtDateTime(exam.startsAtUtc) })
        : tr('This exam has not started yet.');
    case 'EXAM_ALREADY_ATTEMPTED':
      return tr('You have already submitted this exam. Ask your {teacher} if you need another attempt.', { teacher: T.teacher });
    case 'WRONG_SECTION':
      return tr('This exam is not for your {section}.', { section: T.section });
    default:
      // The server's exact reasons (too many attempts, server busy…), already in the user's language.
      return e.message;
  }
}

/* ---------------------------------------------------------------- local copy of an attempt */

/**
 * Everything the runner keeps on this device for one attempt, so a refresh or a dropped connection never
 * loses work: answers not yet confirmed by the server, "mark for review" flags and the open question.
 */
export interface AttemptLocalState {
  examId: string;
  savedAt: number;
  /** Unsaved answers by exam question id (sent with `/sync` when the connection is back). */
  queue: Record<string, SaveAnswerPayload>;
  flags: Record<string, boolean>;
  index: number;
}

const STORE_PREFIX = 'classdesk_exam_attempt:';
const STORE_MAX_AGE_MS = 3 * 86_400_000;

export function loadAttemptState(attemptId: string): AttemptLocalState | null {
  try {
    const raw = localStorage.getItem(STORE_PREFIX + attemptId);
    if (!raw) return null;
    const v = JSON.parse(raw) as AttemptLocalState;
    return v && typeof v === 'object' ? { examId: v.examId, savedAt: v.savedAt ?? 0, queue: v.queue ?? {}, flags: v.flags ?? {}, index: v.index ?? 0 } : null;
  } catch {
    return null;
  }
}

export function saveAttemptState(attemptId: string, state: AttemptLocalState) {
  try {
    localStorage.setItem(STORE_PREFIX + attemptId, JSON.stringify(state));
  } catch {
    /* storage full or private mode — the server copy still exists */
  }
}

export function clearAttemptState(attemptId: string) {
  try {
    localStorage.removeItem(STORE_PREFIX + attemptId);
  } catch {
    /* ignore */
  }
}

/** Drop copies of old attempts (finished long ago, or left behind on a shared computer). */
export function pruneOldAttemptStates() {
  try {
    const now = Date.now();
    for (let i = localStorage.length - 1; i >= 0; i--) {
      const key = localStorage.key(i);
      if (!key?.startsWith(STORE_PREFIX)) continue;
      try {
        const v = JSON.parse(localStorage.getItem(key) ?? 'null') as AttemptLocalState | null;
        if (!v || now - (v.savedAt ?? 0) > STORE_MAX_AGE_MS) localStorage.removeItem(key);
      } catch {
        localStorage.removeItem(key);
      }
    }
  } catch {
    /* ignore */
  }
}
