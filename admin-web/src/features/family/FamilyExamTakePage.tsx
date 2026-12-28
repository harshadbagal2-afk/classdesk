/**
 * Student: take an online exam (`/me/exams/:examId/take`) — full screen, without the menu and top bar.
 *
 * - Opening the page starts the attempt, or resumes the one in progress (`POST /exams/{id}/start` is safe to
 *   call again: it returns the running attempt with its saved answers). The countdown follows the server's
 *   deadline, corrected for the difference between this device's clock and the server's.
 * - Answers are saved while the student works (`examSaveQueue.ts`). Answers the server has not confirmed are
 *   kept in localStorage per attempt and sent again (`/sync`) after a refresh or when the connection is back.
 * - Leaving the page — tab hidden, or the window losing focus for more than a moment — is reported once per
 *   leave (`AppBackground` / `FocusLost`, the same violation types the mobile app uses). At the exam's limit
 *   the server submits the exam by itself and the runner shows that.
 * - When the time is up the exam is submitted automatically. Afterwards the student sees what the server
 *   allows: the score, or that the teacher still has to check the written answers.
 */
import { useCallback, useEffect, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router-dom';
import {
  AlertTriangle, ArrowLeft, CalendarClock, CheckCircle2, CloudOff, FileQuestion, Loader2, Lock, Maximize2, Minimize2, RotateCw, Save,
  Send, ShieldAlert, Timer, WifiOff,
} from 'lucide-react';
import { useTerms, useToast } from '../../app/providers';
import { BrandMark } from '../../components/Brand';
import { Button, Card, EmptyState, IconButton, Spinner } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { tr } from '../../lib/i18n';
import { delayStyle } from '../../lib/motion';
import {
  clearAttemptState, errorCode, examErrorMessage, hasAnswer, isAttemptClosedError, isNetworkError, loadAttemptState,
  MY_EXAMS_QUERY_KEY, pruneOldAttemptStates, saveAttemptState,
} from './examHelpers';
import {
  AnsweredPill, FocusFrame, QuestionCard, QuestionNav, QuestionNavigator, ResultPanel, SaveStatus, SubmitConfirmModal, TimerPill,
  WarningModal, WarningsPill,
} from './examRunnerParts';
import { ExamSaveQueue, type SaveQueueState } from './examSaveQueue';
import type {
  DraftAnswer, ExamQuestion, ExamViolationType, MyExam, SaveAnswerPayload, StartExamResponse, SubmitResult, ViolationResult,
} from './examTypes';

type FinishReason = 'submitted' | 'time' | 'violations' | 'closed';

type Phase =
  | { kind: 'loading' }
  | { kind: 'blocked'; error: unknown }
  | { kind: 'running' }
  | { kind: 'finished'; reason: FinishReason; result: SubmitResult | null };

interface Session {
  attemptId: string;
  examId: string;
  title: string;
  questions: ExamQuestion[];
  /** Server deadline, in server time (ms). */
  deadlineMs: number;
  /** Server clock minus this device's clock (ms). */
  offsetMs: number;
}

/** How long the window may lose focus before it counts as leaving (alt-tab flicker, notifications…). */
const FOCUS_GRACE_MS = 1500;
/** Pause after the last key press before a written answer is sent. */
const TEXT_SAVE_DELAY_MS = 900;
const EMPTY: DraftAnswer = { selectedOptionIds: [], textAnswer: null };

/** Shown to the teacher next to each warning (attempt review). Data, not UI text — kept in English like the mobile app. */
const VIOLATION_DETAILS: Record<ExamViolationType, string> = {
  AppBackground: 'Website: switched to another tab or minimised the browser',
  FocusLost: 'Website: the exam window lost focus (another window or app was used)',
  Screenshot: 'Website: screenshot',
  ScreenRecording: 'Website: screen recording',
};

const secondsLeft = (s: Session) => Math.max(0, Math.ceil((s.deadlineMs - (Date.now() + s.offsetMs)) / 1000));

// One start request per exam at a time: React StrictMode runs effects twice in development, and two
// parallel starts could both try to create the first attempt.
const startRequests = new Map<string, Promise<{ res: StartExamResponse; sentAt: number; receivedAt: number }>>();

function requestStart(examId: string) {
  let p = startRequests.get(examId);
  if (!p) {
    const sentAt = Date.now();
    p = apiRequest<StartExamResponse>(`/exams/${examId}/start`, { method: 'POST' }).then((res) => ({ res, sentAt, receivedAt: Date.now() }));
    startRequests.set(examId, p);
    p.finally(() => startRequests.delete(examId)).catch(() => {});
  }
  return p;
}

export function FamilyExamTakePage() {
  const { examId = '' } = useParams();
  const navigate = useNavigate();
  const T = useTerms();
  const { push } = useToast();
  const qc = useQueryClient();

  // Subject, marks, negative marking and instructions come from the student's exam list.
  const examsQ = useQuery({
    queryKey: MY_EXAMS_QUERY_KEY,
    queryFn: () => apiRequest<MyExam[]>('/exams/my'),
    staleTime: 30_000,
  });
  const exam = examsQ.data?.find((e) => e.id === examId) ?? null;

  const [phase, setPhase] = useState<Phase>({ kind: 'loading' });
  const [session, setSession] = useState<Session | null>(null);
  const [answers, setAnswers] = useState<Record<string, DraftAnswer>>({});
  const [flags, setFlags] = useState<Record<string, boolean>>({});
  const [index, setIndex] = useState(0);
  const [remaining, setRemaining] = useState(0);
  const [violations, setViolations] = useState({ count: 0, max: 3 });
  const [warning, setWarning] = useState<{ count: number | null; max: number } | null>(null);
  const [saveState, setSaveState] = useState<SaveQueueState>({ pending: 0, saving: false, retrying: false });
  const [online, setOnline] = useState(() => navigator.onLine);
  const [submitting, setSubmitting] = useState<false | 'manual' | 'auto'>(false);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [openKey, setOpenKey] = useState(0);
  const [isFullscreen, setIsFullscreen] = useState(() => Boolean(document.fullscreenElement));

  // The save queue, timers and page listeners work outside React renders, so they read these refs.
  const sessionRef = useRef<Session | null>(null);
  const queueRef = useRef<ExamSaveQueue | null>(null);
  const answersRef = useRef<Record<string, DraftAnswer>>({});
  const flagsRef = useRef<Record<string, boolean>>({});
  const indexRef = useRef(0);
  const maxViolationsRef = useRef(3);
  const finishedRef = useRef(false);
  const submittingRef = useRef(false);
  const autoStartedRef = useRef(false);
  const autoRetryTimerRef = useRef<number | undefined>(undefined);
  const lastRemainingRef = useRef<number | null>(null);
  const pendingViolationsRef = useRef<{ type: ExamViolationType; details: string }[]>([]);
  const violationBusyRef = useRef(false);
  const violationRetryRef = useRef<number | undefined>(undefined);
  const examRef = useRef<MyExam | null>(exam);
  examRef.current = exam;

  /* ------------------------------------------------------------ local copy & finishing */

  const payloadFor = useCallback((id: string): SaveAnswerPayload => {
    const a = answersRef.current[id] ?? EMPTY;
    return { examQuestionId: id, selectedOptionIds: a.selectedOptionIds, textAnswer: a.textAnswer, markedForReview: Boolean(flagsRef.current[id]) };
  }, []);

  const persist = useCallback(() => {
    const s = sessionRef.current;
    if (!s || finishedRef.current) return;
    const queue: Record<string, SaveAnswerPayload> = {};
    for (const id of queueRef.current?.pendingIds() ?? []) queue[id] = payloadFor(id);
    saveAttemptState(s.attemptId, { examId: s.examId, savedAt: Date.now(), queue, flags: flagsRef.current, index: indexRef.current });
  }, [payloadFor]);

  const finish = useCallback(
    (reason: FinishReason, result: SubmitResult | null) => {
      if (finishedRef.current) return;
      finishedRef.current = true;
      submittingRef.current = false;
      window.clearTimeout(autoRetryTimerRef.current);
      window.clearTimeout(violationRetryRef.current);
      pendingViolationsRef.current = [];
      queueRef.current?.stop();
      if (sessionRef.current) clearAttemptState(sessionRef.current.attemptId);
      setSubmitting(false);
      setConfirmOpen(false);
      setWarning(null);
      setPhase({ kind: 'finished', reason, result });
      void qc.invalidateQueries({ queryKey: MY_EXAMS_QUERY_KEY });
      if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
    },
    [qc],
  );

  /** The server refused because the attempt is over (time up, or submitted already). */
  const finishFromError = useCallback(
    (e: unknown) => {
      const timeUp = errorCode(e) === 'EXAM_TIME_EXPIRED' || (sessionRef.current ? secondsLeft(sessionRef.current) === 0 : false);
      finish(timeUp ? 'time' : 'closed', null);
    },
    [finish],
  );

  /* ------------------------------------------------------------ start or resume */

  useEffect(() => {
    if (!examId) return;
    let cancelled = false;
    pruneOldAttemptStates();
    setPhase({ kind: 'loading' });
    requestStart(examId)
      .then(({ res, sentAt, receivedAt }) => {
        if (cancelled) return;
        const ids = new Set(res.questions.map((q) => q.examQuestionId));
        const ans: Record<string, DraftAnswer> = {};
        const fl: Record<string, boolean> = {};
        for (const q of res.questions) {
          ans[q.examQuestionId] = { selectedOptionIds: [...(q.savedSelectedOptionIds ?? [])], textAnswer: q.savedTextAnswer ?? null };
          fl[q.examQuestionId] = Boolean(q.markedForReview);
        }
        // Answers this device saved but the server never confirmed are newer than the server's copy.
        const local = loadAttemptState(res.attemptId);
        const restored: string[] = [];
        if (local) {
          for (const [id, p] of Object.entries(local.queue)) {
            if (!ids.has(id) || !p) continue;
            ans[id] = { selectedOptionIds: Array.isArray(p.selectedOptionIds) ? p.selectedOptionIds : [], textAnswer: p.textAnswer ?? null };
            restored.push(id);
          }
          for (const [id, f] of Object.entries(local.flags)) if (ids.has(id)) fl[id] = Boolean(f);
        }

        const s: Session = {
          attemptId: res.attemptId,
          examId: res.examId,
          title: res.examTitle,
          questions: res.questions,
          deadlineMs: Date.parse(res.serverDeadlineAtUtc),
          // The server's "now" was read somewhere between sending and receiving: use the midpoint.
          offsetMs: Date.parse(res.serverNowUtc) - (sentAt + receivedAt) / 2,
        };
        const startIndex = Math.min(Math.max(0, local?.index ?? 0), Math.max(0, res.questions.length - 1));

        sessionRef.current = s;
        answersRef.current = ans;
        flagsRef.current = fl;
        indexRef.current = startIndex;
        maxViolationsRef.current = res.maxViolationsBeforeAutoSubmit;
        finishedRef.current = false;
        submittingRef.current = false;
        autoStartedRef.current = false;
        lastRemainingRef.current = null;

        queueRef.current?.stop();
        const queue = new ExamSaveQueue({
          attemptId: s.attemptId,
          payload: payloadFor,
          onChange: setSaveState,
          onPersist: persist,
          onClosed: finishFromError,
        });
        queueRef.current = queue;

        setSession(s);
        setAnswers(ans);
        setFlags(fl);
        setIndex(startIndex);
        setViolations({ count: res.violationCount, max: res.maxViolationsBeforeAutoSubmit });
        setRemaining(secondsLeft(s));
        setPhase({ kind: 'running' });
        queue.restore(restored);
        if (res.resumed) push('info', tr('Welcome back. Your saved answers are restored — the timer kept running while you were away.'));
      })
      .catch((e: unknown) => {
        if (cancelled) return;
        if (errorCode(e) === 'EXAM_TIME_EXPIRED') {
          // The attempt in progress ran out of time while the student was away; the server has submitted it.
          finishedRef.current = true;
          setPhase({ kind: 'finished', reason: 'time', result: null });
          void qc.invalidateQueries({ queryKey: MY_EXAMS_QUERY_KEY });
          return;
        }
        setPhase({ kind: 'blocked', error: e });
      });
    return () => {
      cancelled = true;
    };
  }, [examId, openKey, payloadFor, persist, finishFromError, push, qc]);

  // Leaving the page by in-app navigation: send what is pending (it also stays in the local copy).
  useEffect(
    () => () => {
      window.clearTimeout(autoRetryTimerRef.current);
      window.clearTimeout(violationRetryRef.current);
      const q = queueRef.current;
      if (q && !finishedRef.current) void q.flush().finally(() => q.stop());
    },
    [],
  );

  /* ------------------------------------------------------------ submitting */

  const submitRef = useRef<(mode: 'manual' | 'auto') => Promise<void>>(async () => {});
  submitRef.current = async (mode) => {
    const s = sessionRef.current;
    const q = queueRef.current;
    if (!s || !q || finishedRef.current || submittingRef.current) return;
    submittingRef.current = true;
    setSubmitting(mode);
    if (mode === 'auto') setConfirmOpen(false);

    const retryAuto = () => {
      submittingRef.current = false;
      setSubmitting('auto');
      window.clearTimeout(autoRetryTimerRef.current);
      autoRetryTimerRef.current = window.setTimeout(() => void submitRef.current('auto'), 3000);
    };

    // Every answer must reach the server before the attempt is closed.
    const saved = await q.flush();
    if (finishedRef.current) return;
    if (!saved) {
      if (mode === 'auto' || autoStartedRef.current) return retryAuto();
      submittingRef.current = false;
      setSubmitting(false);
      push('error', tr('Some answers are not saved yet because the connection dropped. They are kept on this device — check your internet and try again.'));
      return;
    }

    try {
      const result = await apiRequest<SubmitResult>(`/exams/attempts/${s.attemptId}/submit`, { method: 'POST' });
      finish(mode === 'auto' ? 'time' : 'submitted', result);
    } catch (e) {
      if (finishedRef.current) return;
      if (isAttemptClosedError(e)) return finishFromError(e);
      if ((mode === 'auto' || autoStartedRef.current) && isNetworkError(e)) return retryAuto();
      submittingRef.current = false;
      setSubmitting(false);
      push('error', examErrorMessage(e, T, examRef.current));
    }
  };

  /* ------------------------------------------------------------ countdown */

  useEffect(() => {
    if (phase.kind !== 'running' || !session) return;
    const tick = () => {
      const left = secondsLeft(session);
      setRemaining(left);
      const prev = lastRemainingRef.current;
      lastRemainingRef.current = left;
      if (prev !== null && !finishedRef.current) {
        if (prev > 300 && left <= 300 && left > 60) push('info', tr('5 minutes left.'));
        else if (prev > 60 && left <= 60 && left > 0) push('info', tr('1 minute left. Your exam is submitted automatically when the time is up.'));
      }
      if (left <= 0 && !autoStartedRef.current && !finishedRef.current) {
        autoStartedRef.current = true;
        void submitRef.current('auto');
      }
    };
    tick();
    const id = window.setInterval(tick, 500);
    return () => window.clearInterval(id);
  }, [phase.kind, session, push]);

  /* ------------------------------------------------------------ leaving the page (violations) */

  const sendViolations = useCallback(async () => {
    if (violationBusyRef.current) return;
    violationBusyRef.current = true;
    window.clearTimeout(violationRetryRef.current);
    try {
      while (pendingViolationsRef.current.length > 0 && !finishedRef.current) {
        const s = sessionRef.current;
        if (!s) break;
        // Save answers first: if this warning ends the exam, the server marks what it has.
        await queueRef.current?.flush();
        if (finishedRef.current) break;
        try {
          const r = await apiRequest<ViolationResult>(`/exams/attempts/${s.attemptId}/violation`, {
            method: 'POST',
            body: JSON.stringify(pendingViolationsRef.current[0]),
          });
          pendingViolationsRef.current.shift();
          if (finishedRef.current) break;
          maxViolationsRef.current = r.maxAllowed;
          setViolations({ count: r.violationCount, max: r.maxAllowed });
          if (r.autoSubmitted) {
            finish('violations', null);
            break;
          }
          setWarning({ count: r.violationCount, max: r.maxAllowed });
        } catch (e) {
          if (isAttemptClosedError(e)) {
            finishFromError(e);
            break;
          }
          if (!isNetworkError(e)) {
            pendingViolationsRef.current.shift(); // refused for another reason — don't keep resending it
            continue;
          }
          // Offline: still tell the student now; the warning is sent when the connection is back.
          setWarning((w) => w ?? { count: null, max: maxViolationsRef.current });
          violationRetryRef.current = window.setTimeout(() => void sendViolations(), 5000);
          break;
        }
      }
    } finally {
      violationBusyRef.current = false;
    }
  }, [finish, finishFromError]);

  const reportViolation = useCallback(
    (type: ExamViolationType) => {
      if (finishedRef.current || submittingRef.current || !sessionRef.current) return;
      pendingViolationsRef.current.push({ type, details: VIOLATION_DETAILS[type] });
      void sendViolations();
    },
    [sendViolations],
  );

  useEffect(() => {
    if (phase.kind !== 'running') return;
    let away = false; // one report per leave: set when leaving, cleared when the student is back
    let blurTimer: number | undefined;
    let unloading = false;
    let unloadPrompt = false;

    const leave = (type: ExamViolationType) => {
      if (away || finishedRef.current) return;
      away = true;
      reportViolation(type);
    };
    // Back on the page once it is visible again (even if the browser has not handed focus back yet, the
    // student is looking at it; a later leave is a new leave).
    const back = () => {
      if (document.visibilityState !== 'visible') return;
      away = false;
      queueRef.current?.retryNow();
    };
    const onVisibility = () => {
      if (document.visibilityState === 'hidden') {
        window.clearTimeout(blurTimer);
        // Closing or reloading the page also hides it — that is not a leave (the beforeunload prompt covers it).
        if (!unloading) leave('AppBackground');
      } else {
        back();
      }
    };
    const onBlur = () => {
      if (away) return;
      window.clearTimeout(blurTimer);
      blurTimer = window.setTimeout(() => {
        if (unloadPrompt) {
          unloadPrompt = false; // focus went to the browser's "Leave site?" dialog
          return;
        }
        if (document.visibilityState === 'visible' && !document.hasFocus()) leave('FocusLost');
      }, FOCUS_GRACE_MS);
    };
    const onFocus = () => {
      window.clearTimeout(blurTimer);
      unloadPrompt = false;
      back();
    };
    const onPageHide = () => {
      unloading = true;
    };
    const onPageShow = (e: PageTransitionEvent) => {
      if (e.persisted) unloading = false;
    };
    const onBeforeUnload = (e: BeforeUnloadEvent) => {
      if (finishedRef.current) return;
      unloadPrompt = true;
      e.preventDefault();
      e.returnValue = ''; // older browsers need this to show "Leave site?"
    };

    document.addEventListener('visibilitychange', onVisibility);
    window.addEventListener('blur', onBlur);
    window.addEventListener('focus', onFocus);
    window.addEventListener('pagehide', onPageHide);
    window.addEventListener('pageshow', onPageShow);
    window.addEventListener('beforeunload', onBeforeUnload);
    return () => {
      window.clearTimeout(blurTimer);
      document.removeEventListener('visibilitychange', onVisibility);
      window.removeEventListener('blur', onBlur);
      window.removeEventListener('focus', onFocus);
      window.removeEventListener('pagehide', onPageHide);
      window.removeEventListener('pageshow', onPageShow);
      window.removeEventListener('beforeunload', onBeforeUnload);
    };
  }, [phase.kind, reportViolation]);

  /* ------------------------------------------------------------ connection & full screen */

  useEffect(() => {
    const on = () => {
      setOnline(true);
      queueRef.current?.retryNow();
      void sendViolations();
    };
    const off = () => setOnline(false);
    window.addEventListener('online', on);
    window.addEventListener('offline', off);
    return () => {
      window.removeEventListener('online', on);
      window.removeEventListener('offline', off);
    };
  }, [sendViolations]);

  useEffect(() => {
    const onChange = () => setIsFullscreen(Boolean(document.fullscreenElement));
    document.addEventListener('fullscreenchange', onChange);
    return () => document.removeEventListener('fullscreenchange', onChange);
  }, []);

  const toggleFullscreen = () => {
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
    else document.documentElement.requestFullscreen?.().catch(() => {});
  };

  /* ------------------------------------------------------------ answering */

  const updateAnswer = useCallback((id: string, next: DraftAnswer, delayMs: number) => {
    if (finishedRef.current || submittingRef.current) return;
    answersRef.current = { ...answersRef.current, [id]: next };
    setAnswers(answersRef.current);
    queueRef.current?.change(id, delayMs);
  }, []);

  const chooseOption = (q: ExamQuestion, optionId: string) => {
    const cur = answersRef.current[q.examQuestionId] ?? EMPTY;
    const picked = cur.selectedOptionIds.includes(optionId);
    if (q.type !== 'MultipleChoice' && picked) return;
    const ids = q.type === 'MultipleChoice'
      ? picked ? cur.selectedOptionIds.filter((x) => x !== optionId) : [...cur.selectedOptionIds, optionId]
      : [optionId];
    updateAnswer(q.examQuestionId, { ...cur, selectedOptionIds: ids }, 0);
  };

  const clearChoice = (q: ExamQuestion) => {
    const cur = answersRef.current[q.examQuestionId] ?? EMPTY;
    updateAnswer(q.examQuestionId, { ...cur, selectedOptionIds: [] }, 0);
  };

  const typeAnswer = (q: ExamQuestion, text: string) => {
    const cur = answersRef.current[q.examQuestionId] ?? EMPTY;
    updateAnswer(q.examQuestionId, { ...cur, textAnswer: text.length > 0 ? text : null }, TEXT_SAVE_DELAY_MS);
  };

  const saveNow = () => {
    if ((queueRef.current?.pendingCount ?? 0) > 0) void queueRef.current?.flush();
  };

  // "Mark for review" is the student's own reminder: kept on this device and sent along with answers.
  const toggleFlag = (id: string) => {
    flagsRef.current = { ...flagsRef.current, [id]: !flagsRef.current[id] };
    setFlags(flagsRef.current);
    persist();
  };

  const goTo = (i: number) => {
    const total = sessionRef.current?.questions.length ?? 0;
    const n = Math.min(Math.max(0, i), Math.max(0, total - 1));
    indexRef.current = n;
    setIndex(n);
    persist();
    saveNow();
    window.scrollTo({ top: 0 });
  };

  const backToList = () => navigate('/me/exams', { replace: true });

  // Display only: which way the student moved, so the next question slides in from that side.
  const shownIndexRef = useRef(index);
  const slideFrom = Math.sign(index - shownIndexRef.current);
  useEffect(() => {
    shownIndexRef.current = index;
  }, [index]);

  /* ------------------------------------------------------------ screens */

  if (phase.kind === 'loading') {
    return (
      <FocusFrame title={exam?.title}>
        <Spinner label={tr('Opening your exam…')} />
      </FocusFrame>
    );
  }

  if (phase.kind === 'blocked') {
    return <BlockedScreen error={phase.error} exam={exam} onRetry={() => setOpenKey((k) => k + 1)} onBack={backToList} />;
  }

  if (phase.kind === 'finished') {
    return (
      <FinishedScreen
        reason={phase.reason}
        result={phase.result}
        exam={exam}
        examLoading={examsQ.isFetching}
        title={session?.title ?? exam?.title ?? ''}
        maxWarnings={violations.max}
        onBack={backToList}
      />
    );
  }

  const s = session!;
  const total = s.questions.length;
  const q = s.questions[index];
  const answered = s.questions.filter((x) => hasAnswer(answers[x.examQuestionId])).length;
  const flagged = s.questions.filter((x) => flags[x.examQuestionId]).length;
  const connectionProblem = !online || (saveState.retrying && saveState.pending > 0);
  const canFullscreen = Boolean(document.fullscreenEnabled);

  return (
    <div className="flex min-h-dvh flex-col bg-canvas">
      <header className="sticky top-0 z-30 border-b border-line bg-surface/95 backdrop-blur-md">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-2 px-3 sm:gap-3 sm:px-5">
          <BrandMark size={28} className="hidden sm:block" />
          <div className="min-w-0 flex-1">
            <h1 className="truncate text-[14px] font-bold leading-tight text-slate-900 dark:text-white">{s.title}</h1>
            <p className="truncate text-[11.5px] text-slate-500 dark:text-slate-400">
              {exam ? `${exam.subjectName} · ` : ''}
              {total === 1 ? tr('1 question') : tr('{n} questions', { n: total })}
            </p>
          </div>
          <div className="hidden items-center gap-1.5 md:flex">
            <SaveStatus {...saveState} />
            <AnsweredPill answered={answered} total={total} />
            <WarningsPill count={violations.count} max={violations.max} />
          </div>
          <TimerPill seconds={remaining} total={exam ? exam.durationMinutes * 60 : undefined} />
          {canFullscreen && (
            <span className="hidden sm:block">
              <IconButton label={isFullscreen ? tr('Exit full screen') : tr('Full screen')} onClick={toggleFullscreen}>
                {isFullscreen ? <Minimize2 className="h-4 w-4" /> : <Maximize2 className="h-4 w-4" />}
              </IconButton>
            </span>
          )}
          <Button size="sm" onClick={() => setConfirmOpen(true)} disabled={Boolean(submitting)}>
            <Send className="h-3.5 w-3.5" /> {tr('Submit')}
          </Button>
        </div>
        <div className="flex items-center gap-1.5 overflow-x-auto border-t border-line px-3 py-1.5 md:hidden">
          <AnsweredPill answered={answered} total={total} />
          <WarningsPill count={violations.count} max={violations.max} />
          <SaveStatus {...saveState} />
        </div>
        <div className="h-0.5 bg-slate-100 dark:bg-white/[0.06]" aria-hidden="true">
          <div
            className="h-full rounded-r-full bg-linear-to-r from-emerald-400 to-emerald-500 shadow-[0_0_8px_rgb(16_185_129/0.45)] transition-[width] duration-500 ease-premium"
            style={{ width: `${total ? (answered / total) * 100 : 0}%` }}
          />
        </div>
      </header>

      {connectionProblem && (
        <div role="status" className="cd-fade border-b border-amber-200 bg-amber-50 px-4 py-2 dark:border-amber-500/20 dark:bg-amber-500/[0.08]">
          <p className="mx-auto flex max-w-6xl items-start gap-2 text-[12.5px] leading-snug text-amber-900 dark:text-amber-200">
            <CloudOff className="mt-px h-4 w-4 shrink-0" />
            {tr('Connection problem. Keep answering — your answers are kept on this device and will be sent as soon as the connection is back.')}
          </p>
        </div>
      )}

      <div className="mx-auto grid w-full max-w-6xl flex-1 items-start gap-4 px-3 py-4 sm:gap-5 sm:px-5 sm:py-6 lg:grid-cols-[minmax(0,1fr)_300px]">
        {/* Calm entrance when the exam opens (this page has no app frame, so it brings its own). */}
        <main className="cd-rise min-w-0 space-y-4">
          {q ? (
            <>
              <QuestionCard
                key={q.examQuestionId}
                question={q}
                number={index + 1}
                total={total}
                answer={answers[q.examQuestionId]}
                flagged={Boolean(flags[q.examQuestionId])}
                negativeMarking={Boolean(exam?.negativeMarkingEnabled)}
                locked={Boolean(submitting)}
                slideFrom={slideFrom}
                onChoose={(optionId) => chooseOption(q, optionId)}
                onClear={() => clearChoice(q)}
                onText={(text) => typeAnswer(q, text)}
                onTextBlur={saveNow}
                onToggleFlag={() => toggleFlag(q.examQuestionId)}
              />
              <QuestionNav index={index} total={total} onPrev={() => goTo(index - 1)} onNext={() => goTo(index + 1)} onFinish={() => setConfirmOpen(true)} />
            </>
          ) : (
            <EmptyState
              icon={<FileQuestion className="h-5 w-5" />}
              title={tr('No questions in this exam')}
              description={tr('Please tell your {teacher}. You can still submit the exam.', { teacher: T.teacher })}
            />
          )}
        </main>

        <aside className="cd-rise space-y-4 lg:sticky lg:top-20" style={delayStyle(90)}>
          {total > 0 && <QuestionNavigator questions={s.questions} answers={answers} flags={flags} current={index} onJump={goTo} />}
          <Card className="p-4">
            <h2 className="mb-3 font-display text-sm font-bold text-slate-900 dark:text-white">{tr('Exam rules')}</h2>
            <ul className="space-y-2.5 text-[12.5px] leading-relaxed text-slate-600 dark:text-slate-300">
              <li className="flex items-start gap-2">
                <Timer className="mt-0.5 h-4 w-4 shrink-0 text-slate-400" />
                {tr('Your exam is submitted automatically when the time is up.')}
              </li>
              <li className="flex items-start gap-2">
                <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0 text-amber-500" />
                {tr('Leaving the exam page counts as a warning. At {max} warnings the exam is submitted automatically.', { max: violations.max })}
              </li>
              <li className="flex items-start gap-2">
                <Save className="mt-0.5 h-4 w-4 shrink-0 text-slate-400" />
                {tr('Your answers are saved automatically as you go.')}
              </li>
            </ul>
            {exam?.instructions?.trim() && (
              <details className="group mt-4 border-t border-line pt-3">
                <summary className="cursor-pointer select-none text-xs font-semibold text-indigo-600 hover:text-indigo-700 dark:text-indigo-400 dark:hover:text-indigo-300">
                  {tr('Instructions from your {teacher}', { teacher: T.teacher })}
                </summary>
                <p className="mt-2 whitespace-pre-wrap text-[12.5px] leading-relaxed text-slate-600 dark:text-slate-300">{exam.instructions}</p>
              </details>
            )}
          </Card>
        </aside>
      </div>

      {submitting === 'auto' && (
        <div className="animate-fade-in fixed inset-0 z-40 flex items-center justify-center bg-slate-950/50 p-4 backdrop-blur-[3px]" role="alertdialog" aria-live="assertive">
          <Card className="animate-scale-in w-full max-w-sm p-6 text-center">
            <span className="cd-pop mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300" style={delayStyle(120)}>
              <Timer className="h-6 w-6" />
            </span>
            <h2 className="mt-4 font-display text-lg font-bold text-slate-900 dark:text-white">{tr('Time is up')}</h2>
            <p className="mt-1 flex items-center justify-center gap-2 text-[13px] text-slate-600 dark:text-slate-300">
              <Loader2 className="h-4 w-4 animate-spin" /> {tr('Submitting your answers…')}
            </p>
            {connectionProblem && (
              <p className="mt-3 text-xs text-amber-700 dark:text-amber-300">{tr('Waiting for the internet connection. Keep this page open.')}</p>
            )}
          </Card>
        </div>
      )}

      {/* Both dialogs stay mounted and switch `open` (same conditions as before), so they animate closed. */}
      <SubmitConfirmModal
        open={confirmOpen}
        title={s.title}
        total={total}
        answered={answered}
        flagged={flagged}
        pending={saveState.pending}
        submitting={submitting === 'manual'}
        onCancel={() => setConfirmOpen(false)}
        onSubmit={() => void submitRef.current('manual')}
      />
      <WarningModal
        open={Boolean(warning) && !confirmOpen}
        count={warning ? warning.count : null}
        max={warning ? warning.max : 0}
        onClose={() => setWarning(null)}
      />
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Can't open                                                                 */
/* -------------------------------------------------------------------------- */

function BlockedScreen({ error, exam, onRetry, onBack }: { error: unknown; exam: MyExam | null; onRetry: () => void; onBack: () => void }) {
  const T = useTerms();
  const code = errorCode(error);
  const network = isNetworkError(error);
  const view = (() => {
    switch (code) {
      case 'EXAM_NOT_STARTED':
        return { icon: <CalendarClock className="h-6 w-6" />, title: tr('Not open yet'), tone: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300' };
      case 'EXAM_ENDED':
      case 'EXAM_NOT_AVAILABLE':
        return { icon: <Lock className="h-6 w-6" />, title: tr('Exam closed'), tone: 'bg-slate-100 text-slate-600 dark:bg-white/[0.06] dark:text-slate-300' };
      case 'EXAM_ALREADY_ATTEMPTED':
        return { icon: <CheckCircle2 className="h-6 w-6" />, title: tr('Already submitted'), tone: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300' };
      default:
        return network
          ? { icon: <WifiOff className="h-6 w-6" />, title: tr('Could not open the exam'), tone: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300' }
          : { icon: <AlertTriangle className="h-6 w-6" />, title: tr('Could not open the exam'), tone: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300' };
    }
  })();
  const showResult = code === 'EXAM_ALREADY_ATTEMPTED' && exam && exam.myAttemptStatus && exam.myAttemptStatus !== 'InProgress';

  return (
    <FocusFrame title={exam?.title}>
      <Card className="w-full max-w-md p-6 text-center sm:p-8">
        <span className={`cd-pop mx-auto flex h-12 w-12 items-center justify-center rounded-2xl ${view.tone}`} style={delayStyle(140)}>{view.icon}</span>
        <h1 className="cd-rise mt-4 font-display text-xl font-extrabold tracking-tight text-slate-900 dark:text-white" style={delayStyle(80)}>{view.title}</h1>
        <p className="cd-rise mt-2 text-[13.5px] leading-relaxed text-slate-600 dark:text-slate-300" style={delayStyle(130)}>{examErrorMessage(error, T, exam)}</p>
        {showResult && (
          <div className="mt-5">
            <ResultPanel
              finalScore={exam.myFinalScore}
              autoScore={null}
              totalMarks={exam.totalMarks}
              awaitingManualCheck={exam.myFinalScore === null}
              loading={false}
            />
          </div>
        )}
        <div className="mt-6 flex flex-col-reverse justify-center gap-2 sm:flex-row">
          <Button variant={network ? 'secondary' : 'primary'} onClick={onBack}>
            <ArrowLeft className="h-4 w-4" /> {tr('Back to exams')}
          </Button>
          {network && (
            <Button onClick={onRetry}>
              <RotateCw className="h-4 w-4" /> {tr('Try again')}
            </Button>
          )}
        </div>
      </Card>
    </FocusFrame>
  );
}

/* -------------------------------------------------------------------------- */
/* After the attempt                                                          */
/* -------------------------------------------------------------------------- */

function FinishedScreen({
  reason,
  result,
  exam,
  examLoading,
  title,
  maxWarnings,
  onBack,
}: {
  reason: FinishReason;
  result: SubmitResult | null;
  exam: MyExam | null;
  examLoading: boolean;
  title: string;
  maxWarnings: number;
  onBack: () => void;
}) {
  const view = {
    submitted: {
      icon: <CheckCircle2 className="h-7 w-7" />,
      tone: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300',
      heading: tr('Exam submitted'),
      text: tr('Your answers have been submitted.'),
    },
    time: {
      icon: <Timer className="h-7 w-7" />,
      tone: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
      heading: tr('Time is up'),
      text: tr('The time ran out, so your answers were submitted automatically.'),
    },
    violations: {
      icon: <ShieldAlert className="h-7 w-7" />,
      tone: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300',
      heading: tr('Exam submitted automatically'),
      text: tr('You left the exam page {max} times, so your exam was submitted automatically.', { max: maxWarnings }),
    },
    closed: {
      icon: <CheckCircle2 className="h-7 w-7" />,
      tone: 'bg-slate-100 text-slate-600 dark:bg-white/[0.06] dark:text-slate-300',
      heading: tr('Exam already submitted'),
      text: tr('This attempt was already submitted, so it cannot be changed any more.'),
    },
  }[reason];

  // Right after submitting the server tells us the result; otherwise read it from the refreshed exam list.
  const fromList = !result;
  const listDone = Boolean(exam?.myAttemptStatus && exam.myAttemptStatus !== 'InProgress');
  const finalScore = result ? (result.awaitingManualGrading ? null : result.finalScore) : exam?.myFinalScore ?? null;
  const awaiting = result ? result.awaitingManualGrading : listDone && (exam?.myFinalScore ?? null) === null;
  const totalMarks = result?.totalMarks ?? exam?.totalMarks ?? null;
  const loading = fromList && examLoading && !listDone;

  return (
    <FocusFrame title={title}>
      <Card className="w-full max-w-md p-6 text-center sm:p-8">
        <span
          className={`cd-pop mx-auto flex h-14 w-14 items-center justify-center rounded-2xl ring-8 ring-current/5 ${view.tone}`}
          style={delayStyle(140)}
        >
          {view.icon}
        </span>
        <h1 className="cd-rise mt-4 font-display text-[22px] font-extrabold tracking-tight text-slate-900 dark:text-white" style={delayStyle(80)}>{view.heading}</h1>
        <p className="cd-rise mt-1.5 text-[13.5px] leading-relaxed text-slate-600 dark:text-slate-300" style={delayStyle(130)}>{view.text}</p>
        {(loading || finalScore !== null || awaiting) && (
          <div className="mt-5">
            <ResultPanel
              finalScore={finalScore}
              autoScore={result ? result.autoScore : null}
              totalMarks={totalMarks}
              awaitingManualCheck={awaiting}
              loading={loading}
            />
          </div>
        )}
        <Button className="mt-6 w-full sm:w-auto" onClick={onBack}>
          <ArrowLeft className="h-4 w-4" /> {tr('Back to exams')}
        </Button>
      </Card>
    </FocusFrame>
  );
}
