import { Fragment, useEffect, useState, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Award, Check, Download, FileText, Plus, Save, Trash2 } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import { axisTick, chartBarCursor, chartColors, chartMotion, ChartTooltip } from '../../components/charts';
import {
  Badge, Button, Card, CardHeader, EmptyState, Field, IconButton, Input, PageHeader, Select, Spinner, Tabs,
} from '../../components/ui';
import { apiRequest, ApiClientError, downloadFile } from '../../lib/api';
import { tr } from '../../lib/i18n';
import { pickSubject, subjectsFor, useMySections } from '../../lib/teaching';
import type {
  ExamTypeItem, GradeBandItem, GradeScaleItem, MarkSheetRow,
  PagedResult, SectionResultRow, StudentListItem, StudentProgress, Subject,
} from '../../types/api';

type Tab = 'entry' | 'results' | 'progress' | 'setup';

/** Puts React nodes (e.g. a bold number) into a translated sentence in place of its {placeholders}. */
function richText(text: string, nodes: Record<string, ReactNode>): ReactNode {
  return text.split(/(\{\w+\})/g).filter(Boolean).map((part, i) => {
    const key = /^\{(\w+)\}$/.exec(part)?.[1];
    return <Fragment key={i}>{key && key in nodes ? nodes[key] : part}</Fragment>;
  });
}

export function MarksPage() {
  const T = useTerms();
  const { isAdmin, isTeacher } = useAuth();
  const [tab, setTab] = useState<Tab>(isAdmin || isTeacher ? 'entry' : 'results');

  return (
    <div>
      <PageHeader
        title={T.isCoaching ? tr('Marks & Progress Reports') : tr('Marks & Report Cards')}
        subtitle={tr('Bulk marks entry with automatic grades, ranks and printable {reportCards}.', { reportCards: T.reportCards })}
      />

      <Tabs
        tabs={[
          { value: 'entry', label: tr('Marks entry') },
          { value: 'results', label: tr('Results & {reportCards}', { reportCards: T.reportCards }) },
          { value: 'progress', label: tr('Student progress') },
          { value: 'setup', label: tr('Exam types & grades') },
        ]}
        value={tab}
        onChange={setTab}
      />

      {tab === 'entry' && <MarksEntryTab />}
      {tab === 'results' && <ResultsTab />}
      {tab === 'progress' && <ProgressTab />}
      {tab === 'setup' && <SetupTab canEdit={isAdmin} />}
    </div>
  );
}

