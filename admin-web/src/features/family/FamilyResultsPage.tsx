/**
 * Exam results for students (`GET /marks/my-results`) and parents (`GET /parent/children/{id}/marks`):
 * a summary, a chart, subject-wise marks per exam type and the report card PDF for each exam.
 */
import { useMemo } from 'react';
import { Bar, BarChart, CartesianGrid, Cell, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Award, BarChart3, BookOpen, Download, GraduationCap, Medal, Star } from 'lucide-react';
import { useTerms } from '../../app/providers';
import { axisTick, chartBarCursor, chartColors, chartMotion, ChartTooltip } from '../../components/charts';
import { Badge, Card, CardHeader, EmptyState, ErrorState, PageHeader, Spinner, StatCard } from '../../components/ui';
import { tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle, Stagger, staggerDelay } from '../../lib/motion';
import { NoChildLinked, useChildSwitch, useFamily, useFamilyQuery } from './family';
import { DownloadButton, fileSlug, firstName, fmtNumber, fmtPercent, friendlyError, useFileDownload } from './recordsShared';
import type { ExamResultGroup, StudentResults } from './recordsTypes';

interface SubjectAverage {
  subjectId: string;
  subjectName: string;
  average: number;
  exams: number;
}

/** Average percentage per subject over the exams the student sat (absences don't count). */
function subjectAverages(groups: ExamResultGroup[]): SubjectAverage[] {
  const map = new Map<string, { name: string; sum: number; n: number }>();
  for (const g of groups) {
    for (const s of g.subjects) {
      if (s.isAbsent) continue;
      const cur = map.get(s.subjectId) ?? { name: s.subjectName, sum: 0, n: 0 };
      cur.sum += s.percentage;
      cur.n += 1;
      map.set(s.subjectId, cur);
    }
  }
  return [...map.entries()]
    .map(([subjectId, v]) => ({ subjectId, subjectName: v.name, average: v.sum / v.n, exams: v.n }))
    .sort((a, b) => b.average - a.average);
}

const barTone = (pct: number) => (pct >= 75 ? 'bg-emerald-500' : pct >= 50 ? 'bg-indigo-500' : pct >= 35 ? 'bg-amber-500' : 'bg-rose-500');
const chartTone = (pct: number) => (pct >= 75 ? chartColors.emerald : pct >= 50 ? chartColors.brand : pct >= 35 ? chartColors.amber : chartColors.rose);

