import { useEffect, useId, useMemo, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarDays, CalendarX2, Plus, RotateCcw, Trash2, UserCheck } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Badge, Button, Card, CardHeader, EmptyState, Field, IconButton, Input, Modal, PageHeader, SegmentedControl, Select, Skeleton, Spinner,
  Switch, Tabs,
} from '../../components/ui';
import { apiRequest, ApiClientError } from '../../lib/api';
import { fmtDayMonth, localDateInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import type {
  ClassRoom, FreeTeacher, PagedResult, Subject, TeacherListItem, TimetableSlot, TimetableSubstitution,
} from '../../types/api';

// English day names are the values the API sends and expects — only the labels below are translated.
const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'] as const;

/** Full weekday name in the current language ("Monday" → "सोमवार"). Unknown values are shown as-is. */
function dayLabel(day: string): string {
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

/** Short weekday label for column headers ("Monday" → "Mon"). */
function dayShortLabel(day: string): string {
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

type ViewMode = 'class' | 'teacher' | 'changes';

/** "08:30:00" → minutes since midnight. */
function toMinutes(time: string): number {
  const [h, m] = time.split(':').map(Number);
  return (h || 0) * 60 + (m || 0);
}

/** Minutes since midnight → "08:30" (for time inputs). */
function toHhMm(minutes: number): string {
  const m = Math.max(0, Math.min(minutes, 23 * 60 + 59));
  return `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`;
}

/** "23:30" → "11:30 pm" in the chosen language — the way the time box shows it. */
function clockLabel(time: string): string {
  const [h = 0, m = 0] = time.split(':').map(Number);
  return new Date(2000, 0, 1, h, m).toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

/** Classes don't run late at night, so a time like 11:30 pm is almost always a mix-up of AM and PM. */
function isNightTime(time: string): boolean {
  const h = Number(time.split(':')[0]);
  return h >= 21 || h < 5;
}

interface Clock {
  /** English weekday, as the API sends it ("Monday"). */
  day: string;
  minutes: number;
}

/** Today's weekday and the time of day, moving on every 30 seconds so "now" stays right while the page is open. */
function useClock(): Clock {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = window.setInterval(() => setNow(new Date()), 30_000);
    return () => window.clearInterval(id);
  }, []);
  return {
    day: now.toLocaleDateString('en-US', { weekday: 'long' }),
    minutes: now.getHours() * 60 + now.getMinutes() + now.getSeconds() / 60,
  };
}

/** How far through the period we are (0–100) when the slot is happening right now, else null. */
function liveProgress(slot: TimetableSlot, clock: Clock): number | null {
  if (String(slot.dayOfWeek) !== clock.day) return null;
  const start = toMinutes(slot.startTime);
  const end = toMinutes(slot.endTime);
  if (end <= start || clock.minutes < start || clock.minutes >= end) return null;
  return ((clock.minutes - start) / (end - start)) * 100;
}

/** Thin line along the bottom of the current period showing how much of it has passed. */
function PeriodProgress({ pct }: { pct: number }) {
  return (
    <div aria-hidden="true" className="absolute inset-x-0 bottom-0 h-[2px] bg-indigo-500/10 dark:bg-indigo-400/10">
      <div
        className="cd-bar-grow h-full rounded-r-full bg-linear-to-r from-indigo-500 to-violet-500 transition-[width] duration-700 ease-out dark:from-indigo-400 dark:to-violet-400"
        style={{ width: `${Math.min(100, Math.max(0, pct))}%` }}
      />
    </div>
  );
}

export function TimetablePage() {
  const { isAdmin } = useAuth();
  const { selectedYearId, selectedYear } = useAcademicYear();
  const [view, setView] = useState<ViewMode>('class');
  const T = useTerms();

  return (
    <div>
      <PageHeader
        title={tr('Timetable')}
        subtitle={tr('Weekly {cls} and {teacher} schedules — clashes are blocked automatically{year}.', {
          cls: T.cls,
          teacher: T.teacher,
          year: selectedYear?.name ? ` · ${selectedYear.name}` : '',
        })}
      />

      <Tabs
        tabs={[
          { value: 'class', label: tr('{Cls} timetable', { Cls: T.Cls }) },
          { value: 'teacher', label: tr('{Teacher} schedule', { Teacher: T.Teacher }) },
          { value: 'changes', label: tr('Period changes') },
        ]}
        value={view}
        onChange={setView}
      />

      {view === 'class' && <ClassTimetableView yearId={selectedYearId} canEdit={isAdmin} />}
      {view === 'teacher' && <TeacherTimetableView yearId={selectedYearId} />}
      {view === 'changes' && <PeriodChangesView yearId={selectedYearId} canEdit={isAdmin} />}
    </div>
  );
}

function ClassTimetableView({ yearId, canEdit }: { yearId: string | null; canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const classesQ = useQuery({ queryKey: ['classes', yearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const teachersQ = useQuery({ queryKey: ['teachers-dropdown'], queryFn: () => apiRequest<PagedResult<TeacherListItem>>('/teachers?isActive=true&pageSize=100') });
  const clock = useClock();

  const allSections = (classesQ.data ?? []).flatMap((c) => c.sections);
  const [sectionId, setSectionId] = useState('');
  const activeSectionId = sectionId || allSections[0]?.id || '';
  // With today's date the server marks each period's next 7 days of substitutes and cancellations.
  const [today] = useState(() => localDateInput());

  const slotsQ = useQuery({
    queryKey: ['timetable-section', activeSectionId, yearId, 'week', today],
    queryFn: () => apiRequest<TimetableSlot[]>(`/timetable/section/${activeSectionId}?date=${today}${yearId ? `&academicYearId=${yearId}` : ''}`),
    enabled: Boolean(activeSectionId),
  });

  const [modalOpen, setModalOpen] = useState(false);
  const [slotForm, setSlotForm] = useState({
    dayOfWeek: 'Monday',
    periodNumber: 1,
    startTime: '08:30',
    endTime: '09:15',
    subjectId: '',
    teacherId: '',
    room: '101',
  });

  const createSlot = useMutation({
    mutationFn: () =>
      apiRequest('/timetable/slots', {
        method: 'POST',
        body: JSON.stringify({
          academicYearId: yearId,
          sectionId: activeSectionId,
          subjectId: slotForm.subjectId,
          teacherId: slotForm.teacherId,
          dayOfWeek: slotForm.dayOfWeek,
          periodNumber: Number(slotForm.periodNumber),
          startTime: `${slotForm.startTime}:00`,
          endTime: `${slotForm.endTime}:00`,
          room: slotForm.room || null,
        }),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['timetable-section'] });
      qc.invalidateQueries({ queryKey: ['timetable-teacher'] });
      setModalOpen(false);
      push('success', tr('Slot added & students notified.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  // Problems are shown next to the field as soon as they're typed, so nothing has to be sent to find out.
  const endTimeId = useId();
  const timesProblem = slotForm.startTime && slotForm.endTime && slotForm.endTime <= slotForm.startTime
    ? tr('Must be after the start time ({time}). Check AM and PM.', { time: clockLabel(slotForm.startTime) })
    : undefined;
  const nightHint = (time: string) => (time && isNightTime(time) ? tr('That’s at night. Check AM and PM.') : undefined);
  // Anything the server refused for a particular field, shown under that field.
  const serverFieldErrors = createSlot.error instanceof ApiClientError ? createSlot.error.fieldErrors : {};
  const editSlot = (patch: Partial<typeof slotForm>) => {
    setSlotForm((f) => ({ ...f, ...patch }));
    if (createSlot.isError) createSlot.reset();
  };
  const submitSlot = (e: FormEvent) => {
    e.preventDefault();
    if (timesProblem) {
      document.getElementById(endTimeId)?.focus();
      return;
    }
    createSlot.mutate();
  };

  /** Opens the form for an empty cell, with that period's usual times (or the times right after the period before). */
  const openAddSlot = (day?: string, period?: number) => {
    const patch: Partial<typeof slotForm> = {};
    if (day && period) {
      patch.dayOfWeek = day;
      patch.periodNumber = period;
      const same = slotsQ.data?.find((s) => s.periodNumber === period);
      const before = slotsQ.data?.find((s) => s.periodNumber === period - 1);
      if (same) {
        patch.startTime = same.startTime.slice(0, 5);
        patch.endTime = same.endTime.slice(0, 5);
      } else if (before) {
        const start = toMinutes(before.endTime);
        const length = toMinutes(before.endTime) - toMinutes(before.startTime);
        if (length > 0 && start + length < 24 * 60) {
          patch.startTime = toHhMm(start);
          patch.endTime = toHhMm(start + length);
        }
      }
    }
    setSlotForm((f) => ({ ...f, ...patch }));
    createSlot.reset();
    setModalOpen(true);
  };

  const delSlot = useMutation({
    mutationFn: (id: string) => apiRequest(`/timetable/slots/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['timetable-section'] });
      push('success', tr('Timetable slot removed.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const slots = slotsQ.data ?? [];
  const periods = Array.from(new Set([1, 2, 3, 4, 5, ...slots.map((s) => s.periodNumber)])).sort((a, b) => a - b);
  const periodTime = (p: number) => {
    const s = slots.find((x) => x.periodNumber === p);
    return s ? `${s.startTime.slice(0, 5)}–${s.endTime.slice(0, 5)}` : null;
  };

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line p-3">
        <label className="flex items-center gap-2.5">
          <span className="whitespace-nowrap pl-1 text-xs font-semibold text-slate-500 dark:text-slate-400">{T.Section}</span>
          <Select value={activeSectionId} onChange={(e) => setSectionId(e.target.value)} className="w-44">
            {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
          </Select>
        </label>
        {canEdit && (
          <Button size="sm" onClick={() => openAddSlot()}>
            <Plus className="h-4 w-4" /> {tr('Add slot')}
          </Button>
        )}
      </div>

      {slotsQ.isLoading ? (
        <Spinner />
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[780px] table-fixed border-collapse text-xs">
            <thead>
              <tr className="bg-surface-2">
                <th className="w-[92px] border-b border-line px-3 py-2.5 text-left">{tr('Period')}</th>
                {DAYS.map((day) => (
                  <th
                    key={day}
                    className={`border-b border-l border-line px-2 py-2.5 text-left ${day === clock.day ? 'text-indigo-600 dark:text-indigo-400' : ''}`}
                  >
                    <span className="inline-flex items-center gap-1.5">
                      {dayShortLabel(day)}
                      {day === clock.day && <span className="h-1.5 w-1.5 rounded-full bg-indigo-500 dark:bg-indigo-400" aria-hidden="true" />}
                    </span>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {periods.map((p) => (
                <tr key={p} className="border-b border-line last:border-b-0">
                  <td className="px-3 py-2 align-middle">
                    <div className="font-display text-[13px] font-bold text-slate-800 dark:text-slate-100">{tr('P{n}', { n: p })}</div>
                    <div className="mt-0.5 text-[10.5px] tabular-nums text-slate-400">{periodTime(p) ?? '—'}</div>
                  </td>
                  {DAYS.map((day) => {
                    const slot = slots.find((s) => String(s.dayOfWeek) === day && s.periodNumber === p);
                    const cancelled = slot?.isCancelled === true;
                    const covered = !cancelled && slot?.isSubstituted === true;
                    const live = slot && !cancelled ? liveProgress(slot, clock) : null;
                    return (
                      <td key={day} className={`border-l border-line p-1.5 align-top ${day === clock.day ? 'bg-indigo-500/[0.025] dark:bg-indigo-400/[0.03]' : ''}`}>
                        {slot ? (
                          <div
                            title={cancelled ? cancelledHint(slot) : undefined}
                            className={`group relative h-full min-h-[58px] overflow-hidden rounded-lg border px-2 py-2 transition-[background-color,border-color,box-shadow] duration-300 ${
                              cancelled
                                ? 'border-rose-200 bg-rose-50/70 dark:border-rose-400/20 dark:bg-rose-500/[0.07]'
                                : live !== null
                                  ? 'border-indigo-300 bg-indigo-50 shadow-[0_0_0_3px_rgb(90_112_245/0.12)] dark:border-indigo-400/40 dark:bg-indigo-500/[0.14]'
                                  : 'border-indigo-100 bg-indigo-50/70 dark:border-indigo-400/15 dark:bg-indigo-500/[0.08]'
                            }`}
                          >
                            <div className="flex items-start gap-1.5">
                              {live !== null && (
                                <>
                                  <span className="cd-live-dot mt-[5px] h-1.5 w-1.5 text-indigo-500 dark:text-indigo-300" aria-hidden="true" />
                                  <span className="sr-only">{tr('Now')}</span>
                                </>
                              )}
                              <div
                                className={`line-clamp-2 min-w-0 break-words text-[12px] font-semibold leading-snug ${
                                  cancelled ? 'text-slate-500 line-through decoration-rose-400/70 dark:text-slate-400' : 'text-indigo-900 dark:text-indigo-100'
                                }`}
                                title={slot.subjectName}
                              >
                                {slot.subjectName}
                              </div>
                            </div>
                            <div className="mt-0.5 truncate text-[11px] text-slate-600 dark:text-slate-300">{slot.teacherName}</div>
                            {slot.room && !cancelled && <div className="mt-0.5 truncate text-[10.5px] text-slate-400">{tr('Room {room}', { room: slot.room })}</div>}
                            {cancelled && (
                              <div className="mt-1 flex flex-wrap items-center gap-1">
                                <Badge tone="danger" className="px-1.5 text-[10px]">{tr('Cancelled')}</Badge>
                                {slot.occursOn && slot.occursOn !== today && (
                                  <span className="text-[10px] tabular-nums text-rose-700/80 dark:text-rose-300/80">{fmtDayMonth(slot.occursOn)}</span>
                                )}
                              </div>
                            )}
                            {covered && (
                              <div className="mt-1 truncate text-[10.5px] font-medium text-amber-700 dark:text-amber-300" title={coveredHint(slot)}>
                                {tr('Substitute: {name}', { name: slot.substituteTeacherName ?? '—' })}
                              </div>
                            )}
                            {canEdit && (
                              <button
                                onClick={() => delSlot.mutate(slot.id)}
                                className="absolute right-1 top-1 rounded-md bg-white/90 p-1 text-slate-400 opacity-0 shadow-sm transition hover:bg-rose-100 hover:text-rose-600 focus:opacity-100 group-hover:opacity-100 dark:bg-slate-900/90 dark:hover:bg-rose-500/15 cursor-pointer"
                                title={tr('Delete slot')}
                                aria-label={tr('Delete {subject} on {day}', { subject: slot.subjectName, day: dayLabel(day) })}
                              >
                                <Trash2 className="h-3 w-3" />
                              </button>
                            )}
                            {live !== null && <PeriodProgress pct={live} />}
                          </div>
                        ) : canEdit ? (
                          <button
                            onClick={() => openAddSlot(day, p)}
                            aria-label={tr('Add slot for {day}, period {n}', { day: dayLabel(day), n: p })}
                            className="group flex min-h-[58px] w-full items-center justify-center rounded-lg border border-dashed border-transparent text-slate-300 transition hover:border-indigo-300 hover:bg-indigo-50/50 hover:text-indigo-500 dark:text-slate-600 dark:hover:border-indigo-400/30 dark:hover:bg-indigo-500/[0.06] cursor-pointer"
                          >
                            <Plus className="h-4 w-4" />
                          </button>
                        ) : (
                          <div className="flex min-h-[58px] items-center justify-center text-slate-300 dark:text-slate-700">—</div>
                        )}
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <Modal open={modalOpen} onClose={() => setModalOpen(false)} title={tr('Add timetable slot')}
        subtitle={tr('Automatically blocks {teacher}, {section}, and room time clashes.', { teacher: T.teacher, section: T.section })}>
        <form onSubmit={submitSlot} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <Field label={tr('Day')} error={serverFieldErrors.dayOfWeek}>
              <Select value={slotForm.dayOfWeek} onChange={(e) => editSlot({ dayOfWeek: e.target.value })} aria-invalid={serverFieldErrors.dayOfWeek ? true : undefined}>
                {DAYS.map((d) => <option key={d} value={d}>{dayLabel(d)}</option>)}
              </Select>
            </Field>
            <Field label={tr('Period number')} error={serverFieldErrors.periodNumber}>
              <Input type="number" min={1} max={12} value={slotForm.periodNumber} onChange={(e) => editSlot({ periodNumber: Number(e.target.value) })} required
                aria-invalid={serverFieldErrors.periodNumber ? true : undefined} />
            </Field>
            <Field label={tr('Start time')} error={serverFieldErrors.startTime} hint={nightHint(slotForm.startTime)}>
              <Input type="time" value={slotForm.startTime} onChange={(e) => editSlot({ startTime: e.target.value })} required
                aria-invalid={serverFieldErrors.startTime ? true : undefined} />
            </Field>
            <Field label={tr('End time')} error={timesProblem ?? serverFieldErrors.endTime} hint={nightHint(slotForm.endTime)}>
              <Input id={endTimeId} type="time" value={slotForm.endTime} onChange={(e) => editSlot({ endTime: e.target.value })} required
                aria-invalid={timesProblem || serverFieldErrors.endTime ? true : undefined} />
            </Field>
            <Field label={tr('Subject')} error={serverFieldErrors.subjectId}>
              <Select value={slotForm.subjectId} onChange={(e) => editSlot({ subjectId: e.target.value })} required aria-invalid={serverFieldErrors.subjectId ? true : undefined}>
                <option value="">{tr('Select subject...')}</option>
                {(subjectsQ.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name} ({s.code})</option>)}
              </Select>
            </Field>
            <Field label={T.Teacher} error={serverFieldErrors.teacherId}>
              <Select value={slotForm.teacherId} onChange={(e) => editSlot({ teacherId: e.target.value })} required aria-invalid={serverFieldErrors.teacherId ? true : undefined}>
                <option value="">{tr('Select {teacher}...', { teacher: T.teacher })}</option>
                {(teachersQ.data?.items ?? []).map((t) => <option key={t.id} value={t.id}>{t.fullName}</option>)}
              </Select>
            </Field>
          </div>
          <Field label={tr('Room (optional)')} error={serverFieldErrors.room}>
            <Input value={slotForm.room} onChange={(e) => editSlot({ room: e.target.value })} placeholder="101" maxLength={50} aria-invalid={serverFieldErrors.room ? true : undefined} />
          </Field>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setModalOpen(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={createSlot.isPending}>{tr('Save slot')}</Button>
          </div>
        </form>
      </Modal>
    </Card>
  );
}

function TeacherTimetableView({ yearId }: { yearId: string | null }) {
  const teachersQ = useQuery({ queryKey: ['teachers-dropdown'], queryFn: () => apiRequest<PagedResult<TeacherListItem>>('/teachers?isActive=true&pageSize=100') });
  const [teacherId, setTeacherId] = useState('');
  const activeTeacherId = teacherId || teachersQ.data?.items[0]?.id || '';
  const T = useTerms();
  const clock = useClock();
  const [today] = useState(() => localDateInput());

  const slotsQ = useQuery({
    queryKey: ['timetable-teacher', activeTeacherId, yearId, 'week', today],
    queryFn: () => apiRequest<TimetableSlot[]>(`/timetable/teacher/${activeTeacherId}?date=${today}${yearId ? `&academicYearId=${yearId}` : ''}`),
    enabled: Boolean(activeTeacherId),
  });

  return (
    <Card className="overflow-hidden">
      <div className="flex items-center gap-2.5 border-b border-line p-3">
        <label className="flex items-center gap-2.5">
          <span className="whitespace-nowrap pl-1 text-xs font-semibold text-slate-500 dark:text-slate-400">{T.Teacher}</span>
          <Select value={activeTeacherId} onChange={(e) => setTeacherId(e.target.value)} className="w-64">
            {(teachersQ.data?.items ?? []).map((t) => <option key={t.id} value={t.id}>{t.fullName} ({t.employeeCode})</option>)}
          </Select>
        </label>
      </div>
      <div className="p-4">
        {slotsQ.isLoading ? <Spinner /> : (slotsQ.data?.length ?? 0) === 0 ? (
          <EmptyState
            icon={<CalendarDays className="h-5 w-5" />}
            title={tr('No periods scheduled')}
            description={tr('Add slots for this {teacher} from the {Cls} timetable tab.', { teacher: T.teacher, Cls: T.Cls })}
          />
        ) : (
          <div className="cd-stagger grid grid-cols-1 gap-3 @xl:grid-cols-2 @4xl:grid-cols-3">
            {slotsQ.data!.map((s) => {
              const cancelled = s.isCancelled === true;
              const covered = !cancelled && s.isSubstituted;
              const live = cancelled ? null : liveProgress(s, clock);
              return (
                <div
                  key={s.id}
                  className={`relative overflow-hidden rounded-xl border p-3.5 text-xs ${
                    cancelled
                      ? 'border-rose-200 bg-rose-50/60 dark:border-rose-500/25 dark:bg-rose-500/[0.07]'
                      : live !== null ? 'border-indigo-200 bg-indigo-50/60 dark:border-indigo-500/30 dark:bg-indigo-500/[0.08]' : 'border-line bg-surface-2'
                  }`}
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="flex items-center gap-1.5 font-semibold text-indigo-600 dark:text-indigo-400">
                      {live !== null && <span className="cd-live-dot h-1.5 w-1.5" aria-hidden="true" />}
                      {dayLabel(String(s.dayOfWeek))} · {tr('P{n}', { n: s.periodNumber })}
                      {live !== null && <span className="sr-only">{tr('Now')}</span>}
                    </span>
                    <span className="tabular-nums text-slate-500">{s.startTime.slice(0, 5)}–{s.endTime.slice(0, 5)}</span>
                  </div>
                  <div className={`mt-1.5 text-[13px] font-semibold ${cancelled ? 'text-slate-500 line-through decoration-rose-400/70 dark:text-slate-400' : 'text-slate-900 dark:text-white'}`}>
                    {s.subjectName}
                  </div>
                  <div className="mt-0.5 text-slate-500 dark:text-slate-400">{s.classRoomName} {s.sectionName} · {tr('Room {room}', { room: s.room ?? '—' })}</div>
                  {cancelled && (
                    <div className="mt-2 space-y-1">
                      <div className="flex flex-wrap items-center gap-1.5">
                        <Badge tone="danger">{tr('Cancelled')}</Badge>
                        {s.occursOn && <span className="tabular-nums text-rose-700/80 dark:text-rose-300/80">{fmtDayMonth(s.occursOn)}</span>}
                      </div>
                      {s.cancelReason && <div className="text-[11.5px] text-slate-600 dark:text-slate-300">{tr('Reason: {reason}', { reason: s.cancelReason })}</div>}
                    </div>
                  )}
                  {covered && (
                    <div className="mt-2 text-[11.5px] font-medium text-amber-700 dark:text-amber-300" title={coveredHint(s)}>
                      {tr('Substitute: {name}', { name: s.substituteTeacherName ?? '—' })}
                      {s.occursOn && <span className="ml-1 font-normal tabular-nums text-amber-700/80 dark:text-amber-300/80">· {fmtDayMonth(s.occursOn)}</span>}
                    </div>
                  )}
                  {live !== null && <PeriodProgress pct={live} />}
                </div>
              );
            })}
          </div>
        )}
      </div>
    </Card>
  );
}

/* ---------------------------------------------------------------- Period changes (substitutes + cancelled periods) */

type ChangeAction = 'substitute' | 'cancel';

/** "Cancelled on 29 Dec. Reason: …" — hover text for a cancelled period in the weekly views. */
function cancelledHint(slot: TimetableSlot): string {
  const when = slot.occursOn ? fmtDayMonth(slot.occursOn) : '';
  return slot.cancelReason
    ? tr('Cancelled on {date}. Reason: {reason}', { date: when, reason: slot.cancelReason })
    : tr('Cancelled on {date}', { date: when });
}

/** "Substitute on 29 Dec: Name" — hover text for a covered period in the weekly views. */
function coveredHint(slot: TimetableSlot): string {
  return tr('Substitute on {date}: {name}', { date: slot.occursOn ? fmtDayMonth(slot.occursOn) : '', name: slot.substituteTeacherName ?? '—' });
}

/**
 * What to show for a refused period change: our own wording for the refusals we know,
 * otherwise the error itself (the toast then lists the server's exact reasons — for a wrong
 * day or a date outside the academic year that includes the date, the day and the year's name).
 */
function changeError(e: unknown): unknown {
  const code = e instanceof ApiClientError ? e.errors[0]?.code : undefined;
  switch (code) {
    case 'PERIOD_DATE_PASSED': return tr('That date has already passed. You can cancel periods for today or later.');
    case 'PERIOD_ALREADY_CANCELLED': return tr('This period is already cancelled for that date.');
    case 'PERIOD_ATTENDANCE_TAKEN': return tr('Attendance has already been taken for this period, so it can’t be cancelled.');
    case 'PERIOD_CHANGED_MEANWHILE': return tr('Someone else changed this period at the same time. Please try again.');
    case 'CANCELLATION_NOT_FOUND': return tr('This period has already been restored.');
    default: return e;
  }
}

/** "Today", "Tomorrow" or "Friday, 26 Dec" for a yyyy-MM-dd date. */
function changeDateLabel(iso: string, today: string): string {
  if (iso === today) return tr('Today');
  if (iso === localDateInput(1, new Date(`${today}T12:00:00`))) return tr('Tomorrow');
  return new Date(`${iso}T00:00:00`).toLocaleDateString(localeTag(), { weekday: 'long', day: 'numeric', month: 'short' });
}

const timeRange = (start: string, end: string) => `${start.slice(0, 5)}–${end.slice(0, 5)}`;

function PeriodChangesView({ yearId, canEdit }: { yearId: string | null; canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const [today] = useState(() => localDateInput());
  const [date, setDate] = useState(today);
  const [sectionId, setSectionId] = useState('');
  const [slotId, setSlotId] = useState('');
  const [action, setAction] = useState<ChangeAction>('substitute');
  const [subTeacherId, setSubTeacherId] = useState('');
  const [subReason, setSubReason] = useState(() => tr('{Teacher} on leave', { Teacher: T.Teacher }));
  const [cancelReason, setCancelReason] = useState('');
  const [notifyFamilies, setNotifyFamilies] = useState(true);
  const [restoring, setRestoring] = useState<TimetableSubstitution | null>(null);
  const [restoreNotify, setRestoreNotify] = useState(true);

  const yearQs = yearId ? `&academicYearId=${yearId}` : '';
  const classesQ = useQuery({ queryKey: ['classes', yearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const allSections = (classesQ.data ?? []).flatMap((c) => c.sections);
  const activeSec = sectionId || allSections[0]?.id || '';

  const slotsQ = useQuery({
    queryKey: ['timetable-section', activeSec, yearId, date],
    queryFn: () => apiRequest<TimetableSlot[]>(`/timetable/section/${activeSec}?date=${date}${yearQs}`),
    enabled: Boolean(canEdit && activeSec && date),
  });

  // The picked date's changes give the record behind a cancelled period (needed to restore it).
  const dayChangesQ = useQuery({
    queryKey: ['period-changes', yearId, 'day', date],
    queryFn: () => apiRequest<TimetableSubstitution[]>(`/timetable/changes?date=${date}${yearQs}`),
    enabled: Boolean(canEdit && date),
  });

  const upcomingQ = useQuery({
    queryKey: ['period-changes', yearId, 'from', today],
    queryFn: () => apiRequest<TimetableSubstitution[]>(`/timetable/changes?from=${today}${yearQs}`),
  });

  // English on purpose: compared with the API's dayOfWeek. Shown to the user through dayLabel().
  const weekdayName = date ? new Date(`${date}T00:00:00`).toLocaleDateString('en-US', { weekday: 'long' }) : '';
  const daySlots = (slotsQ.data ?? []).filter((s) => String(s.dayOfWeek) === weekdayName);
  const picked = daySlots.find((s) => s.id === slotId);
  const pickedChange = picked ? (dayChangesQ.data ?? []).find((c) => c.timetableSlotId === picked.id) : undefined;
  const isPast = Boolean(date) && date < today;

  const freeQ = useQuery({
    queryKey: ['free-teachers', yearId, date, picked?.id],
    queryFn: () => apiRequest<FreeTeacher[]>(
      `/timetable/free-teachers?academicYearId=${yearId}&date=${date}&startTime=${picked!.startTime}&endTime=${picked!.endTime}`,
    ),
    enabled: Boolean(canEdit && yearId && picked && action === 'substitute'),
  });

  const refresh = () => {
    for (const key of ['period-changes', 'substitutions', 'timetable-section', 'timetable-teacher', 'free-teachers']) {
      qc.invalidateQueries({ queryKey: [key] });
    }
  };

  const assign = useMutation({
    mutationFn: (wasCancelled: boolean) =>
      apiRequest<TimetableSubstitution>('/timetable/substitutions', {
        method: 'POST',
        body: JSON.stringify({ timetableSlotId: slotId, substitutionDate: date, substituteTeacherId: subTeacherId, reason: subReason }),
      }).then(() => wasCancelled),
    onSuccess: (wasCancelled) => {
      refresh();
      setSubTeacherId('');
      push('success', wasCancelled
        ? tr('Substitute {teacher} assigned. The period is back on, and students and parents have been told.', { teacher: T.teacher })
        : tr('Substitute {teacher} assigned.', { teacher: T.teacher }));
    },
    onError: (e) => push('error', changeError(e)),
  });

  const cancelPeriod = useMutation({
    mutationFn: () =>
      apiRequest<TimetableSubstitution>('/timetable/cancellations', {
        method: 'POST',
        body: JSON.stringify({ timetableSlotId: slotId, date, reason: cancelReason.trim(), notifyStudentsAndParents: notifyFamilies }),
      }),
    onSuccess: () => {
      refresh();
      setCancelReason('');
      push('success', notifyFamilies ? tr('Period cancelled. Students and parents have been told.') : tr('Period cancelled.'));
    },
    onError: (e) => push('error', changeError(e)),
  });

  const removeSub = useMutation({
    mutationFn: (id: string) => apiRequest(`/timetable/substitutions/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      refresh();
      push('success', tr('Substitute removed. They’ve been told.'));
    },
    onError: (e) => push('error', changeError(e)),
  });

  const restore = useMutation({
    mutationFn: ({ id, notify }: { id: string; notify: boolean }) =>
      apiRequest(`/timetable/cancellations/${id}?notify=${notify}`, { method: 'DELETE' }).then(() => notify),
    onSuccess: (notified) => {
      refresh();
      setRestoring(null);
      push('success', notified ? tr('Period restored. Students and parents have been told.') : tr('Period restored.'));
    },
    onError: (e) => push('error', changeError(e)),
  });

  const openRestore = (change: TimetableSubstitution) => {
    setRestoreNotify(true);
    setRestoring(change);
  };

  const upcoming = upcomingQ.data ?? [];
  const groups = useMemo(() => {
    const map = new Map<string, TimetableSubstitution[]>();
    for (const c of upcomingQ.data ?? []) map.set(c.substitutionDate, [...(map.get(c.substitutionDate) ?? []), c]);
    return [...map.entries()];
  }, [upcomingQ.data]);

  const restoringPast = restoring ? restoring.substitutionDate < today : false;

  return (
    <div className="grid grid-cols-1 gap-4 @3xl:grid-cols-2">
      {canEdit && (
        <Card className="p-5">
          <CardHeader
            title={tr('Change a period')}
            subtitle={tr('Assign a substitute {teacher} or cancel a period for one day.', { teacher: T.teacher })}
          />
          <div className="space-y-3">
            <div className="grid grid-cols-2 gap-3">
              <Field label={tr('Date')}>
                <Input type="date" value={date} onChange={(e) => { setDate(e.target.value); setSlotId(''); }} required />
              </Field>
              <Field label={T.Section}>
                <Select value={activeSec} onChange={(e) => { setSectionId(e.target.value); setSlotId(''); }}>
                  {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
                </Select>
              </Field>
            </div>
            <Field label={tr('Period on {day}', { day: dayLabel(weekdayName) })}>
              <Select value={slotId} onChange={(e) => { setSlotId(e.target.value); setSubTeacherId(''); }} disabled={!date}>
                <option value="">{daySlots.length ? tr('Select period...') : tr('No periods on {day}', { day: dayLabel(weekdayName) })}</option>
                {daySlots.map((s) => (
                  <option key={s.id} value={s.id}>
                    {tr('P{n}', { n: s.periodNumber })} ({timeRange(s.startTime, s.endTime)}) · {s.subjectName} — {s.teacherName}
                    {s.isCancelled ? ` · ${tr('Cancelled')}` : s.isSubstituted ? ` · ${tr('Substitute: {name}', { name: s.substituteTeacherName ?? '—' })}` : ''}
                  </option>
                ))}
              </Select>
            </Field>

            {picked?.isCancelled && (
              <div className="cd-msg-in rounded-xl border border-rose-200 bg-rose-50/70 p-3 text-xs dark:border-rose-500/25 dark:bg-rose-500/[0.07]">
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <div className="min-w-0">
                    <Badge tone="danger">{tr('Cancelled')}</Badge>
                    {picked.cancelReason && (
                      <p className="mt-1.5 text-slate-700 dark:text-slate-200">{tr('Reason: {reason}', { reason: picked.cancelReason })}</p>
                    )}
                  </div>
                  {pickedChange && (
                    <Button size="xs" variant="secondary" onClick={() => openRestore(pickedChange)}>
                      <RotateCcw className="h-3.5 w-3.5" /> {tr('Restore period')}
                    </Button>
                  )}
                </div>
              </div>
            )}
            {picked && !picked.isCancelled && picked.isSubstituted && (
              <p className="cd-msg-in rounded-xl border border-amber-200 bg-amber-50/60 p-3 text-xs text-amber-900 dark:border-amber-900 dark:bg-amber-950/30 dark:text-amber-200">
                {tr('{name} is covering this period.', { name: picked.substituteTeacherName ?? '—' })}
              </p>
            )}

            {picked && (
              <div className="space-y-3 border-t border-line pt-3">
                <SegmentedControl<ChangeAction>
                  ariaLabel={tr('What would you like to do?')}
                  options={[
                    { value: 'substitute', label: tr('Assign substitute') },
                    { value: 'cancel', label: tr('Cancel period') },
                  ]}
                  value={action}
                  onChange={setAction}
                />

                {action === 'substitute' ? (
                  <form onSubmit={(e: FormEvent) => { e.preventDefault(); assign.mutate(picked.isCancelled === true); }} className="space-y-3">
                    {picked.isCancelled && (
                      <p className="text-xs leading-relaxed text-slate-500 dark:text-slate-400">
                        {tr('This period is cancelled. Assigning a substitute puts it back on, and students and parents are told.')}
                      </p>
                    )}
                    <Field label={tr('Free {teacher}', { teacher: T.teacher })}>
                      <Select value={subTeacherId} onChange={(e) => setSubTeacherId(e.target.value)} required>
                        <option value="">{tr('Select substitute...')}</option>
                        {(freeQ.data ?? []).map((t) => <option key={t.id} value={t.id}>{t.fullName} ({t.employeeCode})</option>)}
                      </Select>
                    </Field>
                    <Field label={tr('Reason')}>
                      <Input value={subReason} onChange={(e) => setSubReason(e.target.value)} maxLength={300} />
                    </Field>
                    <Button type="submit" loading={assign.isPending} disabled={!subTeacherId}>
                      <UserCheck className="h-4 w-4" /> {tr('Assign substitute')}
                    </Button>
                  </form>
                ) : picked.isCancelled ? (
                  <p className="text-xs leading-relaxed text-slate-500 dark:text-slate-400">{tr('This period is already cancelled for that date.')}</p>
                ) : (
                  <form onSubmit={(e: FormEvent) => { e.preventDefault(); cancelPeriod.mutate(); }} className="space-y-3">
                    {picked.isSubstituted && (
                      <p className="text-xs leading-relaxed text-slate-500 dark:text-slate-400">
                        {tr('Cancelling removes the substitute, and they are told.')}
                      </p>
                    )}
                    <Field label={tr('Reason')} hint={tr('Shown to students, parents and {teachers} on the timetable.', { teachers: T.teachers })}>
                      <Input
                        value={cancelReason}
                        onChange={(e) => setCancelReason(e.target.value)}
                        maxLength={300}
                        placeholder={tr('For example: Sports day practice')}
                        required
                      />
                    </Field>
                    <Switch
                      checked={notifyFamilies}
                      onChange={setNotifyFamilies}
                      label={tr('Tell students and parents')}
                      description={tr('The {teacher} is always told.', { teacher: T.teacher })}
                    />
                    {isPast && (
                      <p className="text-xs font-medium text-rose-600 dark:text-rose-400">
                        {tr('That date has already passed. You can cancel periods for today or later.')}
                      </p>
                    )}
                    <Button type="submit" variant="danger" loading={cancelPeriod.isPending} disabled={isPast || !cancelReason.trim()}>
                      <CalendarX2 className="h-4 w-4" /> {tr('Cancel period')}
                    </Button>
                  </form>
                )}
              </div>
            )}
          </div>
        </Card>
      )}

      <Card className="p-5">
        <CardHeader title={tr('Upcoming changes')} subtitle={tr('Substitutes and cancelled periods from today on')} />
        {upcomingQ.isLoading ? (
          <div className="space-y-2">
            {[0, 1, 2].map((i) => <Skeleton key={i} className="h-16 w-full rounded-xl" />)}
          </div>
        ) : upcoming.length === 0 ? (
          <EmptyState
            icon={<CalendarDays className="h-5 w-5" />}
            title={tr('No upcoming period changes')}
            description={tr('Substitutes and cancelled periods for today and later will show here.')}
          />
        ) : (
          <div className="space-y-4 text-xs">
            {groups.map(([day, items]) => (
              <section key={day}>
                <h3 className="mb-1.5 text-[11.5px] font-semibold text-slate-500 dark:text-slate-400">{changeDateLabel(day, today)}</h3>
                <div className="cd-stagger space-y-2">
                  {items.map((c) => (
                    <ChangeRow
                      key={c.id}
                      change={c}
                      canEdit={canEdit}
                      busy={removeSub.isPending && removeSub.variables === c.id}
                      onRemove={() => removeSub.mutate(c.id)}
                      onRestore={() => openRestore(c)}
                    />
                  ))}
                </div>
              </section>
            ))}
          </div>
        )}
      </Card>

      <Modal
        open={restoring !== null}
        onClose={() => setRestoring(null)}
        title={tr('Restore this period?')}
        subtitle={restoring ? `${changeDateLabel(restoring.substitutionDate, today)} · ${tr('P{n}', { n: restoring.periodNumber })} · ${timeRange(restoring.startTime, restoring.endTime)}` : undefined}
      >
        {restoring && (
          <div className="space-y-4">
            <p className="text-[13.5px] leading-relaxed text-slate-700 dark:text-slate-200">
              {tr('{subject} for {cls} will take place as usual.', {
                subject: restoring.subjectName,
                cls: `${restoring.classRoomName} ${restoring.sectionName}`,
              })}
            </p>
            {!restoringPast && (
              <Switch
                checked={restoreNotify}
                onChange={setRestoreNotify}
                label={tr('Tell students and parents')}
                description={tr('The {teacher} is always told.', { teacher: T.teacher })}
              />
            )}
            <div className="flex justify-end gap-2">
              <Button variant="secondary" onClick={() => setRestoring(null)}>{tr('Keep cancelled')}</Button>
              <Button loading={restore.isPending} onClick={() => restore.mutate({ id: restoring.id, notify: !restoringPast && restoreNotify })}>
                <RotateCcw className="h-4 w-4" /> {tr('Restore period')}
              </Button>
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}

function ChangeRow({
  change: c, canEdit, busy, onRemove, onRestore,
}: {
  change: TimetableSubstitution;
  canEdit: boolean;
  busy: boolean;
  onRemove: () => void;
  onRestore: () => void;
}) {
  const T = useTerms();
  const cancelled = c.status === 'Cancelled';
  return (
    <div
      className={`flex items-start justify-between gap-3 rounded-xl border p-3 ${
        cancelled
          ? 'border-rose-200 bg-rose-50/60 dark:border-rose-500/25 dark:bg-rose-500/[0.07]'
          : 'border-amber-200 bg-amber-50/50 dark:border-amber-900 dark:bg-amber-950/30'
      }`}
    >
      <div className="min-w-0">
        <div className="flex flex-wrap items-center gap-1.5">
          <Badge tone={cancelled ? 'danger' : 'warning'}>{cancelled ? tr('Cancelled') : tr('Substitute')}</Badge>
          <span className="font-semibold text-slate-900 dark:text-white">
            {tr('P{n}', { n: c.periodNumber })} · {c.classRoomName} {c.sectionName} · {c.subjectName}
          </span>
        </div>
        <div className="mt-1 text-slate-600 dark:text-slate-300">
          <span className="tabular-nums">{timeRange(c.startTime, c.endTime)}</span>
          {' · '}
          {cancelled ? c.originalTeacherName : <>{c.originalTeacherName} → <strong>{c.substituteTeacherName}</strong></>}
        </div>
        {c.reason && <div className="mt-0.5 text-[11.5px] text-slate-500 dark:text-slate-400">{tr('Reason: {reason}', { reason: c.reason })}</div>}
        {c.changedByName && (
          <div className="mt-0.5 text-[11px] text-slate-400 dark:text-slate-500">
            {cancelled ? tr('Cancelled by {name}', { name: c.changedByName }) : tr('Assigned by {name}', { name: c.changedByName })}
          </div>
        )}
      </div>
      {canEdit && (cancelled ? (
        <Button size="xs" variant="secondary" onClick={onRestore} className="shrink-0">
          <RotateCcw className="h-3.5 w-3.5" /> {tr('Restore')}
        </Button>
      ) : (
        <IconButton
          label={tr('Remove substitute {teacher}', { teacher: T.teacher })}
          onClick={onRemove}
          disabled={busy}
          className="h-8 w-8 hover:bg-rose-100 hover:text-rose-600 dark:hover:bg-rose-500/15"
        >
          <Trash2 className="h-3.5 w-3.5" />
        </IconButton>
      ))}
    </div>
  );
}
