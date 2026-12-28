import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import {
  AlertTriangle, ArrowRight, ArrowUpRight, BookMarked, CalendarCheck2, CheckCircle2, ClipboardCheck, Clock, Laptop, Megaphone,
  PenSquare, UserCheck,
} from 'lucide-react';
import { useAuth, useTerms } from '../../app/providers';
import { Badge, Card, CardHeader, ErrorState, Skeleton } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { localeTag, tr } from '../../lib/i18n';
import type { ModuleCode } from '../../lib/modules';
import { AnimatedNumber } from '../../lib/motion';
import type { TeacherAssignment, TimetableSlot } from '../../types/api';
import { GreetingHero } from './GreetingHero';

/** `GET /mobile/home?activeRole=TEACHER` — the same summary the teacher app shows. */
interface TeacherHome {
  serverNowUtc: string;
  academicYearId: string | null;
  academicYearName: string | null;
  unreadNoticesCount: number;
  teacher: {
    teacherId: string;
    fullName: string;
    assignedSectionCount: number;
    todayClasses: TimetableSlot[];
    unmarkedTodayCount: number;
    pendingLeavesCount: number;
    pendingHomeworkGradingCount: number;
    pendingExamGradingCount: number;
  } | null;
}

const LINK_CLS = 'inline-flex items-center gap-1 text-xs font-semibold text-slate-500 transition-colors hover:text-indigo-600 dark:text-slate-400 dark:hover:text-indigo-400';

/** "08:30:00" → minutes since midnight. */
function minutes(time: string): number {
  const [h, m] = time.split(':').map(Number);
  return (h || 0) * 60 + (m || 0);
}

/** "08:30:00" → "8:30 am" in the chosen language. */
function fmtTime(time: string): string {
  const d = new Date();
  d.setHours(0, minutes(time), 0, 0);
  return d.toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

/**
 * Minutes since midnight on the server's clock (shifted to this browser's time zone, so "Now" is right even
 * if the PC clock is off), moving forward on its own every 30 seconds between refreshes.
 */
function useServerMinutes(serverNowUtc: string, receivedAt: number): number {
  const offset = useMemo(() => {
    const server = new Date(serverNowUtc).getTime();
    return Number.isNaN(server) || !receivedAt ? 0 : server - receivedAt;
  }, [serverNowUtc, receivedAt]);
  const [tick, setTick] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setTick(Date.now()), 30_000);
    return () => window.clearInterval(id);
  }, []);
  const now = new Date(tick + offset);
  return now.getHours() * 60 + now.getMinutes() + now.getSeconds() / 60;
}

/** The to-do cards, in order, by the feature each belongs to. */
const TODO_MODULES: readonly ModuleCode[] = ['ATTENDANCE', 'LEAVES', 'HOMEWORK', 'EXAMS'];
/** Tailwind needs whole class names in the source, so the column counts are spelled out. */
const TODO_COLS = ['', '', '@md:grid-cols-2', '@md:grid-cols-2 @3xl:grid-cols-3', '@md:grid-cols-2 @3xl:grid-cols-4'];

