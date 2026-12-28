import type { ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  AlertTriangle, ArrowRight, ArrowUpRight, Award, Bell, BookMarked, CalendarCheck2, CalendarDays, CheckCircle2, Clock3,
  Laptop, Megaphone, PenSquare, PlayCircle, UserCheck, Users, Wallet,
} from 'lucide-react';
import { useAuth, useTerms } from '../../app/providers';
import { Avatar, Badge, Button, Card, CardHeader, EmptyState, ErrorState, Skeleton, type BadgeTone } from '../../components/ui';
import { fmtDate, fmtDateTime, fmtMoney } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { AnimatedMoney, AnimatedNumber, Aurora, delayStyle, Stagger, staggerDelay } from '../../lib/motion';
import type { Terms } from '../../lib/terms';
import { NoChildLinked, useChildSwitch, useFamily, useFamilyQuery, type ParentChild } from './family';
import {
  classLine, dayLabel, errorText, firstName, greeting, known, LivePill, PeriodList, pct, ProgressBar, slotStates, SoftEmpty,
  todayWeekDay, useNow,
} from './familyParts';
import type { FamilyExamSummary, FamilyHome, FamilySlot, ParentChildHome, StudentHomeSummary } from './familyTypes';

const LINK_CLS =
  'group/link inline-flex items-center gap-1 text-xs font-semibold text-slate-500 transition-colors hover:text-indigo-600 dark:text-slate-400 dark:hover:text-indigo-400';
const LINK_ARROW = 'h-3.5 w-3.5 transition-transform duration-200 ease-premium group-hover/link:translate-x-0.5';

export function FamilyHomePage() {
  const f = useFamily();
  const homeQ = useFamilyQuery<FamilyHome>(
    'home',
    '/mobile/home?activeRole=STUDENT',
    (id) => `/mobile/home?activeRole=PARENT&childStudentId=${id}`,
  );
  const sw = useChildSwitch(homeQ);

  if (f.noChild) {
    return (
      <div className="space-y-5">
        <Greeting />
        <NoChildLinked />
      </div>
    );
  }
  if (homeQ.isError) {
    return (
      <div className="space-y-5">
        <Greeting />
        <ErrorState message={errorText(homeQ.error)} onRetry={() => homeQ.refetch()} />
      </div>
    );
  }
  if (!homeQ.data) return <HomeSkeleton />;
  // Keyed by the child shown: when a parent switches child, the page rises in again with that child's records.
  return <HomeContent key={sw.key} home={homeQ.data} busy={sw.busy} switchClass={sw.className} />;
}

/* -------------------------------------------------------------------------- */

