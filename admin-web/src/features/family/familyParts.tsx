/**
 * Small helpers shared by the student & parent home, timetable, attendance, notices and leave pages.
 * Every label is produced at render time (never at module level) so it follows the chosen language.
 */
import { useEffect, useState, type CSSProperties, type ReactNode } from 'react';
import { Badge, type BadgeTone } from '../../components/ui';
import { ApiClientError } from '../../lib/api';
import { fmtDayMonth, localDateInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle } from '../../lib/motion';
import type { Terms } from '../../lib/terms';
import type { AttendanceStatus, FamilySlot, LeaveStatus, WeekDay } from './familyTypes';

/* ---------------------------------------------------------------- Days & times */

/** Index = JavaScript `Date.getDay()`. */
export const ALL_DAYS: readonly WeekDay[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
/** School week as shown in the timetable (Sunday only appears when it has classes). */
export const SCHOOL_DAYS: readonly WeekDay[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

export function todayWeekDay(now: Date = new Date()): WeekDay {
  return ALL_DAYS[now.getDay()];
}

export function dayLabel(day: string): string {
  switch (day) {
    case 'Monday': return tr('Monday');
    case 'Tuesday': return tr('Tuesday');
    case 'Wednesday': return tr('Wednesday');
    case 'Thursday': return tr('Thursday');
    case 'Friday': return tr('Friday');
    case 'Saturday': return tr('Saturday');
    case 'Sunday': return tr('Sunday');
    default: return day;
  }
}

export function dayShort(day: string): string {
  switch (day) {
    case 'Monday': return tr('Mon');
    case 'Tuesday': return tr('Tue');
    case 'Wednesday': return tr('Wed');
    case 'Thursday': return tr('Thu');
    case 'Friday': return tr('Fri');
    case 'Saturday': return tr('Sat');
    case 'Sunday': return tr('Sun');
    default: return day.slice(0, 3);
  }
}

/** "08:30:00" → minutes since midnight. */
export function minutesOf(time: string): number {
  const [h = 0, m = 0] = time.split(':').map(Number);
  return h * 60 + m;
}

/** "08:30:00" → "8:30 am" in the chosen language. */
export function fmtTime(time: string): string {
  const [h = 0, m = 0] = time.split(':').map(Number);
  return new Date(2000, 0, 1, h, m).toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

/** Re-renders every `ms` so "now" markers (current period, live exam) stay correct. */
export function useNow(ms = 30_000): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = window.setInterval(() => setNow(new Date()), ms);
    return () => window.clearInterval(id);
  }, [ms]);
  return now;
}

/**
 * The latest non-null value, still returned after the value goes back to null. A dialog opened for one
 * item (a homework, an exam) stays mounted with it and gets `open={value !== null}`, so the shared Modal
 * can play its closing animation instead of vanishing.
 */
export function useLastNonNull<T>(value: T | null): T | null {
  const [last, setLast] = useState<T | null>(value);
  if (value !== null && value !== last) setLast(value);
  return value ?? last;
}

export type SlotState = 'past' | 'now' | 'next' | 'later' | 'cancelled';

/** Where each of today's periods stands right now (sorted by start time). A cancelled period is never "now" or "next". */
export function slotStates(slots: FamilySlot[], now: Date): Map<string, SlotState> {
  const mins = now.getHours() * 60 + now.getMinutes();
  const result = new Map<string, SlotState>();
  let nextGiven = false;
  for (const s of [...slots].sort((a, b) => minutesOf(a.startTime) - minutesOf(b.startTime))) {
    const start = minutesOf(s.startTime);
    const end = minutesOf(s.endTime);
    if (s.isCancelled) result.set(s.id, 'cancelled');
    else if (mins >= end) result.set(s.id, 'past');
    else if (mins >= start) result.set(s.id, 'now');
    else if (!nextGiven) {
      result.set(s.id, 'next');
      nextGiven = true;
    } else result.set(s.id, 'later');
  }
  return result;
}

/* ---------------------------------------------------------------- Text helpers */

/** The server sends "—" when a value isn't known (e.g. not enrolled this year). */
export function known(v: string | null | undefined): v is string {
  return Boolean(v && v.trim() && v.trim() !== '—');
}

