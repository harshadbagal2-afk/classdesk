import { useEffect, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { QRCodeSVG } from 'qrcode.react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { AlertTriangle, CalendarX2, Check, CheckCheck, QrCode, RefreshCw, Save } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import { Badge, Button, Card, CardHeader, EmptyState, Field, Input, Modal, PageHeader, Select, Spinner, Tabs } from '../../components/ui';
import { apiRequest, ApiClientError } from '../../lib/api';
import { axisTick, chartBarCursor, chartColors, ChartGradient, chartMotion, ChartTooltip } from '../../components/charts';
import { fmtDate, fmtDayMonth, localDateInput } from '../../lib/format';
import { tr } from '../../lib/i18n';
import { prefersReducedMotion } from '../../lib/motion';
import { useMySections } from '../../lib/teaching';
import type {
  AttendanceMode, AttendanceSessionDetail, AttendanceStatus, LowAttendanceStudent,
  QrCodeResponse, SectionDailyTrend, Subject,
} from '../../types/api';

type Tab = 'mark' | 'alerts' | 'trend';
const STATUSES: { value: AttendanceStatus; short: string; cls: string }[] = [
  { value: 'Present', short: 'P', cls: 'bg-emerald-600 text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.18),0_1px_2px_rgb(4_120_87/0.3),0_4px_10px_-4px_rgb(5_150_105/0.55)]' },
  { value: 'Absent', short: 'A', cls: 'bg-rose-600 text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.18),0_1px_2px_rgb(159_18_57/0.3),0_4px_10px_-4px_rgb(225_29_72/0.55)]' },
  { value: 'Late', short: 'L', cls: 'bg-amber-500 text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.2),0_1px_2px_rgb(180_83_9/0.3),0_4px_10px_-4px_rgb(245_158_11/0.55)]' },
  { value: 'Leave', short: 'LV', cls: 'bg-sky-600 text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.18),0_1px_2px_rgb(3_105_161/0.3),0_4px_10px_-4px_rgb(2_132_199/0.55)]' },
];

/** Quick springy press on a status button (Web Animations: nothing is left on the element afterwards). */
function pop(el: Element | null | undefined, delay = 0) {
  if (!el || prefersReducedMotion() || typeof (el as HTMLElement).animate !== 'function') return;
  (el as HTMLElement).animate(
    [{ transform: 'scale(0.84)' }, { transform: 'scale(1.08)', offset: 0.55 }, { transform: 'scale(1)' }],
    { duration: 260, delay, easing: 'cubic-bezier(0.22, 1, 0.36, 1)' },
  );
}

/** Translated name of an attendance status (the value sent to the API stays English). Call at render time. */
function statusLabel(status: AttendanceStatus): string {
  switch (status) {
    case 'Present': return tr('Present');
    case 'Absent': return tr('Absent');
    case 'Late': return tr('Late');
    case 'Leave': return tr('Leave');
    default: return status;
  }
}

export function AttendancePage() {
  const { isAdmin, isTeacher } = useAuth();
  const [tab, setTab] = useState<Tab>(isAdmin || isTeacher ? 'mark' : 'alerts');
  const T = useTerms();

  return (
    <div>
      <PageHeader
        title={tr('Attendance')}
        subtitle={tr('Daily or period-wise roll call, one-tap mark-all, QR check-in and low-attendance alerts.')}
      />

      <Tabs
        tabs={[
          ...(isAdmin || isTeacher ? [{ value: 'mark' as const, label: tr('Take attendance') }] : []),
          { value: 'alerts', label: tr('Low attendance') },
          { value: 'trend', label: tr('{Section} trend', { Section: T.Section }) },
        ]}
        value={tab}
        onChange={setTab}
      />

      {tab === 'mark' && <MarkAttendanceTab isAdmin={isAdmin} />}
      {tab === 'alerts' && <LowAttendanceTab />}
      {tab === 'trend' && <TrendTab />}
    </div>
  );
}

function MarkAttendanceTab({ isAdmin }: { isAdmin: boolean }) {
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const T = useTerms();

  // Teachers only get their own classes (their class first); admins get every class.
  const mine = useMySections(selectedYearId);
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const allSections = mine.sections;

  const [sectionId, setSectionId] = useState('');
  const [date, setDate] = useState(() => localDateInput());
  const [mode, setMode] = useState<AttendanceMode>('Daily');
  const [subjectId, setSubjectId] = useState('');
  const activeSection = mine.pick(sectionId);

  const [draft, setDraft] = useState<Record<string, { status: AttendanceStatus; remarks: string }>>({});
  const [qrData, setQrData] = useState<QrCodeResponse | null>(null);
  const [qrSecondsLeft, setQrSecondsLeft] = useState(0);
  // Brief "Saved" tick on the save button after a successful save.
  const [justSaved, setJustSaved] = useState(false);
  const rosterRef = useRef<HTMLTableSectionElement>(null);

  useEffect(() => {
    if (!justSaved) return;
    const t = window.setTimeout(() => setJustSaved(false), 1800);
    return () => window.clearTimeout(t);
  }, [justSaved]);

  const sessionQ = useQuery({
    queryKey: ['attendance-session', activeSection, date, mode, subjectId, selectedYearId],
    queryFn: () => {
      const p = new URLSearchParams({ sectionId: activeSection, date, mode });
      if (mode === 'PeriodWise' && subjectId) p.set('subjectId', subjectId);
      if (selectedYearId) p.set('academicYearId', selectedYearId);
      return apiRequest<AttendanceSessionDetail>(`/attendance/session?${p}`);
    },
    enabled: Boolean(activeSection && (mode === 'Daily' || subjectId)),
  });

  useEffect(() => {
    if (!sessionQ.data) return;
    const map: Record<string, { status: AttendanceStatus; remarks: string }> = {};
    sessionQ.data.students.forEach((s) => {
      map[s.studentId] = { status: s.status, remarks: s.remarks ?? '' };
    });
    setDraft(map);
  }, [sessionQ.data]);

  useEffect(() => {
    if (!qrData) return;
    const tick = () => {
      const left = Math.max(0, Math.round((new Date(qrData.expiresAtUtc).getTime() - Date.now()) / 1000));
      setQrSecondsLeft(left);
    };
    tick();
    const timer = setInterval(tick, 1000);
    return () => clearInterval(timer);
  }, [qrData]);

  const save = useMutation({
    mutationFn: () =>
      apiRequest<AttendanceSessionDetail>('/attendance/sessions', {
        method: 'POST',
        body: JSON.stringify({
          academicYearId: selectedYearId,
          sectionId: activeSection,
          mode,
          attendanceDate: date,
          subjectId: mode === 'PeriodWise' ? subjectId : null,
          timetableSlotId: null,
          records: (sessionQ.data?.students ?? []).map((s) => ({
            studentId: s.studentId,
            status: draft[s.studentId]?.status ?? 'Present',
            remarks: draft[s.studentId]?.remarks || null,
          })),
        }),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['attendance-session'] });
      qc.invalidateQueries({ queryKey: ['low-attendance'] });
      qc.invalidateQueries({ queryKey: ['section-trend'] });
      setJustSaved(true);
      push('success', tr('Attendance saved.'));
    },
    onError: (e: ApiClientError) => {
      if (e.errors?.[0]?.code === 'PERIOD_CANCELLED') {
        // The class was cancelled after the roster loaded: reload so the notice shows.
        qc.invalidateQueries({ queryKey: ['attendance-session'] });
        push('error', tr('This class is cancelled for that date, so attendance can’t be taken for it.'));
        return;
      }
      push('error', e);
    },
  });

  const generateQr = useMutation({
    mutationFn: (sessionId: string) => apiRequest<QrCodeResponse>(`/attendance/sessions/${sessionId}/qr`, { method: 'POST' }),
    onSuccess: (data) => setQrData(data),
    onError: (e: ApiClientError) => push('error', e),
  });

  const markAllPresent = () => {
    setDraft((prev) => {
      const next = { ...prev };
      Object.keys(next).forEach((id) => { next[id] = { ...next[id], status: 'Present' }; });
      return next;
    });
    // A light wave down the roster confirms every row changed (capped so long lists don't wait).
    requestAnimationFrame(() => {
      rosterRef.current?.querySelectorAll('button[data-status="Present"]').forEach((el, i) => pop(el, Math.min(i, 24) * 14));
    });
  };

  const students = sessionQ.data?.students ?? [];
  // An admin cancelled this subject's class(es) for the date: the roster is shown but can't be saved.
  const cancelled = mode === 'PeriodWise' && sessionQ.data?.isCancelled === true;
  const counts = students.reduce(
    (acc, s) => {
      const st = draft[s.studentId]?.status ?? s.status;
      acc[st]++;
      return acc;
    },
    { Present: 0, Absent: 0, Late: 0, Leave: 0 },
  );

  return (
    <Card className="p-5">
      <div className="mb-4 grid grid-cols-1 gap-3 @xl:grid-cols-2 @3xl:grid-cols-4">
        <Field label={T.Section}>
          <Select value={activeSection} onChange={(e) => setSectionId(e.target.value)}>
            {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('Date')}><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></Field>
        <Field label={tr('Mode')}>
          <Select value={mode} onChange={(e) => setMode(e.target.value as AttendanceMode)}>
            <option value="Daily">{tr('Daily')}</option>
            <option value="PeriodWise">{tr('Period-wise (by subject)')}</option>
          </Select>
        </Field>
        {mode === 'PeriodWise' && (
          <Field label={tr('Subject')}>
            <Select value={subjectId} onChange={(e) => setSubjectId(e.target.value)}>
              <option value="">{tr('Select subject...')}</option>
              {(subjectsQ.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
            </Select>
          </Field>
        )}
      </div>

      {sessionQ.isLoading ? (
        <Spinner />
      ) : mode === 'PeriodWise' && !subjectId ? (
        <EmptyState icon={<CheckCheck className="h-5 w-5" />} title={tr('Select a subject')} description={tr('Choose the subject to load period-wise attendance roster.')} />
      ) : (
        <>
          {cancelled && (
            <div role="status" className="cd-msg-in mb-4 flex items-start gap-3 rounded-xl border border-rose-200 bg-rose-50/70 px-3.5 py-3 dark:border-rose-500/25 dark:bg-rose-500/[0.07]">
              <CalendarX2 className="mt-0.5 h-4 w-4 shrink-0 text-rose-600 dark:text-rose-400" aria-hidden="true" />
              <div className="min-w-0 text-[13px]">
                <p className="font-semibold text-rose-800 dark:text-rose-200">{tr('This class is cancelled for this date.')}</p>
                {sessionQ.data?.cancelReason && (
                  <p className="mt-0.5 text-rose-700 dark:text-rose-300">{tr('Reason: {reason}', { reason: sessionQ.data.cancelReason })}</p>
                )}
                <p className="mt-0.5 text-xs text-slate-600 dark:text-slate-300">
                  {isAdmin
                    ? tr('Attendance can’t be taken for a cancelled class. If it is going ahead, restore it under Timetable → Period changes.')
                    : tr('Attendance can’t be taken for a cancelled class.')}
                </p>
              </div>
            </div>
          )}
          <div className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface-2 px-3 py-2.5">
            <div className="flex flex-wrap items-center gap-1.5 tabular-nums">
              <Badge tone="success" dot>{tr('{n} present', { n: counts.Present })}</Badge>
              <Badge tone="danger" dot>{tr('{n} absent', { n: counts.Absent })}</Badge>
              <Badge tone="warning" dot>{tr('{n} late', { n: counts.Late })}</Badge>
              <Badge tone="info" dot>{tr('{n} on leave', { n: counts.Leave })}</Badge>
              {sessionQ.data?.isLockedForTeacher && !isAdmin && <Badge tone="danger">{tr('Locked for {teachers}', { teachers: T.teachers })}</Badge>}
            </div>
            <div className="flex flex-wrap gap-2">
              <Button size="sm" variant="secondary" onClick={markAllPresent} disabled={cancelled}>
                <CheckCheck className="h-3.5 w-3.5" /> {tr('Mark all present')}
              </Button>
              <Button
                size="sm"
                variant="secondary"
                disabled={!sessionQ.data?.sessionId || cancelled}
                loading={generateQr.isPending}
                onClick={() => sessionQ.data?.sessionId && generateQr.mutate(sessionQ.data.sessionId)}
              >
                <QrCode className="h-3.5 w-3.5" /> {tr('QR check-in')}
              </Button>
              <Button size="sm" loading={save.isPending} onClick={() => save.mutate()} disabled={cancelled}>
                {!save.isPending && (justSaved ? <Check className="cd-pop h-3.5 w-3.5" /> : <Save className="h-3.5 w-3.5" />)}
                {justSaved ? tr('Saved') : tr('Save attendance')}
              </Button>
            </div>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="border-b border-slate-200 text-xs uppercase text-slate-500 dark:border-slate-800">
                <tr>
                  <th className="py-2 pr-3">{tr('Roll')}</th>
                  <th className="py-2 pr-3">{tr('Student')}</th>
                  <th className="py-2 pr-3">{tr('Status')}</th>
                  <th className="py-2">{tr('Remarks')}</th>
                </tr>
              </thead>
              <tbody ref={rosterRef} className="divide-y divide-slate-100 dark:divide-slate-800">
                {students.map((st) => {
                  const row = draft[st.studentId] ?? { status: st.status, remarks: st.remarks ?? '' };
                  return (
                    <tr key={st.studentId}>
                      <td className="py-2.5 pr-3 text-xs font-medium text-slate-500 tabular-nums">{st.rollNumber}</td>
                      <td className="py-2.5 pr-3">
                        <div className="font-medium text-slate-900 dark:text-white">{st.fullName}</div>
                        <div className="text-[11px] text-slate-400">{st.admissionNumber}</div>
                      </td>
                      <td className="py-2.5 pr-3">
                        <div className="inline-flex gap-1">
                          {STATUSES.map((opt) => (
                            <button
                              key={opt.value}
                              type="button"
                              data-status={opt.value}
                              disabled={cancelled}
                              onClick={(e) => {
                                if (row.status !== opt.value) pop(e.currentTarget);
                                setDraft((prev) => ({ ...prev, [st.studentId]: { ...row, status: opt.value } }));
                              }}
                              title={statusLabel(opt.value)}
                              aria-pressed={row.status === opt.value}
                              aria-label={`${statusLabel(opt.value)} — ${st.fullName}`}
                              className={`h-8 w-9 rounded-lg text-xs font-bold transition-[background-color,border-color,color,box-shadow] duration-150 cursor-pointer disabled:cursor-not-allowed disabled:opacity-50 ${
                                row.status === opt.value
                                  ? opt.cls
                                  : 'border border-slate-200 bg-white text-slate-500 hover:bg-slate-100 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-400'
                              }`}
                            >
                              {opt.short}
                            </button>
                          ))}
                        </div>
                      </td>
                      <td className="py-2.5">
                        <Input
                          value={row.remarks}
                          onChange={(e) => setDraft((prev) => ({ ...prev, [st.studentId]: { ...row, remarks: e.target.value } }))}
                          placeholder={tr('Optional note...')}
                          className="h-8 text-xs"
                          disabled={cancelled}
                        />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </>
      )}

      <Modal open={Boolean(qrData)} onClose={() => setQrData(null)} title={tr('QR check-in')} subtitle={tr('Students check in from the ClassDesk app. The code changes every 60 seconds.')}>
        {qrData && (
          <div className="flex flex-col items-center gap-4 text-center">
            <div key={qrData.qrToken} className={`cd-fade rounded-2xl border border-line bg-white p-5 shadow-sm transition-opacity ${qrSecondsLeft > 0 ? '' : 'opacity-30'}`}>
              {/* Same `sessionId|qrToken` payload the teacher app shows — the student app parses this format. */}
              <QRCodeSVG value={`${qrData.sessionId}|${qrData.qrToken}`} size={210} />
            </div>
            <div className="w-full max-w-[16rem]">
              <div className="mb-1.5 flex items-center justify-between text-xs">
                <span className="text-slate-500 dark:text-slate-400">{qrSecondsLeft > 0 ? tr('Expires in') : tr('Expired')}</span>
                <span className={`font-display font-bold tabular-nums ${qrSecondsLeft <= 10 ? 'text-rose-600 dark:text-rose-400' : 'text-slate-900 dark:text-white'}`}>
                  {tr('{n}s', { n: Math.max(0, qrSecondsLeft) })}
                </span>
              </div>
              <div className="h-1.5 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                <div
                  className={`h-full rounded-full transition-[width] duration-1000 ease-linear ${qrSecondsLeft <= 10 ? 'bg-rose-500' : 'bg-indigo-500'}`}
                  style={{ width: `${Math.max(0, Math.min(100, (qrSecondsLeft / 60) * 100))}%` }}
                />
              </div>
            </div>
            <details className="w-full text-left">
              <summary className="cursor-pointer text-center text-xs font-medium text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-200">
                {tr("Can't scan? Show the code to type in")}
              </summary>
              <div className="mt-2 break-all rounded-lg bg-surface-2 px-3 py-2 font-mono text-[11px] text-slate-600 dark:text-slate-300">
                {qrData.sessionId}|{qrData.qrToken}
              </div>
            </details>
            <Button size="sm" onClick={() => generateQr.mutate(qrData.sessionId)} loading={generateQr.isPending}>
              <RefreshCw className="h-3.5 w-3.5" /> {tr('New code')}
            </Button>
          </div>
        )}
      </Modal>
    </Card>
  );
}

function LowAttendanceTab() {
  const { selectedYearId } = useAcademicYear();
  const T = useTerms();
  const [threshold, setThreshold] = useState(75);
  const lowsQ = useQuery({
    queryKey: ['low-attendance', selectedYearId, threshold],
    queryFn: () => apiRequest<LowAttendanceStudent[]>(`/attendance/low-attendance?thresholdPercent=${threshold}${selectedYearId ? `&academicYearId=${selectedYearId}` : ''}`),
  });

  return (
    <Card className="p-5">
      <CardHeader
        title={tr('Students below threshold')}
        subtitle={tr('Parents are alerted automatically when a student drops below this level.')}
        action={
          <label className="flex items-center gap-2 text-xs font-medium text-slate-500 dark:text-slate-400">
            {tr('Threshold')}
            <div className="relative">
              <Input type="number" min={1} max={100} value={threshold} onChange={(e) => setThreshold(Number(e.target.value) || 75)} className="w-20 pr-7" />
              <span className="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-xs text-slate-400">%</span>
            </div>
          </label>
        }
      />

      {lowsQ.isLoading ? <Spinner /> : (lowsQ.data?.length ?? 0) === 0 ? (
        <EmptyState icon={<AlertTriangle className="h-5 w-5" />} title={tr('All students meet threshold')} description={tr('No student is currently below {threshold}% attendance.', { threshold })} />
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-slate-200 text-xs uppercase text-slate-500 dark:border-slate-800">
              <tr>
                <th className="py-2 pr-4">{tr('Student')}</th>
                <th className="py-2 pr-4">{T.Cls}</th>
                <th className="py-2 pr-4">{tr('Present / Total')}</th>
                <th className="py-2 pr-4">{tr('Absent')}</th>
                <th className="py-2">{tr('Attendance %')}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {lowsQ.data!.map((s) => (
                <tr key={s.studentId}>
                  <td className="py-2.5 pr-4">
                    <div className="font-semibold">{s.fullName}</div>
                    <div className="text-xs text-slate-500">{s.admissionNumber}</div>
                  </td>
                  <td className="py-2.5 pr-4 text-xs">{s.classRoomName} {s.sectionName}</td>
                  <td className="py-2.5 pr-4 text-xs tabular-nums">{s.presentCount + s.lateCount} / {s.totalCount}</td>
                  <td className="py-2.5 pr-4 text-xs tabular-nums text-rose-600 font-semibold">{s.absentCount}</td>
                  <td className="py-2.5">
                    <Badge tone="danger">{s.percentage}%</Badge>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
}

function TrendTab() {
  const { selectedYearId } = useAcademicYear();
  const T = useTerms();
  const mine = useMySections(selectedYearId);
  const allSections = mine.sections;
  const [sectionId, setSectionId] = useState('');
  const activeSec = mine.pick(sectionId);

  const [from, setFrom] = useState(() => localDateInput(-14));
  const [to, setTo] = useState(() => localDateInput());

  const trendQ = useQuery({
    queryKey: ['section-trend', activeSec, from, to, selectedYearId],
    queryFn: () => apiRequest<SectionDailyTrend[]>(`/attendance/section-trend?sectionId=${activeSec}&from=${from}&to=${to}${selectedYearId ? `&academicYearId=${selectedYearId}` : ''}`),
    enabled: Boolean(activeSec),
  });

  return (
    <Card className="p-5">
      <div className="mb-5 grid grid-cols-1 gap-3 sm:grid-cols-3">
        <Field label={T.Section}>
          <Select value={activeSec} onChange={(e) => setSectionId(e.target.value)}>
            {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('From')}><Input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></Field>
        <Field label={tr('To')}><Input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></Field>
      </div>

      {trendQ.isLoading ? <Spinner /> : (trendQ.data?.length ?? 0) === 0 ? (
        <p className="py-12 text-center text-xs text-slate-500">{tr('No attendance sessions recorded in this date range.')}</p>
      ) : (
        <div className="h-72">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={trendQ.data} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
              <defs>
                <ChartGradient id="cdSectionTrend" color={chartColors.brand} from={1} to={0.72} />
              </defs>
              <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
              <XAxis dataKey="date" tick={axisTick} axisLine={false} tickLine={false} minTickGap={16} tickFormatter={(v: string) => fmtDayMonth(v, v)} />
              <YAxis tick={axisTick} axisLine={false} tickLine={false} domain={[0, 100]} unit="%" />
              <Tooltip content={<ChartTooltip valueFormatter={(v) => `${v}%`} labelFormatter={(l) => fmtDate(l, l)} />} cursor={chartBarCursor} />
              <Bar dataKey="percentage" name={tr('Attendance %')} fill="url(#cdSectionTrend)" radius={[6, 6, 2, 2]} maxBarSize={40} {...chartMotion(100)} />
            </BarChart>
          </ResponsiveContainer>
        </div>
      )}
    </Card>
  );
}