function HomeContent({ home, busy, switchClass }: { home: FamilyHome; busy: boolean; switchClass: string }) {
  const f = useFamily();
  const T = useTerms();
  const navigate = useNavigate();
  // Features switched off for the institute are left out of the home page.
  const { access } = useAuth();

  const summary: StudentHomeSummary | ParentChildHome | null = f.isParent ? home.parent?.selectedChild ?? null : home.student;
  const student = f.isParent ? null : home.student;
  const child = f.isParent ? home.parent?.selectedChild ?? null : null;

  if (!summary) {
    return (
      <div className="space-y-5">
        <Greeting yearName={home.academicYearName} />
        <EmptyState
          icon={<CalendarDays className="h-5 w-5" />}
          title={tr('Nothing to show yet')}
          description={tr('Your {institute} has not started the current {academicYear} yet. Records will appear here once it begins.', {
            institute: T.institute,
            academicYear: T.academicYear,
          })}
        />
      </div>
    );
  }

  const notEnrolled = !known(summary.classRoomName);
  const name = firstName(summary.fullName);
  const timetableOn = access.hasModule('TIMETABLE');
  // Beside today's classes: upcoming exams for students, the children for parents.
  const side = student
    ? access.hasModule('EXAMS') ? <UpcomingExams exams={student.nextExams} /> : null
    : <ChildrenCard children={home.parent?.children ?? []} />;

  return (
    <div className={`space-y-5 ${switchClass}`} aria-busy={busy || undefined}>
      <Greeting
        yearName={home.academicYearName}
        summary={summary}
        actions={
          <>
            {home.unreadNoticesCount > 0 && access.hasModule('NOTICES') && (
              <Button variant="soft" size="sm" onClick={() => navigate('/me/notices')}>
                <Bell className="h-3.5 w-3.5" />
                {home.unreadNoticesCount === 1 ? tr('1 new notice') : tr('{n} new notices', { n: home.unreadNoticesCount })}
              </Button>
            )}
            {access.hasModule('LEAVES') && (
              <Button variant="secondary" size="sm" onClick={() => navigate('/me/leaves?apply=1')}>
                <CalendarCheck2 className="h-3.5 w-3.5" />
                {f.isParent ? tr('Apply for leave for {name}', { name }) : tr('Apply for leave')}
              </Button>
            )}
          </>
        }
      />

      {notEnrolled && (
        <Notice tone="warning">
          {f.isParent
            ? tr('{name} is not added to a {cls} for this {academicYear} yet. Please contact the {institute} office.', {
                name, cls: T.cls, academicYear: T.academicYear, institute: T.institute,
              })
            : tr('You are not added to a {cls} for this {academicYear} yet. Please contact your {institute} office.', {
                cls: T.cls, academicYear: T.academicYear, institute: T.institute,
              })}
        </Notice>
      )}

      {summary.isLowAttendance && access.hasModule('ATTENDANCE') && (
        <Notice
          tone="danger"
          action={
            <Link to="/me/attendance" className={LINK_CLS}>
              {tr('View attendance')} <ArrowRight className={LINK_ARROW} />
            </Link>
          }
        >
          {f.isParent
            ? tr('{name}’s attendance is {pct}, below the required level. Please make sure {name} attends classes regularly.', { name, pct: pct(summary.attendancePercent) })
            : tr('Your attendance is {pct}, below the required level. Try not to miss any more classes.', { pct: pct(summary.attendancePercent) })}
        </Notice>
      )}

      <Kpis home={home} summary={summary} />

      {(timetableOn || side) && (
        <div className={`grid grid-cols-1 gap-4 ${timetableOn ? (side ? '@4xl:grid-cols-3' : '') : '@4xl:grid-cols-2'}`}>
          {timetableOn && <TodayClasses slots={summary.todayClasses} childName={child ? name : null} T={T} wide={Boolean(side)} />}
          {side}
        </div>
      )}

      <QuickLinks unread={home.unreadNoticesCount} />
    </div>
  );
}

/* ---------------------------------------------------------------- Greeting */