/** Teachers' dashboard: what needs doing today, today's classes and shortcuts. */
export function TeacherDashboardPage() {
  const { user, access } = useAuth();
  const T = useTerms();

  const homeQ = useQuery({
    queryKey: ['teacher-home', user?.id],
    queryFn: () => apiRequest<TeacherHome>('/mobile/home?activeRole=TEACHER'),
    refetchInterval: 5 * 60_000,
  });
  const yearId = homeQ.data?.academicYearId ?? null;
  const assignmentsQ = useQuery({
    queryKey: ['teacher-assignments', yearId, user?.teacherId],
    queryFn: () => apiRequest<TeacherAssignment[]>(`/academics/teacher-assignments?academicYearId=${yearId}&teacherId=${user?.teacherId}`),
    enabled: Boolean(yearId && user?.teacherId),
  });

  const d = homeQ.data;
  const t = d?.teacher;
  const todayLabel = new Date().toLocaleDateString(localeTag(), { weekday: 'long', day: 'numeric', month: 'long' });
  const firstName = user?.fullName?.split(' ')[0] ?? tr('there');

  // Features switched off for the institute drop out of the to-do cards and shortcuts.
  const todos = TODO_MODULES.filter((m) => access.hasModule(m));
  const timetableOn = access.hasModule('TIMETABLE');
  const quickActions = [
    { to: '/attendance', icon: <UserCheck className="h-4 w-4" />, label: tr('Mark attendance') },
    { to: '/homework', icon: <PenSquare className="h-4 w-4" />, label: tr('Give homework') },
    { to: '/materials', icon: <BookMarked className="h-4 w-4" />, label: tr('Share study material') },
    { to: '/marks', icon: <ClipboardCheck className="h-4 w-4" />, label: tr('Enter marks') },
    { to: '/exams', icon: <Laptop className="h-4 w-4" />, label: tr('Online exams') },
    { to: '/notices', icon: <Megaphone className="h-4 w-4" />, label: tr('Post a notice') },
  ].filter((a) => access.canOpen(a.to));

  return (
    <div className="space-y-5">
      <GreetingHero
        eyebrow={
          <>
            {todayLabel}
            {d?.academicYearName ? ` · ${d.academicYearName}` : ''}
          </>
        }
        name={firstName}
        subtitle={tr('Here’s your day at a glance.')}
      />

      {homeQ.isError ? (
        <ErrorState message={tr((homeQ.error as Error)?.message ?? 'Unable to load dashboard.')} onRetry={() => homeQ.refetch()} />
      ) : homeQ.isLoading ? (
        <TeacherSkeleton />
      ) : !t ? (
        <Card className="p-6 text-sm text-slate-500 dark:text-slate-400">
          {tr('Your {teacher} profile isn’t set up for the current {academicYear} yet. Ask your {institute} admin to assign your {sections} and subjects.', {
            teacher: T.teacher,
            academicYear: T.academicYear,
            institute: T.institute,
            sections: T.sections,
          })}
        </Card>
      ) : (
        <>
          {/* To do — only for features switched on for the institute */}
          {todos.length > 0 && (
            <div className={`cd-stagger grid grid-cols-1 gap-4 ${TODO_COLS[todos.length]}`} style={{ ['--cd-step' as string]: '55ms' }}>
              {todos.includes('ATTENDANCE') && (
                <TodoCard
                  label={tr('Attendance to mark')}
                  count={t.unmarkedTodayCount}
                  doneText={tr('All marked for today')}
                  pendingText={tr('Classes not marked yet today')}
                  icon={<UserCheck className="h-4 w-4" />}
                  tone="emerald"
                  href="/attendance"
                />
              )}
              {todos.includes('LEAVES') && (
                <TodoCard
                  label={tr('Leave requests')}
                  count={t.pendingLeavesCount}
                  doneText={tr('Nothing waiting')}
                  pendingText={tr('Waiting for your review')}
                  icon={<CalendarCheck2 className="h-4 w-4" />}
                  tone="amber"
                  href="/leaves"
                />
              )}
              {todos.includes('HOMEWORK') && (
                <TodoCard
                  label={tr('Homework to check')}
                  count={t.pendingHomeworkGradingCount}
                  doneText={tr('All checked')}
                  pendingText={tr('Submissions waiting for marks')}
                  icon={<PenSquare className="h-4 w-4" />}
                  tone="brand"
                  href="/homework"
                />
              )}
              {todos.includes('EXAMS') && (
                <TodoCard
                  label={tr('Exam answers to check')}
                  count={t.pendingExamGradingCount}
                  doneText={tr('All checked')}
                  pendingText={tr('Answers waiting for marks')}
                  icon={<Laptop className="h-4 w-4" />}
                  tone="violet"
                  href="/exams"
                />
              )}
            </div>
          )}

          <div className={`grid grid-cols-1 gap-4 ${timetableOn ? '@4xl:grid-cols-3' : ''}`}>
            {/* Today's classes (part of the timetable) */}
            {timetableOn && (
              <Card className="p-5 @4xl:col-span-2">
                <CardHeader
                  title={tr('Today’s classes')}
                  subtitle={
                    (t.todayClasses.length === 1 ? tr('{n} class', { n: 1 }) : tr('{n} classes', { n: t.todayClasses.length })) +
                    (t.todayClasses.some((s) => s.isCancelled)
                      ? ` · ${tr('{n} cancelled', { n: t.todayClasses.filter((s) => s.isCancelled).length })}`
                      : '')
                  }
                  action={<Link to="/timetable" className={LINK_CLS}>{tr('Full timetable')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
                />
                <TodayClasses slots={t.todayClasses} serverNowUtc={d!.serverNowUtc} receivedAt={homeQ.dataUpdatedAt} />
              </Card>
            )}

            <div className={timetableOn ? 'space-y-4' : 'grid grid-cols-1 items-start gap-4 @3xl:grid-cols-2'}>
              {/* My classes & subjects */}
              <Card className="p-5">
                <CardHeader
                  title={tr('My {sections}', { sections: T.sections })}
                  subtitle={T.count(t.assignedSectionCount, 'section')}
                />
                <MyAssignments items={assignmentsQ.data} loading={assignmentsQ.isLoading} />
              </Card>

              {/* Shortcuts */}
              {quickActions.length > 0 && (
                <Card className="p-5">
                  <CardHeader title={tr('Quick actions')} />
                  <div
                    className={`cd-stagger grid grid-cols-1 gap-2 @md:grid-cols-2 ${timetableOn ? '@2xl:grid-cols-3 @4xl:grid-cols-1' : ''}`}
                    style={{ ['--cd-step' as string]: '40ms' }}
                  >
                    {quickActions.map((a) => <QuickAction key={a.to} {...a} />)}
                  </div>
                </Card>
              )}
            </div>
          </div>
        </>
      )}
    </div>
  );
}

const TONES = {
  brand: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300',
  emerald: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300',
  amber: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
  violet: 'bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300',
};

function TodoCard({
  label, count, doneText, pendingText, icon, tone, href,
}: { label: string; count: number; doneText: string; pendingText: string; icon: ReactNode; tone: keyof typeof TONES; href: string }) {
  const pending = count > 0;
  return (
    <Link to={href} className="group block rounded-2xl focus:outline-none">
      <Card interactive className="cd-spotlight flex h-full flex-col p-4">
        <div className="flex items-center justify-between gap-3">
          <span className="truncate text-[12.5px] font-medium text-slate-500 dark:text-slate-400">{label}</span>
          <span
            className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg transition-transform duration-200 ease-spring group-hover:-rotate-6 group-hover:scale-110 ${TONES[tone]}`}
          >
            {icon}
          </span>
        </div>
        <p className="mt-2 font-display text-[24px] font-extrabold leading-tight tracking-[-0.025em] tabular-nums text-slate-900 dark:text-white">
          <AnimatedNumber value={count} />
        </p>
        <p className={`mt-auto flex items-start gap-1.5 pt-3 text-xs leading-snug ${pending ? 'font-medium text-amber-700 dark:text-amber-400' : 'text-slate-500 dark:text-slate-400'}`}>
          {pending ? <AlertTriangle className="mt-px h-3.5 w-3.5 shrink-0" /> : <CheckCircle2 className="mt-px h-3.5 w-3.5 shrink-0 text-emerald-500" />}
          <span className="min-w-0 flex-1">{pending ? pendingText : doneText}</span>
          <ArrowUpRight className="h-3.5 w-3.5 shrink-0 text-transparent transition-[color,translate] duration-200 ease-premium group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-slate-400" />
        </p>
      </Card>
    </Link>
  );
}

function TodayClasses({ slots, serverNowUtc, receivedAt }: { slots: TimetableSlot[]; serverNowUtc: string; receivedAt: number }) {
  const T = useTerms();
  const nowMin = useServerMinutes(serverNowUtc, receivedAt);
  if (slots.length === 0) {
    return <p className="rounded-xl border border-dashed border-line bg-surface-2 px-4 py-8 text-center text-xs text-slate-400">{tr('No classes today.')}</p>;
  }
  const sorted = [...slots].sort((a, b) => minutes(a.startTime) - minutes(b.startTime));
  // A cancelled period is never "now" or "next".
  const nextId = sorted.find((s) => !s.isCancelled && minutes(s.startTime) > nowMin)?.id;

  return (
    <ol className="cd-stagger space-y-2">
      {sorted.map((s) => {
        const start = minutes(s.startTime);
        const end = minutes(s.endTime);
        const cancelled = s.isCancelled === true;
        const state = cancelled
          ? 'cancelled'
          : nowMin >= start && nowMin < end ? 'now' : nowMin >= end ? 'done' : s.id === nextId ? 'next' : 'later';
        const live = state === 'now';
        // How far through the period we are, for the thin line along the bottom of the current class.
        const through = live && end > start ? Math.min(100, Math.max(0, ((nowMin - start) / (end - start)) * 100)) : 0;
        const minutesLeft = Math.max(1, Math.ceil(end - nowMin));
        return (
          <li
            key={s.id}
            className={`relative flex items-center gap-3.5 overflow-hidden rounded-xl border px-3.5 py-3 transition-[background-color,border-color,opacity] duration-300 ${
              live
                ? 'border-indigo-200 bg-indigo-50/60 shadow-[0_1px_2px_rgb(68_83_226/0.06),0_8px_20px_-12px_rgb(68_83_226/0.35)] dark:border-indigo-500/30 dark:bg-indigo-500/[0.08] dark:shadow-none'
                : cancelled
                  ? 'border-rose-200 bg-rose-50/50 dark:border-rose-500/25 dark:bg-rose-500/[0.06]'
                  : 'border-line bg-surface'
            } ${state === 'done' ? 'opacity-60' : ''}`}
          >
            <div
              className={`flex w-12 shrink-0 flex-col items-center rounded-lg py-1.5 ${
                live ? 'bg-indigo-100/80 dark:bg-indigo-500/15' : 'bg-surface-2'
              }`}
            >
              <span className={`text-[10px] font-semibold uppercase tracking-wide ${live ? 'text-indigo-500 dark:text-indigo-300' : 'text-slate-400'}`}>{tr('Period')}</span>
              <span className={`font-display text-lg font-extrabold leading-none ${live ? 'text-indigo-700 dark:text-indigo-200' : 'text-slate-900 dark:text-white'}`}>
                {s.periodNumber}
              </span>
            </div>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                <span
                  className={`truncate text-sm font-semibold ${
                    cancelled ? 'text-slate-500 line-through decoration-rose-400/70 dark:text-slate-400' : 'text-slate-900 dark:text-white'
                  }`}
                >
                  {s.subjectName}
                </span>
                {live && (
                  <Badge tone="brand" live>
                    {tr('Now')}
                  </Badge>
                )}
                {state === 'next' && <Badge tone="info">{tr('Next::class')}</Badge>}
                {cancelled && <Badge tone="danger">{tr('Cancelled')}</Badge>}
                {!cancelled && s.isSubstituted && <Badge tone="warning">{tr('Substitution')}</Badge>}
              </div>
              <p className="mt-0.5 truncate text-xs text-slate-500 dark:text-slate-400">
                {s.classRoomName} {T.sectionLabel(s.sectionName)}
                {s.room ? ` · ${tr('Room {room}', { room: s.room })}` : ''}
              </p>
              {cancelled && s.cancelReason && (
                <p className="mt-0.5 line-clamp-2 text-xs text-rose-700 dark:text-rose-300">{tr('Reason: {reason}', { reason: s.cancelReason })}</p>
              )}
            </div>
            <div className="flex shrink-0 flex-col items-end gap-0.5">
              <span className="flex items-center gap-1 text-xs font-semibold tabular-nums text-slate-600 dark:text-slate-300">
                <Clock className={`h-3.5 w-3.5 ${live ? 'text-indigo-500 dark:text-indigo-300' : 'text-slate-400'}`} />
                {fmtTime(s.startTime)} – {fmtTime(s.endTime)}
              </span>
              {live && (
                <span className="text-[11px] font-semibold tabular-nums text-indigo-600 dark:text-indigo-300">{tr('{n} min left', { n: minutesLeft })}</span>
              )}
            </div>
            {live && (
              <div
                aria-hidden="true"
                className="absolute inset-x-0 bottom-0 h-[3px] bg-indigo-500/10 dark:bg-indigo-400/10"
              >
                <div
                  className="cd-bar-grow h-full rounded-r-full bg-linear-to-r from-indigo-500 to-violet-500 transition-[width] duration-700 ease-out dark:from-indigo-400 dark:to-violet-400"
                  style={{ width: `${through}%` }}
                />
              </div>
            )}
          </li>
        );
      })}
    </ol>
  );
}

function MyAssignments({ items, loading }: { items: TeacherAssignment[] | undefined; loading: boolean }) {
  const T = useTerms();
  if (loading) return <Skeleton className="h-16 w-full" />;
  if (!items || items.length === 0) {
    return <p className="text-xs text-slate-400">{tr('No {sections} assigned yet.', { sections: T.sections })}</p>;
  }
  // Group subjects under each class-section.
  const groups = new Map<string, { label: string; subjects: string[] }>();
  for (const a of items) {
    const g = groups.get(a.sectionId) ?? { label: `${a.classRoomName} ${T.sectionLabel(a.sectionName)}`, subjects: [] };
    if (!g.subjects.includes(a.subjectName)) g.subjects.push(a.subjectName);
    groups.set(a.sectionId, g);
  }
  return (
    <ul className="cd-stagger space-y-2.5">
      {[...groups.entries()].map(([id, g]) => (
        <li key={id}>
          <p className="text-[13px] font-semibold text-slate-800 dark:text-slate-100">{g.label}</p>
          <div className="mt-1 flex flex-wrap gap-1.5">
            {g.subjects.map((s) => <Badge key={s} tone="neutral">{s}</Badge>)}
          </div>
        </li>
      ))}
    </ul>
  );
}

function QuickAction({ to, icon, label }: { to: string; icon: ReactNode; label: string }) {
  return (
    <Link
      to={to}
      className="cd-spotlight group flex items-center gap-2 rounded-xl border border-line bg-surface px-3 py-2.5 text-[12.5px] font-semibold text-slate-700 transition-colors duration-150 hover:border-indigo-200 hover:bg-indigo-50/40 hover:text-indigo-700 dark:text-slate-200 dark:hover:border-indigo-500/30 dark:hover:bg-indigo-500/[0.06] dark:hover:text-indigo-200"
    >
      <span className="shrink-0 text-slate-400 transition-[color,scale,rotate] duration-200 ease-spring group-hover:-rotate-6 group-hover:scale-110 group-hover:text-indigo-500 dark:group-hover:text-indigo-300">
        {icon}
      </span>
      <span className="min-w-0 flex-1 leading-snug">{label}</span>
      <ArrowRight className="h-3.5 w-3.5 shrink-0 -translate-x-1 text-indigo-400 opacity-0 transition-[opacity,translate] duration-200 ease-premium group-hover:translate-x-0 group-hover:opacity-100" />
    </Link>
  );
}

function TeacherSkeleton() {
  return (
    <div className="space-y-5" aria-busy="true" aria-label={tr('Loading dashboard')}>
      <div className="grid grid-cols-1 gap-4 @md:grid-cols-2 @3xl:grid-cols-4">
        {Array.from({ length: 4 }).map((_, i) => (
          <Card key={i} className="p-4">
            <Skeleton className="h-3.5 w-24" />
            <Skeleton className="mt-4 h-7 w-12" />
            <Skeleton className="mt-4 h-3 w-36" />
          </Card>
        ))}
      </div>
      <Card className="p-5">
        <Skeleton className="h-4 w-40" />
        <Skeleton className="mt-4 h-14 w-full" />
        <Skeleton className="mt-2 h-14 w-full" />
      </Card>
    </div>
  );
}
