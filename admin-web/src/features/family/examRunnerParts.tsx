/**
 * Building blocks of the full-screen exam runner (`FamilyExamTakePage`). Presentational only — all exam
 * state (timer, saving, warnings, submitting) lives in the page.
 */
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import {
  AlertTriangle, Check, CheckCircle2, ChevronLeft, ChevronRight, CloudOff, Eraser, Flag, Hourglass, ImageOff, Loader2, Send,
  ShieldAlert, Timer,
} from 'lucide-react';
import { useTerms } from '../../app/providers';
import { BrandMark } from '../../components/Brand';
import { Badge, Button, Card, Modal, Skeleton, inputClass } from '../../components/ui';
import { apiUrl, ensureAccessToken, getImpersonatedTenantId } from '../../lib/api';
import { tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle, useReducedMotion } from '../../lib/motion';
import { fmtClock, fmtNum, hasAnswer, isChoiceQuestion, marksText, optionText, questionHint, questionTypeLabel } from './examHelpers';
import type { DraftAnswer, ExamQuestion } from './examTypes';

/* -------------------------------------------------------------------------- */
/* Page frame for the loading / blocked / finished screens                    */
/* -------------------------------------------------------------------------- */

export function FocusFrame({ title, children }: { title?: string; children: ReactNode }) {
  return (
    <div className="relative isolate flex min-h-dvh flex-col bg-canvas">
      {/* One soft, still glow behind the centre card — calm, no movement. */}
      <div
        className="pointer-events-none absolute inset-x-0 top-0 -z-10 h-[420px] bg-[radial-gradient(560px_circle_at_50%_0%,rgb(90_112_245/0.09),transparent_70%)] dark:bg-[radial-gradient(560px_circle_at_50%_0%,rgb(126_149_245/0.08),transparent_70%)]"
        aria-hidden="true"
      />
      <header className="border-b border-line bg-surface/90 backdrop-blur-md">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-3 px-4 sm:px-5">
          <BrandMark size={28} />
          <span className="min-w-0 truncate text-[14px] font-bold text-slate-900 dark:text-white">{title || tr('Online Exams')}</span>
        </div>
      </header>
      <main className="flex flex-1 items-center justify-center p-4 sm:p-6">
        <div className="cd-rise flex w-full justify-center">{children}</div>
      </main>
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Header pills                                                               */
/* -------------------------------------------------------------------------- */

/**
 * Time left. With `total` (the exam's full time in seconds) a small ring shows how much is left; the pill
 * shifts calmly from neutral to amber (5 minutes) and rose (last minute) — no flashing.
 */
export function TimerPill({ seconds, total }: { seconds: number; total?: number }) {
  const phase = seconds <= 60 ? 'end' : seconds <= 300 ? 'soon' : 'calm';
  const tone = {
    end: 'border-rose-300 bg-rose-50 text-rose-700 dark:border-rose-500/30 dark:bg-rose-500/12 dark:text-rose-300',
    soon: 'border-amber-300 bg-amber-50 text-amber-800 dark:border-amber-500/30 dark:bg-amber-500/12 dark:text-amber-300',
    calm: 'border-line bg-surface-2 text-slate-800 dark:text-slate-100',
  }[phase];
  const ringTone = { end: 'text-rose-500', soon: 'text-amber-500', calm: 'text-indigo-500 dark:text-indigo-400' }[phase];
  const left = total && total > 0 ? Math.max(0, Math.min(1, seconds / total)) : null;
  const r = 7;
  const c = 2 * Math.PI * r;
  return (
    <div
      role="timer"
      aria-label={tr('Time left')}
      title={tr('Time left')}
      className={`flex h-9 shrink-0 items-center gap-1.5 rounded-xl border pl-2 pr-2.5 transition-[background-color,border-color,color] duration-700 ease-soft ${tone}`}
    >
      {left === null ? (
        <Timer className="h-4 w-4 shrink-0" />
      ) : (
        <svg viewBox="0 0 18 18" className="h-[18px] w-[18px] shrink-0 -rotate-90" aria-hidden="true">
          <circle cx="9" cy="9" r={r} fill="none" strokeWidth="2.4" stroke="currentColor" className="opacity-15" />
          <circle
            cx="9"
            cy="9"
            r={r}
            fill="none"
            strokeWidth="2.4"
            strokeLinecap="round"
            stroke="currentColor"
            strokeDasharray={c}
            strokeDashoffset={c * (1 - left)}
            className={`${ringTone} transition-[stroke-dashoffset,color] duration-700 ease-linear`}
          />
        </svg>
      )}
      <span className="font-display text-[15px] font-bold tabular-nums">{fmtClock(seconds)}</span>
      <span className="hidden text-[11px] font-medium opacity-75 lg:inline">{tr('left::time remaining')}</span>
    </div>
  );
}

export function WarningsPill({ count, max }: { count: number; max: number }) {
  const tone =
    count === 0
      ? 'bg-slate-100 text-slate-600 dark:bg-white/[0.06] dark:text-slate-300'
      : count >= max - 1
        ? 'bg-rose-50 text-rose-700 dark:bg-rose-500/12 dark:text-rose-300'
        : 'bg-amber-50 text-amber-800 dark:bg-amber-500/12 dark:text-amber-300';
  return (
    <span
      className={`inline-flex h-7 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-lg px-2 text-[11.5px] font-semibold tabular-nums transition-colors duration-500 ${tone}`}
      title={tr('Leaving the exam page counts as a warning. At {max} warnings the exam is submitted automatically.', { max })}
    >
      <ShieldAlert className="h-3.5 w-3.5" />
      {tr('Warnings {count}/{max}', { count, max })}
    </span>
  );
}

export function AnsweredPill({ answered, total }: { answered: number; total: number }) {
  return (
    <span className="inline-flex h-7 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-lg bg-slate-100 px-2 text-[11.5px] font-semibold tabular-nums text-slate-600 dark:bg-white/[0.06] dark:text-slate-300">
      <CheckCircle2 className="h-3.5 w-3.5 text-emerald-500" />
      {tr('{answered}/{total} answered', { answered, total })}
    </span>
  );
}

/** Autosave state. Each state fades in softly (keyed), and the tick pops when everything is saved. */
export function SaveStatus({ pending, saving, retrying }: { pending: number; saving: boolean; retrying: boolean }) {
  if (retrying && pending > 0) {
    return (
      <span
        key="retrying"
        role="status"
        className="cd-fade inline-flex h-7 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-lg bg-amber-50 px-2 text-[11.5px] font-semibold text-amber-800 dark:bg-amber-500/12 dark:text-amber-300"
        title={tr('Your answers are kept on this device and will be sent when the connection is back.')}
      >
        <CloudOff className="h-3.5 w-3.5" /> {tr('Not saved — retrying')}
      </span>
    );
  }
  if (saving || pending > 0) {
    return (
      <span key="saving" role="status" className="cd-fade inline-flex h-7 shrink-0 items-center gap-1.5 whitespace-nowrap px-1 text-[11.5px] font-medium text-slate-500 dark:text-slate-400">
        <Loader2 className="h-3.5 w-3.5 animate-spin" /> {tr('Saving…')}
      </span>
    );
  }
  return (
    <span key="saved" role="status" className="cd-fade inline-flex h-7 shrink-0 items-center gap-1.5 whitespace-nowrap px-1 text-[11.5px] font-medium text-emerald-700 dark:text-emerald-400">
      <Check className="cd-pop h-3.5 w-3.5" strokeWidth={2.6} /> {tr('Saved')}
    </span>
  );
}

/* -------------------------------------------------------------------------- */
/* Question                                                                   */
/* -------------------------------------------------------------------------- */

const EMPTY: DraftAnswer = { selectedOptionIds: [], textAnswer: null };

/**
 * Quick slide + fade when a question appears: from the right when moving forward (`from` 1), from the
 * left when going back (-1), none on first open (0). Mount only — the card is keyed by question.
 */
function useSlideIn<T extends HTMLElement>(from: number) {
  const ref = useRef<T>(null);
  const reduced = useReducedMotion();
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el || !from || reduced || typeof el.animate !== 'function') return;
    const anim = el.animate(
      [
        { opacity: 0, transform: `translateX(${from * 18}px)` },
        { opacity: 1, transform: 'none' },
      ],
      { duration: 240, easing: 'cubic-bezier(0.22, 1, 0.36, 1)' },
    );
    return () => anim.cancel();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  return ref;
}

export function QuestionCard({
  question,
  number,
  total,
  answer,
  flagged,
  negativeMarking,
  locked,
  slideFrom = 0,
  onChoose,
  onClear,
  onText,
  onTextBlur,
  onToggleFlag,
}: {
  question: ExamQuestion;
  number: number;
  total: number;
  answer: DraftAnswer | undefined;
  flagged: boolean;
  /** The exam takes marks off for wrong objective answers. */
  negativeMarking: boolean;
  locked: boolean;
  /** Which way the student moved to this question (1 forward, -1 back, 0 first open) — for the slide-in only. */
  slideFrom?: number;
  onChoose: (optionId: string) => void;
  onClear: () => void;
  onText: (text: string) => void;
  onTextBlur: () => void;
  onToggleFlag: () => void;
}) {
  const a = answer ?? EMPTY;
  const choice = isChoiceQuestion(question.type);
  const multi = question.type === 'MultipleChoice';
  const trueFalse = question.type === 'TrueFalse';
  const showNegative = negativeMarking && choice && question.negativeMarks > 0;
  const text = a.textAnswer ?? '';
  const slideRef = useSlideIn<HTMLDivElement>(slideFrom);

  return (
    <div ref={slideRef}>
    <Card className="p-5 sm:p-6">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="mr-1 font-display text-[15px] font-bold text-slate-900 dark:text-white">
          {tr('Question {n} of {total}', { n: number, total })}
        </h2>
        <Badge>{questionTypeLabel(question.type)}</Badge>
        <Badge tone="brand">{marksText(question.marks)}</Badge>
        {showNegative && <Badge tone="warning">{tr('−{n} if wrong', { n: fmtNum(question.negativeMarks) })}</Badge>}
      </div>

      <p className="mt-4 whitespace-pre-wrap break-words text-[15.5px] leading-relaxed text-slate-900 dark:text-slate-100 sm:text-base">
        {question.prompt}
      </p>

      {question.imageAttachmentId && (
        <div className="mt-4">
          <QuestionImage attachmentId={question.imageAttachmentId} />
        </div>
      )}

      <p className="mb-2.5 mt-5 text-xs font-medium text-slate-500 dark:text-slate-400">{questionHint(question.type)}</p>

      {choice ? (
        <div
          role={multi ? 'group' : 'radiogroup'}
          aria-label={tr('Answer options')}
          className={trueFalse ? 'grid grid-cols-2 gap-2.5' : 'space-y-2.5'}
        >
          {question.options.map((o, i) => {
            const selected = a.selectedOptionIds.includes(o.id);
            return (
              <button
                key={o.id}
                type="button"
                role={multi ? 'checkbox' : 'radio'}
                aria-checked={selected}
                disabled={locked}
                onClick={() => onChoose(o.id)}
                className={`group flex w-full cursor-pointer items-center gap-3 rounded-xl border px-3.5 py-3 text-left transition-[background-color,border-color,box-shadow,scale] duration-150 ease-out focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 active:scale-[0.995] disabled:cursor-not-allowed disabled:opacity-60 disabled:active:scale-100 ${
                  selected
                    ? 'border-indigo-500 bg-indigo-50/80 shadow-[0_0_0_1px_var(--color-indigo-500),0_4px_14px_-8px_rgb(68_83_226/0.45)] dark:border-indigo-400 dark:bg-indigo-500/12 dark:shadow-[0_0_0_1px_var(--color-indigo-400)]'
                    : 'border-line bg-surface hover:border-line-strong hover:bg-surface-2'
                }`}
              >
                {!trueFalse && (
                  <span
                    className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg text-xs font-bold transition-colors duration-150 ${
                      selected
                        ? 'bg-indigo-600 text-white dark:bg-indigo-500'
                        : 'bg-slate-100 text-slate-500 group-hover:bg-slate-200/70 dark:bg-white/[0.06] dark:text-slate-400 dark:group-hover:bg-white/[0.09]'
                    }`}
                  >
                    {String.fromCharCode(65 + i)}
                  </span>
                )}
                <span className="min-w-0 flex-1 whitespace-pre-wrap break-words text-[14.5px] leading-snug text-slate-800 dark:text-slate-100">
                  {optionText(question.type, o.text)}
                </span>
                <span
                  aria-hidden="true"
                  className={`flex h-5 w-5 shrink-0 items-center justify-center border-2 transition-colors duration-150 ${multi ? 'rounded-md' : 'rounded-full'} ${
                    selected ? 'border-indigo-600 bg-indigo-600 text-white dark:border-indigo-400 dark:bg-indigo-500' : 'border-slate-300 group-hover:border-slate-400 dark:border-white/20'
                  }`}
                >
                  {/* The tick / dot pops in when chosen. */}
                  {selected && (multi ? <Check className="cd-pop h-3.5 w-3.5" strokeWidth={3} /> : <span className="cd-pop h-2 w-2 rounded-full bg-white" />)}
                </span>
              </button>
            );
          })}
        </div>
      ) : (
        <div>
          <textarea
            value={text}
            disabled={locked}
            onChange={(e) => onText(e.target.value)}
            onBlur={onTextBlur}
            rows={question.type === 'LongAnswer' ? 10 : 4}
            aria-label={tr('Your answer')}
            placeholder={tr('Type your answer here')}
            spellCheck
            className={`${inputClass} resize-y text-[14.5px] leading-relaxed`}
          />
          <p className="mt-1.5 text-right text-[11px] tabular-nums text-slate-400">
            {text.length === 1 ? tr('1 character') : tr('{n} characters', { n: text.length })}
          </p>
        </div>
      )}

      <div className="mt-5 flex flex-wrap items-center gap-2 border-t border-line pt-4">
        <button
          type="button"
          onClick={onToggleFlag}
          aria-pressed={flagged}
          className={`inline-flex h-8 cursor-pointer items-center gap-1.5 rounded-lg border px-3 text-xs font-semibold transition-[background-color,border-color,color,scale] duration-150 focus:outline-none focus-visible:ring-[3px] focus-visible:ring-amber-500/30 active:scale-[0.97] ${
            flagged
              ? 'border-amber-300 bg-amber-50 text-amber-800 dark:border-amber-500/30 dark:bg-amber-500/12 dark:text-amber-300'
              : 'border-line text-slate-600 hover:bg-surface-2 dark:text-slate-300'
          }`}
        >
          <Flag key={flagged ? 'on' : 'off'} className={`h-3.5 w-3.5 ${flagged ? 'cd-pop fill-current' : ''}`} />
          {flagged ? tr('Marked for review') : tr('Mark for review')}
        </button>
        {choice && a.selectedOptionIds.length > 0 && !locked && (
          <span className="cd-fade inline-flex">
            <Button size="sm" variant="ghost" onClick={onClear}>
              <Eraser className="h-3.5 w-3.5" /> {tr('Clear answer')}
            </Button>
          </span>
        )}
      </div>
    </Card>
    </div>
  );
}

// Question pictures are fetched with the sign-in token; keep them for the rest of the visit.
const imageCache = new Map<string, string>();

function QuestionImage({ attachmentId }: { attachmentId: string }) {
  const [src, setSrc] = useState<string | null>(() => imageCache.get(attachmentId) ?? null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    const cached = imageCache.get(attachmentId);
    if (cached) {
      setSrc(cached);
      return;
    }
    let cancelled = false;
    setSrc(null);
    setFailed(false);
    (async () => {
      try {
        const token = await ensureAccessToken();
        const headers: Record<string, string> = {};
        if (token) headers.Authorization = `Bearer ${token}`;
        const tenant = getImpersonatedTenantId();
        if (tenant) headers['X-Tenant-Id'] = tenant;
        const res = await fetch(apiUrl(`/homework/attachments/${attachmentId}`), { headers });
        if (!res.ok) throw new Error(String(res.status));
        const url = URL.createObjectURL(await res.blob());
        imageCache.set(attachmentId, url);
        if (!cancelled) setSrc(url);
      } catch {
        if (!cancelled) setFailed(true);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [attachmentId]);

  if (failed) {
    return (
      <p className="flex items-center gap-2 rounded-xl border border-dashed border-line px-3 py-4 text-xs text-slate-500 dark:text-slate-400">
        <ImageOff className="h-4 w-4 shrink-0" /> {tr('The picture for this question could not be loaded.')}
      </p>
    );
  }
  if (!src) return <Skeleton className="h-48 w-full max-w-lg rounded-xl" />;
  return <img src={src} alt={tr('Picture for this question')} className="max-h-[420px] max-w-full rounded-xl border border-line object-contain" />;
}

/* -------------------------------------------------------------------------- */
/* Previous / next                                                            */
/* -------------------------------------------------------------------------- */

export function QuestionNav({
  index,
  total,
  onPrev,
  onNext,
  onFinish,
}: {
  index: number;
  total: number;
  onPrev: () => void;
  onNext: () => void;
  onFinish: () => void;
}) {
  const last = index >= total - 1;
  return (
    <div className="flex items-center justify-between gap-3">
      <Button variant="secondary" size="lg" onClick={onPrev} disabled={index === 0}>
        <ChevronLeft className="h-4 w-4" /> {tr('Previous')}
      </Button>
      <span className="hidden text-xs font-medium tabular-nums text-slate-500 dark:text-slate-400 sm:block">
        {index + 1} / {total}
      </span>
      {last ? (
        <Button size="lg" onClick={onFinish}>
          <Send className="h-4 w-4" /> {tr('Review and submit')}
        </Button>
      ) : (
        <Button size="lg" onClick={onNext}>
          {tr('Next')} <ChevronRight className="h-4 w-4" />
        </Button>
      )}
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Question navigator                                                         */
/* -------------------------------------------------------------------------- */

export function QuestionNavigator({
  questions,
  answers,
  flags,
  current,
  onJump,
}: {
  questions: ExamQuestion[];
  answers: Record<string, DraftAnswer>;
  flags: Record<string, boolean>;
  current: number;
  onJump: (index: number) => void;
}) {
  const answered = questions.filter((q) => hasAnswer(answers[q.examQuestionId])).length;
  const flagged = questions.filter((q) => flags[q.examQuestionId]).length;
  return (
    <Card className="p-4">
      <div className="mb-3 flex items-baseline justify-between gap-2">
        <h2 className="font-display text-sm font-bold text-slate-900 dark:text-white">{tr('Questions')}</h2>
        <span className="text-xs tabular-nums text-slate-500 dark:text-slate-400">{tr('{answered}/{total} answered', { answered, total: questions.length })}</span>
      </div>
      <div className="grid grid-cols-6 gap-2 sm:grid-cols-10 lg:grid-cols-5">
        {questions.map((q, i) => {
          const isAnswered = hasAnswer(answers[q.examQuestionId]);
          const isFlagged = Boolean(flags[q.examQuestionId]);
          const isCurrent = i === current;
          const state = [isAnswered ? tr('Answered') : tr('Not answered'), isFlagged ? tr('Marked for review') : null].filter(Boolean).join(', ');
          return (
            <button
              key={q.examQuestionId}
              type="button"
              onClick={() => onJump(i)}
              aria-current={isCurrent ? 'step' : undefined}
              aria-label={`${tr('Question {n}', { n: i + 1 })} — ${state}`}
              title={state}
              className={`relative flex h-10 cursor-pointer items-center justify-center rounded-lg border text-[13px] font-bold tabular-nums outline-2 outline-offset-2 transition-[background-color,border-color,color,outline-color,scale] duration-200 ease-premium focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 active:scale-95 ${
                isAnswered
                  ? 'border-emerald-300 bg-emerald-50 text-emerald-700 hover:bg-emerald-100 dark:border-emerald-500/30 dark:bg-emerald-500/12 dark:text-emerald-300 dark:hover:bg-emerald-500/20'
                  : 'border-line bg-surface-2 text-slate-600 hover:border-line-strong dark:text-slate-300'
              } ${isCurrent ? 'outline-indigo-500 dark:outline-indigo-400' : 'outline-transparent'}`}
            >
              {i + 1}
              {isFlagged && (
                <span className="cd-pop absolute -right-1.5 -top-1.5 flex h-4 w-4 items-center justify-center rounded-full bg-amber-500 text-white ring-2 ring-surface">
                  <Flag className="h-2.5 w-2.5 fill-current" />
                </span>
              )}
            </button>
          );
        })}
      </div>
      <ul className="mt-4 flex flex-wrap gap-x-4 gap-y-1.5 text-[11.5px] text-slate-500 dark:text-slate-400">
        <li className="flex items-center gap-1.5 whitespace-nowrap">
          <span className="h-3 w-3 shrink-0 rounded border border-emerald-300 bg-emerald-50 dark:border-emerald-500/30 dark:bg-emerald-500/12" /> {tr('Answered')}
        </li>
        <li className="flex items-center gap-1.5 whitespace-nowrap">
          <span className="h-3 w-3 shrink-0 rounded border border-line bg-surface-2" /> {tr('Not answered')}
        </li>
        <li className="flex items-center gap-1.5 whitespace-nowrap">
          <span className="flex h-3 w-3 shrink-0 items-center justify-center rounded-full bg-amber-500 text-white">
            <Flag className="h-2 w-2 fill-current" />
          </span>
          {tr('Marked for review')}
          {flagged > 0 && <span className="tabular-nums">· {flagged}</span>}
        </li>
        <li className="flex items-center gap-1.5 whitespace-nowrap">
          <span className="h-3 w-3 shrink-0 rounded outline-2 outline-offset-1 outline-indigo-500 dark:outline-indigo-400" /> {tr('Current question')}
        </li>
      </ul>
    </Card>
  );
}

/* -------------------------------------------------------------------------- */
/* Modals                                                                     */
/* -------------------------------------------------------------------------- */

export function SubmitConfirmModal({
  open = true,
  title,
  total,
  answered,
  flagged,
  pending,
  submitting,
  onCancel,
  onSubmit,
}: {
  /** Keep the dialog mounted and switch this, so it can animate closed. */
  open?: boolean;
  title: string;
  total: number;
  answered: number;
  flagged: number;
  pending: number;
  submitting: boolean;
  onCancel: () => void;
  onSubmit: () => void;
}) {
  const unanswered = total - answered;
  const donePct = total > 0 ? (answered / total) * 100 : 0;
  return (
    <Modal open={open} onClose={submitting ? () => {} : onCancel} title={tr('Submit your exam?')} subtitle={title}>
      <div className="space-y-4">
        <div className="overflow-hidden rounded-xl border border-line bg-surface-2">
          <dl className="cd-stagger grid grid-cols-3 divide-x divide-line text-center">
            {[
              [tr('Answered'), `${answered}/${total}`, 'text-emerald-700 dark:text-emerald-400'],
              [tr('Not answered'), String(unanswered), unanswered > 0 ? 'text-rose-600 dark:text-rose-400' : 'text-slate-900 dark:text-white'],
              [tr('Marked for review'), String(flagged), flagged > 0 ? 'text-amber-700 dark:text-amber-400' : 'text-slate-900 dark:text-white'],
            ].map(([k, v, cls]) => (
              <div key={k} className="min-w-0 px-2 py-3">
                <dd className={`font-display text-lg font-bold tabular-nums ${cls}`}>{v}</dd>
                <dt className="mt-0.5 text-[11px] font-medium leading-tight text-slate-500 dark:text-slate-400">{k}</dt>
              </div>
            ))}
          </dl>
          {/* Share of questions answered, filling in along the bottom edge. */}
          <div className="h-1 bg-slate-100 dark:bg-white/[0.05]" aria-hidden="true">
            <div className="cd-bar-grow h-full bg-linear-to-r from-emerald-400 to-emerald-500" style={delayStyle(200, { width: `${donePct}%` })} />
          </div>
        </div>

        {unanswered > 0 && (
          <div className="cd-rise" style={delayStyle(120)}>
            <Note tone="rose" icon={<AlertTriangle className="h-4 w-4" />}>
              {unanswered === 1 ? tr('You have 1 unanswered question.') : tr('You have {n} unanswered questions.', { n: unanswered })}
            </Note>
          </div>
        )}
        {flagged > 0 && (
          <div className="cd-rise" style={delayStyle(170)}>
            <Note tone="amber" icon={<Flag className="h-4 w-4" />}>
              {flagged === 1 ? tr('1 question is marked for review.') : tr('{n} questions are marked for review.', { n: flagged })}
            </Note>
          </div>
        )}
        {pending > 0 && (
          <div className="cd-rise" style={delayStyle(220)}>
            <Note tone="slate" icon={<Loader2 className="h-4 w-4 animate-spin" />}>
              {tr('Some answers are still being saved. They will be saved before your exam is submitted.')}
            </Note>
          </div>
        )}

        <p className="text-[13px] leading-relaxed text-slate-600 dark:text-slate-300">{tr('Once you submit, you cannot change your answers.')}</p>

        <div className="flex flex-col-reverse gap-2 border-t border-line pt-4 sm:flex-row sm:justify-end">
          <Button variant="secondary" onClick={onCancel} disabled={submitting}>{tr('Keep answering')}</Button>
          <Button onClick={onSubmit} loading={submitting}>
            {!submitting && <Send className="h-4 w-4" />} {tr('Submit exam')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

export function WarningModal({
  open = true, count, max, onClose,
}: { open?: boolean; count: number | null; max: number; onClose: () => void }) {
  const left = count === null ? null : Math.max(0, max - count);
  return (
    <Modal open={open} onClose={onClose} title={tr('You left the exam page')}>
      <div className="space-y-4">
        <div className="flex items-start gap-3 rounded-xl border border-amber-200 bg-amber-50/80 p-4 dark:border-amber-500/20 dark:bg-amber-500/[0.08]">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-amber-100 text-amber-700 dark:bg-amber-500/15 dark:text-amber-300">
            {/* One gentle nudge to draw the eye, then still. */}
            <ShieldAlert className="cd-wiggle h-5 w-5" />
          </span>
          <div className="min-w-0 text-[13.5px] leading-relaxed text-amber-900 dark:text-amber-100">
            <p className="font-semibold">
              {count === null ? tr('This counts as a warning.') : tr('This counts as warning {count} of {max}.', { count, max })}
            </p>
            {left !== null && left > 0 && (
              <p className="mt-0.5 opacity-90">
                {left === 1
                  ? tr('One more warning and your exam will be submitted automatically.')
                  : tr('After {n} more warnings your exam will be submitted automatically.', { n: left })}
              </p>
            )}
          </div>
        </div>
        <p className="text-[13px] leading-relaxed text-slate-600 dark:text-slate-300">
          {tr('Stay on this page until you submit. Do not switch to other tabs or apps.')}
        </p>
        <div className="flex justify-end">
          <Button onClick={onClose}>{tr('Back to the exam')}</Button>
        </div>
      </div>
    </Modal>
  );
}

function Note({ tone, icon, children }: { tone: 'rose' | 'amber' | 'slate'; icon: ReactNode; children: ReactNode }) {
  const cls = {
    rose: 'border-rose-200 bg-rose-50/70 text-rose-800 dark:border-rose-500/20 dark:bg-rose-500/[0.07] dark:text-rose-200',
    amber: 'border-amber-200 bg-amber-50/70 text-amber-900 dark:border-amber-500/20 dark:bg-amber-500/[0.07] dark:text-amber-200',
    slate: 'border-line bg-surface-2 text-slate-700 dark:text-slate-200',
  }[tone];
  return (
    <p className={`flex items-start gap-2.5 rounded-xl border px-3.5 py-2.5 text-[13px] leading-relaxed ${cls}`}>
      <span className="mt-0.5 shrink-0">{icon}</span>
      <span>{children}</span>
    </p>
  );
}

/* -------------------------------------------------------------------------- */
/* Result after submitting                                                    */
/* -------------------------------------------------------------------------- */

/**
 * What the student may see once the attempt is closed: the full score when everything is marked, otherwise
 * the marks of the auto-checked questions and a note that the teacher will check the written answers.
 */
export function ResultPanel({
  finalScore,
  autoScore,
  totalMarks,
  awaitingManualCheck,
  loading,
}: {
  finalScore: number | null;
  autoScore: number | null;
  totalMarks: number | null;
  awaitingManualCheck: boolean;
  loading: boolean;
}) {
  const T = useTerms();
  if (loading) {
    return (
      <div className="flex items-center justify-center gap-2 rounded-xl border border-line bg-surface-2 px-4 py-5 text-xs text-slate-500 dark:text-slate-400">
        <Loader2 className="h-4 w-4 animate-spin" /> {tr('Checking your result…')}
      </div>
    );
  }
  if (finalScore !== null && !awaitingManualCheck) {
    const percent = totalMarks ? Math.round((finalScore / totalMarks) * 100) : null;
    return (
      <div className="cd-fade rounded-xl border border-line bg-surface-2 px-4 py-5">
        <div className="text-xs font-medium text-slate-500 dark:text-slate-400">{tr('Your score')}</div>
        <div className="mt-1 font-display text-[34px] font-extrabold leading-none tracking-tight tabular-nums text-slate-900 dark:text-white">
          <AnimatedNumber value={finalScore} format={fmtNum} duration={1000} />
          {totalMarks !== null && <span className="text-lg font-bold text-slate-400"> / {fmtNum(totalMarks)}</span>}
        </div>
        {percent !== null && (
          <>
            <div className="cd-pop mt-1.5 text-sm font-semibold tabular-nums text-indigo-600 dark:text-indigo-400" style={delayStyle(500)}>
              {percent}%
            </div>
            <div className="mx-auto mt-3 h-1.5 max-w-[14rem] overflow-hidden rounded-full bg-slate-200/70 dark:bg-white/[0.07]" aria-hidden="true">
              <div
                className="cd-bar-grow h-full rounded-full bg-linear-to-r from-indigo-400 to-indigo-600"
                style={delayStyle(260, { width: `${Math.max(0, Math.min(100, percent))}%` })}
              />
            </div>
          </>
        )}
      </div>
    );
  }
  if (awaitingManualCheck) {
    return (
      <div className="space-y-3 rounded-xl border border-line bg-surface-2 px-4 py-4 text-left">
        <p className="flex items-start gap-2.5 text-[13px] leading-relaxed text-slate-700 dark:text-slate-200">
          <Hourglass className="mt-0.5 h-4 w-4 shrink-0 text-amber-500" />
          {tr('Your {teacher} will check the written answers. Your final score will then appear on the Online Exams page and in Results.', { teacher: T.teacher })}
        </p>
        {autoScore !== null && (
          <p className="border-t border-line pt-3 text-xs text-slate-500 dark:text-slate-400">
            {tr('Marks from auto-checked questions: {score}', { score: fmtNum(autoScore) })}
          </p>
        )}
      </div>
    );
  }
  return null;
}