function Greeting({
  yearName,
  summary,
  actions,
}: {
  yearName?: string | null;
  summary?: StudentHomeSummary | ParentChildHome;
  actions?: ReactNode;
}) {
  const { user } = useAuth();
  const f = useFamily();
  const T = useTerms();
  const now = new Date();
  const todayText = now.toLocaleDateString(localeTag(), { weekday: 'long', day: 'numeric', month: 'long' });
  const who = firstName(f.isParent ? user?.fullName : summary?.fullName ?? user?.fullName);

  return (
    <Card className="relative isolate overflow-hidden p-5 @2xl:p-7">
      {/* Slowly drifting glows behind the greeting (still when the device asks for less motion). */}
      <Aurora
        className="-z-10 opacity-90 dark:opacity-100"
        colors={['rgb(90 112 245 / 0.22)', 'rgb(125 104 240 / 0.17)', 'rgb(16 185 129 / 0.12)']}
      />
      <div className="pointer-events-none absolute inset-x-0 top-0 -z-10 h-px bg-linear-to-r from-transparent via-indigo-500/30 to-transparent dark:via-indigo-300/25" aria-hidden="true" />
      <div className="relative flex flex-col gap-5 @3xl:flex-row @3xl:items-end @3xl:justify-between">
        <div className="min-w-0">
          <p className="flex flex-wrap items-center gap-x-1.5 gap-y-0.5 text-xs font-semibold text-indigo-600 dark:text-indigo-400">
            <CalendarDays className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
            <span>{todayText}</span>
            {yearName && (
              <span className="font-medium text-slate-500 dark:text-slate-400">
                <span aria-hidden="true">· </span>
                {T.AcademicYear} {yearName}
              </span>
            )}
          </p>
          <h1 className="mt-2 font-display text-[27px] font-extrabold leading-[1.15] tracking-[-0.035em] text-slate-900 @2xl:text-[31px] dark:text-white">
            {greeting(now)}
            {who && (
              <>
                ,{' '}
                <span className="bg-linear-to-br from-indigo-700 via-indigo-600 to-violet-600 bg-clip-text pr-[0.12em] font-serif text-[1.18em] font-normal italic tracking-[-0.01em] text-transparent dark:from-indigo-200 dark:via-indigo-300 dark:to-violet-300">
                  {who}
                </span>
              </>
            )}
          </h1>

          {summary && !f.isParent && known(summary.classRoomName) && (
            <div className="mt-3 flex flex-wrap items-center gap-1.5">
              <Badge tone="brand">{summary.classRoomName}</Badge>
              {known(summary.sectionName) && <Badge tone="brand">{T.sectionLabel(summary.sectionName)}</Badge>}
              {known(summary.rollNumber) && <Badge tone="neutral">{tr('Roll no. {n}', { n: summary.rollNumber })}</Badge>}
            </div>
          )}
          {summary && !f.isParent && !known(summary.classRoomName) && (
            <p className="mt-1.5 text-[13.5px] text-slate-500 dark:text-slate-400">{tr('Here’s your day at a glance.')}</p>
          )}

          {summary && f.isParent && (
            <div
              key={summary.studentId}
              className="cd-fade mt-3.5 inline-flex max-w-full items-center gap-3 rounded-xl border border-line bg-surface/75 py-2 pl-2 pr-4 shadow-xs backdrop-blur-sm"
            >
              <Avatar name={summary.fullName} size="md" tone="emerald" />
              <div className="min-w-0">
                <p className="text-[11px] font-medium text-slate-500 dark:text-slate-400">{tr('Showing records for')}</p>
                <p className="truncate text-[14px] font-bold text-slate-900 dark:text-white">{summary.fullName}</p>
                {classLine(T, summary.classRoomName, summary.sectionName, summary.rollNumber) && (
                  <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                    {classLine(T, summary.classRoomName, summary.sectionName, summary.rollNumber)}
                  </p>
                )}
              </div>
            </div>
          )}
          {!summary && <p className="mt-1.5 text-[13.5px] text-slate-500 dark:text-slate-400">{tr('Here’s your day at a glance.')}</p>}
        </div>
        {actions && <div className="flex shrink-0 flex-wrap items-center gap-2">{actions}</div>}
      </div>
    </Card>
  );
}

function Notice({ tone, children, action }: { tone: 'warning' | 'danger'; children: ReactNode; action?: ReactNode }) {
  const cls =
    tone === 'danger'
      ? 'border-rose-200/80 bg-rose-50/70 text-rose-900 dark:border-rose-500/20 dark:bg-rose-500/[0.07] dark:text-rose-200'
      : 'border-amber-200/80 bg-amber-50/70 text-amber-900 dark:border-amber-500/20 dark:bg-amber-500/[0.07] dark:text-amber-200';
  const icon =
    tone === 'danger'
      ? 'bg-rose-100 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300'
      : 'bg-amber-100 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300';
  return (
    <div role="status" className={`flex flex-col gap-3 rounded-2xl border p-4 text-[13px] leading-relaxed @2xl:flex-row @2xl:items-center ${cls}`}>
      <div className="flex min-w-0 flex-1 items-start gap-3">
        <span className={`cd-pop flex h-8 w-8 shrink-0 items-center justify-center rounded-lg ${icon}`} style={delayStyle(160)}>
          <AlertTriangle className="h-4 w-4" />
        </span>
        <p className="min-w-0 flex-1 pt-1.5 font-medium">{children}</p>
      </div>
      {action && <div className="shrink-0 pl-11 @2xl:pl-0">{action}</div>}
    </div>
  );
}