export function FamilyResultsPage() {
  const T = useTerms();
  const family = useFamily();
  const resultsQ = useFamilyQuery<StudentResults>('results', '/marks/my-results', (id) => `/parent/children/${id}/marks`);
  const sw = useChildSwitch(resultsQ);
  const { download, busyKey, doneKey } = useFileDownload();

  const groups = useMemo(() => resultsQ.data?.examResults ?? [], [resultsQ.data]);
  const averages = useMemo(() => subjectAverages(groups), [groups]);

  if (family.noChild) return <NoChildLinked />;

  const childName = family.activeChild?.fullName ?? '';
  const header = (
    <PageHeader
      title={tr('Results')}
      subtitle={
        family.isParent
          ? tr("{name}'s marks and grades in every exam this {academicYear}.", { name: childName, academicYear: T.academicYear })
          : tr('Your marks and grades in every exam this {academicYear}.', { academicYear: T.academicYear })
      }
    />
  );

  if (resultsQ.isPending) return <>{header}<Spinner /></>;
  if (resultsQ.isError) return <>{header}<ErrorState message={friendlyError(resultsQ.error)} onRetry={() => resultsQ.refetch()} /></>;

  if (groups.length === 0) {
    return (
      <>
        {header}
        <EmptyState
          icon={<Award className="h-5 w-5" />}
          title={tr('No results yet')}
          description={
            family.isParent
              ? tr('Marks for {name} will appear here once the {teachers} enter them.', { name: firstName(childName), teachers: T.teachers })
              : tr('Your marks will appear here once your {teachers} enter them.', { teachers: T.teachers })
          }
        />
      </>
    );
  }

  const totalObtained = groups.reduce((s, g) => s + g.totalObtained, 0);
  const totalMax = groups.reduce((s, g) => s + g.totalMax, 0);
  const overall = totalMax > 0 ? (totalObtained / totalMax) * 100 : 0;
  const latest = groups[groups.length - 1];
  const best = averages[0];
  const passedCount = groups.filter((g) => g.passed).length;
  const chartData = groups.map((g) => ({ exam: g.examTypeName, percentage: Math.round(g.percentage * 10) / 10 }));

  const reportCardWord = T.isCoaching ? 'progress-report' : 'report-card';
  const childId = family.activeChild?.studentId;
  const downloadReportCard = (g: ExamResultGroup) => {
    const path = family.isParent && childId
      ? `/parent/children/${childId}/report-card?examTypeId=${g.examTypeId}`
      : `/marks/my-report-card?examTypeId=${g.examTypeId}`;
    const who = family.isParent ? `${fileSlug(firstName(childName))}-` : '';
    void download(g.examTypeId, path, `${reportCardWord}-${who}${fileSlug(g.examTypeName)}.pdf`, {
      notFound: tr('The {reportCard} for this exam is not ready yet.', { reportCard: T.reportCard }),
    });
  };

  return (
    // Keyed by the child shown, so switching child brings the page in again with that child's results.
    <div key={sw.key} className={sw.className} aria-busy={sw.busy || undefined}>
      {header}

      <Stagger className="mb-4 grid grid-cols-2 gap-3 @3xl:grid-cols-4 @3xl:gap-4">
        <StatCard
          label={tr('Overall score')}
          value={fmtPercent(overall)}
          icon={<GraduationCap className="h-4 w-4" />}
          tone="brand"
          progress={overall}
          caption={groups.length === 1 ? tr('From {n} exam', { n: groups.length }) : tr('From {n} exams', { n: groups.length })}
        />
        <StatCard
          label={tr('Latest exam')}
          value={fmtPercent(latest.percentage)}
          icon={<Star className="h-4 w-4" />}
          tone="violet"
          caption={`${latest.examTypeName} · ${tr('Grade {grade}', { grade: latest.overallGrade })}`}
        />
        <StatCard
          label={tr('Best subject')}
          value={best ? fmtPercent(best.average) : '—'}
          icon={<Medal className="h-4 w-4" />}
          tone="emerald"
          caption={best ? <span title={best.subjectName}>{best.subjectName}</span> : undefined}
          captionTone="positive"
        />
        <StatCard
          label={tr('Exams passed')}
          value={
            <>
              <AnimatedNumber value={passedCount} format={(n) => String(Math.round(n))} />
              <span className="text-base font-bold text-slate-400 dark:text-slate-500"> / {groups.length}</span>
            </>
          }
          icon={<Award className="h-4 w-4" />}
          tone={passedCount === groups.length ? 'emerald' : 'amber'}
          caption={passedCount === groups.length ? tr('Passed every exam') : tr('Some subjects need more practice')}
          captionTone={passedCount === groups.length ? 'positive' : 'warning'}
        />
      </Stagger>

      <div className="mb-6 grid grid-cols-1 gap-4 @4xl:grid-cols-3">
        <Card className="p-5 @4xl:col-span-2">
          <CardHeader title={tr('Score in each exam')} subtitle={tr('Overall percentage in each exam')} icon={<BarChart3 className="h-4 w-4" />} />
          <div className="h-60">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={chartData} margin={{ top: 8, right: 8, left: -12, bottom: 0 }}>
                <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                <XAxis dataKey="exam" tick={axisTick} axisLine={false} tickLine={false} interval={0} />
                <YAxis domain={[0, 100]} unit="%" tick={axisTick} axisLine={false} tickLine={false} />
                <Tooltip content={<ChartTooltip valueFormatter={(v) => fmtPercent(v)} />} cursor={chartBarCursor} />
                <Bar
                  dataKey="percentage"
                  name={tr('Score')}
                  radius={[7, 7, 2, 2]}
                  maxBarSize={56}
                  // Bars grow up from the axis after the card has risen in.
                  {...chartMotion(260)}
                >
                  {chartData.map((d) => (
                    <Cell key={d.exam} fill={chartTone(d.percentage)} />
                  ))}
                </Bar>
              </BarChart>
            </ResponsiveContainer>
          </div>
        </Card>

        <Card className="p-5">
          <CardHeader title={tr('Subject averages')} subtitle={tr('Average percentage across exams')} icon={<BookOpen className="h-4 w-4" />} />
          {averages.length === 0 ? (
            <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No marks recorded yet')}</p>
          ) : (
            <ul className="cd-stagger space-y-3">
              {averages.map((s, i) => (
                <li key={s.subjectId}>
                  <div className="mb-1 flex items-center justify-between gap-3 text-[13px]">
                    <span className="min-w-0 truncate font-medium text-slate-700 dark:text-slate-200">{s.subjectName}</span>
                    <span className="shrink-0 font-semibold tabular-nums text-slate-900 dark:text-white">{fmtPercent(s.average)}</span>
                  </div>
                  <div className="h-1.5 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                    <div
                      className={`cd-bar-grow h-full rounded-full ${barTone(s.average)}`}
                      style={delayStyle(staggerDelay(i, 55, 280), { width: `${Math.max(0, Math.min(100, s.average))}%` })}
                    />
                  </div>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>

      <Stagger step={60} className="space-y-4">
        {[...groups].reverse().map((g) => (
          <ExamCard
            key={g.examTypeId}
            group={g}
            downloading={busyKey === g.examTypeId}
            downloaded={doneKey === g.examTypeId}
            onDownload={() => downloadReportCard(g)}
          />
        ))}
      </Stagger>
    </div>
  );
}

function ExamCard({
  group: g, downloading, downloaded, onDownload,
}: { group: ExamResultGroup; downloading: boolean; downloaded: boolean; onDownload: () => void }) {
  const T = useTerms();
  const hasRemarks = g.subjects.some((s) => s.remarks);
  return (
    <Card className="overflow-hidden">
      <div className="flex flex-col gap-4 p-5 @2xl:flex-row @2xl:items-center @2xl:justify-between">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="font-display text-[17px] font-bold text-slate-900 dark:text-white">{g.examTypeName}</h2>
            <Badge tone={g.passed ? 'success' : 'danger'} dot>{g.passed ? tr('Pass') : tr('Fail')}</Badge>
          </div>
          <p className="mt-1 text-[13px] text-slate-500 dark:text-slate-400">
            {tr('{obtained} out of {max} marks', { obtained: fmtNumber(g.totalObtained), max: fmtNumber(g.totalMax) })}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-3 @2xl:justify-end">
          <div className="flex items-center gap-3 rounded-xl border border-line bg-surface-2 px-3.5 py-2">
            <div className="text-right">
              <div className="text-[11px] font-medium text-slate-500 dark:text-slate-400">{tr('Percentage')}</div>
              <div className="font-display text-lg font-extrabold leading-tight tabular-nums text-slate-900 dark:text-white">{fmtPercent(g.percentage)}</div>
            </div>
            <span className="h-8 w-px bg-line" aria-hidden="true" />
            <div className="text-right">
              <div className="text-[11px] font-medium text-slate-500 dark:text-slate-400">{tr('Grade')}</div>
              <div className="font-display text-lg font-extrabold leading-tight text-indigo-600 dark:text-indigo-300">{g.overallGrade}</div>
            </div>
          </div>
          <DownloadButton busy={downloading} done={downloaded} onClick={onDownload} icon={<Download className="h-3.5 w-3.5" />}>
            {tr('Download {reportCard}', { reportCard: T.reportCard })}
          </DownloadButton>
        </div>
      </div>

      <div className="overflow-x-auto border-t border-line">
        <table className="w-full text-left text-sm">
          <thead className="bg-surface-2 text-xs text-slate-500 dark:text-slate-400">
            <tr>
              <th className="px-5 py-2.5 font-semibold">{tr('Subject')}</th>
              <th className="px-4 py-2.5 text-right font-semibold">{tr('Marks')}</th>
              <th className="hidden w-[26%] px-4 py-2.5 font-semibold @2xl:table-cell">{tr('Percentage')}</th>
              <th className="px-4 py-2.5 text-center font-semibold">{tr('Grade')}</th>
              {hasRemarks && <th className="hidden px-5 py-2.5 font-semibold @3xl:table-cell">{tr('Remarks')}</th>}
            </tr>
          </thead>
          <tbody className="divide-y divide-line text-[13px]">
            {g.subjects.map((s) => (
              <tr key={s.subjectId} className="align-top transition-colors hover:bg-surface-2">
                <td className="px-5 py-3">
                  <div className="font-semibold text-slate-900 dark:text-white">{s.subjectName}</div>
                  {s.remarks && <div className={`mt-0.5 text-xs text-slate-500 dark:text-slate-400 ${hasRemarks ? '@3xl:hidden' : ''}`}>{s.remarks}</div>}
                </td>
                <td className="whitespace-nowrap px-4 py-3 text-right tabular-nums">
                  {s.isAbsent ? (
                    <Badge tone="warning">{tr('Absent')}</Badge>
                  ) : (
                    <>
                      <span className="font-semibold text-slate-900 dark:text-white">{fmtNumber(s.marksObtained)}</span>
                      <span className="text-slate-400 dark:text-slate-500"> / {fmtNumber(s.maxMarks)}</span>
                    </>
                  )}
                </td>
                <td className="hidden px-4 py-3 @2xl:table-cell">
                  {s.isAbsent ? (
                    <span className="text-slate-400">—</span>
                  ) : (
                    <div className="flex items-center gap-3">
                      <div className="h-1.5 flex-1 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                        <div
                          className={`cd-bar-grow h-full rounded-full ${barTone(s.percentage)}`}
                          style={delayStyle(320, { width: `${Math.max(0, Math.min(100, s.percentage))}%` })}
                        />
                      </div>
                      <span className="w-12 text-right text-xs font-semibold tabular-nums text-slate-700 dark:text-slate-200">{fmtPercent(s.percentage)}</span>
                    </div>
                  )}
                </td>
                <td className="px-4 py-3 text-center">
                  <span
                    className={`font-display text-[13.5px] font-extrabold ${
                      s.isAbsent ? 'text-slate-400' : s.passed ? 'text-slate-900 dark:text-white' : 'text-rose-600 dark:text-rose-400'
                    }`}
                  >
                    {s.isAbsent ? '—' : s.gradeCode}
                  </span>
                </td>
                {hasRemarks && <td className="hidden px-5 py-3 text-slate-600 @3xl:table-cell dark:text-slate-300">{s.remarks ?? '—'}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
