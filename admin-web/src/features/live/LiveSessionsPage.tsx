import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, CalendarPlus, Clock, Handshake, ListChecks, PhoneOff, Radio, Search, Video, XCircle } from 'lucide-react';
import { pageLoaders } from '../../app/pages';
import { useAuth, useTerms, useToast } from '../../app/providers';
import {
  Avatar, Badge, Button, Card, EmptyState, ErrorState, Field, Input, inputClass, Modal, PageHeader, SegmentedControl, Select, Spinner, Switch, Tabs,
} from '../../components/ui';
import { apiRequest, ApiClientError } from '../../lib/api';
import { localDateTimeInput } from '../../lib/format';
import { tr } from '../../lib/i18n';
import {
  apiBase, ATTENDANCE_TONE, attendanceLabel, fmtClock, fmtMinutes, fmtTimeOfDay, fmtWhen, kindName, roleLabel, roomPath, sessionTitle,
  statusBadge, type LiveClassOptions, type LiveKind, type LivePeriod, type LiveReport, type LiveSession, type MeetingStudent,
} from './liveTypes';

type Scope = 'upcoming' | 'past';

export function MeetingsPage() {
  return <LiveSessionsPage kind="ParentMeeting" />;
}

export function OnlineClassesPage() {
  return <LiveSessionsPage kind="OnlineClass" />;
}