/* ---------------------------------------------------------------- KPIs */

/** Tailwind needs whole class names in the source, so the column counts are spelled out. */
const FAMILY_KPI_COLS = ['', 'grid-cols-1', 'grid-cols-2', 'grid-cols-2 @3xl:grid-cols-3', 'grid-cols-2 @3xl:grid-cols-4'];

function Kpis({ home, summary }: { home: FamilyHome; summary: StudentHomeSummary | ParentChildHome }) {
  const f = useFamily();
  const { access } = useAuth();
  const attEmpty = summary.attendancePercent === 0 && !summary.isLowAttendance;
  const latest = 'latestResultPercent' in summary ? summary.latestResultPercent : null;

  // Only the cards of features switched on for the institute.
  const show = {
    attendance: access.hasModule('ATTENDANCE'),
    homework: access.hasModule('HOMEWORK'),
    result: f.isParent && access.hasModule('MARKS'),
    fees: access.hasModule('FEES'),
    notices: !f.isParent && access.hasModule('NOTICES'),
  };
  const count = Object.values(show).filter(Boolean).length;
  if (count === 0) return null;
  // Bars fill in just after their card has risen in (by the card's place in the row).
  const barDelay = (card: keyof typeof show) => {
    const order = (Object.keys(show) as (keyof typeof show)[]).filter((k) => show[k]);
    return staggerDelay(order.indexOf(card), 60, 260);
  };

  return (
    <Stagger className={`grid gap-3 @md:gap-4 ${FAMILY_KPI_COLS[count]}`}>
      {show.attendance && (
        <KpiCard
          to="/me/attendance"
          label={tr('Attendance')}
          value={attEmpty ? '—' : <AnimatedNumber value={summary.attendancePercent} format={pct} />}
          icon={<UserCheck className="h-4 w-4" />}
          tone={summary.isLowAttendance ? 'rose' : 'emerald'}
          progress={attEmpty ? undefined : summary.attendancePercent}
          barDelay={barDelay('attendance')}
          meta={attEmpty ? tr('Not marked yet') : summary.isLowAttendance ? tr('Below the required level') : tr('On track')}
          metaTone={attEmpty ? 'neutral' : summary.isLowAttendance ? 'negative' : 'positive'}
        />
      )}
      {show.homework && (
        <KpiCard
          to="/me/homework"
          label={tr('Pending homework')}
          value={<AnimatedNumber value={summary.pendingHomeworkCount} />}
          icon={<PenSquare className="h-4 w-4" />}
          tone="amber"
          meta={summary.pendingHomeworkCount === 0 ? tr('All caught up') : tr('Not submitted yet')}
          metaTone={summary.pendingHomeworkCount === 0 ? 'positive' : 'warning'}
        />
      )}
      {show.result && (
        <KpiCard
          to="/me/results"
          label={tr('Latest result')}
          value={latest === null ? '—' : <AnimatedNumber value={latest} format={pct} />}
          icon={<Award className="h-4 w-4" />}
          tone="violet"
          progress={latest === null ? undefined : latest}
          barDelay={barDelay('result')}
          meta={latest === null ? tr('No results yet') : tr('Overall score in the latest exam')}
        />
      )}
      {show.fees && (
        <KpiCard
          to="/me/fees"
          label={tr('Fees due')}
          value={<AnimatedMoney minor={summary.pendingFeesMinor} />}
          icon={<Wallet className="h-4 w-4" />}
          tone={summary.overdueFeesMinor > 0 ? 'rose' : 'brand'}
          meta={
            summary.overdueFeesMinor > 0
              ? tr('{amount} overdue', { amount: fmtMoney(summary.overdueFeesMinor) })
              : summary.pendingFeesMinor > 0 && summary.nextFeeDueDate
                ? tr('Next due on {date}', { date: fmtDate(summary.nextFeeDueDate) })
                : tr('All fees paid')
          }
          metaTone={summary.overdueFeesMinor > 0 ? 'negative' : summary.pendingFeesMinor > 0 ? 'neutral' : 'positive'}
        />
      )}
      {show.notices && (
        <KpiCard
          to="/me/notices"
          label={tr('New notices')}
          value={<AnimatedNumber value={home.unreadNoticesCount} />}
          icon={<Megaphone className="h-4 w-4" />}
          tone="sky"
          meta={home.unreadNoticesCount === 0 ? tr('All read') : tr('Waiting for you to read')}
          metaTone={home.unreadNoticesCount === 0 ? 'positive' : 'neutral'}
        />
      )}
    </Stagger>
  );
}