/** "Grade 9 · Section A · Roll no. 01" — skips parts that aren't known. */
export function classLine(T: Terms, classRoomName: string, sectionName: string, rollNumber?: string | null): string {
  const parts: string[] = [];
  if (known(classRoomName)) parts.push(classRoomName);
  if (known(sectionName)) parts.push(T.sectionLabel(sectionName));
  if (known(rollNumber)) parts.push(tr('Roll no. {n}', { n: rollNumber }));
  return parts.join(' · ');
}

export function firstName(fullName: string | null | undefined): string {
  return (fullName ?? '').trim().split(/\s+/)[0] ?? '';
}

export function greeting(now: Date = new Date()): string {
  const h = now.getHours();
  return h < 12 ? tr('Good morning') : h < 17 ? tr('Good afternoon') : tr('Good evening');
}

/** 1 → "1 day", 3 → "3 days". */
export function daysText(n: number): string {
  return n === 1 ? tr('{n} day', { n }) : tr('{n} days', { n });
}

/** Whole calendar days from `from` to `to`, both included ("2026-12-01", "2026-12-03" → 3). */
export function inclusiveDays(from: string, to: string): number {
  const a = new Date(`${from}T00:00:00`).getTime();
  const b = new Date(`${to}T00:00:00`).getTime();
  return Math.max(1, Math.round((b - a) / 86_400_000) + 1);
}

/** Percent for display: 100 → "100%", 87.456 → "87.5%". */
export function pct(n: number): string {
  return `${Math.round(n * 10) / 10}%`;
}

/** A friendly, translated message for a failed request: exactly what is wrong (every reason). */
export function errorText(e: unknown): string {
  if (e instanceof ApiClientError) return e.message;
  return tr('Something went wrong. Please try again.');
}

/* ---------------------------------------------------------------- Status labels */

export function attendanceLabel(status: string): string {
  switch (status) {
    case 'Present': return tr('Present');
    case 'Absent': return tr('Absent');
    case 'Late': return tr('Late');
    case 'Leave': return tr('Leave');
    default: return status;
  }
}

export const ATTENDANCE_TONE: Record<AttendanceStatus, BadgeTone> = {
  Present: 'success',
  Late: 'warning',
  Absent: 'danger',
  Leave: 'info',
};

/** Solid colours for calendar cells and legend dots (static class names so Tailwind keeps them). */
export const ATTENDANCE_DOT: Record<AttendanceStatus, string> = {
  Present: 'bg-emerald-500',
  Late: 'bg-amber-500',
  Absent: 'bg-rose-500',
  Leave: 'bg-sky-500',
};

export function leaveLabel(status: string): string {
  switch (status) {
    case 'Pending': return tr('Pending');
    case 'Approved': return tr('Approved');
    case 'Rejected': return tr('Rejected');
    case 'Cancelled': return tr('Cancelled');
    default: return status;
  }
}

export const LEAVE_TONE: Record<LeaveStatus, BadgeTone> = {
  Pending: 'warning',
  Approved: 'success',
  Rejected: 'danger',
  Cancelled: 'neutral',
};

/* ---------------------------------------------------------------- Subject colours */

const SUBJECT_TONES = [
  { bar: 'bg-indigo-500', cell: 'bg-indigo-50 ring-indigo-500/15 dark:bg-indigo-500/10 dark:ring-indigo-400/20' },
  { bar: 'bg-emerald-500', cell: 'bg-emerald-50 ring-emerald-500/15 dark:bg-emerald-500/10 dark:ring-emerald-400/20' },
  { bar: 'bg-amber-500', cell: 'bg-amber-50 ring-amber-500/20 dark:bg-amber-500/10 dark:ring-amber-400/20' },
  { bar: 'bg-sky-500', cell: 'bg-sky-50 ring-sky-500/15 dark:bg-sky-500/10 dark:ring-sky-400/20' },
  { bar: 'bg-violet-500', cell: 'bg-violet-50 ring-violet-500/15 dark:bg-violet-500/10 dark:ring-violet-400/20' },
  { bar: 'bg-rose-500', cell: 'bg-rose-50 ring-rose-500/15 dark:bg-rose-500/10 dark:ring-rose-400/20' },
  { bar: 'bg-teal-500', cell: 'bg-teal-50 ring-teal-500/15 dark:bg-teal-500/10 dark:ring-teal-400/20' },
  { bar: 'bg-fuchsia-500', cell: 'bg-fuchsia-50 ring-fuchsia-500/15 dark:bg-fuchsia-500/10 dark:ring-fuchsia-400/20' },
] as const;