function MarksEntryTab() {
  const T = useTerms();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();

  const examTypesQ = useQuery({
    queryKey: ['exam-types', selectedYearId],
    queryFn: () => apiRequest<ExamTypeItem[]>(`/marks/exam-types${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
    enabled: Boolean(selectedYearId),
  });
  // Teachers only get the classes and subjects they teach (their own class and subject first); admins get all.
  const mine = useMySections(selectedYearId);
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const allSections = mine.sections;

  const [examTypeId, setExamTypeId] = useState('');
  const [sectionId, setSectionId] = useState('');
  const [subjectId, setSubjectId] = useState('');
  const [maxMarks, setMaxMarks] = useState(100);

  const activeExam = examTypeId || examTypesQ.data?.[0]?.id || '';
  const activeSec = mine.pick(sectionId);
  const subjectOptions = subjectsFor(subjectsQ.data ?? [], mine, activeSec);
  const activeSub = pickSubject(subjectOptions, subjectId, mine, activeSec);

  const sheetQ = useQuery({
    queryKey: ['mark-sheet', selectedYearId, activeExam, activeSec, activeSub],
    queryFn: () => apiRequest<MarkSheetRow[]>(
      `/marks/sheet?academicYearId=${selectedYearId}&examTypeId=${activeExam}&sectionId=${activeSec}&subjectId=${activeSub}`,
    ),
    enabled: Boolean(selectedYearId && activeExam && activeSec && activeSub),
  });

  const [draft, setDraft] = useState<Record<string, { marks: string; isAbsent: boolean; remarks: string }>>({});
  // Brief "Saved" tick on the button; grades that change with the save pop in while it shows.
  const [justSaved, setJustSaved] = useState(false);

  useEffect(() => {
    if (!justSaved) return;
    const t = window.setTimeout(() => setJustSaved(false), 1800);
    return () => window.clearTimeout(t);
  }, [justSaved]);

  useEffect(() => {
    if (!sheetQ.data) return;
    if (sheetQ.data[0]?.maxMarks) setMaxMarks(sheetQ.data[0].maxMarks);
    const map: Record<string, { marks: string; isAbsent: boolean; remarks: string }> = {};
    sheetQ.data.forEach((r) => {
      map[r.studentId] = { marks: String(r.marksObtained), isAbsent: r.isAbsent, remarks: r.remarks ?? '' };
    });
    setDraft(map);
  }, [sheetQ.data]);

  const save = useMutation({
    mutationFn: () => apiRequest('/marks/sheet', {
      method: 'POST',
      body: JSON.stringify({
        academicYearId: selectedYearId,
        examTypeId: activeExam,
        sectionId: activeSec,
        subjectId: activeSub,
        maxMarks: Number(maxMarks),
        entries: (sheetQ.data ?? []).map((r) => ({
          studentId: r.studentId,
          marksObtained: draft[r.studentId]?.isAbsent ? 0 : Number(draft[r.studentId]?.marks ?? 0),
          isAbsent: Boolean(draft[r.studentId]?.isAbsent),
          remarks: draft[r.studentId]?.remarks || null,
        })),
      }),
    }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['mark-sheet'] });
      qc.invalidateQueries({ queryKey: ['section-results'] });
      setJustSaved(true);
      push('success', tr('Marks saved and grades updated.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Card className="p-5">
      <div className="mb-4 grid grid-cols-1 gap-3 @xl:grid-cols-2 @3xl:grid-cols-4">
        <Field label={tr('Exam type')}>
          <Select value={activeExam} onChange={(e) => setExamTypeId(e.target.value)}>
            {(examTypesQ.data ?? []).map((et) => <option key={et.id} value={et.id}>{et.name}</option>)}
          </Select>
        </Field>
        <Field label={T.Section}>
          <Select value={activeSec} onChange={(e) => setSectionId(e.target.value)}>
            {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('Subject')}>
          <Select value={activeSub} onChange={(e) => setSubjectId(e.target.value)}>
            {subjectOptions.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('Maximum marks')}>
          <Input type="number" min={1} value={maxMarks} onChange={(e) => setMaxMarks(Number(e.target.value) || 100)} />
        </Field>
      </div>

      {sheetQ.isLoading ? <Spinner /> : (
        <>
          <div className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface-2 px-3 py-2.5">
            <p className="text-xs text-slate-500 dark:text-slate-400">
              {richText(tr('{n} students · grades update automatically when you save'), {
                n: <strong className="font-semibold text-slate-800 dark:text-slate-100">{sheetQ.data?.length ?? 0}</strong>,
              })}
            </p>
            <Button size="sm" loading={save.isPending} onClick={() => save.mutate()}>
              {!save.isPending && (justSaved ? <Check className="cd-pop h-4 w-4" /> : <Save className="h-4 w-4" />)}
              {justSaved ? tr('Saved') : tr('Save marks')}
            </Button>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="border-b border-line">
                <tr>
                  <th className="w-14 py-2 pr-3">{tr('Roll')}</th>
                  <th className="py-2 pr-3">{tr('Student')}</th>
                  <th className="w-20 py-2 pr-3 text-center">{tr('Absent')}</th>
                  <th className="w-32 py-2 pr-3">{tr('Marks / {max}', { max: maxMarks })}</th>
                  <th className="w-16 py-2 pr-3 text-center">{tr('Grade')}</th>
                  <th className="py-2">{tr('Remarks')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-line">
                {(sheetQ.data ?? []).map((r) => {
                  const d = draft[r.studentId] ?? { marks: String(r.marksObtained), isAbsent: r.isAbsent, remarks: r.remarks ?? '' };
                  return (
                    <tr key={r.studentId} className={d.isAbsent ? 'bg-slate-50/70 dark:bg-white/[0.02]' : ''}>
                      <td className="py-2 pr-3 text-xs font-medium text-slate-500 tabular-nums">{r.rollNumber}</td>
                      <td className="py-2 pr-3 font-medium text-slate-900 dark:text-white">{r.fullName}</td>
                      <td className="py-2 pr-3 text-center">
                        <input
                          type="checkbox"
                          checked={d.isAbsent}
                          aria-label={tr('{name} was absent', { name: r.fullName })}
                          onChange={(e) => setDraft((p) => ({ ...p, [r.studentId]: { ...d, isAbsent: e.target.checked } }))}
                        />
                      </td>
                      <td className="py-2 pr-3">
                        <Input
                          type="number"
                          min={0}
                          max={maxMarks}
                          disabled={d.isAbsent}
                          value={d.isAbsent ? '0' : d.marks}
                          onChange={(e) => setDraft((p) => ({ ...p, [r.studentId]: { ...d, marks: e.target.value } }))}
                          className="w-24 tabular-nums"
                          aria-label={tr('Marks for {name}', { name: r.fullName })}
                        />
                      </td>
                      <td className="py-2 pr-3 text-center font-display text-sm font-bold">
                        {r.gradeCode && r.gradeCode !== '—' && r.gradeCode !== '-'
                          ? <span key={r.gradeCode} className={`inline-block text-indigo-600 dark:text-indigo-400 ${justSaved ? 'cd-pop' : ''}`}>{r.gradeCode}</span>
                          : <span className="text-slate-300 dark:text-slate-600">—</span>}
                      </td>
                      <td className="py-2">
                        <Input
                          value={d.remarks}
                          onChange={(e) => setDraft((p) => ({ ...p, [r.studentId]: { ...d, remarks: e.target.value } }))}
                          placeholder={tr('Optional')}
                          aria-label={tr('Remarks for {name}', { name: r.fullName })}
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
    </Card>
  );
}

function ResultsTab() {
  const T = useTerms();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const examTypesQ = useQuery({
    queryKey: ['exam-types', selectedYearId],
    queryFn: () => apiRequest<ExamTypeItem[]>(`/marks/exam-types${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
    enabled: Boolean(selectedYearId),
  });
  const mine = useMySections(selectedYearId);
  const allSections = mine.sections;

  const [examTypeId, setExamTypeId] = useState('');
  const [sectionId, setSectionId] = useState('');
  const activeExam = examTypeId || examTypesQ.data?.[0]?.id || '';
  const activeSec = mine.pick(sectionId);

  const resultsQ = useQuery({
    queryKey: ['section-results', selectedYearId, activeExam, activeSec],
    queryFn: () => apiRequest<SectionResultRow[]>(
      `/marks/section-results?academicYearId=${selectedYearId}&examTypeId=${activeExam}&sectionId=${activeSec}`,
    ),
    enabled: Boolean(selectedYearId && activeExam && activeSec),
  });

  const downloadClassPdf = async () => {
    try {
      await downloadFile(
        `/marks/report-card/section/${activeSec}?academicYearId=${selectedYearId}&examTypeId=${activeExam}`,
        'classdesk-section-report-cards.pdf',
      );
      push('success', tr('{ReportCards} for the whole {section} downloaded.', { ReportCards: T.ReportCards, section: T.section }));
    } catch (e) {
      push('error', e, tr('Could not create the PDF.'));
    }
  };

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center gap-2 border-b border-line p-3">
        <Select value={activeExam} onChange={(e) => setExamTypeId(e.target.value)} className="w-44" aria-label={tr('Exam type')}>
          {(examTypesQ.data ?? []).map((et) => <option key={et.id} value={et.id}>{et.name}</option>)}
        </Select>
        <Select value={activeSec} onChange={(e) => setSectionId(e.target.value)} className="w-44" aria-label={T.Section}>
          {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
        </Select>
        <Button size="sm" className="ml-auto" onClick={downloadClassPdf} disabled={!activeExam || !activeSec}>
          <Download className="h-4 w-4" /> {tr('All {reportCards}', { reportCards: T.reportCards })}
        </Button>
      </div>

      {resultsQ.isLoading ? <Spinner /> : (resultsQ.data?.length ?? 0) === 0 ? (
        <div className="p-6">
          <EmptyState icon={<Award className="h-5 w-5" />} title={tr('No results yet')} description={tr('Enter marks for this exam to see ranks and grades.')} />
        </div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-line bg-surface-2">
              <tr>
                <th className="w-16 px-4 py-2.5 text-center">{tr('Rank')}</th>
                <th className="px-4 py-2.5">{tr('Student')}</th>
                <th className="px-4 py-2.5 text-right">{tr('Total')}</th>
                <th className="px-4 py-2.5 text-right">{tr('Score')}</th>
                <th className="px-4 py-2.5 text-center">{tr('Grade')}</th>
                <th className="px-4 py-2.5">{tr('Result')}</th>
                <th className="px-4 py-2.5 text-right"><span className="sr-only">{T.ReportCard}</span></th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {(resultsQ.data ?? []).map((r) => (
                <tr key={r.studentId} className="transition-colors hover:bg-surface-2">
                  <td className="px-4 py-3 text-center">
                    {r.rank > 0 ? (
                      <span className={`inline-flex h-7 min-w-7 items-center justify-center rounded-full px-1.5 font-display text-xs font-bold tabular-nums ${
                        r.rank === 1 ? 'bg-amber-100 text-amber-800 dark:bg-amber-500/20 dark:text-amber-200'
                          : r.rank <= 3 ? 'bg-slate-100 text-slate-700 dark:bg-white/[0.08] dark:text-slate-200'
                          : 'text-slate-500'
                      }`}>{r.rank}</span>
                    ) : <span className="text-slate-300">—</span>}
                  </td>
                  <td className="px-4 py-3">
                    <div className="font-semibold text-slate-900 dark:text-white">{r.fullName}</div>
                    <div className="text-xs text-slate-500">{tr('Roll {roll}', { roll: r.rollNumber })} · {r.admissionNumber}</div>
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 text-right text-xs text-slate-500">{r.totalObtained} / {r.totalMax}</td>
                  <td className="px-4 py-3 text-right font-semibold text-slate-900 dark:text-white">{r.percentage}%</td>
                  <td className="px-4 py-3 text-center font-display font-bold">
                    {r.subjects.length > 0 && r.overallGrade
                      ? <span className="text-indigo-600 dark:text-indigo-400">{r.overallGrade}</span>
                      : <span className="text-slate-300 dark:text-slate-600">—</span>}
                  </td>
                  <td className="px-4 py-3">
                    {r.subjects.length === 0 ? <Badge>{tr('Pending')}</Badge> : <Badge tone={r.passed ? 'success' : 'danger'} dot>{r.passed ? tr('Pass') : tr('Fail')}</Badge>}
                  </td>
                  <td className="px-4 py-3 text-right">
                    {r.subjects.length > 0 && (
                      <Button size="xs" variant="secondary" onClick={() =>
                        downloadFile(
                          `/marks/report-card/student/${r.studentId}?academicYearId=${selectedYearId}&examTypeId=${activeExam}`,
                          `${r.admissionNumber}-report-card.pdf`,
                        )
                      }>
                        <FileText className="h-3.5 w-3.5" /> {T.ReportCard}
                      </Button>
                    )}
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

function ProgressTab() {
  const { selectedYearId } = useAcademicYear();
  const studentsQ = useQuery({
    queryKey: ['students-picker', selectedYearId],
    queryFn: () => apiRequest<PagedResult<StudentListItem>>(`/students?pageSize=100${selectedYearId ? `&academicYearId=${selectedYearId}` : ''}`),
  });
  const [studentId, setStudentId] = useState('');
  const activeStudent = studentId || studentsQ.data?.items[0]?.id || '';

  const progQ = useQuery({
    queryKey: ['student-progress', activeStudent, selectedYearId],
    queryFn: () => apiRequest<StudentProgress>(`/marks/student/${activeStudent}${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
    enabled: Boolean(activeStudent),
  });

  const chartData = (progQ.data?.examResults ?? []).map((g) => ({ exam: g.examTypeName, percentage: g.percentage }));

  return (
    <Card className="overflow-hidden">
      <div className="flex items-center gap-2.5 border-b border-line p-3">
        <label className="flex items-center gap-2.5">
          <span className="whitespace-nowrap pl-1 text-xs font-semibold text-slate-500 dark:text-slate-400">{tr('Student')}</span>
          <Select value={activeStudent} onChange={(e) => setStudentId(e.target.value)} className="w-72">
            {(studentsQ.data?.items ?? []).map((s) => <option key={s.id} value={s.id}>{s.fullName} ({s.admissionNumber})</option>)}
          </Select>
        </label>
      </div>
      <div className="p-5">
        {progQ.isLoading ? <Spinner /> : chartData.length === 0 ? (
          <EmptyState icon={<Award className="h-5 w-5" />} title={tr('No marks recorded yet')} description={tr('Once marks are entered for this student, their progress across exams shows here.')} />
        ) : (
          <>
            <CardHeader title={tr('Score across exams')} subtitle={tr('Overall percentage in each exam')} />
            <div className="h-64">
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={chartData} margin={{ top: 8, right: 8, left: -12, bottom: 0 }}>
                  <defs>
                    <linearGradient id="cdProgressBar" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor={chartColors.brand} />
                      <stop offset="100%" stopColor={chartColors.brandDeep} stopOpacity={0.85} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                  <XAxis dataKey="exam" tick={axisTick} axisLine={false} tickLine={false} />
                  <YAxis domain={[0, 100]} unit="%" tick={axisTick} axisLine={false} tickLine={false} />
                  <Tooltip content={<ChartTooltip valueFormatter={(v) => `${v}%`} />} cursor={chartBarCursor} />
                  <Bar dataKey="percentage" name={tr('Score')} fill="url(#cdProgressBar)" radius={[7, 7, 2, 2]} maxBarSize={56} {...chartMotion(120)} />
                </BarChart>
              </ResponsiveContainer>
            </div>
          </>
        )}
      </div>
    </Card>
  );
}

function SetupTab({ canEdit }: { canEdit: boolean }) {
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();

  const examTypesQ = useQuery({
    queryKey: ['exam-types', selectedYearId],
    queryFn: () => apiRequest<ExamTypeItem[]>(`/marks/exam-types${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
    enabled: Boolean(selectedYearId),
  });
  const scaleQ = useQuery({ queryKey: ['grade-scale'], queryFn: () => apiRequest<GradeScaleItem>('/marks/grade-scale') });

  const [etName, setEtName] = useState('');
  const [etWeight, setEtWeight] = useState(20);
  const [bands, setBands] = useState<GradeBandItem[]>([]);

  useEffect(() => { if (scaleQ.data) setBands(scaleQ.data.bands); }, [scaleQ.data]);

  const addEt = useMutation({
    mutationFn: () => apiRequest('/marks/exam-types', {
      method: 'POST',
      body: JSON.stringify({ academicYearId: selectedYearId, name: etName, weightagePercent: Number(etWeight), sortOrder: (examTypesQ.data?.length ?? 0) + 1 }),
    }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['exam-types'] }); setEtName(''); push('success', tr('Exam type added.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const delEt = useMutation({
    mutationFn: (id: string) => apiRequest(`/marks/exam-types/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['exam-types'] }); push('success', tr('Removed.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const saveScale = useMutation({
    mutationFn: () => apiRequest('/marks/grade-scale', {
      method: 'PUT',
      body: JSON.stringify({ name: scaleQ.data?.name ?? 'Default K-12 Scale', bands }),
    }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['grade-scale'] }); push('success', tr('Grade scale saved.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <div className="grid grid-cols-1 items-start gap-4 @3xl:grid-cols-2">
      <Card className="p-5">
        <CardHeader title={tr('Exam types')} subtitle={tr("Each exam's share of the final result")} />
        {canEdit && (
          <form onSubmit={(e) => { e.preventDefault(); addEt.mutate(); }} className="mb-4 flex gap-2">
            <Input value={etName} onChange={(e) => setEtName(e.target.value)} placeholder={tr('Name, e.g. Term 1')} className="min-w-0 flex-1" aria-label={tr('Exam type name')} required />
            <div className="relative">
              <Input type="number" min={0} max={100} value={etWeight} onChange={(e) => setEtWeight(Number(e.target.value))} className="w-20 pr-7" aria-label={tr('Weightage')} />
              <span className="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-xs text-slate-400">%</span>
            </div>
            <Button type="submit" size="md" loading={addEt.isPending}><Plus className="h-4 w-4" /> {tr('Add')}</Button>
          </form>
        )}
        {(examTypesQ.data?.length ?? 0) === 0 ? (
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No exam types yet.')}</p>
        ) : (
          <ul className="divide-y divide-line rounded-xl border border-line">
            {examTypesQ.data!.map((et) => (
              <li key={et.id} className="group flex items-center gap-3 px-3.5 py-2.5 text-sm">
                <span className="min-w-0 flex-1 truncate font-medium text-slate-800 dark:text-slate-100">{et.name}</span>
                <Badge tone="brand">{et.weightagePercent}%</Badge>
                {canEdit && (
                  <IconButton label={tr('Remove {name}', { name: et.name })} onClick={() => delEt.mutate(et.id)} className="opacity-60 hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 dark:hover:bg-rose-500/10">
                    <Trash2 className="h-4 w-4" />
                  </IconButton>
                )}
              </li>
            ))}
          </ul>
        )}
      </Card>

      <Card className="p-5">
        <CardHeader
          title={tr('Grade scale')}
          subtitle={tr('Percentage range for each grade')}
          action={canEdit && <Button size="sm" loading={saveScale.isPending} onClick={() => saveScale.mutate()}><Save className="h-4 w-4" /> {tr('Save')}</Button>}
        />
        <div className="overflow-hidden rounded-xl border border-line">
          <div className="grid grid-cols-[4.5rem_1fr_1fr_4rem] gap-2 border-b border-line bg-surface-2 px-3 py-2 text-[11px] font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
            <span>{tr('Grade')}</span><span>{tr('From %')}</span><span>{tr('To %')}</span><span className="text-center">{tr('Pass')}</span>
          </div>
          <div className="divide-y divide-line">
            {bands.map((b, i) => (
              <div key={i} className="grid grid-cols-[4.5rem_1fr_1fr_4rem] items-center gap-2 px-3 py-2">
                <Input value={b.code} onChange={(e) => setBands((p) => p.map((x, j) => (j === i ? { ...x, code: e.target.value } : x)))} className="font-display font-bold" disabled={!canEdit} aria-label={tr('Grade')} />
                <Input type="number" value={b.minPercent} onChange={(e) => setBands((p) => p.map((x, j) => (j === i ? { ...x, minPercent: Number(e.target.value) } : x)))} disabled={!canEdit} aria-label={tr('{code} from', { code: b.code })} />
                <Input type="number" value={b.maxPercent} onChange={(e) => setBands((p) => p.map((x, j) => (j === i ? { ...x, maxPercent: Number(e.target.value) } : x)))} disabled={!canEdit} aria-label={tr('{code} to', { code: b.code })} />
                <div className="flex justify-center">
                  <input type="checkbox" checked={b.isPassing} disabled={!canEdit} aria-label={tr('{code} is a pass', { code: b.code })} onChange={(e) => setBands((p) => p.map((x, j) => (j === i ? { ...x, isPassing: e.target.checked } : x)))} />
                </div>
              </div>
            ))}
          </div>
        </div>
      </Card>
    </div>
  );
}
