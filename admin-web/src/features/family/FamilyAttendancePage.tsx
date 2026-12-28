import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { AlertTriangle, BookOpen, CalendarCheck2, CalendarDays, ChevronLeft, ChevronRight, ListChecks, QrCode, UserCheck } from 'lucide-react';
import { useAuth, useTerms } from '../../app/providers';
import { Badge, Button, Card, CardHeader, EmptyState, ErrorState, IconButton, PageHeader, Skeleton } from '../../components/ui';
import { fmtDate, localDateInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle, staggerDelay } from '../../lib/motion';
import { NoChildLinked, useChildSwitch, useFamily, useFamilyQuery } from './family';
import {
  ATTENDANCE_DOT, ATTENDANCE_TONE, attendanceLabel, classLine, dayShort, errorText, firstName, PercentRing, pct, ProgressBar,
} from './familyParts';
import type { AttendanceEntry, AttendanceStatus, AttendanceSummary } from './familyTypes';

/** "2026-12" for a "2026-12-20" date or a Date. */
const monthKeyOf = (d: string | Date) =>
  typeof d === 'string' ? d.slice(0, 7) : `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`;

function shiftMonth(key: string, by: number): string {
  const [y, m] = key.split('-').map(Number);
  return monthKeyOf(new Date(y, m - 1 + by, 1));
}

function monthLabel(key: string): string {
  const [y, m] = key.split('-').map(Number);
  return new Date(y, m - 1, 1).toLocaleDateString(localeTag(), { month: 'long', year: 'numeric' });
}

/** When a day has several entries (period-wise marking), show the one that needs the most attention. */
const PRIORITY: AttendanceStatus[] = ['Absent', 'Late', 'Leave', 'Present'];
function worst(entries: AttendanceEntry[]): AttendanceStatus {
  return PRIORITY.find((p) => entries.some((e) => e.status === p)) ?? 'Present';
}

interface Counts { present: number; late: number; absent: number; leave: number; total: number; percent: number }
function countOf(entries: AttendanceEntry[]): Counts {
  const present = entries.filter((e) => e.status === 'Present').length;
  const late = entries.filter((e) => e.status === 'Late').length;
  const absent = entries.filter((e) => e.status === 'Absent').length;
  const leave = entries.filter((e) => e.status === 'Leave').length;
  const total = entries.length;
  return { present, late, absent, leave, total, percent: total ? Math.round(((present + late) * 1000) / total) / 10 : 0 };
}

function countsLine(c: { present: number; late: number; absent: number; leave: number }) {
  return tr('{present} present · {late} late · {absent} absent · {leave} on leave', c);
}

function entryWhat(e: AttendanceEntry): string {
  if (e.subjectName) return e.subjectName;
  return e.mode === 'Daily' ? tr('Whole day') : tr('Period-wise');
}

export function FamilyAttendancePage() {
  const f = useFamily();
  const T = useTerms();
  const attQ = useFamilyQuery<AttendanceSummary>('attendance', '/attendance/my-summary', (id) => `/parent/children/${id}/attendance`);
  const sw = useChildSwitch(attQ);
  const childName = f.activeChild ? firstName(f.activeChild.fullName) : '';
  const who = f.isParent && f.activeChild ? classLine(T, f.activeChild.classRoomName, f.activeChild.sectionName) : '';

  const header = (
    <PageHeader
      eyebrow={f.isParent && f.activeChild ? `${f.activeChild.fullName}${who ? ` · ${who}` : ''}` : undefined}
      title={tr('Attendance')}
      subtitle={
        f.isParent
          ? tr('{name}’s attendance for this {academicYear}, day by day.', { name: childName, academicYear: T.academicYear })
          : tr('Your attendance for this {academicYear}, day by day.', { academicYear: T.academicYear })
      }
    />
  );

  if (f.noChild) {
    return (
      <div>
        {header}
        <NoChildLinked />
      </div>
    );
  }

  return (
    <div>
      {header}
      {attQ.isError ? (
        <ErrorState message={errorText(attQ.error)} onRetry={() => attQ.refetch()} />
      ) : !attQ.data ? (
        <AttendanceSkeleton />
      ) : attQ.data.totalCount === 0 ? (
        <EmptyState
          icon={<UserCheck className="h-5 w-5" />}
          title={tr('No attendance marked yet')}
          description={
            f.isParent
              ? tr('{name}’s attendance will appear here once the {teacher} starts marking it.', { name: childName, teacher: T.teacher })
              : tr('Your attendance will appear here once your {teacher} starts marking it.', { teacher: T.teacher })
          }
        />
      ) : (
        // Keyed by the child shown: switching child resets the month and brings the records in again.
        <div key={sw.key} className={sw.className} aria-busy={sw.busy || undefined}>
          <AttendanceContent data={attQ.data} childName={f.isParent ? childName : null} />
        </div>
      )}
    </div>
  );
}

