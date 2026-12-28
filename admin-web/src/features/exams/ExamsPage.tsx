import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import {
  ArrowLeft, BarChart3, BookOpen, CalendarClock, CheckCircle2, Circle, Eye, Laptop, Plus, ShieldAlert, Trash2, Users, XCircle,
} from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Avatar, Badge, Button, Card, EmptyState, Field, IconButton, Input, Modal, PageHeader, Select, Spinner, Tabs, inputClass, type BadgeTone,
} from '../../components/ui';
import { axisTick, chartBarCursor, chartColors, ChartGradient, chartMotion, ChartTooltip } from '../../components/charts';
import { apiRequest, ApiClientError } from '../../lib/api';
import { fmtDateTime, localDateTimeInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { AnimatedNumber } from '../../lib/motion';
import { pickSubject, subjectsFor, useMySections } from '../../lib/teaching';
import type {
  AttemptReview, ExamAnalytics, ExamAttemptSummary, ExamSummary, ExamTypeItem,
  QuestionBankItem, QuestionType, Subject,
} from '../../types/api';

/* Labels for API values. They build translated text, so call them at render time (never at module level). */

function examStatus(status: string): { label: string; tone: BadgeTone } | undefined {
  switch (status) {
    case 'Published': return { label: tr('Published'), tone: 'success' };
    case 'PendingApproval': return { label: tr('Awaiting approval'), tone: 'warning' };
    case 'Draft': return { label: tr('Draft'), tone: 'neutral' };
    case 'Closed': return { label: tr('Closed'), tone: 'neutral' };
    default: return undefined;
  }
}

function questionTypeLabel(type: string): string {
  switch (type) {
    case 'SingleChoice': return tr('Single choice');
    case 'MultipleChoice': return tr('Multiple choice');
    case 'TrueFalse': return tr('True / false');
    case 'ShortAnswer': return tr('Short answer');
    case 'LongAnswer': return tr('Long answer');
    default: return type;
  }
}

function attemptStatus(status: string): { label: string; tone: BadgeTone } | undefined {
  switch (status) {
    case 'InProgress': return { label: tr('In progress'), tone: 'info' };
    case 'Submitted': return { label: tr('Submitted'), tone: 'brand' };
    case 'AutoSubmitted': return { label: tr('Auto-submitted'), tone: 'warning' };
    case 'Graded': return { label: tr('Graded'), tone: 'success' };
    default: return undefined;
  }
}

function violationLabel(type: string): string {
  switch (type) {
    case 'AppBackground': return tr('Left the exam app');
    case 'Screenshot': return tr('Took a screenshot');
    case 'ScreenRecording': return tr('Screen recording detected');
    case 'FocusLost': return tr('Switched away from the exam');
    default: return type;
  }
}

/** "1 mark" / "2 marks" */
const marksText = (n: number) => (n === 1 ? tr('{n} mark', { n }) : tr('{n} marks', { n }));

const isWrittenAnswer = (type: string) => type === 'ShortAnswer' || type === 'LongAnswer';
const round1 = (n: number) => Math.round(n * 10) / 10;

export function ExamsPage() {
  const { isAdmin, isTeacher } = useAuth();
  const [tab, setTab] = useState<'exams' | 'bank'>('exams');
  const [createOpen, setCreateOpen] = useState(false);
  const canCreate = isAdmin || isTeacher;
  return (
    <div>
      <PageHeader
        title={tr('Online Exams')}
        subtitle={tr('Build timed exams from your question bank, approve, publish and review results.')}
      />
      <Tabs
        tabs={[
          { value: 'exams', label: tr('Exams & grading'), icon: <Laptop className="h-4 w-4" /> },
          { value: 'bank', label: tr('Question bank'), icon: <BookOpen className="h-4 w-4" /> },
        ]}
        value={tab}
        onChange={setTab}
        trailing={tab === 'exams' && canCreate && (
          <Button size="sm" onClick={() => setCreateOpen(true)}><Plus className="h-4 w-4" /> {tr('Create exam')}</Button>
        )}
      />
      {tab === 'exams' ? <ExamsTab createOpen={createOpen} setCreateOpen={setCreateOpen} /> : <QuestionBankTab />}
    </div>
  );
}

function ExamsTab({ createOpen, setCreateOpen }: { createOpen: boolean; setCreateOpen: (open: boolean) => void }) {
  const { isAdmin, isTeacher } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const canCreate = isAdmin || isTeacher;

  const examsQ = useQuery({
    queryKey: ['exams', selectedYearId],
    queryFn: () => apiRequest<ExamSummary[]>(`/exams${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });

  const [attemptsExam, setAttemptsExam] = useState<ExamSummary | null>(null);
  const [analyticsExamId, setAnalyticsExamId] = useState<string | null>(null);

  const approve = useMutation({
    mutationFn: (id: string) => apiRequest(`/exams/${id}/approve`, { method: 'POST' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['exams'] }); push('success', tr('Exam approved & published!')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const closeExam = useMutation({
    mutationFn: (id: string) => apiRequest(`/exams/${id}/close`, { method: 'POST' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['exams'] }); push('success', tr('Exam closed.')); },
  });

  return (
    <div className="space-y-4">
      {examsQ.isLoading ? <Spinner /> : (examsQ.data?.length ?? 0) === 0 ? (
        <EmptyState
          icon={<Laptop className="h-5 w-5" />}
          title={tr('No online exams yet')}
          description={tr('Add questions to the question bank first, then build your first timed exam.')}
          action={canCreate && <Button size="sm" onClick={() => setCreateOpen(true)}><Plus className="h-4 w-4" /> {tr('Create exam')}</Button>}
        />
      ) : (
        <div className="cd-stagger grid grid-cols-1 gap-4 @2xl:grid-cols-2 @6xl:grid-cols-3" style={{ ['--cd-step' as string]: '50ms' }}>
          {examsQ.data!.map((ex) => {
            const status = examStatus(ex.status) ?? { label: ex.status, tone: 'neutral' as BadgeTone };
            const nowMs = Date.now();
            // A published exam inside its time window is being taken right now.
            const live = ex.status === 'Published' && nowMs >= new Date(ex.startsAtUtc).getTime() && nowMs < new Date(ex.endsAtUtc).getTime();
            const justApproved = approve.isSuccess && approve.variables === ex.id;
            return (
              <Card key={ex.id} className="flex flex-col p-5">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <h3 className="truncate text-[15px] font-bold text-slate-900 dark:text-white">{ex.title}</h3>
                    <p className="mt-0.5 truncate text-xs text-slate-500 dark:text-slate-400">
                      {ex.classRoomName} {ex.sectionName} · {ex.subjectName} · {ex.examTypeName}
                    </p>
                  </div>
                  {live ? (
                    <Badge tone="success" live>
                      {tr('Live now')}
                    </Badge>
                  ) : (
                    // Re-keyed on status so "Published" pops in right after approving
                    <Badge key={ex.status} tone={status.tone} dot className={justApproved ? 'cd-pop' : ''}>{status.label}</Badge>
                  )}
                </div>

                <dl className="mt-4 grid grid-cols-4 divide-x divide-line rounded-xl border border-line bg-surface-2 text-center">
                  {[
                    [tr('Duration'), tr('{n}m', { n: ex.durationMinutes })],
                    [tr('Marks'), `${ex.totalMarks}`],
                    [tr('Questions'), `${ex.questionCount}`],
                    [tr('Attempts'), `${ex.attemptCount}`],
                  ].map(([k, v]) => (
                    <div key={k} className="px-2 py-2.5">
                      <dd className="font-display text-[15px] font-bold tabular-nums text-slate-900 dark:text-white">{v}</dd>
                      <dt className="mt-0.5 text-[10.5px] font-medium text-slate-500 dark:text-slate-400">{k}</dt>
                    </div>
                  ))}
                </dl>

                <p className="mt-3 flex items-center gap-1.5 text-xs text-slate-500 dark:text-slate-400">
                  <CalendarClock className="h-3.5 w-3.5 shrink-0 text-slate-400" />
                  <span className="truncate tabular-nums">{fmtDateTime(ex.startsAtUtc)} – {fmtDateTime(ex.endsAtUtc)}</span>
                </p>
                <p className="mt-1 text-xs text-slate-400">{tr('Pass mark {pass} of {total}', { pass: ex.passingMarks, total: ex.totalMarks })}</p>

                <div className="mt-4 flex flex-wrap items-center gap-2 border-t border-line pt-4">
                  {isAdmin && ex.status === 'PendingApproval' && (
                    <Button size="sm" loading={approve.isPending} onClick={() => approve.mutate(ex.id)}>
                      <CheckCircle2 className="h-3.5 w-3.5" /> {tr('Approve & publish')}
                    </Button>
                  )}
                  <Button size="sm" variant="secondary" onClick={() => setAttemptsExam(ex)}>
                    <Eye className="h-3.5 w-3.5" /> {tr('Attempts')}
                  </Button>
                  <Button size="sm" variant="secondary" onClick={() => setAnalyticsExamId(ex.id)}>
                    <BarChart3 className="h-3.5 w-3.5" /> {tr('Analytics')}
                  </Button>
                  {canCreate && ex.status === 'Published' && (
                    <Button size="sm" variant="ghost" className="ml-auto text-rose-600 hover:bg-rose-50 hover:text-rose-700 dark:text-rose-400 dark:hover:bg-rose-500/10" onClick={() => closeExam.mutate(ex.id)}>
                      {tr('Close exam')}
                    </Button>
                  )}
                </div>
              </Card>
            );
          })}
        </div>
      )}

      {createOpen && selectedYearId && (
        <CreateExamModal yearId={selectedYearId} onClose={() => setCreateOpen(false)} onCreated={() => { qc.invalidateQueries({ queryKey: ['exams'] }); setCreateOpen(false); }} />
      )}
      {attemptsExam && <AttemptsModal exam={attemptsExam} onClose={() => setAttemptsExam(null)} />}
      {analyticsExamId && <AnalyticsModal examId={analyticsExamId} onClose={() => setAnalyticsExamId(null)} />}
    </div>
  );
}

function CreateExamModal({ yearId, onClose, onCreated }: { yearId: string; onClose: () => void; onCreated: () => void }) {
  const T = useTerms();
  const { push } = useToast();
  // A teacher picks from the classes and subjects they teach (their own class and subject first).
  const mine = useMySections(yearId);
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const examTypesQ = useQuery({ queryKey: ['exam-types', yearId], queryFn: () => apiRequest<ExamTypeItem[]>(`/marks/exam-types?academicYearId=${yearId}`) });
  const [sectionId, setSectionId] = useState('');
  const [subjectId, setSubjectId] = useState('');
  const activeSection = mine.pick(sectionId);
  const subjectOptions = subjectsFor(subjectsQ.data ?? [], mine, activeSection);
  const activeSub = pickSubject(subjectOptions, subjectId, mine, activeSection);
  const bankQ = useQuery({
    queryKey: ['question-bank', activeSub],
    queryFn: () => apiRequest<QuestionBankItem[]>(`/exams/questions${activeSub ? `?subjectId=${activeSub}` : ''}`),
    enabled: Boolean(activeSub),
  });

  const [title, setTitle] = useState('');
  const [examTypeId, setExamTypeId] = useState('');
  const [starts, setStarts] = useState(() => localDateTimeInput(3600_000));
  const [ends, setEnds] = useState(() => localDateTimeInput(7200_000));
  const [duration, setDuration] = useState(30);
  const [passing, setPassing] = useState(5);
  const [maxViolations, setMaxViolations] = useState(3);
  const [negative, setNegative] = useState(false);
  const [picked, setPicked] = useState<Record<string, boolean>>({});

  const create = useMutation({
    mutationFn: () => {
      const selectedQs = (bankQ.data ?? [])
        .filter((q) => picked[q.id])
        .map((q) => ({ questionId: q.id, marks: q.defaultMarks, negativeMarks: q.defaultNegativeMarks }));
      return apiRequest('/exams', {
        method: 'POST',
        body: JSON.stringify({
          academicYearId: yearId,
          examTypeId: examTypeId || examTypesQ.data?.[0]?.id,
          sectionId: activeSection,
          subjectId: activeSub,
          title,
          instructions: tr('The timer keeps running once you start. Stay in the exam until you submit — leaving the app counts as a warning.'),
          startsAtUtc: new Date(starts).toISOString(),
          endsAtUtc: new Date(ends).toISOString(),
          durationMinutes: Number(duration),
          passingMarks: Number(passing),
          negativeMarkingEnabled: negative,
          shuffleQuestions: true,
          shuffleOptions: true,
          maxViolationsBeforeAutoSubmit: Number(maxViolations),
          questions: selectedQs,
        }),
      });
    },
    onSuccess: () => { push('success', tr('Exam created!')); onCreated(); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const pickedCount = Object.values(picked).filter(Boolean).length;
  const pickedMarks = round1((bankQ.data ?? []).filter((q) => picked[q.id]).reduce((sum, q) => sum + q.defaultMarks, 0));

  return (
    <Modal open onClose={onClose} title={tr('Create online exam')} maxWidth="max-w-2xl">
      <form onSubmit={(e: FormEvent) => { e.preventDefault(); create.mutate(); }} className="space-y-4">
        <Field label={tr('Exam title')}><Input value={title} onChange={(e) => setTitle(e.target.value)} required placeholder={tr('e.g. Algebra unit quiz')} /></Field>
        <div className="grid grid-cols-3 gap-3">
          <Field label={tr('Exam type')}>
            <Select value={examTypeId || examTypesQ.data?.[0]?.id || ''} onChange={(e) => setExamTypeId(e.target.value)}>
              {(examTypesQ.data ?? []).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
            </Select>
          </Field>
          <Field label={T.Section}>
            <Select value={activeSection} onChange={(e) => setSectionId(e.target.value)}>
              {mine.sections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
            </Select>
          </Field>
          <Field label={tr('Subject')}>
            <Select value={activeSub} onChange={(e) => { setSubjectId(e.target.value); setPicked({}); }}>
              {subjectOptions.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
            </Select>
          </Field>
        </div>
        <div className="grid grid-cols-2 gap-3">
          <Field label={tr('Starts')}><Input type="datetime-local" value={starts} onChange={(e) => setStarts(e.target.value)} required /></Field>
          <Field label={tr('Ends')}><Input type="datetime-local" value={ends} onChange={(e) => setEnds(e.target.value)} required /></Field>
        </div>
        <div className="grid grid-cols-3 gap-3">
          <Field label={tr('Duration (min)')}><Input type="number" min={1} value={duration} onChange={(e) => setDuration(Number(e.target.value))} /></Field>
          <Field label={tr('Passing marks')}><Input type="number" min={0} value={passing} onChange={(e) => setPassing(Number(e.target.value))} /></Field>
          <Field label={tr('Warnings allowed')}><Input type="number" min={1} value={maxViolations} onChange={(e) => setMaxViolations(Number(e.target.value))} /></Field>
        </div>
        <label className="flex cursor-pointer items-center gap-2 text-sm">
          <input type="checkbox" checked={negative} onChange={(e) => setNegative(e.target.checked)} />
          {tr('Negative marking')}
          <span className="text-xs text-slate-500">· {tr('wrong answers lose marks')}</span>
        </label>

        <div>
          <div className="mb-2 flex items-baseline justify-between gap-3">
            <p className="text-xs font-medium text-slate-700 dark:text-slate-300">{tr('Questions')}</p>
            <span className="text-xs tabular-nums text-slate-500">
              {pickedCount ? tr('{n} selected · {marks} marks', { n: pickedCount, marks: pickedMarks }) : tr('None selected')}
            </span>
          </div>
          <div className="max-h-52 divide-y divide-line overflow-y-auto rounded-xl border border-line">
            {(bankQ.data ?? []).length === 0 ? (
              <p className="px-4 py-6 text-center text-xs text-slate-500">{tr('No questions for this subject yet — add some in the Question bank tab.')}</p>
            ) : (bankQ.data ?? []).map((q) => (
              <label
                key={q.id}
                className={`flex cursor-pointer items-start gap-3 px-3.5 py-2.5 transition-colors hover:bg-surface-2 ${picked[q.id] ? 'bg-indigo-50/50 dark:bg-indigo-500/[0.06]' : ''}`}
              >
                <input type="checkbox" className="mt-0.5" checked={Boolean(picked[q.id])} onChange={(e) => setPicked((p) => ({ ...p, [q.id]: e.target.checked }))} />
                <span className="min-w-0 flex-1 text-sm leading-snug">{q.prompt}</span>
                <span className="shrink-0 text-xs text-slate-500">
                  {questionTypeLabel(q.type)} · {marksText(q.defaultMarks)}
                </span>
              </label>
            ))}
          </div>
        </div>

        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button type="submit" disabled={pickedCount === 0} loading={create.isPending}>{tr('Create exam')}</Button>
        </div>
      </form>
    </Modal>
  );
}

function AttemptsModal({ exam, onClose }: { exam: ExamSummary; onClose: () => void }) {
  const T = useTerms();
  const { push } = useToast();
  const qc = useQueryClient();
  const attemptsQ = useQuery({
    queryKey: ['exam-attempts', exam.id],
    queryFn: () => apiRequest<ExamAttemptSummary[]>(`/exams/${exam.id}/attempts`),
  });
  const [reviewId, setReviewId] = useState<string | null>(null);
  const reviewQ = useQuery({
    queryKey: ['attempt-review', reviewId],
    queryFn: () => apiRequest<AttemptReview>(`/exams/attempts/${reviewId}/review`),
    enabled: Boolean(reviewId),
  });
  const [manualMarks, setManualMarks] = useState<Record<string, string>>({});

  const grade = useMutation({
    mutationFn: (attemptId: string) => apiRequest(`/exams/attempts/${attemptId}/grade`, {
      method: 'POST',
      body: JSON.stringify({
        grades: (reviewQ.data?.answers ?? [])
          .filter((a) => a.type === 'ShortAnswer' || a.type === 'LongAnswer')
          .map((a) => ({ examQuestionId: a.examQuestionId, awardedMarks: Number(manualMarks[a.examQuestionId] ?? a.awardedMarks ?? 0), teacherComment: null })),
      }),
    }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['exam-attempts', exam.id] });
      qc.invalidateQueries({ queryKey: ['attempt-review', reviewId] });
      push('success', tr('Manual grading saved & published to Marks.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const reattempt = useMutation({
    mutationFn: (studentId: string) => apiRequest(`/exams/${exam.id}/grant-reattempt/${studentId}`, { method: 'POST' }),
    onSuccess: () => push('success', tr('Retake allowed.')),
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Modal open onClose={onClose} title={tr('Attempts')} subtitle={`${exam.title} · ${exam.classRoomName} ${exam.sectionName}`} maxWidth="max-w-3xl">
      {reviewId && reviewQ.isLoading ? <Spinner /> : reviewId && reviewQ.data ? (() => {
        const r = reviewQ.data;
        const st = attemptStatus(r.summary.status) ?? { label: r.summary.status, tone: 'neutral' as BadgeTone };
        const score = r.summary.finalScore ?? r.summary.autoScore;
        return (
          <div className="space-y-4">
            <Button size="sm" variant="ghost" onClick={() => setReviewId(null)} className="-ml-2">
              <ArrowLeft className="h-3.5 w-3.5" /> {tr('All attempts')}
            </Button>

            <div className="flex items-center gap-3 rounded-xl border border-line bg-surface-2 p-3.5">
              <Avatar name={r.summary.studentName} size="md" />
              <div className="min-w-0 flex-1">
                <div className="truncate font-semibold">{r.summary.studentName}</div>
                <div className="text-xs text-slate-500">
                  {r.summary.admissionNumber}{r.summary.attemptNumber > 1 ? ` · ${tr('Attempt {n}', { n: r.summary.attemptNumber })}` : ''}
                  {r.summary.submittedAtUtc ? ` · ${tr('Submitted {date}', { date: fmtDateTime(r.summary.submittedAtUtc) })}` : ''}
                </div>
              </div>
              <Badge tone={st.tone}>{st.label}</Badge>
              <div className="pl-2 text-right">
                <div className="font-display text-lg font-bold tabular-nums leading-tight">
                  {score ?? '—'}<span className="text-sm font-medium text-slate-500">/{exam.totalMarks}</span>
                </div>
                <div className="text-[11px] text-slate-500">{tr('Score')}</div>
              </div>
            </div>

            {r.violations.length > 0 && (
              <div className="rounded-xl border border-amber-200 bg-amber-50/70 p-3.5 text-xs dark:border-amber-500/20 dark:bg-amber-500/[0.07]">
                <div className="mb-2 flex items-center gap-1.5 font-semibold text-amber-800 dark:text-amber-300">
                  <ShieldAlert className="h-4 w-4" /> {r.violations.length === 1
                    ? tr('{n} warning during the exam', { n: r.violations.length })
                    : tr('{n} warnings during the exam', { n: r.violations.length })}
                </div>
                <ul className="space-y-1 text-amber-900/80 dark:text-amber-200/80">
                  {r.violations.map((v, i) => (
                    <li key={i} className="flex gap-3">
                      <span className="w-20 shrink-0 whitespace-nowrap tabular-nums">
                        {new Date(v.occurredAtUtc).toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit', second: '2-digit' })}
                      </span>
                      <span>{violationLabel(v.type)}{v.details ? ` — ${v.details}` : ''}</span>
                    </li>
                  ))}
                </ul>
              </div>
            )}

            <ol className="space-y-3">
              {r.answers.map((a, i) => {
                const written = isWrittenAnswer(a.type);
                return (
                  <li key={a.examQuestionId} className="flex items-start gap-3 rounded-xl border border-line p-4">
                    <span className="mt-0.5 w-5 shrink-0 text-right font-display text-xs font-bold tabular-nums text-slate-400">{i + 1}.</span>
                    <div className="min-w-0 flex-1">
                      <p className="text-sm font-medium leading-relaxed">{a.prompt}</p>
                      <div className="mt-0.5 text-xs text-slate-500">
                        {questionTypeLabel(a.type)} · {marksText(a.maxMarks)}
                      </div>
                      {a.options.length > 0 && (
                        <ul className="mt-3 space-y-1.5">
                          {a.options.map((o) => {
                            const chosen = a.selectedOptionIds.includes(o.id);
                            return (
                              <li
                                key={o.id}
                                className={`flex items-center gap-2 rounded-lg border px-3 py-1.5 text-xs ${
                                  o.isCorrect
                                    ? 'border-emerald-200 bg-emerald-50/70 dark:border-emerald-500/20 dark:bg-emerald-500/[0.07]'
                                    : chosen
                                      ? 'border-rose-200 bg-rose-50/70 dark:border-rose-500/20 dark:bg-rose-500/[0.07]'
                                      : 'border-line'
                                }`}
                              >
                                {o.isCorrect ? <CheckCircle2 className="h-3.5 w-3.5 shrink-0 text-emerald-600 dark:text-emerald-400" />
                                  : chosen ? <XCircle className="h-3.5 w-3.5 shrink-0 text-rose-600 dark:text-rose-400" />
                                    : <Circle className="h-3.5 w-3.5 shrink-0 text-slate-300 dark:text-slate-600" />}
                                <span className="min-w-0 flex-1">{o.text}</span>
                                {chosen && <span className="shrink-0 text-[11px] font-semibold text-slate-500">{tr('Their answer')}</span>}
                              </li>
                            );
                          })}
                        </ul>
                      )}
                      {a.options.length > 0 && a.selectedOptionIds.length === 0 && (
                        <p className="mt-2 text-xs text-slate-500">{tr('Not answered.')}</p>
                      )}
                      {a.textAnswer && <p className="mt-3 whitespace-pre-wrap rounded-lg bg-surface-2 p-3 text-sm leading-relaxed">{a.textAnswer}</p>}
                      {written && !a.textAnswer && <p className="mt-2 text-xs text-slate-500">{tr('Not answered.')}</p>}
                    </div>
                    <div className="shrink-0 text-right">
                      {written ? (
                        <label className="flex items-center gap-1.5 text-xs text-slate-500">
                          <Input
                            type="number"
                            min={0}
                            max={a.maxMarks}
                            step="0.5"
                            value={manualMarks[a.examQuestionId] ?? (a.awardedMarks?.toString() ?? '0')}
                            onChange={(e) => setManualMarks((p) => ({ ...p, [a.examQuestionId]: e.target.value }))}
                            className="h-8 w-16 text-right"
                            aria-label={tr('Marks for question {n}', { n: i + 1 })}
                          />
                          / {a.maxMarks}
                        </label>
                      ) : (
                        <>
                          <div className="text-sm font-bold tabular-nums">
                            {a.awardedMarks ?? 0}<span className="text-xs font-normal text-slate-500">/{a.maxMarks}</span>
                          </div>
                          <div className="text-[11px] text-slate-500">{tr('Marked automatically')}</div>
                        </>
                      )}
                    </div>
                  </li>
                );
              })}
            </ol>

            <div className="flex flex-wrap items-center gap-3 border-t border-line pt-4">
              <p className="min-w-0 flex-1 text-xs text-slate-500">{tr('Saving adds the final score to Marks & {reportCards}.', { reportCards: T.reportCards })}</p>
              <Button size="sm" loading={grade.isPending} onClick={() => grade.mutate(reviewId)}>{tr('Save & publish marks')}</Button>
            </div>
          </div>
        );
      })() : attemptsQ.isLoading ? <Spinner /> : (attemptsQ.data?.length ?? 0) === 0 ? (
        <EmptyState icon={<Users className="h-5 w-5" />} title={tr('No attempts yet')} description={tr('Students’ attempts show up here as soon as they start the exam.')} />
      ) : (
        <div className="cd-stagger divide-y divide-line overflow-hidden rounded-xl border border-line">
          {attemptsQ.data!.map((a) => {
            const st = attemptStatus(a.status) ?? { label: a.status, tone: 'neutral' as BadgeTone };
            const score = a.finalScore ?? a.autoScore;
            return (
              <div key={a.attemptId} className="flex flex-wrap items-center gap-3 px-4 py-3 transition-colors hover:bg-surface-2">
                <Avatar name={a.studentName} size="sm" />
                <div className="min-w-0 flex-1">
                  <div className="truncate text-sm font-semibold">
                    {a.studentName}
                    {a.attemptNumber > 1 && <span className="ml-1.5 text-xs font-normal text-slate-500">{tr('Attempt {n}', { n: a.attemptNumber })}</span>}
                  </div>
                  <div className="text-xs text-slate-500">
                    {a.admissionNumber}{a.submittedAtUtc ? ` · ${fmtDateTime(a.submittedAtUtc)}` : ''}
                  </div>
                </div>
                <Badge tone={st.tone}>{st.label}</Badge>
                <div className="w-20 text-right">
                  <div className="text-sm font-bold tabular-nums">
                    {score ?? '—'}<span className="text-xs font-normal text-slate-500">/{exam.totalMarks}</span>
                  </div>
                  <div className={`text-[11px] ${a.violationCount > 0 ? 'font-medium text-rose-600 dark:text-rose-400' : 'text-slate-500'}`}>
                    {a.violationCount === 1 ? tr('{n} warning', { n: a.violationCount }) : tr('{n} warnings', { n: a.violationCount })}
                  </div>
                </div>
                <div className="flex gap-1.5">
                  <Button size="sm" variant="ghost" loading={reattempt.isPending && reattempt.variables === a.studentId} onClick={() => reattempt.mutate(a.studentId)}>{tr('Allow retake')}</Button>
                  <Button size="sm" variant="secondary" onClick={() => setReviewId(a.attemptId)}>{tr('Review')}</Button>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </Modal>
  );
}

function AnalyticsModal({ examId, onClose }: { examId: string; onClose: () => void }) {
  const analyticsQ = useQuery({
    queryKey: ['exam-analytics', examId],
    queryFn: () => apiRequest<ExamAnalytics>(`/exams/${examId}/analytics`),
  });

  return (
    <Modal open onClose={onClose} title={tr('Exam analytics')} subtitle={analyticsQ.data?.title} maxWidth="max-w-2xl">
      {analyticsQ.isLoading || !analyticsQ.data ? <Spinner /> : analyticsQ.data.attemptCount === 0 ? (
        <EmptyState
          icon={<BarChart3 className="h-5 w-5" />}
          title={tr('No results yet')}
          description={tr('Scores and question-by-question accuracy appear here once students submit this exam.')}
        />
      ) : (() => {
        const a = analyticsQ.data;
        // Count up to the same one-decimal figures the plain text showed.
        const num = (v: number, suffix = '') => {
          const r = round1(v);
          return <AnimatedNumber value={r} decimals={Number.isInteger(r) ? 0 : 1} suffix={suffix} />;
        };
        const stats = [
          { label: tr('Attempts'), value: <AnimatedNumber value={a.attemptCount} />, sub: tr('{n} graded', { n: a.gradedCount }) },
          { label: tr('Average score'), value: num(a.averageScore), sub: null },
          { label: tr('Highest / lowest'), value: <>{num(a.highestScore)} / {num(a.lowestScore)}</>, sub: null },
          { label: tr('Pass rate'), value: num(a.passPercentage, '%'), sub: null },
        ];
        const chartData = a.questionStats.map((q, i) => ({ name: tr('Q{n}', { n: i + 1 }), accuracy: round1(q.correctPercent), prompt: q.prompt }));
        return (
          <div className="space-y-5">
            <div className="grid grid-cols-2 overflow-hidden rounded-xl border border-line sm:grid-cols-4 sm:divide-x sm:divide-line">
              {stats.map((s) => (
                <div key={s.label} className="px-4 py-3">
                  <div className="text-xs text-slate-500">{s.label}</div>
                  <div className="mt-0.5 font-display text-xl font-bold tabular-nums">{s.value}</div>
                  {s.sub && <div className="text-[11px] text-slate-500">{s.sub}</div>}
                </div>
              ))}
            </div>
            <div>
              <div className="mb-2 text-xs font-semibold text-slate-500">{tr('Correct answers by question')}</div>
              <div className="h-52">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={chartData} margin={{ top: 4, right: 4, left: -12, bottom: 0 }}>
                    <defs>
                      <ChartGradient id="cdExamAccuracy" color={chartColors.brand} from={1} to={0.72} />
                    </defs>
                    <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                    <XAxis dataKey="name" tick={axisTick} axisLine={false} tickLine={false} />
                    <YAxis domain={[0, 100]} unit="%" tick={axisTick} axisLine={false} tickLine={false} />
                    <Tooltip
                      content={<ChartTooltip
                        valueFormatter={(v) => `${v}%`}
                        labelFormatter={(l) => {
                          const p = chartData.find((d) => d.name === l)?.prompt ?? '';
                          return p ? `${l} · ${p.length > 48 ? `${p.slice(0, 48)}…` : p}` : l;
                        }}
                      />}
                      cursor={chartBarCursor}
                    />
                    <Bar dataKey="accuracy" name={tr('Got it right')} fill="url(#cdExamAccuracy)" radius={[6, 6, 2, 2]} maxBarSize={40} {...chartMotion(150)} />
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>
          </div>
        );
      })()}
    </Modal>
  );
}

function QuestionBankTab() {
  const { push } = useToast();
  const qc = useQueryClient();
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const [subjectFilter, setSubjectFilter] = useState('');
  const questionsQ = useQuery({
    queryKey: ['question-bank', subjectFilter],
    queryFn: () => apiRequest<QuestionBankItem[]>(`/exams/questions${subjectFilter ? `?subjectId=${subjectFilter}` : ''}`),
  });

  const [open, setOpen] = useState(false);
  const [subjectId, setSubjectId] = useState('');
  const [type, setType] = useState<QuestionType>('SingleChoice');
  const [prompt, setPrompt] = useState('');
  const [marks, setMarks] = useState(2);
  const [negMarks, setNegMarks] = useState(0.5);
  const [opt1, setOpt1] = useState('');
  const [opt2, setOpt2] = useState('');
  const [correctIdx, setCorrectIdx] = useState(0);
  const [busy, setBusy] = useState(false);

  const create = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    try {
      const fd = new FormData();
      fd.append('subjectId', subjectId || subjectsQ.data?.[0]?.id || '');
      fd.append('type', type);
      fd.append('prompt', prompt);
      fd.append('defaultMarks', String(marks));
      fd.append('defaultNegativeMarks', String(negMarks));
      const opts = type === 'TrueFalse'
        ? [{ text: 'True', isCorrect: correctIdx === 0 }, { text: 'False', isCorrect: correctIdx === 1 }]
        : (type === 'SingleChoice' || type === 'MultipleChoice')
        ? [{ text: opt1, isCorrect: correctIdx === 0 }, { text: opt2, isCorrect: correctIdx === 1 }]
        : [];
      fd.append('optionsJson', JSON.stringify(opts));
      await apiRequest('/exams/questions', { method: 'POST', body: fd });
      push('success', tr('Question added to bank.'));
      qc.invalidateQueries({ queryKey: ['question-bank'] });
      setOpen(false); setPrompt(''); setOpt1(''); setOpt2('');
    } catch (err) {
      push('error', err, tr('Failed.'));
    } finally {
      setBusy(false);
    }
  };

  const del = useMutation({
    mutationFn: (id: string) => apiRequest(`/exams/questions/${id}`, { method: 'DELETE' }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['question-bank'] }),
  });

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-line p-3">
        <Select value={subjectFilter} onChange={(e) => setSubjectFilter(e.target.value)} className="w-52" aria-label={tr('Subject')}>
          <option value="">{tr('All subjects')}</option>
          {(subjectsQ.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
        </Select>
        <Button size="sm" onClick={() => setOpen(true)}><Plus className="h-4 w-4" /> {tr('Add question')}</Button>
      </div>

      {questionsQ.isLoading ? <Spinner /> : (questionsQ.data?.length ?? 0) === 0 ? (
        <div className="p-5">
          <EmptyState icon={<BookOpen className="h-5 w-5" />} title={tr('No questions yet')} description={tr('Questions you add here can be reused across any number of exams.')} />
        </div>
      ) : (
        <ul className="cd-stagger divide-y divide-line text-sm">
          {(questionsQ.data ?? []).map((q, i) => (
            <li key={q.id} className="group flex items-start gap-4 px-5 py-4 transition-colors hover:bg-surface-2">
              <span className="mt-0.5 w-6 shrink-0 text-right font-display text-xs font-bold tabular-nums text-slate-400">{i + 1}.</span>
              <div className="min-w-0 flex-1">
                <p className="font-medium leading-relaxed text-slate-900 dark:text-white">{q.prompt}</p>
                <div className="mt-2 flex flex-wrap items-center gap-1.5">
                  <Badge tone="brand">{q.subjectName}</Badge>
                  <Badge>{questionTypeLabel(q.type)}</Badge>
                  <span className="text-xs text-slate-500">{marksText(q.defaultMarks)}</span>
                </div>
              </div>
              <IconButton label={tr('Delete question')} onClick={() => del.mutate(q.id)} className="opacity-60 hover:bg-rose-50 hover:text-rose-600 hover:opacity-100 group-hover:opacity-100 dark:hover:bg-rose-500/10">
                <Trash2 className="h-4 w-4" />
              </IconButton>
            </li>
          ))}
        </ul>
      )}

      <Modal open={open} onClose={() => setOpen(false)} title={tr('Add question to bank')}>
        <form onSubmit={create} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <Field label={tr('Subject')}>
              <Select value={subjectId || subjectsQ.data?.[0]?.id || ''} onChange={(e) => setSubjectId(e.target.value)}>
                {(subjectsQ.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
              </Select>
            </Field>
            <Field label={tr('Type')}>
              <Select value={type} onChange={(e) => { setType(e.target.value as QuestionType); setCorrectIdx(0); }}>
                {(['SingleChoice', 'MultipleChoice', 'TrueFalse', 'ShortAnswer', 'LongAnswer'] as QuestionType[]).map((t) => (
                  <option key={t} value={t}>{questionTypeLabel(t)}</option>
                ))}
              </Select>
            </Field>
          </div>
          <Field label={tr('Question')}>
            <textarea value={prompt} onChange={(e) => setPrompt(e.target.value)} required rows={3} className={inputClass} />
          </Field>
          <div className="grid grid-cols-2 gap-3">
            <Field label={tr('Marks')}><Input type="number" step="0.5" value={marks} onChange={(e) => setMarks(Number(e.target.value))} /></Field>
            <Field label={tr('Negative marks')} hint={tr('Taken off for a wrong answer')}><Input type="number" step="0.25" value={negMarks} onChange={(e) => setNegMarks(Number(e.target.value))} /></Field>
          </div>
          {(type === 'SingleChoice' || type === 'MultipleChoice') && (
            <fieldset className="space-y-2">
              <legend className="mb-1.5 text-xs font-medium text-slate-700 dark:text-slate-300">
                {tr('Answer options')} <span className="font-normal text-slate-500">· {tr('select the correct one')}</span>
              </legend>
              {([[opt1, setOpt1], [opt2, setOpt2]] as const).map(([value, setValue], i) => (
                <div key={i} className="flex items-center gap-2.5">
                  <input
                    type="radio"
                    name="correct-option"
                    checked={correctIdx === i}
                    onChange={() => setCorrectIdx(i)}
                    aria-label={tr('Option {letter} is correct', { letter: 'AB'[i] })}
                  />
                  <Input value={value} onChange={(e) => setValue(e.target.value)} placeholder={tr('Option {letter}', { letter: 'AB'[i] })} required />
                  <span className={`w-14 shrink-0 text-[11px] font-semibold ${correctIdx === i ? 'text-emerald-600 dark:text-emerald-400' : 'text-transparent'}`}>{tr('Correct')}</span>
                </div>
              ))}
            </fieldset>
          )}
          {type === 'TrueFalse' && (
            <fieldset>
              <legend className="mb-1.5 text-xs font-medium text-slate-700 dark:text-slate-300">{tr('Correct answer')}</legend>
              <div className="inline-flex rounded-lg border border-line bg-surface-2 p-0.5">
                {[tr('True'), tr('False')].map((label, i) => (
                  <button
                    key={label}
                    type="button"
                    onClick={() => setCorrectIdx(i)}
                    aria-pressed={correctIdx === i}
                    className={`h-7 cursor-pointer rounded-md px-5 text-xs font-semibold transition-colors ${
                      correctIdx === i ? 'bg-surface text-slate-900 shadow-xs dark:text-white' : 'text-slate-500 hover:text-slate-800 dark:hover:text-slate-200'
                    }`}
                  >
                    {label}
                  </button>
                ))}
              </div>
            </fieldset>
          )}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setOpen(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={busy}>{tr('Save question')}</Button>
          </div>
        </form>
      </Modal>
    </Card>
  );
}