function LiveSessionsPage({ kind }: { kind: LiveKind }) {
  const { isAdmin, isTeacher, access } = useAuth();
  const T = useTerms();
  const navigate = useNavigate();
  const { push } = useToast();
  const qc = useQueryClient();
  const canBook = access.portal === 'staff' && (isAdmin || isTeacher);
  const [scope, setScope] = useState<Scope>('upcoming');
  const [booking, setBooking] = useState(false);
  const [bookingKey, setBookingKey] = useState(0);
  const [reportFor, setReportFor] = useState<LiveSession | null>(null);
  const [cancelFor, setCancelFor] = useState<LiveSession | null>(null);
  const base = apiBase(kind);

  const listQ = useQuery({
    queryKey: ['live', kind, scope],
    queryFn: () => apiRequest<LiveSession[]>(`${base}?scope=${scope}`),
    // The Join button turns on by itself when the host starts.
    refetchInterval: scope === 'upcoming' ? 15_000 : false,
  });
  const statusQ = useQuery({
    queryKey: ['video-status'],
    queryFn: () => apiRequest<{ configured: boolean }>('/video/status'),
    staleTime: 60_000,
  });
  const optionsQ = useQuery({
    queryKey: ['live-class-options'],
    queryFn: () => apiRequest<LiveClassOptions>('/online-classes/options'),
    enabled: kind === 'OnlineClass' && canBook,
    refetchInterval: 30_000,
  });

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['live', kind] });
    qc.invalidateQueries({ queryKey: ['live-class-options'] });
  };

  const end = useMutation({
    mutationFn: (s: LiveSession) => apiRequest<LiveSession>(`${base}/${s.id}/end`, { method: 'POST' }),
    onSuccess: (s) => {
      refresh();
      push('success', s.attendanceFilled ? tr('Ended for everyone. Attendance is filled in.') : tr('Ended for everyone.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  // A timetable period: the current one starts now; a later one is booked for its own time.
  const fromPeriod = useMutation({
    mutationFn: ({ period, later }: { period: LivePeriod; later: boolean }) =>
      apiRequest<LiveSession>('/online-classes', {
        method: 'POST',
        body: JSON.stringify({
          timetableSlotId: period.timetableSlotId,
          startsAtUtc: later ? todayAt(period.startTime).toISOString() : null,
          autoAttendance: optionsQ.data?.attendanceOn ?? false,
        }),
      }),
    onSuccess: (s, { later }) => {
      refresh();
      if (later) push('success', tr('Online class booked. Students get a message.'));
      else navigate(roomPath('OnlineClass', s.id));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const sessions = listQ.data ?? [];
  const liveCount = scope === 'upcoming' ? sessions.filter((s) => s.status === 'Live').length : 0;
  const somethingToJoin = sessions.some((s) => s.canJoin || s.canStart) || (optionsQ.data?.todayPeriods.length ?? 0) > 0;

  // Fetch the call screen's code ahead of time, so pressing Join opens it at once (even on slow internet).
  useEffect(() => {
    if (somethingToJoin) pageLoaders.liveRoom().catch(() => {});
  }, [somethingToJoin]);
  const videoReady = statusQ.data?.configured !== false;
  const periods = optionsQ.data?.todayPeriods ?? [];

  const subtitle = kind === 'ParentMeeting'
    ? canBook
      ? tr('Book a video meeting with the parents of a student. They join from ClassDesk, no other app needed.')
      : tr('Video meetings with your child’s {teachers}. No other app needed.', { teachers: T.teachers })
    : canBook
      ? tr('Teach live from ClassDesk. Students who join are marked present automatically.')
      : tr('Live classes with your {teachers}. No other app needed.', { teachers: T.teachers });

  return (
    <div>
      <PageHeader
        title={kindName(kind)}
        subtitle={subtitle}
        actions={canBook && (
          <Button onClick={() => { setBookingKey((k) => k + 1); setBooking(true); }}>
            <CalendarPlus className="h-4 w-4" />
            {kind === 'ParentMeeting' ? tr('Book a meeting') : tr('New online class')}
          </Button>
        )}
      />

      {!videoReady && (
        <div className="cd-rise mb-5 flex items-start gap-3 rounded-2xl border border-amber-200/80 bg-amber-50/70 p-4 text-sm text-amber-900 dark:border-amber-500/20 dark:bg-amber-500/[0.07] dark:text-amber-200">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <div>
            <p className="font-semibold">{tr('Video calls aren’t ready yet')}</p>
            <p className="mt-0.5 text-xs leading-relaxed opacity-90">
              {tr('ClassDesk support still needs to connect the video service. You can book now, but nobody can join until then.')}
            </p>
          </div>
        </div>
      )}

      {kind === 'OnlineClass' && canBook && scope === 'upcoming' && periods.length > 0 && (
        <TodayPeriods periods={periods} busy={fromPeriod.isPending ? fromPeriod.variables?.period.timetableSlotId : undefined}
          onUse={(period, later) => fromPeriod.mutate({ period, later })} onOpen={(id) => navigate(roomPath('OnlineClass', id))} />
      )}

      <Tabs
        tabs={[
          { value: 'upcoming' as Scope, label: tr('Upcoming'), count: scope === 'upcoming' ? sessions.length : undefined },
          { value: 'past' as Scope, label: tr('Past') },
        ]}
        value={scope}
        onChange={setScope}
        trailing={liveCount > 0 && (
          <Badge tone="danger" live>{liveCount === 1 ? tr('1 live now') : tr('{n} live now', { n: liveCount })}</Badge>
        )}
      />

      {listQ.isLoading ? (
        <Spinner />
      ) : listQ.isError ? (
        <ErrorState message={(listQ.error as Error).message} onRetry={() => listQ.refetch()} />
      ) : sessions.length === 0 ? (
        <EmptyState
          icon={kind === 'ParentMeeting' ? <Handshake className="h-5 w-5" /> : <Video className="h-5 w-5" />}
          title={scope === 'upcoming'
            ? kind === 'ParentMeeting' ? tr('No meetings booked') : tr('No online classes coming up')
            : kind === 'ParentMeeting' ? tr('No past meetings') : tr('No past online classes')}
          description={scope === 'upcoming'
            ? canBook
              ? kind === 'ParentMeeting'
                ? tr('Book a meeting and the parents get a message with the time.')
                : tr('Start a class now, or book one for later. Students get a message.')
              : tr('When one is booked for you, it shows up here.')
            : tr('Finished and cancelled ones show up here.')}
        />
      ) : (
        <ul className="cd-stagger space-y-3">
          {sessions.map((s) => (
            <SessionRow
              key={s.id}
              session={s}
              ending={end.isPending && end.variables?.id === s.id}
              onOpen={() => navigate(roomPath(kind, s.id))}
              onEnd={() => end.mutate(s)}
              onCancel={() => setCancelFor(s)}
              onReport={() => setReportFor(s)}
            />
          ))}
        </ul>
      )}

      {kind === 'ParentMeeting' ? (
        <BookMeetingDialog key={`m${bookingKey}`} open={booking} onClose={() => setBooking(false)} onBooked={refresh} />
      ) : (
        <BookClassDialog key={`c${bookingKey}`} open={booking} options={optionsQ.data} onClose={() => setBooking(false)}
          onBooked={(s, startNow) => { refresh(); if (startNow) navigate(roomPath('OnlineClass', s.id)); }} />
      )}
      <CancelDialog session={cancelFor} onClose={() => setCancelFor(null)} onCancelled={refresh} />
      <ReportDialog session={reportFor} onClose={() => setReportFor(null)} />
    </div>
  );
}

/* ---- One meeting / class ------------------------------------------------------------------ */

function SessionRow({ session: s, ending, onOpen, onEnd, onCancel, onReport }: {
  session: LiveSession;
  ending: boolean;
  onOpen: () => void;
  onEnd: () => void;
  onCancel: () => void;
  onReport: () => void;
}) {
  const T = useTerms();
  const badge = statusBadge(s);
  const live = s.status === 'Live';
  const who = s.kind === 'OnlineClass'
    ? [s.classRoomName && `${s.classRoomName} ${s.sectionName ?? ''}`.trim(), s.teacherName ?? s.hostName].filter(Boolean).join(' · ')
    : [s.studentName && tr('About {student}', { student: s.studentName }), tr('with {name}', { name: s.hostName })].filter(Boolean).join(' · ');

  return (
    <li>
      <Card className={`flex flex-col gap-4 p-4 @2xl:flex-row @2xl:items-center ${live ? 'ring-1 ring-rose-500/30' : ''}`}>
        <div className="flex min-w-0 flex-1 items-start gap-3.5">
          <span className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${
            live ? 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300' : 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/12 dark:text-indigo-300'
          }`}>
            {s.kind === 'ParentMeeting' ? <Handshake className="h-[18px] w-[18px]" /> : <Video className="h-[18px] w-[18px]" />}
          </span>
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
              <span className="text-sm font-semibold text-slate-900 dark:text-white">{sessionTitle(s)}</span>
              <Badge tone={badge.tone} live={badge.live} dot={!badge.live}>{badge.label}</Badge>
              {s.attendanceFilled && <Badge tone="success">{tr('Attendance filled in')}</Badge>}
            </div>
            <p className="mt-1 flex flex-wrap items-center gap-x-2 text-xs font-medium tabular-nums text-slate-600 dark:text-slate-300">
              <Clock className="h-3.5 w-3.5 text-slate-400" />
              {fmtWhen(s.scheduledStartUtc, s.scheduledEndUtc)}
              <span className="text-slate-400">· {fmtMinutes(s.durationMinutes)}</span>
            </p>
            {who && <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">{who}</p>}
            {s.agenda && <p className="mt-1.5 line-clamp-2 text-[13px] leading-relaxed text-slate-600 dark:text-slate-300">{s.agenda}</p>}
            {s.status === 'Cancelled' && s.cancelReason && (
              <p className="mt-1 text-xs text-slate-500">{tr('Reason: {reason}', { reason: s.cancelReason })}</p>
            )}
            {(live || s.status === 'Ended') && s.canManage && (
              <p className="mt-1 text-xs text-slate-500">
                {s.kind === 'OnlineClass'
                  ? s.joinedCount === 1 ? tr('1 student joined') : tr('{n} students joined', { n: s.joinedCount })
                  : s.joinedCount === 0 ? tr('No parent joined') : tr('Parent joined')}
              </p>
            )}
            {s.status === 'Scheduled' && !s.canManage && !s.isMissed && (
              <p className="mt-1 text-xs text-slate-500">
                {s.kind === 'OnlineClass'
                  ? tr('The Join button turns on when the {teacher} starts the class.', { teacher: T.teacher })
                  : tr('The Join button turns on when the meeting starts.')}
              </p>
            )}
          </div>
        </div>

        <div className="flex shrink-0 flex-wrap gap-2 pl-[3.375rem] @2xl:pl-0">
          {s.canManage && (live || s.status === 'Ended') && (
            <Button size="sm" variant="ghost" onClick={onReport}>
              <ListChecks className="h-3.5 w-3.5" /> {tr('Who joined')}
            </Button>
          )}
          {s.canManage && s.status === 'Scheduled' && !s.isMissed && (
            <Button size="sm" variant="secondary" onClick={onCancel}>
              <XCircle className="h-3.5 w-3.5" /> {tr('Cancel::booking')}
            </Button>
          )}
          {s.canManage && live && (
            <Button size="sm" variant="secondary" loading={ending} onClick={onEnd}>
              <PhoneOff className="h-3.5 w-3.5" /> {tr('End for everyone')}
            </Button>
          )}
          {s.canStart && !live && (
            <Button size="sm" onClick={onOpen}>
              <Radio className="h-3.5 w-3.5" /> {s.status === 'Ended' ? tr('Start again') : tr('Start')}
            </Button>
          )}
          {live && (
            <Button size="sm" onClick={onOpen}>
              <Video className="h-3.5 w-3.5" /> {tr('Join')}
            </Button>
          )}
          {s.status === 'Scheduled' && !s.canStart && !s.isMissed && (
            <Button size="sm" variant="secondary" disabled>
              <Clock className="h-3.5 w-3.5" /> {tr('Starts {time}', { time: fmtClock(s.scheduledStartUtc) })}
            </Button>
          )}
        </div>
      </Card>
    </li>
  );
}

/* ---- Teacher: today's timetable periods ---------------------------------------------------- */

/** Today at a timetable time ("09:20:00"), on this computer's clock. */
function todayAt(hhmmss: string): Date {
  const [h, m] = hhmmss.split(':').map(Number);
  const d = new Date();
  d.setHours(h || 0, m || 0, 0, 0);
  return d;
}

/** The current time, refreshed every half minute (buttons that depend on the clock change by themselves). */
function useNow(everyMs = 30_000): number {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const t = window.setInterval(() => setNow(Date.now()), everyMs);
    return () => window.clearInterval(t);
  }, [everyMs]);
  return now;
}

const EARLY_START_MS = 15 * 60_000;

function TodayPeriods({ periods, busy, onUse, onOpen }: {
  periods: LivePeriod[];
  busy?: string;
  /** Start now (`later` false) or book for the period's time. */
  onUse: (p: LivePeriod, later: boolean) => void;
  onOpen: (sessionId: string) => void;
}) {
  const now = useNow();
  return (
    <Card className="mb-6 overflow-hidden">
      <div className="border-b border-line px-5 py-3">
        <h2 className="text-[13.5px] font-semibold text-slate-900 dark:text-white">{tr('Your periods today')}</h2>
        <p className="mt-0.5 text-xs text-slate-500">{tr('Teach a period online: go live when it starts, or book a later one now.')}</p>
      </div>
      <ul className="divide-y divide-line">
        {periods.map((p) => {
          const opens = todayAt(p.startTime).getTime() - EARLY_START_MS;
          const over = now >= todayAt(p.endTime).getTime();
          const canStartNow = now >= opens && !over;
          let action: ReactNode;
          if (p.isCancelled) action = <Badge tone="neutral">{tr('Cancelled')}</Badge>;
          else if (p.liveSessionId && p.liveSessionStatus === 'Live')
            action = <Button size="sm" onClick={() => onOpen(p.liveSessionId!)}><Video className="h-3.5 w-3.5" /> {tr('Join')}</Button>;
          else if (p.liveSessionId && p.liveSessionStatus === 'Scheduled')
            action = canStartNow
              ? <Button size="sm" onClick={() => onOpen(p.liveSessionId!)}><Radio className="h-3.5 w-3.5" /> {tr('Start')}</Button>
              : <Badge tone="info" dot>{tr('Booked')}</Badge>;
          else if (p.liveSessionId && p.liveSessionStatus === 'Ended')
            action = <Badge tone="success" dot>{tr('Taught online')}</Badge>;
          else if (over) action = <span className="text-xs text-slate-400">{tr('Period over')}</span>;
          else
            action = (
              <Button size="sm" variant="soft" loading={busy === p.timetableSlotId} onClick={() => onUse(p, !canStartNow)}>
                {canStartNow ? <Radio className="h-3.5 w-3.5" /> : <CalendarPlus className="h-3.5 w-3.5" />}
                {canStartNow ? tr('Go live') : tr('Book for {time}', { time: fmtTimeOfDay(p.startTime) })}
              </Button>
            );
          return (
            <li key={p.timetableSlotId} className="flex flex-wrap items-center gap-3 px-5 py-3">
              <span className="w-20 shrink-0 text-xs font-semibold tabular-nums text-slate-700 dark:text-slate-200">
                {fmtTimeOfDay(p.startTime)}
              </span>
              <div className="min-w-0 flex-1">
                <p className="text-[13px] font-semibold text-slate-900 dark:text-white">{p.subjectName}</p>
                <p className="text-xs text-slate-500">
                  {p.classRoomName} {p.sectionName} · {tr('Period {n}', { n: p.periodNumber })} · {fmtTimeOfDay(p.startTime)} – {fmtTimeOfDay(p.endTime)}
                </p>
              </div>
              {action}
            </li>
          );
        })}
      </ul>
    </Card>
  );
}

/* ---- Booking ------------------------------------------------------------------------------ */

const MEETING_LENGTHS = [15, 20, 30, 45, 60];
const CLASS_LENGTHS = [30, 40, 45, 60, 90];

/** Next quarter hour, at least 30 minutes from now (for the date-time box). */
function nextSlot(): string {
  const d = new Date(Date.now() + 30 * 60_000);
  d.setMinutes(Math.ceil(d.getMinutes() / 15) * 15, 0, 0);
  return localDateTimeInput(0, d);
}

function BookMeetingDialog({ open, onClose, onBooked }: { open: boolean; onClose: () => void; onBooked: () => void }) {
  const { push } = useToast();
  const [search, setSearch] = useState('');
  const [query, setQuery] = useState('');
  const [student, setStudent] = useState<MeetingStudent | null>(null);
  const [startsAt, setStartsAt] = useState(nextSlot);
  const [minutes, setMinutes] = useState(20);
  const [title, setTitle] = useState('');
  const [agenda, setAgenda] = useState('');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const t = window.setTimeout(() => setQuery(search.trim()), 250);
    return () => window.clearTimeout(t);
  }, [search]);

  const studentsQ = useQuery({
    queryKey: ['meeting-students', query],
    queryFn: () => apiRequest<MeetingStudent[]>(`/meetings/students${query ? `?search=${encodeURIComponent(query)}` : ''}`),
    enabled: open,
  });

  const book = useMutation({
    mutationFn: () => apiRequest<LiveSession>('/meetings', {
      method: 'POST',
      body: JSON.stringify({
        studentId: student!.studentId,
        startsAtUtc: new Date(startsAt).toISOString(),
        durationMinutes: minutes,
        title: title.trim() || null,
        agenda: agenda.trim() || null,
      }),
    }),
    onSuccess: () => {
      push('success', tr('Meeting booked. The parents have been told.'));
      onBooked();
      onClose();
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const submit = () => {
    if (!student) return setError(tr('Choose the student this meeting is about.'));
    if (!startsAt || new Date(startsAt).getTime() < Date.now() - 5 * 60_000) return setError(tr('Choose a start time that hasn’t passed yet.'));
    setError(null);
    book.mutate();
  };

  return (
    <Modal open={open} onClose={onClose} title={tr('Book a meeting')} subtitle={tr('The parents get a message with the time.')} maxWidth="max-w-xl">
      <div className="space-y-4">
        <Field label={tr('Student')} error={!student ? error ?? undefined : undefined}>
          <div className="relative">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
            <Input className="pl-9" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={tr('Search by name or admission number')} />
          </div>
        </Field>
        <div className="max-h-56 overflow-y-auto rounded-xl border border-line">
          {studentsQ.isLoading ? (
            <p className="px-4 py-6 text-center text-xs text-slate-500">{tr('Loading…')}</p>
          ) : (studentsQ.data ?? []).length === 0 ? (
            <p className="px-4 py-6 text-center text-xs text-slate-500">{tr('No students found')}</p>
          ) : (
            <ul className="divide-y divide-line">
              {studentsQ.data!.map((st) => {
                const selected = student?.studentId === st.studentId;
                const noParent = st.parentCount === 0;
                return (
                  <li key={st.studentId}>
                    <button
                      type="button"
                      disabled={noParent}
                      onClick={() => setStudent(st)}
                      className={`flex w-full items-center gap-3 px-4 py-2.5 text-left transition-colors cursor-pointer disabled:cursor-not-allowed disabled:opacity-50 ${
                        selected ? 'bg-indigo-50 dark:bg-indigo-500/12' : 'hover:bg-slate-50 dark:hover:bg-white/[0.04]'
                      }`}
                    >
                      <Avatar name={st.fullName} size="sm" />
                      <span className="min-w-0 flex-1">
                        <span className="block text-[13px] font-semibold text-slate-900 dark:text-white">{st.fullName}</span>
                        <span className="block text-xs text-slate-500">
                          {st.classRoomName} {st.sectionName} · {st.admissionNumber}
                          {noParent && ` · ${tr('No parent account')}`}
                        </span>
                      </span>
                      {selected && <Badge tone="brand">{tr('Selected')}</Badge>}
                    </button>
                  </li>
                );
              })}
            </ul>
          )}
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field label={tr('Date and time')} error={student ? error ?? undefined : undefined}>
            <Input type="datetime-local" value={startsAt} onChange={(e) => setStartsAt(e.target.value)} />
          </Field>
          <Field label={tr('Duration')}>
            <Select value={minutes} onChange={(e) => setMinutes(Number(e.target.value))}>
              {MEETING_LENGTHS.map((m) => <option key={m} value={m}>{fmtMinutes(m)}</option>)}
            </Select>
          </Field>
        </div>
        <Field label={`${tr('Title')} (${tr('Optional')})`} hint={student ? tr('Leave empty to use “{title}”.', { title: tr('Meeting about {student}', { student: student.fullName }) }) : undefined}>
          <Input value={title} maxLength={160} onChange={(e) => setTitle(e.target.value)} />
        </Field>
        <Field label={`${tr('Notes for the parents')} (${tr('Optional')})`}>
          <textarea className={inputClass} rows={3}
            value={agenda} maxLength={1000} onChange={(e) => setAgenda(e.target.value)} placeholder={tr('What you would like to talk about')} />
        </Field>
        <div className="flex justify-end gap-2 pt-1">
          <Button variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button loading={book.isPending} onClick={submit}>
            <CalendarPlus className="h-4 w-4" /> {tr('Book meeting')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

function BookClassDialog({ open, options, onClose, onBooked }: {
  open: boolean;
  options: LiveClassOptions | undefined;
  onClose: () => void;
  onBooked: (s: LiveSession, startNow: boolean) => void;
}) {
  const T = useTerms();
  const { push } = useToast();
  const targets = options?.targets ?? [];
  const [targetKey, setTargetKey] = useState('');
  const [when, setWhen] = useState<'now' | 'later'>('now');
  const [startsAt, setStartsAt] = useState(nextSlot);
  const [minutes, setMinutes] = useState(45);
  const [title, setTitle] = useState('');
  const [agenda, setAgenda] = useState('');
  const [autoAttendance, setAutoAttendance] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const target = useMemo(() => targets.find((t) => `${t.sectionId}|${t.subjectId}` === targetKey), [targets, targetKey]);

  const book = useMutation({
    mutationFn: () => apiRequest<LiveSession>('/online-classes', {
      method: 'POST',
      body: JSON.stringify({
        sectionId: target!.sectionId,
        subjectId: target!.subjectId,
        startsAtUtc: when === 'later' ? new Date(startsAt).toISOString() : null,
        durationMinutes: minutes,
        title: title.trim() || null,
        agenda: agenda.trim() || null,
        autoAttendance: options?.attendanceOn ? autoAttendance : false,
      }),
    }),
    onSuccess: (s) => {
      if (when === 'later') push('success', tr('Online class booked. Students get a message.'));
      onBooked(s, when === 'now');
      onClose();
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const submit = () => {
    if (!target) return setError(tr('Choose the {section} and subject.', { section: T.section }));
    if (when === 'later' && (!startsAt || new Date(startsAt).getTime() < Date.now() - 5 * 60_000)) return setError(tr('Choose a start time that hasn’t passed yet.'));
    setError(null);
    book.mutate();
  };

  return (
    <Modal open={open} onClose={onClose} title={tr('New online class')} subtitle={tr('Start now, or book it for later.')} maxWidth="max-w-xl">
      <div className="space-y-4">
        <Field label={tr('{Section} and subject', { Section: T.Section })} error={!target ? error ?? undefined : undefined}>
          <Select value={targetKey} onChange={(e) => setTargetKey(e.target.value)}>
            <option value="">{tr('Choose…')}</option>
            {targets.map((t) => (
              <option key={`${t.sectionId}|${t.subjectId}`} value={`${t.sectionId}|${t.subjectId}`}>
                {t.classRoomName} {t.sectionName} · {t.subjectName} ({t.studentCount === 1 ? tr('1 student') : tr('{n} students', { n: t.studentCount })})
              </option>
            ))}
          </Select>
        </Field>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label={tr('When')} error={target ? error ?? undefined : undefined}>
            <div className="space-y-2">
              <SegmentedControl
                options={[{ value: 'now' as const, label: tr('Now') }, { value: 'later' as const, label: tr('Later') }]}
                value={when}
                onChange={setWhen}
                ariaLabel={tr('When')}
              />
              {when === 'later' && <Input type="datetime-local" value={startsAt} onChange={(e) => setStartsAt(e.target.value)} />}
            </div>
          </Field>
          <Field label={tr('Duration')}>
            <Select value={minutes} onChange={(e) => setMinutes(Number(e.target.value))}>
              {CLASS_LENGTHS.map((m) => <option key={m} value={m}>{fmtMinutes(m)}</option>)}
            </Select>
          </Field>
        </div>
        <Field label={`${tr('Title')} (${tr('Optional')})`} hint={target ? tr('Leave empty to use “{title}”.', { title: tr('{subject} online class', { subject: target.subjectName }) }) : undefined}>
          <Input value={title} maxLength={160} onChange={(e) => setTitle(e.target.value)} />
        </Field>
        <Field label={`${tr('Notes for students')} (${tr('Optional')})`}>
          <textarea className={inputClass} rows={2}
            value={agenda} maxLength={1000} onChange={(e) => setAgenda(e.target.value)} placeholder={tr('Topic, or what to keep ready')} />
        </Field>
        {options?.attendanceOn && (
          <Switch
            checked={autoAttendance}
            onChange={setAutoAttendance}
            label={tr('Mark attendance automatically')}
            description={tr('When the class ends, students who joined are marked present and the rest absent. You can still change it in Attendance.')}
          />
        )}
        <div className="flex justify-end gap-2 pt-1">
          <Button variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button loading={book.isPending} onClick={submit}>
            {when === 'now' ? <Radio className="h-4 w-4" /> : <CalendarPlus className="h-4 w-4" />}
            {when === 'now' ? tr('Start class') : tr('Book class')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

/* ---- Cancel and report -------------------------------------------------------------------- */

function CancelDialog({ session, onClose, onCancelled }: { session: LiveSession | null; onClose: () => void; onCancelled: () => void }) {
  const { push } = useToast();
  const [reason, setReason] = useState('');
  const cancel = useMutation({
    mutationFn: (s: LiveSession) => apiRequest<LiveSession>(`${apiBase(s.kind)}/${s.id}/cancel`, {
      method: 'POST',
      body: JSON.stringify({ reason: reason.trim() || null }),
    }),
    onSuccess: () => {
      push('success', tr('Cancelled. Everyone invited has been told.'));
      setReason('');
      onCancelled();
      onClose();
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Modal
      open={session !== null}
      onClose={onClose}
      title={session?.kind === 'ParentMeeting' ? tr('Cancel this meeting?') : tr('Cancel this class?')}
      subtitle={session ? `${sessionTitle(session)} · ${fmtWhen(session.scheduledStartUtc, session.scheduledEndUtc)}` : undefined}
    >
      <div className="space-y-4">
        <Field label={`${tr('Reason')} (${tr('Optional')})`} hint={tr('Everyone invited gets a message with this reason.')}>
          <Input value={reason} maxLength={300} onChange={(e) => setReason(e.target.value)} />
        </Field>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>{tr('Keep it')}</Button>
          <Button variant="danger" loading={cancel.isPending} onClick={() => session && cancel.mutate(session)}>
            <XCircle className="h-4 w-4" /> {tr('Cancel::booking')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

function ReportDialog({ session, onClose }: { session: LiveSession | null; onClose: () => void }) {
  const T = useTerms();
  const reportQ = useQuery({
    queryKey: ['live-report', session?.id],
    queryFn: () => apiRequest<LiveReport>(`${apiBase(session!.kind)}/${session!.id}/attendees`),
    enabled: session !== null,
    refetchInterval: session?.status === 'Live' ? 10_000 : false,
  });
  const report = reportQ.data;
  const invited = report?.attendees.filter((a) => a.roleCode === 'STUDENT' || a.roleCode === 'PARENT') ?? [];
  const joined = invited.filter((a) => a.joined).length;

  return (
    <Modal open={session !== null} onClose={onClose} title={tr('Who joined')} subtitle={session ? sessionTitle(session) : undefined} maxWidth="max-w-2xl">
      {reportQ.isLoading || !report ? (
        reportQ.isError ? <ErrorState message={(reportQ.error as Error).message} onRetry={() => reportQ.refetch()} /> : <Spinner />
      ) : (
        <div className="space-y-3">
          <p className="text-[13px] text-slate-600 dark:text-slate-300">
            {tr('{joined} of {total} joined', { joined, total: invited.length })}
            {report.session.attendanceFilled && ` · ${tr('Attendance filled in')}`}
          </p>
          {!report.timesAreExact && (
            <p className="text-xs text-slate-500">{tr('Joining times show when people pressed Join; minutes aren’t available.')}</p>
          )}
          <div className="max-h-[60vh] overflow-y-auto rounded-xl border border-line">
            <ul className="divide-y divide-line">
              {report.attendees.map((a, i) => (
                <li key={a.userId ?? `${a.name}-${i}`} className="flex flex-wrap items-center gap-3 px-4 py-2.5">
                  <Avatar name={a.name} size="sm" />
                  <div className="min-w-0 flex-1">
                    <p className="text-[13px] font-semibold text-slate-900 dark:text-white">
                      {a.rollNumber ? <span className="mr-1.5 tabular-nums text-slate-400">{a.rollNumber}</span> : null}
                      {a.name}
                    </p>
                    <p className="text-xs text-slate-500">
                      {[roleLabel(a.roleCode, T.Teacher),
                        a.joined && a.firstJoinedAtUtc ? tr('joined {time}', { time: fmtClock(a.firstJoinedAtUtc) }) : null,
                        a.joined && report.timesAreExact ? fmtMinutes(a.minutesAttended) : null,
                        a.removed ? tr('removed by the host') : null].filter(Boolean).join(' · ')}
                    </p>
                  </div>
                  {a.isOnline && <Badge tone="success" live>{tr('In the call')}</Badge>}
                  {a.attendance ? (
                    <Badge tone={ATTENDANCE_TONE[a.attendance]}>{attendanceLabel(a.attendance)}</Badge>
                  ) : !a.joined ? (
                    <Badge tone="neutral">{tr('Didn’t join')}</Badge>
                  ) : null}
                </li>
              ))}
            </ul>
          </div>
        </div>
      )}
    </Modal>
  );
}