/* -------------------------------------------------------------------------- */

function AttendanceContent({ data, childName }: { data: AttendanceSummary; childName: string | null }) {
  const navigate = useNavigate();
  const f = useFamily();
  const { access } = useAuth();
  const threshold = pct(data.thresholdPercent);
  const attended = data.presentCount + data.lateCount;
  // Classes in a row needed to climb back to the required level.
  const needed =
    data.isLowAttendance && data.thresholdPercent < 100
      ? Math.max(1, Math.ceil((data.thresholdPercent * data.totalCount - 100 * attended) / (100 - data.thresholdPercent)))
      : 0;

  return (
    <div className="cd-stagger space-y-5">
      {data.isLowAttendance && (
        <div role="status" className="flex flex-col gap-3 rounded-2xl border border-rose-200/80 bg-rose-50/70 p-4 text-rose-900 @2xl:flex-row @2xl:items-center dark:border-rose-500/20 dark:bg-rose-500/[0.07] dark:text-rose-200">
          <div className="flex min-w-0 flex-1 items-start gap-3">
            <span className="cd-pop flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-rose-100 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300" style={delayStyle(160)}>
              <AlertTriangle className="h-4 w-4" />
            </span>
            <div className="min-w-0 flex-1 text-[13px] leading-relaxed">
              <p className="font-semibold">
                {childName
                  ? tr('{name}’s attendance is {pct}, below the required {threshold}.', { name: childName, pct: pct(data.percentage), threshold })
                  : tr('Your attendance is {pct}, below the required {threshold}.', { pct: pct(data.percentage), threshold })}
              </p>
              <p className="mt-0.5 opacity-90">
                {needed === 1
                  ? tr('Being present for the next class will bring it back to {threshold}.', { threshold })
                  : tr('Being present for the next {n} classes in a row will bring it back to {threshold}.', { n: needed, threshold })}{' '}
                {childName && access.hasModule('LEAVES') ? tr('For planned absences, apply for leave in advance.') : ''}
              </p>
            </div>
          </div>
          {f.isParent && access.hasModule('LEAVES') && (
            <div className="shrink-0 pl-11 @2xl:pl-0">
              <Button size="sm" variant="secondary" onClick={() => navigate('/me/leaves?apply=1')}>
                <CalendarCheck2 className="h-3.5 w-3.5" /> {tr('Apply for leave')}
              </Button>
            </div>
          )}
        </div>
      )}

      <div className="grid grid-cols-1 gap-4 @4xl:grid-cols-5">
        <SummaryCard data={data} />
        <MonthCalendar entries={data.calendar} />
      </div>

      <div className="grid grid-cols-1 gap-4 @4xl:grid-cols-2">
        <MonthByMonth entries={data.calendar} threshold={data.thresholdPercent} />
        <SubjectWise data={data} />
      </div>
    </div>
  );
}

/* ---------------------------------------------------------------- Summary */

