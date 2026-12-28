import { useState, type ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { Area, AreaChart, Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import {
  AlertTriangle, ArrowRight, ArrowUpRight, Award, CheckCircle2, CreditCard, GraduationCap, Laptop, PenSquare, Receipt,
  UserCheck, Users, Wallet,
} from 'lucide-react';
import { useAcademicYear, useAuth, useTerms } from '../../app/providers';
import { axisTick, categoricalPalette, chartActiveDot, chartBarCursor, chartColors, chartMotion, ChartTooltip } from '../../components/charts';
import { Avatar, Card, CardHeader, ErrorState, Input, SegmentedControl, Skeleton } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { fmtDateRange, fmtDayMonth, localDateInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle } from '../../lib/motion';
import type { AdminDashboard } from '../../types/api';
import { GreetingHero } from './GreetingHero';

const fmtInr = (minor: number) => `₹${(minor / 100).toLocaleString('en-IN', { maximumFractionDigits: 0 })}`;
const fmtInrCompact = (rupees: number) =>
  rupees >= 1_00_00_000 ? `₹${(rupees / 1_00_00_000).toFixed(1)}Cr` : rupees >= 1_00_000 ? `₹${(rupees / 1_00_000).toFixed(1)}L` : rupees >= 1000 ? `₹${(rupees / 1000).toFixed(0)}k` : `₹${rupees}`;

/** Decimals the API value really has (max 2), so a counted-up percentage lands exactly where the plain one did. */
function decimalsOf(v: number) {
  if (!Number.isFinite(v) || Number.isInteger(v)) return 0;
  const s = String(v);
  return Math.min(2, s.length - s.indexOf('.') - 1);
}

/** A percentage that counts up: "87.5%". */
function Pct({ value }: { value: number }) {
  return <AnimatedNumber value={value} decimals={decimalsOf(value)} suffix="%" />;
}

/** Payment mode from the API (PaymentMode enum) → label in the chosen language. */
function modeLabel(mode: string) {
  switch (mode) {
    case 'Razorpay': return tr('Online');
    case 'BankTransfer': return tr('Bank transfer');
    case 'Upi': return tr('UPI');
    case 'Cash': return tr('Cash');
    case 'Cheque': return tr('Cheque');
    default: return mode;
  }
}

const LINK_CLS = 'inline-flex items-center gap-1 text-xs font-semibold text-slate-500 transition-colors hover:text-indigo-600 dark:text-slate-400 dark:hover:text-indigo-400';

export function DashboardPage() {
  const { user } = useAuth();
  const { selectedYear, selectedYearId } = useAcademicYear();
  const [preset, setPreset] = useState<string>('AcademicYear');
  const [fromDate, setFromDate] = useState(() => localDateInput(-30));
  const [toDate, setToDate] = useState(() => localDateInput());
  const T = useTerms();

  const PRESETS = [
    { value: 'Today', label: tr('Today') },
    { value: 'ThisWeek', label: tr('Week') },
    { value: 'ThisMonth', label: tr('Month') },
    { value: 'ThisYear', label: tr('Year') },
    { value: 'AcademicYear', label: T.AcademicYear },
    { value: 'Custom', label: tr('Custom') },
  ] as const;

  const dashQ = useQuery({
    queryKey: ['admin-dashboard', preset, fromDate, toDate, selectedYearId],
    queryFn: () => {
      const p = new URLSearchParams({ preset });
      if (selectedYearId) p.set('academicYearId', selectedYearId);
      if (preset === 'Custom') {
        p.set('fromDate', fromDate);
        p.set('toDate', toDate);
      }
      return apiRequest<AdminDashboard>(`/dashboard?${p}`);
    },
  });

  const d = dashQ.data;
  const todayLabel = new Date().toLocaleDateString(localeTag(), { weekday: 'long', day: 'numeric', month: 'long' });
  const firstName = user?.fullName?.split(' ')[0] ?? tr('there');

  return (
    <div className="space-y-5">
      {/* Header */}
      <GreetingHero
        eyebrow={
          <>
            {todayLabel}
            {selectedYear?.name ? ` · ${selectedYear.name}` : ''}
          </>
        }
        name={firstName}
        subtitle={tr('Here’s what’s happening across your {institute}.', { institute: T.institute })}
        actions={
          <>
            <SegmentedControl options={PRESETS} value={preset} onChange={setPreset} ariaLabel={tr('Date range')} />
            {preset === 'Custom' && (
              <div className="cd-rise flex flex-wrap items-center gap-2" style={delayStyle(0, { ['--cd-rise-y' as string]: '-4px' })}>
                <Input type="date" value={fromDate} onChange={(e) => setFromDate(e.target.value)} className="w-40" aria-label={tr('From date')} />
                <span className="text-xs text-slate-400">{tr('to')}</span>
                <Input type="date" value={toDate} onChange={(e) => setToDate(e.target.value)} className="w-40" aria-label={tr('To date')} />
              </div>
            )}
          </>
        }
      />

      {dashQ.isError ? (
        <ErrorState message={(dashQ.error as Error)?.message ?? tr('Unable to load dashboard.')} onRetry={() => dashQ.refetch()} />
      ) : dashQ.isLoading || !d ? (
        <DashboardSkeleton />
      ) : (
        <DashboardContent d={d} />
      )}
    </div>
  );
}

/** Tailwind needs whole class names in the source, so the column counts are spelled out. */
const KPI_COLS = ['', '', '@md:grid-cols-2', '@md:grid-cols-2 @3xl:grid-cols-3', '@md:grid-cols-2 @3xl:grid-cols-4'];

function DashboardContent({ d }: { d: AdminDashboard }) {
  const T = useTerms();
  // Cards of features switched off for the institute are left out.
  const { access } = useAuth();
  const attendanceOn = access.hasModule('ATTENDANCE');
  const feesOn = access.hasModule('FEES');
  const marksOn = access.hasModule('MARKS');
  const examsOn = access.hasModule('EXAMS');
  const homeworkOn = access.hasModule('HOMEWORK');
  const pulseCards = (examsOn ? 1 : 0) + (homeworkOn ? 1 : 0);
  const kpiCount = 1 + (attendanceOn ? 1 : 0) + (feesOn ? 2 : 0);

  const collectionRate = d.feesExpectedMinor > 0 ? Math.round((d.feesCollectedMinor / d.feesExpectedMinor) * 100) : 0;
  const belowThreshold = d.lowestAttendanceStudents.filter((s) => s.percentage < 75).length;
  const modeTotal = d.feeByPaymentMode.reduce((sum, m) => sum + m.collectedMinor, 0);
  const monthly = d.monthlyFeeCollections.map((m) => ({ month: m.month, amount: m.collectedMinor / 100, payments: m.paymentCount }));

  return (
    <>
      {/* KPIs */}
      <div className={`cd-stagger grid grid-cols-1 gap-4 ${KPI_COLS[kpiCount]}`} style={{ ['--cd-step' as string]: '55ms' }}>
        <KpiCard
          label={tr('Students')}
          value={<AnimatedNumber value={d.totalStudents} />}
          meta={tr('{active} active · {newCount} new', { active: d.activeStudents, newCount: d.newAdmissions })}
          icon={<GraduationCap className="h-4 w-4" />}
          tone="brand"
          href="/students"
        />
        {attendanceOn && (
          <KpiCard
            label={tr('Attendance')}
            value={<Pct value={d.overallAttendancePercent} />}
            meta={belowThreshold > 0 ? tr('{n} below 75%', { n: belowThreshold }) : tr('All above 75%')}
            metaTone={belowThreshold > 0 ? 'warning' : 'positive'}
            icon={<UserCheck className="h-4 w-4" />}
            tone="emerald"
            progress={d.overallAttendancePercent}
            href="/attendance"
          />
        )}
        {feesOn && (
          <KpiCard
            label={tr('Fees collected')}
            value={<AnimatedNumber value={d.feesCollectedMinor} format={fmtInr} />}
            meta={tr('{rate}% of {total}', { rate: collectionRate, total: fmtInrCompact(d.feesExpectedMinor / 100) })}
            metaTone={collectionRate >= 90 ? 'positive' : 'neutral'}
            icon={<Receipt className="h-4 w-4" />}
            tone="violet"
            progress={collectionRate}
            href="/fees"
          />
        )}
        {feesOn && (
          <KpiCard
            label={tr('Pending fees')}
            value={<AnimatedNumber value={d.feesPendingMinor} format={fmtInr} />}
            meta={d.feesOverdueMinor > 0 ? tr('{amount} overdue', { amount: fmtInr(d.feesOverdueMinor) }) : tr('Nothing overdue')}
            metaTone={d.feesOverdueMinor > 0 ? 'negative' : 'positive'}
            icon={<CreditCard className="h-4 w-4" />}
            tone="amber"
            href="/fees"
          />
        )}
      </div>

      {/* Attendance trend + academics pulse */}
      {(attendanceOn || pulseCards > 0) && (
      <div className={`grid grid-cols-1 gap-4 ${attendanceOn && pulseCards > 0 ? '@4xl:grid-cols-3' : ''}`}>
        {attendanceOn && (
        <Card className={`p-5 ${pulseCards > 0 ? '@4xl:col-span-2' : ''}`}>
          <CardHeader
            title={tr('Attendance trend')}
            subtitle={fmtDateRange(d.filter.fromDate, d.filter.toDate)}
            action={<Link to="/attendance" className={LINK_CLS}>{tr('Open')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
          />
          <div className="h-64">
            {d.attendanceTrend.length === 0 ? (
              <ChartEmpty text={tr('No attendance recorded in this period.')} />
            ) : (
              <ResponsiveContainer width="100%" height="100%">
                <AreaChart data={d.attendanceTrend} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
                  <defs>
                    <linearGradient id="cdAttArea" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor={chartColors.emerald} stopOpacity={0.28} />
                      <stop offset="100%" stopColor={chartColors.emerald} stopOpacity={0} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                  <XAxis dataKey="date" tick={axisTick} axisLine={false} tickLine={false} minTickGap={24} tickFormatter={(v: string) => fmtDayMonth(v, v)} />
                  <YAxis domain={[0, 100]} unit="%" tick={axisTick} axisLine={false} tickLine={false} />
                  <Tooltip content={<ChartTooltip valueFormatter={(v) => `${v}%`} />} cursor={{ stroke: chartColors.grid, strokeWidth: 1 }} />
                  <Area
                    type="monotone"
                    dataKey="percentage"
                    name={tr('Attendance')}
                    stroke={chartColors.emerald}
                    strokeWidth={2.25}
                    fill="url(#cdAttArea)"
                    activeDot={chartActiveDot(chartColors.emerald)}
                    {...chartMotion(150)}
                  />
                </AreaChart>
              </ResponsiveContainer>
            )}
          </div>
        </Card>
        )}

        {pulseCards > 0 && (
        <div
          className={`grid grid-cols-1 gap-4 ${
            attendanceOn ? '@2xl:grid-cols-2 @4xl:grid-cols-1' : pulseCards === 2 ? '@2xl:grid-cols-2' : ''
          }`}
        >
          {examsOn && (
          <Card className="p-5">
            <CardHeader
              title={tr('Online exams')}
              icon={<Laptop className="h-4 w-4" />}
              action={<Link to="/exams" className={LINK_CLS}>{tr('Manage')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
              className="mb-5"
            />
            <div className="grid grid-cols-3 divide-x divide-line rounded-xl border border-line bg-surface-2">
              <Stat label={tr('Upcoming')} value={d.exams.upcoming} />
              <Stat label={tr('Live')} value={d.exams.running} tone={d.exams.running > 0 ? 'emerald' : undefined} pulse={d.exams.running > 0} />
              <Stat label={tr('Completed')} value={d.exams.completed} />
            </div>
            <p className="mt-4 flex items-center justify-between text-xs text-slate-500 dark:text-slate-400">
              {tr('Average score')}
              <strong className="font-display text-sm font-bold text-slate-900 dark:text-white"><Pct value={d.exams.averageScorePercent} /></strong>
            </p>
          </Card>
          )}

          {homeworkOn && (
          <Card className="p-5">
            <CardHeader
              title={tr('Homework submissions')}
              icon={<PenSquare className="h-4 w-4" />}
              action={<span className="font-display text-xl font-extrabold tabular-nums text-slate-900 dark:text-white"><Pct value={d.homework.submissionRatePercent} /></span>}
              className="mb-4"
            />
            <ProgressBar value={d.homework.submissionRatePercent} tone="brand" delay={260} />
            <p className="mt-3 text-xs text-slate-500 dark:text-slate-400">
              {d.homework.totalAssignments === 1
                ? tr('{submitted} of {expected} across {n} assignment', {
                    submitted: d.homework.totalSubmissions.toLocaleString('en-IN'),
                    expected: d.homework.expectedSubmissions.toLocaleString('en-IN'),
                    n: d.homework.totalAssignments,
                  })
                : tr('{submitted} of {expected} across {n} assignments', {
                    submitted: d.homework.totalSubmissions.toLocaleString('en-IN'),
                    expected: d.homework.expectedSubmissions.toLocaleString('en-IN'),
                    n: d.homework.totalAssignments,
                  })}
            </p>
          </Card>
          )}
        </div>
        )}
      </div>
      )}

      {/* Fee collections + payment modes */}
      {feesOn && (
      <div className="grid grid-cols-1 gap-4 @3xl:grid-cols-3">
        <Card className="p-5 @3xl:col-span-2">
          <CardHeader
            title={tr('Fee collections')}
            subtitle={tr('Collected by month')}
            action={<Link to="/fees" className={LINK_CLS}>{tr('Open fees')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
          />
          <div className="h-64">
            {monthly.length === 0 ? (
              <ChartEmpty text={tr('No payments recorded yet.')} />
            ) : (
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={monthly} margin={{ top: 8, right: 8, left: -6, bottom: 0 }}>
                  <defs>
                    <linearGradient id="cdFeeBar" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor={chartColors.brand} />
                      <stop offset="100%" stopColor={chartColors.brandDeep} stopOpacity={0.85} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                  <XAxis dataKey="month" tick={axisTick} axisLine={false} tickLine={false} />
                  <YAxis tick={axisTick} axisLine={false} tickLine={false} tickFormatter={(v: number) => fmtInrCompact(v)} width={56} />
                  <Tooltip
                    content={<ChartTooltip valueFormatter={(v) => `₹${v.toLocaleString('en-IN')}`} />}
                    cursor={chartBarCursor}
                  />
                  <Bar
                    dataKey="amount"
                    name={tr('Collected')}
                    fill="url(#cdFeeBar)"
                    radius={[7, 7, 2, 2]}
                    maxBarSize={44}
                    {...chartMotion(150)}
                  />
                </BarChart>
              </ResponsiveContainer>
            )}
          </div>
        </Card>

        <Card className="@container p-5">
          <CardHeader title={tr('Payment modes')} subtitle={tr('Share of collections')} />
          {d.feeByPaymentMode.length === 0 ? (
            <div className="h-64"><ChartEmpty text={tr('No payments in this period.')} /></div>
          ) : (
            <div className="flex flex-col gap-4 @md:flex-row @md:items-center @md:gap-8">
              <div className="relative h-44 @md:w-56 @md:shrink-0">
                <ResponsiveContainer width="100%" height="100%">
                  <PieChart>
                    <Pie
                      data={d.feeByPaymentMode.map((m) => ({ name: modeLabel(m.mode), value: m.collectedMinor / 100 }))}
                      dataKey="value"
                      nameKey="name"
                      innerRadius={58}
                      outerRadius={80}
                      paddingAngle={2}
                      cornerRadius={5}
                      stroke="none"
                      {...chartMotion(150)}
                    >
                      {d.feeByPaymentMode.map((_, i) => <Cell key={i} fill={categoricalPalette[i % categoricalPalette.length]} />)}
                    </Pie>
                    <Tooltip content={<ChartTooltip valueFormatter={(v) => `₹${v.toLocaleString('en-IN')}`} />} />
                  </PieChart>
                </ResponsiveContainer>
                <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center">
                  <span className="text-[10.5px] font-medium uppercase tracking-[0.08em] text-slate-400">{tr('Total')}</span>
                  <span className="font-display text-lg font-extrabold tabular-nums text-slate-900 dark:text-white">
                    <AnimatedNumber value={modeTotal / 100} format={(n) => fmtInrCompact(Math.round(n))} />
                  </span>
                </div>
              </div>
              <ul className="cd-stagger min-w-0 flex-1 space-y-2.5">
                {d.feeByPaymentMode.map((m, i) => (
                  <li key={m.mode} className="flex items-center gap-2.5 text-xs">
                    <span className="h-2.5 w-2.5 shrink-0 rounded-[3px]" style={{ background: categoricalPalette[i % categoricalPalette.length] }} />
                    <span className="flex-1 truncate font-medium text-slate-700 dark:text-slate-300">{modeLabel(m.mode)}</span>
                    <span className="tabular-nums text-slate-500">{fmtInr(m.collectedMinor)}</span>
                    <span className="w-10 text-right font-semibold tabular-nums text-slate-900 dark:text-white">
                      {modeTotal > 0 ? Math.round((m.collectedMinor / modeTotal) * 100) : 0}%
                    </span>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </Card>
      </div>
      )}

      {/* Academics */}
      {marksOn && (
      <div className="grid grid-cols-1 gap-4 @3xl:grid-cols-3">
        <Card className="p-5 @3xl:col-span-2">
          <CardHeader
            title={tr('Average marks by subject')}
            subtitle={<>{tr('Overall pass rate')} <strong className="font-semibold text-emerald-600 dark:text-emerald-400"><Pct value={d.overallPassPercent} /></strong></>}
            action={<Link to="/marks" className={LINK_CLS}>{tr('Open marks')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
          />
          <div className="h-64">
            {d.averageBySubject.length === 0 ? (
              <ChartEmpty text={tr('No marks recorded yet.')} />
            ) : (
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={d.averageBySubject} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
                  <defs>
                    <linearGradient id="cdSubGrad" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor={chartColors.violet} />
                      <stop offset="100%" stopColor={chartColors.brand} stopOpacity={0.85} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                  <XAxis dataKey="subjectName" tick={axisTick} axisLine={false} tickLine={false} interval={0} />
                  <YAxis domain={[0, 100]} unit="%" tick={axisTick} axisLine={false} tickLine={false} />
                  <Tooltip content={<ChartTooltip valueFormatter={(v) => `${v}%`} />} cursor={{ ...chartBarCursor, fill: 'rgba(125, 104, 240, 0.06)' }} />
                  <Bar
                    dataKey="averagePercent"
                    name={tr('Average')}
                    fill="url(#cdSubGrad)"
                    radius={[7, 7, 2, 2]}
                    maxBarSize={44}
                    {...chartMotion(150)}
                  />
                </BarChart>
              </ResponsiveContainer>
            )}
          </div>
        </Card>

        <Card className="p-5">
          <CardHeader title={tr('Top performers')} icon={<Award className="h-4 w-4" />} />
          {d.topPerformers.length === 0 ? (
            <ListEmpty text={tr('No marks recorded yet.')} />
          ) : (
            <ol className="cd-stagger -my-1 divide-y divide-line">
              {d.topPerformers.map((s, i) => (
                <li key={s.studentId} className="flex items-center gap-3 py-2.5">
                  <span className={`w-4 text-center font-display text-xs font-bold tabular-nums ${i < 3 ? 'text-amber-500' : 'text-slate-400'}`}>{i + 1}</span>
                  <Avatar name={s.fullName} size="sm" tone="emerald" />
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{s.fullName}</p>
                    <p className="truncate text-xs text-slate-500 dark:text-slate-400">{s.className}</p>
                  </div>
                  <span className="text-[13px] font-bold tabular-nums text-emerald-600 dark:text-emerald-400">{s.percentage}%</span>
                </li>
              ))}
            </ol>
          )}
        </Card>
      </div>
      )}

      {/* Watch lists */}
      {(attendanceOn || feesOn) && (
      <div className={`grid grid-cols-1 gap-4 ${attendanceOn && feesOn ? '@3xl:grid-cols-2' : ''}`}>
        {attendanceOn && (
        <Card className="p-5">
          <CardHeader
            title={tr('Lowest attendance')}
            subtitle={tr('Students who may need a check-in')}
            icon={<AlertTriangle className="h-4 w-4" />}
            action={<Link to="/attendance" className={LINK_CLS}>{tr('View all')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
          />
          {d.lowestAttendanceStudents.length === 0 ? (
            <ListEmpty text={tr('No attendance data yet.')} />
          ) : (
            <ul className="cd-stagger -my-1 divide-y divide-line">
              {d.lowestAttendanceStudents.map((s, i) => {
                const low = s.percentage < 75;
                return (
                  <li key={s.studentId} className="flex items-center gap-3 py-2.5">
                    <Avatar name={s.fullName} size="sm" tone={low ? 'amber' : 'indigo'} />
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{s.fullName}</p>
                      <p className="truncate text-xs text-slate-500 dark:text-slate-400">{s.classRoomName} {s.sectionName}</p>
                    </div>
                    <div className="hidden w-24 sm:block"><ProgressBar value={s.percentage} tone={low ? 'rose' : 'emerald'} thin delay={160 + Math.min(i, 10) * 45} /></div>
                    <span className={`w-12 text-right text-[13px] font-bold tabular-nums ${low ? 'text-rose-600 dark:text-rose-400' : 'text-slate-600 dark:text-slate-300'}`}>
                      {s.percentage}%
                    </span>
                  </li>
                );
              })}
            </ul>
          )}
        </Card>
        )}

        {feesOn && (
        <Card className="p-5">
          <CardHeader
            title={tr('Top fee defaulters')}
            subtitle={tr('Largest overdue balances')}
            icon={<Wallet className="h-4 w-4" />}
            action={<Link to="/fees" className={LINK_CLS}>{tr('Open fees')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
          />
          {d.topDefaulters.length === 0 ? (
            <ListEmpty text={tr('No overdue balances — great work.')} />
          ) : (
            <ul className="cd-stagger -my-1 divide-y divide-line">
              {d.topDefaulters.map((s) => (
                <li key={s.studentId} className="flex items-center gap-3 py-2.5">
                  <Avatar name={s.studentName} size="sm" tone="violet" />
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{s.studentName}</p>
                    <p className="truncate text-xs text-slate-500 dark:text-slate-400">{tr('{n} days overdue', { n: s.maxDaysOverdue })}</p>
                  </div>
                  <span className="text-[13px] font-bold tabular-nums text-rose-600 dark:text-rose-400">{fmtInr(s.overdueAmountMinor)}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
        )}
      </div>
      )}

      {/* Teacher activity */}
      <Card className="overflow-hidden">
        <div className="px-5 pt-5">
          <CardHeader
            title={tr('{Teacher} activity', { Teacher: T.Teacher })}
            icon={<Users className="h-4 w-4" />}
            action={<Link to="/teachers" className={LINK_CLS}>{tr('Directory')} <ArrowRight className="h-3.5 w-3.5" /></Link>}
          />
        </div>
        {d.teacherActivity.length === 0 ? (
          <div className="px-6 pb-6"><ListEmpty text={tr('No {teacher} activity in this period.', { teacher: T.teacher })} /></div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="border-y border-line bg-surface-2">
                <tr>
                  <th className="px-6 py-2.5">{T.Teacher}</th>
                  <th className="px-6 py-2.5 text-right">{tr('Subjects')}</th>
                  {attendanceOn && <th className="px-6 py-2.5 text-right">{tr('Attendance sessions')}</th>}
                  {homeworkOn && <th className="px-6 py-2.5 text-right">{tr('Homework posted')}</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-line tabular-nums">
                {d.teacherActivity.map((t) => (
                  <tr key={t.teacherId} className="hover:bg-slate-50/70 dark:hover:bg-white/[0.02]">
                    <td className="px-6 py-3">
                      <div className="flex items-center gap-3">
                        <Avatar name={t.fullName} size="sm" />
                        <span className="font-semibold text-slate-900 dark:text-white">{t.fullName}</span>
                      </div>
                    </td>
                    <td className="px-6 py-3 text-right text-slate-600 dark:text-slate-300">{t.assignedSubjects}</td>
                    {attendanceOn && <td className="px-6 py-3 text-right text-slate-600 dark:text-slate-300">{t.attendanceSessionsMarked}</td>}
                    {homeworkOn && <td className="px-6 py-3 text-right text-slate-600 dark:text-slate-300">{t.homeworkPosted}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </>
  );
}

/* -------------------------------------------------------------------------- */

const KPI_TONES = {
  brand: { chip: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300', bar: 'brand' as const },
  emerald: { chip: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300', bar: 'emerald' as const },
  violet: { chip: 'bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300', bar: 'violet' as const },
  amber: { chip: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300', bar: 'amber' as const },
};

const META_TONES = {
  neutral: { cls: 'text-slate-500 dark:text-slate-400', icon: null },
  positive: { cls: 'text-slate-500 dark:text-slate-400', icon: <CheckCircle2 className="h-3.5 w-3.5 text-emerald-500" /> },
  warning: { cls: 'font-medium text-amber-700 dark:text-amber-400', icon: <AlertTriangle className="h-3.5 w-3.5" /> },
  negative: { cls: 'font-semibold text-rose-600 dark:text-rose-400', icon: <AlertTriangle className="h-3.5 w-3.5" /> },
};

function KpiCard({
  label, value, meta, icon, tone, href, progress, metaTone = 'neutral',
}: {
  label: string; value: ReactNode; meta: string; icon: ReactNode; tone: keyof typeof KPI_TONES; href: string; progress?: number; metaTone?: keyof typeof META_TONES;
}) {
  const t = KPI_TONES[tone];
  const m = META_TONES[metaTone];
  return (
    <Link to={href} className="group block rounded-2xl focus:outline-none">
      <Card interactive className="cd-spotlight relative flex h-full flex-col p-4">
        <div className="flex items-center justify-between gap-3">
          <span className="truncate text-[12.5px] font-medium text-slate-500 dark:text-slate-400">{label}</span>
          <span
            className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg transition-transform duration-200 ease-spring group-hover:-rotate-6 group-hover:scale-110 ${t.chip}`}
          >
            {icon}
          </span>
        </div>
        <p className="mt-2 truncate font-display text-[24px] font-extrabold leading-tight tracking-[-0.025em] tabular-nums text-slate-900 dark:text-white">{value}</p>
        <div className="mt-auto pt-3">
          {progress !== undefined ? <ProgressBar value={progress} tone={t.bar} thin delay={280} /> : <div className="h-1.5" />}
          <p className={`mt-2.5 flex items-center gap-1.5 text-xs ${m.cls}`}>
            {m.icon}
            <span className="truncate">{meta}</span>
            <ArrowUpRight className="ml-auto h-3.5 w-3.5 shrink-0 text-transparent transition-[color,translate] duration-200 ease-premium group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-slate-400" />
          </p>
        </div>
      </Card>
    </Link>
  );
}

const BAR_TONES = {
  brand: 'bg-linear-to-r from-indigo-400 to-indigo-600',
  emerald: 'bg-linear-to-r from-emerald-400 to-emerald-500',
  violet: 'bg-linear-to-r from-violet-400 to-indigo-500',
  amber: 'bg-linear-to-r from-amber-300 to-amber-500',
  rose: 'bg-linear-to-r from-rose-400 to-rose-500',
};

/** Fills in from the left on first paint (`delay` ms), then follows later changes smoothly. */
function ProgressBar({ value, tone, thin = false, delay = 160 }: { value: number; tone: keyof typeof BAR_TONES; thin?: boolean; delay?: number }) {
  const pct = Math.max(0, Math.min(100, value));
  return (
    <div className={`w-full overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06] ${thin ? 'h-1.5' : 'h-2'}`} role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}>
      <div className={`cd-bar-grow h-full rounded-full transition-[width] duration-700 ease-out ${BAR_TONES[tone]}`} style={delayStyle(delay, { width: `${pct}%` })} />
    </div>
  );
}

function Stat({ label, value, tone, pulse }: { label: string; value: number; tone?: 'emerald'; pulse?: boolean }) {
  return (
    <div className="px-3 py-3 text-center">
      <div className={`flex items-center justify-center gap-1.5 font-display text-xl font-extrabold tabular-nums ${tone === 'emerald' ? 'text-emerald-600 dark:text-emerald-400' : 'text-slate-900 dark:text-white'}`}>
        {pulse && <span className="cd-live-dot text-emerald-500" aria-hidden="true" />}
        <AnimatedNumber value={value} />
      </div>
      <div className="mt-0.5 text-[11px] font-medium text-slate-500 dark:text-slate-400">{label}</div>
    </div>
  );
}

function ChartEmpty({ text }: { text: string }) {
  return (
    <div className="flex h-full items-center justify-center rounded-xl border border-dashed border-line bg-surface-2 text-xs text-slate-400">
      {text}
    </div>
  );
}

function ListEmpty({ text }: { text: string }) {
  return <p className="rounded-xl border border-dashed border-line bg-surface-2 px-4 py-8 text-center text-xs text-slate-400">{text}</p>;
}

function DashboardSkeleton() {
  return (
    <div className="space-y-5" aria-busy="true" aria-label={tr('Loading dashboard')}>
      <div className="grid grid-cols-1 gap-4 @md:grid-cols-2 @3xl:grid-cols-4">
        {Array.from({ length: 4 }).map((_, i) => (
          <Card key={i} className="p-4">
            <div className="flex items-center justify-between">
              <Skeleton className="h-3.5 w-24" />
              <Skeleton className="h-8 w-8 rounded-lg" />
            </div>
            <Skeleton className="mt-4 h-7 w-32" />
            <Skeleton className="mt-4 h-1.5 w-full rounded-full" />
            <Skeleton className="mt-3 h-3 w-40" />
          </Card>
        ))}
      </div>
      <div className="grid grid-cols-1 gap-4 @4xl:grid-cols-3">
        <Card className="p-5 @4xl:col-span-2">
          <Skeleton className="h-4 w-40" />
          <Skeleton className="mt-2 h-3 w-28" />
          <Skeleton className="mt-6 h-56 w-full rounded-xl" />
        </Card>
        <Card className="p-6">
          <Skeleton className="h-4 w-32" />
          <Skeleton className="mt-6 h-20 w-full rounded-xl" />
          <Skeleton className="mt-6 h-4 w-40" />
          <Skeleton className="mt-3 h-2 w-full rounded-full" />
        </Card>
      </div>
    </div>
  );
}
