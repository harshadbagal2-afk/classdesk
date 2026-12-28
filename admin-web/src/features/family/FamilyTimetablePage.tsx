import { useMemo, useState } from 'react';
import { CalendarDays } from 'lucide-react';
import { useTerms } from '../../app/providers';
import { Badge, Card, CardHeader, EmptyState, ErrorState, PageHeader, SegmentedControl, Skeleton } from '../../components/ui';
import { fmtDayMonth, localDateInput } from '../../lib/format';
import { tr } from '../../lib/i18n';
import type { Terms } from '../../lib/terms';
import { NoChildLinked, useChildSwitch, useFamily, useFamilyQuery } from './family';
import { delayStyle } from '../../lib/motion';
import {
  classLine, dayLabel, dayShort, errorText, firstName, fmtTime, known, LivePill, minutesOf, PeriodList, PeriodListSkeleton,
  periodProgress, SCHOOL_DAYS, slotStates, SoftEmpty, subjectTone, todayWeekDay, useNow, type SlotState,
} from './familyParts';
import type { FamilySlot, WeekDay } from './familyTypes';

type View = 'day' | 'week';

const byTime = (a: FamilySlot, b: FamilySlot) => minutesOf(a.startTime) - minutesOf(b.startTime) || a.periodNumber - b.periodNumber;