function SummaryCard({ data }: { data: AttendanceSummary }) {
  const f = useFamily();
  const T = useTerms();
  const counts: { status: AttendanceStatus; n: number }[] = [
    { status: 'Present', n: data.presentCount },
    { status: 'Late', n: data.lateCount },
    { status: 'Absent', n: data.absentCount },
    { status: 'Leave', n: data.leaveCount },
  ];
  return (
    <Card className="p-5 @4xl:col-span-2">
      <CardHeader title={tr('Overall attendance')} icon={<UserCheck className="h-4 w-4" />} />
      <div className="flex items-center gap-5">
        <PercentRing value={data.percentage} low={data.isLowAttendance} size={112} />
        <div className="min-w-0 space-y-1.5">
          <Badge tone={data.isLowAttendance ? 'danger' : 'success'} dot>
            {data.isLowAttendance ? tr('Below the required level') : tr('On track')}
          </Badge>
          <p className="text-[13px] text-slate-600 dark:text-slate-300">
            {tr('Required: at least {threshold}', { threshold: pct(data.thresholdPercent) })}
          </p>
          <p className="text-xs text-slate-500 dark:text-slate-400">
            {data.totalCount === 1 ? tr('Based on 1 marked record') : tr('Based on {n} marked records', { n: data.totalCount })}
          </p>
        </div>
      </div>

      <dl className="cd-stagger mt-5 grid grid-cols-2 gap-2">
        {counts.map((c) => (
          <div key={c.status} className="rounded-xl border border-line bg-surface-2 px-3 py-2.5">
            <dt className="flex items-center gap-1.5 text-[11.5px] font-medium text-slate-500 dark:text-slate-400">
              <span className={`h-2 w-2 rounded-full ${ATTENDANCE_DOT[c.status]}`} aria-hidden="true" />
              {attendanceLabel(c.status)}
            </dt>
            <dd className="mt-0.5 font-display text-xl font-extrabold tabular-nums text-slate-900 dark:text-white">
              <AnimatedNumber value={c.n} />
            </dd>
          </div>
        ))}
      </dl>
      <p className="mt-3 text-[11.5px] leading-relaxed text-slate-500 dark:text-slate-400">{tr('Arriving late still counts as attended.')}</p>

      {f.isStudent && !f.isParent && (
        <p className="mt-3 flex items-start gap-2 rounded-xl bg-indigo-50/70 px-3 py-2.5 text-[12px] leading-relaxed text-indigo-800 dark:bg-indigo-500/[0.08] dark:text-indigo-200">
          <QrCode className="mt-0.5 h-3.5 w-3.5 shrink-0" />
          {tr('When your {teacher} shows a QR code in class, scan it in the ClassDesk app to mark yourself present.', { teacher: T.teacher })}
        </p>
      )}
    </Card>
  );
}

/* ---------------------------------------------------------------- Month calendar */