/** A stable colour per subject, so Maths looks the same on every day and page. */
export function subjectTone(subjectId: string) {
  let h = 0;
  for (let i = 0; i < subjectId.length; i++) h = (h * 31 + subjectId.charCodeAt(i)) >>> 0;
  return SUBJECT_TONES[h % SUBJECT_TONES.length];
}

/* ---------------------------------------------------------------- Visual bits */

const BAR_TONES = {
  brand: 'bg-linear-to-r from-indigo-400 to-indigo-600',
  emerald: 'bg-linear-to-r from-emerald-400 to-emerald-500',
  amber: 'bg-linear-to-r from-amber-300 to-amber-500',
  rose: 'bg-linear-to-r from-rose-400 to-rose-500',
  sky: 'bg-linear-to-r from-sky-400 to-sky-500',
};

/**
 * Thin progress bar. The fill grows in from the left when it first appears (`delay` ms after mount, for
 * staggering several bars) and glides to a new value when it changes.
 */
export function ProgressBar({
  value, tone = 'brand', thin = false, label, delay = 120,
}: { value: number; tone?: keyof typeof BAR_TONES; thin?: boolean; label?: string; delay?: number }) {
  const v = Math.max(0, Math.min(100, value));
  return (
    <div
      className={`w-full overflow-hidden rounded-full bg-slate-100 shadow-[inset_0_1px_1px_rgb(16_24_40/0.05)] dark:bg-white/[0.06] dark:shadow-none ${thin ? 'h-1.5' : 'h-2'}`}
      role="progressbar"
      aria-label={label}
      aria-valuenow={Math.round(v)}
      aria-valuemin={0}
      aria-valuemax={100}
    >
      <div
        className={`cd-bar-grow h-full rounded-full transition-[width] duration-700 ease-premium ${BAR_TONES[tone]}`}
        style={delayStyle(delay, { width: `${v}%` })}
      />
    </div>
  );
}

/**
 * Circular percentage (attendance). The ring draws in and the number counts up when it first appears.
 * `empty` shows a neutral ring when nothing is recorded yet.
 */
export function PercentRing({ value, low, empty = false, size = 92, label }: { value: number; low: boolean; empty?: boolean; size?: number; label?: string }) {
  const stroke = size >= 80 ? 8 : 6;
  const r = (size - stroke) / 2;
  const c = 2 * Math.PI * r;
  const v = empty ? 0 : Math.max(0, Math.min(100, value));
  const color = empty ? 'text-slate-300 dark:text-white/15' : low ? 'text-rose-500' : 'text-emerald-500';
  const glow = empty ? '' : low ? 'drop-shadow-[0_2px_6px_rgb(244_63_94/0.28)]' : 'drop-shadow-[0_2px_6px_rgb(16_185_129/0.28)]';
  return (
    <div className="relative shrink-0" style={{ width: size, height: size }} role="img" aria-label={label ?? (empty ? tr('Not marked yet') : pct(v))}>
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} className={`-rotate-90 ${glow}`} aria-hidden="true">
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" strokeWidth={stroke} className="stroke-slate-100 dark:stroke-white/[0.07]" />
        <circle
          cx={size / 2}
          cy={size / 2}
          r={r}
          fill="none"
          strokeWidth={stroke}
          strokeLinecap="round"
          stroke="currentColor"
          strokeDasharray={c}
          strokeDashoffset={c - (v / 100) * c}
          className={`${color} cd-ring-draw transition-[stroke-dashoffset,color] duration-700 ease-premium`}
          style={{ ['--cd-ring-from' as string]: c } as CSSProperties}
        />
      </svg>
      <div className="absolute inset-0 flex items-center justify-center" aria-hidden="true">
        <span className={`font-display font-extrabold tabular-nums tracking-[-0.02em] text-slate-900 dark:text-white ${size >= 80 ? 'text-[19px]' : 'text-[14px]'}`}>
          {empty ? '—' : <AnimatedNumber value={v} format={pct} duration={1100} />}
        </span>
      </div>
    </div>
  );
}

const LIVE_DOT: Record<BadgeTone, string> = {
  neutral: 'text-slate-400',
  brand: 'text-indigo-500 dark:text-indigo-300',
  success: 'text-emerald-500 dark:text-emerald-400',
  warning: 'text-amber-500 dark:text-amber-400',
  danger: 'text-rose-500 dark:text-rose-400',
  info: 'text-sky-500 dark:text-sky-400',
};