export function FamilyTimetablePage() {
  const f = useFamily();
  const T = useTerms();
  const now = useNow();
  const today = todayWeekDay(now);
  const [todayIso] = useState(() => localDateInput());

  // Passing today's date makes the server fill in substitute teachers and cancelled periods for the coming
  // 7 days, each on its own weekday (`occursOn` says which date).
  const slotsQ = useFamilyQuery<FamilySlot[]>(
    'timetable',
    `/timetable/my?date=${todayIso}`,
    (id) => `/parent/children/${id}/timetable?date=${todayIso}`,
  );
  const sw = useChildSwitch(slotsQ);
  const slots = useMemo(() => slotsQ.data ?? [], [slotsQ.data]);

  const days: WeekDay[] = useMemo(
    () => (slots.some((s) => s.dayOfWeek === 'Sunday') ? [...SCHOOL_DAYS, 'Sunday'] : [...SCHOOL_DAYS]),
    [slots],
  );

  const [view, setView] = useState<View>(() =>
    typeof window !== 'undefined' && window.matchMedia('(min-width: 1100px)').matches ? 'week' : 'day',
  );
  const [picked, setPicked] = useState<WeekDay | null>(null);
  const selected: WeekDay = picked ?? (days.includes(today) ? today : 'Monday');

  const childName = f.activeChild ? firstName(f.activeChild.fullName) : '';
  const who = f.isParent && f.activeChild ? classLine(T, f.activeChild.classRoomName, f.activeChild.sectionName) : '';

  const header = (
    <PageHeader
      eyebrow={f.isParent && f.activeChild ? `${f.activeChild.fullName}${who ? ` · ${who}` : ''}` : undefined}
      title={tr('Timetable')}
      subtitle={
        f.isParent
          ? tr('{name}’s classes for the week. Today and the current period are highlighted.', { name: childName })
          : tr('Your classes for the week. Today and the current period are highlighted.')
      }
      actions={
        slots.length > 0 && (
          <SegmentedControl<View>
            ariaLabel={tr('View')}
            options={[
              { value: 'day', label: tr('Day') },
              { value: 'week', label: tr('Week') },
            ]}
            value={view}
            onChange={setView}
          />
        )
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
      {slotsQ.isError ? (
        <ErrorState message={errorText(slotsQ.error)} onRetry={() => slotsQ.refetch()} />
      ) : !slotsQ.data ? (
        <Card className="p-5">
          <Skeleton className="mb-5 h-9 w-full max-w-md rounded-xl" />
          <PeriodListSkeleton />
        </Card>
      ) : slots.length === 0 ? (
        <EmptyState
          icon={<CalendarDays className="h-5 w-5" />}
          title={tr('Timetable not added yet')}
          description={tr('Your {institute} has not added the timetable for this {section} yet. Please check again later.', {
            institute: T.institute,
            section: T.section,
          })}
        />
      ) : (
        // Keyed by child and view: switching either brings the timetable in again.
        <div key={`${sw.key}-${view}`} className={sw.className} aria-busy={sw.busy || undefined}>
          {view === 'week' ? (
            <WeekGrid slots={slots} days={days} today={today} now={now} T={T} />
          ) : (
            <DayView slots={slots} days={days} selected={selected} onSelect={setPicked} today={today} now={now} T={T} />
          )}
        </div>
      )}
    </div>
  );
}

/* ---------------------------------------------------------------- Day view */

function DayView({
  slots, days, selected, onSelect, today, now, T,
}: {
  slots: FamilySlot[];
  days: WeekDay[];
  selected: WeekDay;
  onSelect: (d: WeekDay) => void;
  today: WeekDay;
  now: Date;
  T: Terms;
}) {
  const daySlots = slots.filter((s) => s.dayOfWeek === selected).sort(byTime);
  const isToday = selected === today;
  const states = isToday ? slotStates(daySlots, now) : undefined;
  const span = daySlots.length > 0 ? `${fmtTime(daySlots[0].startTime)} – ${fmtTime(daySlots[daySlots.length - 1].endTime)}` : '';

  return (
    <div className="space-y-4">
      <div role="tablist" aria-label={tr('Day')} className="-mx-1 -mt-2 flex gap-1.5 overflow-x-auto px-1 pb-1 pt-2.5">
        {days.map((d) => {
          const count = slots.filter((s) => s.dayOfWeek === d).length;
          const active = d === selected;
          return (
            <button
              key={d}
              type="button"
              role="tab"
              aria-selected={active}
              onClick={() => onSelect(d)}
              className={`relative flex min-w-[4.25rem] shrink-0 cursor-pointer flex-col items-center rounded-xl border px-3 py-2 transition-[background-color,border-color,color,box-shadow,translate,scale] duration-200 ease-premium active:scale-[0.97] ${
                active
                  ? 'border-indigo-500 bg-linear-to-b from-indigo-500 to-indigo-600 text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.18),0_6px_14px_-6px_rgb(68_83_226/0.55)] dark:border-indigo-400 dark:from-indigo-500 dark:to-indigo-600'
                  : 'border-line bg-surface text-slate-600 hover:-translate-y-px hover:border-line-strong hover:text-slate-900 hover:shadow-sm dark:text-slate-300 dark:hover:text-white'
              }`}
            >
              <span className="text-[13px] font-semibold">{dayShort(d)}</span>
              <span className={`text-[11px] tabular-nums ${active ? 'text-indigo-100' : 'text-slate-400'}`}>
                {count === 1 ? tr('1 period') : tr('{n} periods', { n: count })}
              </span>
              {d === today && (
                <span
                  className={`absolute -top-2 left-1/2 -translate-x-1/2 rounded-full px-1.5 text-[9.5px] font-bold uppercase leading-4 tracking-wide ${
                    active ? 'bg-white text-indigo-700' : 'bg-indigo-600 text-white dark:bg-indigo-500'
                  }`}
                >
                  {tr('Today')}
                </span>
              )}
            </button>
          );
        })}
      </div>

      {/* Keyed by day: picking another day brings its periods in again, one after another. */}
      <Card key={selected} className="p-5">
        <CardHeader
          title={
            <span className="flex flex-wrap items-center gap-2">
              {dayLabel(selected)}
              {isToday && <Badge tone="brand">{tr('Today')}</Badge>}
            </span>
          }
          subtitle={daySlots.length > 0 ? `${daySlots.length === 1 ? tr('1 period') : tr('{n} periods', { n: daySlots.length })} · ${span}` : undefined}
          icon={<CalendarDays className="h-4 w-4" />}
        />
        {daySlots.length === 0 ? (
          <SoftEmpty icon={<CalendarDays className="h-[18px] w-[18px]" />} text={tr('No classes on {day}.', { day: dayLabel(selected) })} />
        ) : (
          <PeriodList slots={daySlots} states={states} now={isToday ? now : undefined} T={T} />
        )}
      </Card>
    </div>
  );
}

/* ---------------------------------------------------------------- Week grid */

function WeekGrid({ slots, days, today, now, T }: { slots: FamilySlot[]; days: WeekDay[]; today: WeekDay; now: Date; T: Terms }) {
  const periods = [...new Set(slots.map((s) => s.periodNumber))].sort((a, b) => a - b);
  const todayStates = slotStates(slots.filter((s) => s.dayOfWeek === today), now);

  // Most periods start at the same time every day — show that time once in the row header.
  const rowTime = (p: number) => {
    const counts = new Map<string, number>();
    for (const s of slots.filter((x) => x.periodNumber === p)) {
      const k = `${s.startTime}|${s.endTime}`;
      counts.set(k, (counts.get(k) ?? 0) + 1);
    }
    const best = [...counts.entries()].sort((a, b) => b[1] - a[1])[0]?.[0];
    return best ? best.split('|') : null;
  };

  return (
    <Card className="overflow-hidden">
      <div className="overflow-x-auto">
        <table className="w-full min-w-[760px] table-fixed border-collapse text-left">
          <caption className="sr-only">{tr('Timetable')}</caption>
          <thead>
            <tr className="border-b border-line bg-surface-2">
              <th scope="col" className="w-[7.5rem] px-4 py-3 align-top text-[11.5px] font-semibold text-slate-500 dark:text-slate-400">{tr('Period')}</th>
              {days.map((d) => (
                <th
                  key={d}
                  scope="col"
                  aria-current={d === today ? 'date' : undefined}
                  className={`px-2 py-3 align-top text-[12.5px] font-semibold ${
                    d === today ? 'bg-indigo-50/80 text-indigo-700 dark:bg-indigo-500/[0.08] dark:text-indigo-300' : 'text-slate-700 dark:text-slate-200'
                  }`}
                >
                  <span className="flex flex-col items-start gap-1">
                    <span className="truncate">{dayLabel(d)}</span>
                    {d === today && (
                      <span className="rounded-full bg-indigo-600 px-1.5 text-[9.5px] font-bold leading-4 text-white dark:bg-indigo-500">{tr('Today')}</span>
                    )}
                  </span>
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="cd-stagger divide-y divide-line" style={{ ['--cd-step' as string]: '40ms' }}>
            {periods.map((p) => {
              const time = rowTime(p);
              return (
                <tr key={p}>
                  <th scope="row" className="px-4 py-2.5 align-top">
                    <div className="text-[13px] font-semibold text-slate-900 dark:text-white">{tr('Period {n}', { n: p })}</div>
                    {time && (
                      <div className="mt-0.5 text-[11px] font-normal tabular-nums text-slate-400">
                        <span className="whitespace-nowrap">{fmtTime(time[0])}</span> – <span className="whitespace-nowrap">{fmtTime(time[1])}</span>
                      </div>
                    )}
                  </th>
                  {days.map((d) => {
                    const cell = slots.filter((s) => s.dayOfWeek === d && s.periodNumber === p).sort(byTime);
                    return (
                      <td key={d} className={`px-1.5 py-1.5 align-top ${d === today ? 'bg-indigo-50/40 dark:bg-indigo-500/[0.04]' : ''}`}>
                        {cell.length === 0 ? (
                          <div className="flex h-full min-h-[3.5rem] items-center justify-center text-xs text-slate-300 dark:text-slate-600">
                            <span aria-hidden="true">—</span>
                            <span className="sr-only">{tr('No class')}</span>
                          </div>
                        ) : (
                          <div className="space-y-1">
                            {cell.map((s) => (
                              <WeekCell key={s.id} slot={s} state={d === today ? todayStates.get(s.id) : undefined} now={now} rowTime={time} T={T} />
                            ))}
                          </div>
                        )}
                      </td>
                    );
                  })}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </Card>
  );
}

function WeekCell({
  slot: s, state, now, rowTime, T,
}: { slot: FamilySlot; state?: SlotState; now: Date; rowTime: string[] | null; T: Terms }) {
  const tone = subjectTone(s.subjectId);
  const cancelled = s.isCancelled === true;
  const teacher = !cancelled && s.isSubstituted && s.substituteTeacherName ? s.substituteTeacherName : s.teacherName;
  const differentTime = !rowTime || rowTime[0] !== s.startTime || rowTime[1] !== s.endTime;
  const progress = state === 'now' && !cancelled ? periodProgress(s, now) : null;
  const when = s.occursOn ? fmtDayMonth(s.occursOn) : '';
  return (
    <div
      aria-current={state === 'now' && !cancelled ? 'time' : undefined}
      title={
        cancelled
          ? s.cancelReason
            ? tr('Cancelled on {date}. Reason: {reason}', { date: when, reason: s.cancelReason })
            : tr('Cancelled on {date}', { date: when })
          : undefined
      }
      className={`relative overflow-hidden rounded-lg px-2.5 py-2 ring-1 ring-inset transition-shadow duration-200 hover:shadow-sm ${
        cancelled ? 'bg-rose-50/70 ring-rose-500/20 dark:bg-rose-500/[0.07] dark:ring-rose-400/20' : tone.cell
      } ${state === 'past' ? 'opacity-60' : ''} ${
        state === 'now' && !cancelled ? 'outline-2 outline-offset-1 outline-indigo-500 dark:outline-indigo-400' : ''
      }`}
    >
      <div className="flex items-start justify-between gap-1">
        <span
          className={`min-w-0 truncate text-[12.5px] font-semibold ${
            cancelled ? 'text-slate-500 line-through decoration-rose-400/70 dark:text-slate-400' : 'text-slate-900 dark:text-white'
          }`}
          title={s.subjectName}
        >
          {s.subjectName}
        </span>
        {state === 'now' && !cancelled && <LivePill className="shrink-0">{tr('Now')}</LivePill>}
      </div>
      {progress && (
        // How far the period has got: a hairline along the bottom of the cell.
        <span className="pointer-events-none absolute inset-x-0 bottom-0 h-0.5 bg-indigo-500/10 dark:bg-indigo-400/15" aria-hidden="true">
          <span
            className="cd-bar-grow block h-full bg-linear-to-r from-indigo-400 to-indigo-600 transition-[width] duration-1000 ease-linear dark:from-indigo-400 dark:to-indigo-300"
            style={delayStyle(400, { width: `${progress.percent}%` })}
          />
        </span>
      )}
      <div className="mt-0.5 truncate text-[11px] text-slate-600 dark:text-slate-300" title={teacher}>{teacher}</div>
      {(known(s.room) || differentTime) && (
        <div className="mt-0.5 truncate text-[10.5px] text-slate-500 dark:text-slate-400">
          {differentTime && `${fmtTime(s.startTime)} – ${fmtTime(s.endTime)}`}
          {differentTime && known(s.room) && ' · '}
          {known(s.room) && tr('Room {room}', { room: s.room })}
        </div>
      )}
      {cancelled && (
        <div className="mt-1 flex flex-wrap items-center gap-1 overflow-hidden">
          <Badge tone="danger">{tr('Cancelled')}</Badge>
          {when && <span className="text-[10.5px] tabular-nums text-rose-700/80 dark:text-rose-300/80">{when}</span>}
        </div>
      )}
      {!cancelled && s.isSubstituted && (
        <div className="mt-1 overflow-hidden">
          <Badge tone="warning">{tr('Substitute {teacher}', { teacher: T.teacher })}</Badge>
        </div>
      )}
    </div>
  );
}