function MonthCalendar({ entries }: { entries: AttendanceEntry[] }) {
  const todayKey = monthKeyOf(new Date());
  const firstKey = entries.length ? entries.reduce((m, e) => (e.date < m ? e.date : m), entries[0].date).slice(0, 7) : todayKey;
  const lastRecordKey = entries.length ? entries.reduce((m, e) => (e.date > m ? e.date : m), entries[0].date).slice(0, 7) : todayKey;
  const lastKey = lastRecordKey > todayKey ? lastRecordKey : todayKey;
  const [month, setMonth] = useState(() => (entries.some((e) => e.date.startsWith(todayKey)) ? todayKey : lastRecordKey));

  const byDate = useMemo(() => {
    const map = new Map<string, AttendanceEntry[]>();
    for (const e of entries) map.set(e.date, [...(map.get(e.date) ?? []), e]);
    return map;
  }, [entries]);

  const [y, m] = month.split('-').map(Number);
  const daysInMonth = new Date(y, m, 0).getDate();
  const lead = (new Date(y, m - 1, 1).getDay() + 6) % 7; // Monday first
  const todayIso = localDateInput();
  const monthEntries = entries.filter((e) => e.date.startsWith(month)).sort((a, b) => b.date.localeCompare(a.date));
  const monthCounts = countOf(monthEntries);

  const cellTone: Record<AttendanceStatus, string> = {
    Present: 'bg-emerald-50 text-emerald-800 ring-emerald-500/25 dark:bg-emerald-500/12 dark:text-emerald-200 dark:ring-emerald-400/25',
    Late: 'bg-amber-50 text-amber-800 ring-amber-500/30 dark:bg-amber-500/12 dark:text-amber-200 dark:ring-amber-400/25',
    Absent: 'bg-rose-50 text-rose-800 ring-rose-500/30 dark:bg-rose-500/12 dark:text-rose-200 dark:ring-rose-400/25',
    Leave: 'bg-sky-50 text-sky-800 ring-sky-500/25 dark:bg-sky-500/12 dark:text-sky-200 dark:ring-sky-400/25',
  };

  return (
    <Card className="p-5 @4xl:col-span-3">
      <CardHeader
        title={monthLabel(month)}
        subtitle={monthCounts.total > 0 ? `${pct(monthCounts.percent)} · ${countsLine(monthCounts)}` : tr('Nothing marked this month')}
        icon={<CalendarDays className="h-4 w-4" />}
        action={
          <div className="flex items-center gap-0.5">
            <IconButton label={tr('Previous month')} onClick={() => setMonth(shiftMonth(month, -1))} disabled={month <= firstKey} className="disabled:cursor-not-allowed disabled:opacity-40">
              <ChevronLeft className="h-4 w-4" />
            </IconButton>
            <IconButton label={tr('Next month')} onClick={() => setMonth(shiftMonth(month, 1))} disabled={month >= lastKey} className="disabled:cursor-not-allowed disabled:opacity-40">
              <ChevronRight className="h-4 w-4" />
            </IconButton>
          </div>
        }
      />

      <div className="grid grid-cols-1 gap-5 @2xl:grid-cols-[minmax(0,1fr)_minmax(0,15rem)]">
        <div>
          <div className="grid grid-cols-7 gap-1 text-center" aria-hidden="true">
            {(['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'] as const).map((d) => (
              <div key={d} className="pb-1 text-[10.5px] font-semibold text-slate-400">{dayShort(d)}</div>
            ))}
          </div>
          {/* Days pop in quickly one after another (again when the month changes — cells are keyed by date). */}
          <div className="grid grid-cols-7 gap-1">
            {Array.from({ length: lead }).map((_, i) => <div key={`lead-${i}`} />)}
            {Array.from({ length: daysInMonth }).map((_, i) => {
              const day = i + 1;
              const iso = `${month}-${String(day).padStart(2, '0')}`;
              const list = byDate.get(iso) ?? [];
              const status = list.length ? worst(list) : null;
              const isToday = iso === todayIso;
              const future = iso > todayIso;
              const label = status
                ? `${fmtDate(iso)}: ${[...new Set(list.map((e) => attendanceLabel(e.status)))].join(', ')}`
                : fmtDate(iso);
              return (
                <div
                  key={iso}
                  title={label}
                  className={`cd-pop relative flex aspect-square min-h-8 items-center justify-center rounded-lg text-[12.5px] font-semibold tabular-nums ring-1 ring-inset transition-shadow duration-150 ${
                    status ? `${cellTone[status]} hover:shadow-sm` : future ? 'text-slate-300 ring-transparent dark:text-slate-600' : 'text-slate-500 ring-transparent dark:text-slate-400'
                  } ${isToday ? 'outline-2 outline-offset-1 outline-indigo-500 dark:outline-indigo-400' : ''}`}
                  style={delayStyle(staggerDelay(lead + i, 10, 60, 40))}
                >
                  <span aria-hidden="true">{day}</span>
                  <span className="sr-only">{label}</span>
                  {list.length > 1 && (
                    <span className="absolute bottom-0.5 right-1 text-[8.5px] font-bold opacity-70" aria-hidden="true">×{list.length}</span>
                  )}
                </div>
              );
            })}
          </div>
          <ul className="mt-4 flex flex-wrap gap-x-4 gap-y-1.5 text-[11.5px] text-slate-500 dark:text-slate-400">
            {(['Present', 'Late', 'Absent', 'Leave'] as const).map((s) => (
              <li key={s} className="flex items-center gap-1.5">
                <span className={`h-2.5 w-2.5 rounded-[3px] ${ATTENDANCE_DOT[s]}`} aria-hidden="true" />
                {attendanceLabel(s)}
              </li>
            ))}
          </ul>
        </div>

        <div className="min-w-0 @2xl:border-l @2xl:border-line @2xl:pl-5">
          <h3 className="mb-2 flex items-center gap-1.5 text-[12.5px] font-semibold text-slate-700 dark:text-slate-200">
            <ListChecks className="h-3.5 w-3.5 text-slate-400" /> {tr('Records this month')}
          </h3>
          {monthEntries.length === 0 ? (
            <p className="rounded-xl border border-dashed border-line bg-surface-2 px-3 py-6 text-center text-xs text-slate-400">{tr('Nothing marked this month')}</p>
          ) : (
            <ul key={month} className="cd-stagger max-h-[19rem] divide-y divide-line overflow-y-auto pr-1" style={{ ['--cd-step' as string]: '30ms' }}>
              {monthEntries.map((e, i) => (
                <li key={`${e.date}-${i}`} className="flex items-center gap-2 py-2">
                  <div className="min-w-0 flex-1">
                    <p className="text-[12.5px] font-semibold tabular-nums text-slate-800 dark:text-slate-100">
                      {new Date(`${e.date}T00:00:00`).toLocaleDateString(localeTag(), { weekday: 'short', day: 'numeric', month: 'short' })}
                    </p>
                    <p className="truncate text-[11.5px] text-slate-500 dark:text-slate-400">{entryWhat(e)}</p>
                  </div>
                  <Badge tone={ATTENDANCE_TONE[e.status] ?? 'neutral'}>{attendanceLabel(e.status)}</Badge>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </Card>
  );
}

/* ---------------------------------------------------------------- Month by month */

function MonthByMonth({ entries, threshold }: { entries: AttendanceEntry[]; threshold: number }) {
  const months = useMemo(() => {
    const groups = new Map<string, AttendanceEntry[]>();
    for (const e of entries) {
      const k = monthKeyOf(e.date);
      groups.set(k, [...(groups.get(k) ?? []), e]);
    }
    return [...groups.entries()].sort((a, b) => b[0].localeCompare(a[0])).map(([k, list]) => ({ key: k, ...countOf(list) }));
  }, [entries]);

  return (
    <Card className="p-5">
      <CardHeader title={tr('Month by month')} icon={<CalendarDays className="h-4 w-4" />} />
      <ul className="cd-stagger space-y-3.5">
        {months.map((mo, i) => {
          const low = mo.percent < threshold;
          return (
            <li key={mo.key}>
              <div className="mb-1.5 flex items-baseline justify-between gap-3">
                <span className="text-[13px] font-semibold text-slate-800 dark:text-slate-100">{monthLabel(mo.key)}</span>
                <span className={`text-[13px] font-bold tabular-nums ${low ? 'text-rose-600 dark:text-rose-400' : 'text-slate-900 dark:text-white'}`}>{pct(mo.percent)}</span>
              </div>
              <ProgressBar value={mo.percent} tone={low ? 'rose' : 'emerald'} thin label={monthLabel(mo.key)} delay={staggerDelay(i, 60, 220)} />
              <p className="mt-1.5 text-[11.5px] text-slate-500 dark:text-slate-400">{countsLine(mo)}</p>
            </li>
          );
        })}
      </ul>
    </Card>
  );
}

/* ---------------------------------------------------------------- Subject-wise */

function SubjectWise({ data }: { data: AttendanceSummary }) {
  return (
    <Card className="p-5">
      <CardHeader title={tr('Subject-wise attendance')} icon={<BookOpen className="h-4 w-4" />} />
      {data.subjectBreakdown.length === 0 ? (
        <p className="rounded-xl border border-dashed border-line bg-surface-2 px-4 py-8 text-center text-xs leading-relaxed text-slate-500 dark:text-slate-400">
          {tr('Attendance is taken once a day, so there is no subject-wise break-up.')}
        </p>
      ) : (
        <ul className="cd-stagger space-y-3.5">
          {data.subjectBreakdown.map((s, i) => {
            const low = s.percentage < data.thresholdPercent;
            return (
              <li key={s.subjectId}>
                <div className="mb-1.5 flex items-baseline justify-between gap-3">
                  <span className="truncate text-[13px] font-semibold text-slate-800 dark:text-slate-100">{s.subjectName}</span>
                  <span className={`text-[13px] font-bold tabular-nums ${low ? 'text-rose-600 dark:text-rose-400' : 'text-slate-900 dark:text-white'}`}>{pct(s.percentage)}</span>
                </div>
                <ProgressBar value={s.percentage} tone={low ? 'rose' : 'emerald'} thin label={s.subjectName} delay={staggerDelay(i, 60, 220)} />
                <p className="mt-1.5 text-[11.5px] text-slate-500 dark:text-slate-400">{countsLine(s)}</p>
              </li>
            );
          })}
        </ul>
      )}
    </Card>
  );
}

/* ---------------------------------------------------------------- Loading */

function AttendanceSkeleton() {
  return (
    <div className="grid grid-cols-1 gap-4 @4xl:grid-cols-5" aria-busy="true">
      <Card className="p-5 @4xl:col-span-2">
        <Skeleton className="h-4 w-36" />
        <div className="mt-5 flex items-center gap-5">
          <Skeleton className="h-28 w-28 rounded-full" />
          <div className="flex-1 space-y-2">
            <Skeleton className="h-5 w-24 rounded-full" />
            <Skeleton className="h-3.5 w-40" />
          </div>
        </div>
        <div className="mt-5 grid grid-cols-2 gap-2">
          {Array.from({ length: 4 }).map((_, i) => <Skeleton key={i} className="h-16 rounded-xl" />)}
        </div>
      </Card>
      <Card className="p-5 @4xl:col-span-3">
        <Skeleton className="h-4 w-40" />
        <Skeleton className="mt-5 h-64 w-full rounded-xl" />
      </Card>
    </div>
  );
}