/**
 * Add next to `cd-live-dot`: its ring pings three times when the live item appears, then rests as a
 * solid dot. Keeps the page calm (looping motion is only for the hero) while the label says it is live.
 */
export const LIVE_DOT_SETTLE = 'after:[animation-iteration-count:3]';

/** A status pill with a softly pulsing dot, for things happening right now ("Now", "Live now"). */
export function LivePill({ tone = 'brand', className = '', children }: { tone?: BadgeTone; className?: string; children: ReactNode }) {
  return (
    <Badge tone={tone} className={className}>
      <span className={`cd-live-dot h-1.5 w-1.5 ${LIVE_DOT_SETTLE} ${LIVE_DOT[tone]}`} aria-hidden="true" />
      {children}
    </Badge>
  );
}

/** Friendly empty message inside a card: a dashed box with a soft icon. */
export function SoftEmpty({ icon, title, text, compact = false }: { icon?: ReactNode; title?: string; text: string; compact?: boolean }) {
  return (
    <div className={`cd-fade flex flex-col items-center rounded-xl border border-dashed border-line bg-surface-2/70 px-4 text-center ${compact ? 'py-7' : 'py-10'}`}>
      {icon && (
        <span
          className="cd-pop mb-3 flex h-10 w-10 items-center justify-center rounded-2xl border border-line bg-surface text-indigo-500 shadow-xs dark:text-indigo-300"
          style={delayStyle(90)}
          aria-hidden="true"
        >
          {icon}
        </span>
      )}
      {title && <p className="text-[13.5px] font-semibold text-slate-700 dark:text-slate-200">{title}</p>}
      <p className={`mx-auto max-w-sm text-xs leading-relaxed text-slate-500 dark:text-slate-400 ${title ? 'mt-1' : ''}`}>{text}</p>
    </div>
  );
}

/** How far through a period we are right now: percent done and whole minutes left (at least 1). */
export function periodProgress(slot: Pick<FamilySlot, 'startTime' | 'endTime'>, now: Date): { percent: number; minutesLeft: number } {
  const start = minutesOf(slot.startTime);
  const end = minutesOf(slot.endTime);
  const mins = now.getHours() * 60 + now.getMinutes() + now.getSeconds() / 60;
  const span = Math.max(1, end - start);
  return {
    percent: Math.max(0, Math.min(100, ((mins - start) / span) * 100)),
    minutesLeft: Math.max(1, Math.ceil(end - mins)),
  };
}

/* ---------------------------------------------------------------- Periods list */

/**
 * One day's periods as a vertical list: time, subject, teacher, room, substitutions. Rows rise in one after
 * another. Pass `states` (from `slotStates`) for today to highlight the current and next period, and `now`
 * to show how far the current period has got.
 */