const KPI_TONES = {
  brand: { chip: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300', bar: 'brand' as const },
  emerald: { chip: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300', bar: 'emerald' as const },
  violet: { chip: 'bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300', bar: 'brand' as const },
  amber: { chip: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300', bar: 'amber' as const },
  rose: { chip: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300', bar: 'rose' as const },
  sky: { chip: 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300', bar: 'sky' as const },
};

const META_TONES = {
  neutral: { cls: 'text-slate-500 dark:text-slate-400', icon: null },
  positive: { cls: 'text-slate-500 dark:text-slate-400', icon: <CheckCircle2 className="h-3.5 w-3.5 shrink-0 text-emerald-500" /> },
  warning: { cls: 'font-medium text-amber-700 dark:text-amber-400', icon: <Clock3 className="h-3.5 w-3.5 shrink-0" /> },
  negative: { cls: 'font-semibold text-rose-600 dark:text-rose-400', icon: <AlertTriangle className="h-3.5 w-3.5 shrink-0" /> },
};

/** Icon chips nudge on hover (scale + slight tilt, with a tiny spring). */
const CHIP_MOTION = 'transition-transform duration-200 ease-spring group-hover:-rotate-6 group-hover:scale-110';

function KpiCard({
  to, label, value, meta, icon, tone, progress, barDelay, metaTone = 'neutral',
}: {
  to: string;
  label: string;
  value: ReactNode;
  meta: string;
  icon: ReactNode;
  tone: keyof typeof KPI_TONES;
  progress?: number;
  barDelay?: number;
  metaTone?: keyof typeof META_TONES;
}) {
  const t = KPI_TONES[tone];
  const m = META_TONES[metaTone];
  return (
    <Link to={to} className="group block rounded-2xl focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30">
      <Card interactive className="cd-spotlight flex h-full flex-col p-4">
        <div className="flex items-start justify-between gap-2">
          <span className="line-clamp-2 min-w-0 pt-1 text-[12.5px] font-medium leading-snug text-slate-500 dark:text-slate-400">{label}</span>
          <span className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg ${t.chip} ${CHIP_MOTION}`}>{icon}</span>
        </div>
        <p className="mt-2 truncate font-display text-[24px] font-extrabold leading-tight tracking-[-0.025em] tabular-nums text-slate-900 dark:text-white">{value}</p>
        <div className="mt-auto pt-3">
          {progress !== undefined ? <ProgressBar value={progress} tone={t.bar} thin label={label} delay={barDelay} /> : <div className="h-1.5" />}
          <p className={`mt-2.5 flex items-start gap-1.5 text-xs leading-snug ${m.cls}`}>
            {m.icon && <span className="mt-px">{m.icon}</span>}
            <span className="line-clamp-2 min-w-0">{meta}</span>
            <ArrowUpRight className="ml-auto h-3.5 w-3.5 shrink-0 text-transparent transition-[color,translate] duration-200 ease-premium group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-slate-400" />
          </p>
        </div>
      </Card>
    </Link>
  );
}

/* ---------------------------------------------------------------- Today's classes */

/** @param wide spans two of three columns, leaving room for a card beside it. */
function TodayClasses({ slots, childName, T, wide = true }: { slots: FamilySlot[]; childName: string | null; T: Terms; wide?: boolean }) {
  const now = useNow();
  const sorted = [...slots].sort((a, b) => a.startTime.localeCompare(b.startTime));
  const states = slotStates(sorted, now);
  const cancelledCount = sorted.filter((s) => s.isCancelled).length;
  // "All over" needs at least one class that actually took place; cancelled ones don't count either way.
  const allOver =
    sorted.some((s) => states.get(s.id) === 'past') &&
    sorted.every((s) => states.get(s.id) === 'past' || states.get(s.id) === 'cancelled');

  return (
    <Card className={`p-5 ${wide ? '@4xl:col-span-2' : ''}`}>
      <CardHeader
        title={childName ? tr('{name}’s classes today', { name: childName }) : tr('Today’s classes')}
        subtitle={
          sorted.length === 0
            ? dayLabel(todayWeekDay(now))
            : `${dayLabel(todayWeekDay(now))} · ${sorted.length === 1 ? tr('1 period') : tr('{n} periods', { n: sorted.length })}${
                cancelledCount > 0 ? ` · ${tr('{n} cancelled', { n: cancelledCount })}` : ''
              }`
        }
        icon={<CalendarDays className="h-4 w-4" />}
        action={
          <Link to="/me/timetable" className={LINK_CLS}>
            {tr('Full timetable')} <ArrowRight className={LINK_ARROW} />
          </Link>
        }
      />
      {sorted.length === 0 ? (
        <SoftEmpty
          icon={<CalendarDays className="h-[18px] w-[18px]" />}
          title={tr('No classes today')}
          text={childName ? tr('{name} has no periods scheduled today.', { name: childName }) : tr('A good day to finish homework or revise from study material.')}
        />
      ) : (
        <>
          <PeriodList slots={sorted} states={states} now={now} T={T} />
          {allOver && (
            <p className="cd-fade mt-3 flex items-center justify-center gap-1.5 text-xs text-slate-400" style={delayStyle(300)}>
              <CheckCircle2 className="h-3.5 w-3.5 text-emerald-500/80" aria-hidden="true" />
              {tr('All of today’s classes are over.')}
            </p>
          )}
        </>
      )}
    </Card>
  );
}

/* ---------------------------------------------------------------- Exams (students) */

function examBadge(ex: FamilyExamSummary, now: Date): { label: string; tone: BadgeTone; live: boolean } {
  switch (ex.myAttemptStatus) {
    case 'Submitted':
    case 'AutoSubmitted':
      return { label: tr('Submitted'), tone: 'success', live: false };
    case 'Graded':
      return { label: tr('Graded'), tone: 'success', live: false };
    case 'InProgress':
      return { label: tr('In progress'), tone: 'warning', live: true };
  }
  const start = new Date(ex.startsAtUtc).getTime();
  const end = new Date(ex.endsAtUtc).getTime();
  const t = now.getTime();
  if (t >= start && t <= end) return { label: tr('Live now'), tone: 'success', live: true };
  return { label: tr('Upcoming'), tone: 'neutral', live: false };
}

function UpcomingExams({ exams }: { exams: FamilyExamSummary[] }) {
  const now = useNow();
  return (
    <Card className="p-5">
      <CardHeader
        title={tr('Online exams')}
        icon={<Laptop className="h-4 w-4" />}
        action={
          <Link to="/me/exams" className={LINK_CLS}>
            {tr('View all')} <ArrowRight className={LINK_ARROW} />
          </Link>
        }
      />
      {exams.length === 0 ? (
        <SoftEmpty compact icon={<Laptop className="h-[18px] w-[18px]" />} text={tr('No online exams coming up. You will see them here as soon as they are published.')} />
      ) : (
        <ul className="cd-stagger -mx-2 space-y-1">
          {exams.map((ex) => {
            const b = examBadge(ex, now);
            return (
              <li key={ex.id}>
                <Link
                  to="/me/exams"
                  className="group flex items-start gap-3 rounded-xl px-2 py-2.5 transition-colors duration-150 hover:bg-slate-50 dark:hover:bg-white/[0.03]"
                >
                  <span
                    className={`mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl transition-transform duration-200 ease-spring group-hover:scale-105 ${
                      b.live
                        ? 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300'
                        : 'bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300'
                    }`}
                  >
                    {b.live ? <PlayCircle className="h-4 w-4" /> : <Clock3 className="h-4 w-4" />}
                  </span>
                  <div className="min-w-0 flex-1">
                    <div className="flex items-start justify-between gap-2">
                      <p className="min-w-0 text-[13.5px] font-semibold leading-snug text-slate-900 dark:text-white">{ex.title}</p>
                      {b.live ? <LivePill tone={b.tone}>{b.label}</LivePill> : <Badge tone={b.tone}>{b.label}</Badge>}
                    </div>
                    <p className="mt-0.5 truncate text-xs text-slate-500 dark:text-slate-400">
                      {tr('{subject} · {minutes} min · {marks} marks', {
                        subject: ex.subjectName,
                        minutes: ex.durationMinutes,
                        marks: Math.round(ex.totalMarks * 100) / 100,
                      })}
                    </p>
                    <p className="mt-0.5 text-xs tabular-nums text-slate-400">{fmtDateTime(ex.startsAtUtc)}</p>
                  </div>
                </Link>
              </li>
            );
          })}
        </ul>
      )}
    </Card>
  );
}

/* ---------------------------------------------------------------- Children (parents) */

function ChildrenCard({ children }: { children: ParentChild[] }) {
  const f = useFamily();
  const T = useTerms();
  return (
    <Card className="p-5">
      <CardHeader
        title={children.length === 1 ? tr('Your child') : tr('Your children')}
        subtitle={children.length > 1 ? tr('Choose whose records to see') : undefined}
        icon={<Users className="h-4 w-4" />}
      />
      <ul className="cd-stagger space-y-2">
        {children.map((c) => {
          const active = c.studentId === f.activeChild?.studentId;
          return (
            <li
              key={c.studentId}
              className={`flex items-center gap-3 rounded-xl border p-2.5 transition-[background-color,border-color,box-shadow] duration-200 ${
                active
                  ? 'border-indigo-200 bg-indigo-50/60 shadow-[0_1px_2px_rgb(68_83_226/0.06)] dark:border-indigo-400/25 dark:bg-indigo-500/[0.07] dark:shadow-none'
                  : 'border-line hover:border-line-strong'
              }`}
            >
              <Avatar name={c.fullName} size="md" tone={active ? 'emerald' : 'indigo'} />
              <div className="min-w-0 flex-1">
                <p className="truncate text-[13.5px] font-semibold text-slate-900 dark:text-white">{c.fullName}</p>
                <p className="truncate text-xs text-slate-500 dark:text-slate-400">{classLine(T, c.classRoomName, c.sectionName) || c.admissionNumber}</p>
              </div>
              {active ? (
                <span key="viewing" className="cd-pop inline-flex">
                  <Badge tone="brand" dot>{tr('Viewing')}</Badge>
                </span>
              ) : (
                <Button size="xs" variant="secondary" onClick={() => f.setActiveChildId(c.studentId)}>
                  {tr('View')}
                </Button>
              )}
            </li>
          );
        })}
      </ul>
    </Card>
  );
}

/* ---------------------------------------------------------------- Quick links */

function QuickLinks({ unread }: { unread: number }) {
  const { access } = useAuth();
  const links = [
    { to: '/me/timetable', label: tr('Timetable'), icon: <CalendarDays className="h-[18px] w-[18px]" />, tone: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300' },
    { to: '/me/attendance', label: tr('Attendance'), icon: <UserCheck className="h-[18px] w-[18px]" />, tone: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300' },
    { to: '/me/homework', label: tr('Homework'), icon: <PenSquare className="h-[18px] w-[18px]" />, tone: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300' },
    { to: '/materials', label: tr('Study Material'), icon: <BookMarked className="h-[18px] w-[18px]" />, tone: 'bg-teal-50 text-teal-600 dark:bg-teal-500/15 dark:text-teal-300' },
    { to: '/me/exams', label: tr('Online Exams'), icon: <Laptop className="h-[18px] w-[18px]" />, tone: 'bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300' },
    { to: '/me/results', label: tr('Results'), icon: <Award className="h-[18px] w-[18px]" />, tone: 'bg-fuchsia-50 text-fuchsia-600 dark:bg-fuchsia-500/15 dark:text-fuchsia-300' },
    { to: '/me/notices', label: tr('Notices'), icon: <Megaphone className="h-[18px] w-[18px]" />, tone: 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300', badge: unread },
    { to: '/me/fees', label: tr('Fees'), icon: <Wallet className="h-[18px] w-[18px]" />, tone: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300' },
    { to: '/me/leaves', label: tr('Leave Requests'), icon: <CalendarCheck2 className="h-[18px] w-[18px]" />, tone: 'bg-slate-100 text-slate-600 dark:bg-white/[0.06] dark:text-slate-300' },
  ].filter((l) => access.canOpen(l.to));

  return (
    <section aria-labelledby="family-quick-links">
      <h2 id="family-quick-links" className="mb-3 font-display text-[15px] font-bold text-slate-900 dark:text-white">{tr('Go to')}</h2>
      <Stagger step={40} className="grid grid-cols-2 gap-3 @md:grid-cols-3 @3xl:grid-cols-[repeat(auto-fill,minmax(11rem,1fr))]">
        {links.map((l) => (
          <Link key={l.to} to={l.to} className="group block rounded-2xl focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30">
            <Card interactive className="cd-spotlight flex h-full items-center gap-3 p-3">
              <span className={`relative flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${l.tone} ${CHIP_MOTION}`}>
                {l.icon}
                {l.badge ? (
                  <span className="cd-pop absolute -right-1.5 -top-1.5 flex h-[18px] min-w-[18px] items-center justify-center rounded-full bg-rose-500 px-1 text-[10px] font-bold text-white ring-2 ring-white dark:ring-slate-900" style={delayStyle(420)}>
                    {l.badge > 9 ? '9+' : l.badge}
                  </span>
                ) : null}
              </span>
              <span className="min-w-0 flex-1 text-[13px] font-semibold leading-snug text-slate-800 dark:text-slate-100">{l.label}</span>
              <ArrowRight
                className="h-3.5 w-3.5 shrink-0 -translate-x-1 text-slate-300 opacity-0 transition-[opacity,translate] duration-200 ease-premium group-hover:translate-x-0 group-hover:opacity-100 dark:text-slate-500"
                aria-hidden="true"
              />
            </Card>
          </Link>
        ))}
      </Stagger>
    </section>
  );
}

/* ---------------------------------------------------------------- Loading */

function HomeSkeleton() {
  return (
    <div className="space-y-5" aria-busy="true" aria-label={tr('Loading…')}>
      <Card className="p-6">
        <Skeleton className="h-3 w-48" />
        <Skeleton className="mt-3 h-7 w-72" />
        <Skeleton className="mt-3 h-5 w-56" />
      </Card>
      <div className="grid grid-cols-2 gap-3 @md:gap-4 @3xl:grid-cols-4">
        {Array.from({ length: 4 }).map((_, i) => (
          <Card key={i} className="p-4">
            <div className="flex items-center justify-between">
              <Skeleton className="h-3.5 w-24" />
              <Skeleton className="h-7 w-7 rounded-lg" />
            </div>
            <Skeleton className="mt-3 h-7 w-20" />
            <Skeleton className="mt-4 h-1.5 w-full rounded-full" />
            <Skeleton className="mt-3 h-3 w-32" />
          </Card>
        ))}
      </div>
      <div className="grid grid-cols-1 gap-4 @4xl:grid-cols-3">
        <Card className="p-5 @4xl:col-span-2">
          <Skeleton className="h-4 w-40" />
          <div className="mt-5 space-y-3">
            {Array.from({ length: 3 }).map((_, i) => <Skeleton key={i} className="h-12 w-full rounded-xl" />)}
          </div>
        </Card>
        <Card className="p-5">
          <Skeleton className="h-4 w-32" />
          <Skeleton className="mt-5 h-16 w-full rounded-xl" />
          <Skeleton className="mt-3 h-16 w-full rounded-xl" />
        </Card>
      </div>
    </div>
  );
}