export function PeriodList({ slots, states, now, T }: { slots: FamilySlot[]; states?: Map<string, SlotState>; now?: Date; T: Terms }) {
  const today = localDateInput();
  return (
    <ol className="cd-stagger space-y-1.5">
      {slots.map((s) => {
        const cancelled = s.isCancelled === true;
        const state = cancelled ? 'cancelled' : states?.get(s.id);
        const tone = subjectTone(s.subjectId);
        const teacher = !cancelled && s.isSubstituted && s.substituteTeacherName ? s.substituteTeacherName : s.teacherName;
        const progress = state === 'now' && now ? periodProgress(s, now) : null;
        return (
          <li
            key={s.id}
            aria-current={state === 'now' ? 'time' : undefined}
            className={`relative flex items-start gap-3 overflow-hidden rounded-xl px-3 py-2.5 transition-colors duration-200 ${
              state === 'now'
                ? 'bg-indigo-50/80 shadow-[0_1px_2px_rgb(68_83_226/0.06)] ring-1 ring-inset ring-indigo-500/25 dark:bg-indigo-500/[0.09] dark:shadow-none dark:ring-indigo-400/25'
                : cancelled
                  ? 'bg-rose-50/60 ring-1 ring-inset ring-rose-500/15 dark:bg-rose-500/[0.06] dark:ring-rose-400/20'
                  : 'hover:bg-slate-50 dark:hover:bg-white/[0.02]'
            }`}
          >
            <div className={`w-[4.75rem] shrink-0 pt-0.5 text-right tabular-nums ${state === 'past' || cancelled ? 'opacity-60' : ''}`}>
              <div className="text-[13px] font-semibold text-slate-900 dark:text-white">{fmtTime(s.startTime)}</div>
              <div className="text-[11.5px] text-slate-400 dark:text-slate-500">{fmtTime(s.endTime)}</div>
            </div>
            <span className={`mt-0.5 h-10 w-1 shrink-0 rounded-full ${cancelled ? 'bg-rose-300 dark:bg-rose-400/50' : tone.bar} ${state === 'past' ? 'opacity-40' : ''}`} aria-hidden="true" />
            <div className={`min-w-0 flex-1 ${state === 'past' ? 'opacity-60' : ''}`}>
              <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                <span
                  className={`text-[14px] font-semibold ${
                    cancelled ? 'text-slate-500 line-through decoration-rose-400/70 dark:text-slate-400' : 'text-slate-900 dark:text-white'
                  }`}
                >
                  {s.subjectName}
                </span>
                {state === 'now' && <LivePill>{tr('Now')}</LivePill>}
                {progress && (
                  <span className="text-[11px] font-medium tabular-nums text-indigo-600 dark:text-indigo-300">
                    {tr('{n} min left', { n: progress.minutesLeft })}
                  </span>
                )}
                {state === 'next' && <Badge tone="neutral">{tr('Up next')}</Badge>}
                {state === 'past' && <span className="text-[11px] font-medium text-slate-400">{tr('Over')}</span>}
                {cancelled && <Badge tone="danger">{tr('Cancelled')}</Badge>}
                {cancelled && s.occursOn && s.occursOn !== today && (
                  <span className="text-[11px] font-medium tabular-nums text-rose-700/80 dark:text-rose-300/80">{fmtDayMonth(s.occursOn)}</span>
                )}
                {!cancelled && s.isSubstituted && <Badge tone="warning">{tr('Substitute {teacher}', { teacher: T.teacher })}</Badge>}
              </div>
              <div className="mt-0.5 flex flex-wrap items-center gap-x-1.5 gap-y-0.5 text-xs text-slate-500 dark:text-slate-400">
                <span>{tr('Period {n}', { n: s.periodNumber })}</span>
                <span aria-hidden="true">·</span>
                <span className="truncate">{teacher}</span>
                {known(s.room) && (
                  <>
                    <span aria-hidden="true">·</span>
                    <span>{tr('Room {room}', { room: s.room })}</span>
                  </>
                )}
              </div>
              {!cancelled && s.isSubstituted && (
                <p className="mt-0.5 text-[11.5px] text-amber-700 dark:text-amber-400">{tr('In place of {name}', { name: s.teacherName })}</p>
              )}
              {cancelled && (
                <p className="mt-0.5 text-[11.5px] text-rose-700 dark:text-rose-300">
                  {s.cancelReason ? tr('Reason: {reason}', { reason: s.cancelReason }) : tr('This class won’t take place.')}
                </p>
              )}
            </div>
            {progress && (
              // How far the period has got: a hairline along the bottom of the row.
              <span className="pointer-events-none absolute inset-x-3 bottom-1 h-0.5 overflow-hidden rounded-full bg-indigo-500/10 dark:bg-indigo-400/15" aria-hidden="true">
                <span
                  className="cd-bar-grow block h-full rounded-full bg-linear-to-r from-indigo-400 to-indigo-600 transition-[width] duration-1000 ease-linear dark:from-indigo-400 dark:to-indigo-300"
                  style={delayStyle(320, { width: `${progress.percent}%` })}
                />
              </span>
            )}
          </li>
        );
      })}
    </ol>
  );
}

/** Placeholder rows while periods load. */
export function PeriodListSkeleton({ rows = 4 }: { rows?: number }) {
  return (
    <div className="space-y-3" aria-hidden="true">
      {Array.from({ length: rows }).map((_, i) => (
        <div key={i} className="flex items-center gap-3 px-3">
          <div className="cd-skeleton h-8 w-[4.75rem] rounded-lg" />
          <div className="cd-skeleton h-10 w-1 rounded-full" />
          <div className="flex-1 space-y-1.5">
            <div className="cd-skeleton h-3.5 w-36 rounded-md" />
            <div className="cd-skeleton h-3 w-52 rounded-md" />
          </div>
        </div>
      ))}
    </div>
  );
}
