import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarClock, CheckCircle2, Download, FileText, PenSquare, Plus, Trash2 } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Badge, Button, Card, EmptyState, Field, IconButton, Input, inputClass, Modal, PageHeader, Select, Spinner, type BadgeTone,
} from '../../components/ui';
import { apiRequest, ApiClientError, downloadFile } from '../../lib/api';
import { fmtDateTime, localDateTimeInput } from '../../lib/format';
import { tr } from '../../lib/i18n';
import { delayStyle } from '../../lib/motion';
import { pickSubject, subjectsFor, useMySections, type MySections } from '../../lib/teaching';
import type { AssignmentItem, Subject, SubmissionRosterItem } from '../../types/api';

/** Badge for a submission status from the API. Builds translated labels, so call it at render time. */
function submissionStatus(status: string): { label: string; tone: BadgeTone } | undefined {
  switch (status) {
    case 'GRADED': return { label: tr('Graded'), tone: 'brand' };
    case 'SUBMITTED': return { label: tr('Submitted'), tone: 'success' };
    case 'LATE': return { label: tr('Late'), tone: 'warning' };
    case 'PENDING': return { label: tr('Not submitted'), tone: 'neutral' };
    case 'NOT_SUBMITTED': return { label: tr('Not submitted'), tone: 'neutral' };
    default: return undefined;
  }
}

export function HomeworkPage() {
  const T = useTerms();
  const { isAdmin, isTeacher } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const canPost = isAdmin || isTeacher;

  // Teachers only see their own classes in the filter and the form; admins see every class.
  const mine = useMySections(selectedYearId);
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const allSections = mine.sections;

  const [sectionFilter, setSectionFilter] = useState('');
  const [createOpen, setCreateOpen] = useState(false);
  const [rosterHw, setRosterHw] = useState<AssignmentItem | null>(null);

  const hwQ = useQuery({
    queryKey: ['homework', selectedYearId, sectionFilter],
    queryFn: () => {
      const p = new URLSearchParams();
      if (selectedYearId) p.set('academicYearId', selectedYearId);
      if (sectionFilter) p.set('sectionId', sectionFilter);
      return apiRequest<AssignmentItem[]>(`/homework?${p}`);
    },
  });

  const del = useMutation({
    mutationFn: (id: string) => apiRequest(`/homework/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['homework'] }); push('success', tr('Homework deleted.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <div>
      <PageHeader
        title={tr('Homework')}
        subtitle={tr('Post assignments, follow submissions and grade answers.')}
        actions={
          <>
            <Select value={sectionFilter} onChange={(e) => setSectionFilter(e.target.value)} aria-label={T.Section}>
              <option value="">{tr('All {sections}', { sections: T.sections })}</option>
              {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
            </Select>
            {canPost && (
              <Button size="sm" onClick={() => setCreateOpen(true)}>
                <Plus className="h-4 w-4" /> {tr('Post homework')}
              </Button>
            )}
          </>
        }
      />

      {hwQ.isLoading ? <Spinner /> : (hwQ.data?.length ?? 0) === 0 ? (
        <EmptyState
          icon={<PenSquare className="h-5 w-5" />}
          title={tr('No homework posted yet')}
          description={tr('Post an assignment with a due date and, optionally, a worksheet or PDF.')}
          action={canPost && <Button size="sm" onClick={() => setCreateOpen(true)}><Plus className="h-4 w-4" /> {tr('Post homework')}</Button>}
        />
      ) : (
        <div className="cd-stagger grid grid-cols-1 gap-4 @2xl:grid-cols-2 @6xl:grid-cols-3" style={{ ['--cd-step' as string]: '50ms' }}>
          {hwQ.data!.map((hw, i) => {
            const rate = hw.totalStudents > 0 ? Math.round((hw.submittedCount / hw.totalStudents) * 100) : 0;
            const overdue = new Date(hw.dueAtUtc).getTime() < Date.now();
            return (
              <Card key={hw.id} className="group flex flex-col p-5">
                <div className="flex items-start justify-between gap-3">
                  <div className="flex flex-wrap items-center gap-1.5">
                    <Badge tone="brand">{hw.subjectName}</Badge>
                    <Badge>{hw.classRoomName} {hw.sectionName}</Badge>
                  </div>
                  {canPost && (
                    <IconButton label={tr('Delete homework')} onClick={() => del.mutate(hw.id)} className="-mr-1.5 -mt-1.5 opacity-60 hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 dark:hover:bg-rose-500/10">
                      <Trash2 className="h-4 w-4" />
                    </IconButton>
                  )}
                </div>
                <h3 className="mt-2.5 text-[15px] font-bold leading-snug text-slate-900 dark:text-white">{hw.title}</h3>
                <p className="mt-1 line-clamp-2 text-[13px] leading-relaxed text-slate-600 dark:text-slate-300">{hw.description}</p>

                <div className="mt-3 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-slate-500 dark:text-slate-400">
                  <span className={`inline-flex items-center gap-1.5 ${overdue ? 'text-slate-400' : 'font-medium text-slate-700 dark:text-slate-200'}`}>
                    <CalendarClock className="h-3.5 w-3.5" />
                    {overdue ? tr('Closed {date}', { date: fmtDateTime(hw.dueAtUtc) }) : tr('Due {date}', { date: fmtDateTime(hw.dueAtUtc) })}
                  </span>
                  {hw.maxMarks ? <span>{tr('{n} marks', { n: hw.maxMarks })}</span> : null}
                  <span className="truncate">{hw.teacherName}</span>
                </div>

                <div className="mt-auto pt-4">
                  <div className="mb-1.5 flex items-center justify-between text-xs">
                    <span className="text-slate-500 dark:text-slate-400">{tr('Submitted')}</span>
                    <span className="font-semibold tabular-nums text-slate-800 dark:text-slate-100">
                      {hw.submittedCount}<span className="font-normal text-slate-400"> / {hw.totalStudents}</span>
                    </span>
                  </div>
                  <div className="h-1.5 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                    <div
                      className={`cd-bar-grow h-full rounded-full ${rate >= 75 ? 'bg-emerald-500' : rate >= 40 ? 'bg-indigo-500' : 'bg-amber-500'}`}
                      style={delayStyle(260 + Math.min(i, 10) * 50, { width: `${rate}%` })}
                    />
                  </div>
                  <div className="mt-4 flex items-center gap-2 border-t border-line pt-4">
                    <Button size="sm" onClick={() => setRosterHw(hw)}>
                      <FileText className="h-3.5 w-3.5" /> {tr('Submissions')}
                    </Button>
                    {hw.attachmentId && (
                      <Button size="sm" variant="secondary" onClick={() => downloadFile(`/homework/attachments/${hw.attachmentId}`, hw.attachmentName ?? 'attachment')}>
                        <Download className="h-3.5 w-3.5" /> {tr('Worksheet')}
                      </Button>
                    )}
                  </div>
                </div>
              </Card>
            );
          })}
        </div>
      )}

      {createOpen && selectedYearId && (
        <CreateHomeworkModal
          yearId={selectedYearId}
          mine={mine}
          subjects={subjectsQ.data ?? []}
          onClose={() => setCreateOpen(false)}
          onCreated={() => { qc.invalidateQueries({ queryKey: ['homework'] }); setCreateOpen(false); }}
        />
      )}

      {rosterHw && <SubmissionsModal hw={rosterHw} onClose={() => { setRosterHw(null); qc.invalidateQueries({ queryKey: ['homework'] }); }} />}
    </div>
  );
}

function CreateHomeworkModal({
  yearId, mine, subjects, onClose, onCreated,
}: {
  yearId: string; mine: MySections; subjects: Subject[]; onClose: () => void; onCreated: () => void;
}) {
  const T = useTerms();
  const { push } = useToast();
  // A teacher picks from the classes and subjects they teach (their own class and subject first).
  const [sectionId, setSectionId] = useState('');
  const [subjectId, setSubjectId] = useState('');
  const activeSection = mine.pick(sectionId);
  const subjectOptions = subjectsFor(subjects, mine, activeSection);
  const activeSubject = pickSubject(subjectOptions, subjectId, mine, activeSection);
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [due, setDue] = useState(() => localDateTimeInput(3 * 86_400_000));
  const [maxMarks, setMaxMarks] = useState('20');
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    try {
      const fd = new FormData();
      fd.append('academicYearId', yearId);
      fd.append('sectionId', activeSection);
      fd.append('subjectId', activeSubject);
      fd.append('title', title);
      fd.append('description', description);
      fd.append('dueAtUtc', new Date(due).toISOString());
      if (maxMarks) fd.append('maxMarks', maxMarks);
      if (file) fd.append('file', file);
      await apiRequest('/homework', { method: 'POST', body: fd });
      push('success', tr('Homework posted and students notified.'));
      onCreated();
    } catch (err) {
      push('error', err, tr('Failed to post homework.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal open onClose={onClose} title={tr('Post homework')} subtitle={tr('Students in the {section} are notified straight away.', { section: T.section })} maxWidth="max-w-xl">
      <form onSubmit={submit} className="space-y-4">
        <div className="grid grid-cols-2 gap-3">
          <Field label={T.Section}>
            <Select value={activeSection} onChange={(e) => setSectionId(e.target.value)} required>
              {mine.sections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
            </Select>
          </Field>
          <Field label={tr('Subject')}>
            <Select value={activeSubject} onChange={(e) => setSubjectId(e.target.value)} required>
              {subjectOptions.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
            </Select>
          </Field>
        </div>
        <Field label={tr('Title')}><Input value={title} onChange={(e) => setTitle(e.target.value)} required placeholder={tr('e.g. Chapter 4 exercise problems')} /></Field>
        <Field label={tr('Instructions')}>
          <textarea value={description} onChange={(e) => setDescription(e.target.value)} required rows={4} className={inputClass} />
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label={tr('Due')}><Input type="datetime-local" value={due} onChange={(e) => setDue(e.target.value)} required /></Field>
          <Field label={tr('Maximum marks')} hint={tr('Optional')}><Input type="number" min={1} value={maxMarks} onChange={(e) => setMaxMarks(e.target.value)} /></Field>
        </div>
        <Field label={tr('Attachment')} hint={tr('Optional · up to 15 MB')}>
          <input type="file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} className="block w-full" />
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button type="submit" loading={busy}>{tr('Post homework')}</Button>
        </div>
      </form>
    </Modal>
  );
}

function SubmissionsModal({ hw, onClose }: { hw: AssignmentItem; onClose: () => void }) {
  const T = useTerms();
  const { push } = useToast();
  const qc = useQueryClient();
  const rosterQ = useQuery({
    queryKey: ['hw-submissions', hw.id],
    queryFn: () => apiRequest<SubmissionRosterItem[]>(`/homework/${hw.id}/submissions`),
  });
  const [marks, setMarks] = useState<Record<string, string>>({});
  const [feedback, setFeedback] = useState<Record<string, string>>({});

  const grade = useMutation({
    mutationFn: ({ submissionId, m, f }: { submissionId: string; m: string; f: string }) =>
      apiRequest(`/homework/submissions/${submissionId}/grade`, {
        method: 'POST',
        body: JSON.stringify({ marksObtained: m ? Number(m) : null, feedback: f || null }),
      }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['hw-submissions', hw.id] }); push('success', tr('Submission graded.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Modal open onClose={onClose} title={hw.title} subtitle={`${tr('Submissions')} · ${hw.classRoomName} ${hw.sectionName} · ${hw.subjectName}`} maxWidth="max-w-3xl">
      {rosterQ.isLoading ? <Spinner /> : (rosterQ.data?.length ?? 0) === 0 ? (
        <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No students in this {section}.', { section: T.section })}</p>
      ) : (
        <ul className="cd-stagger divide-y divide-line rounded-xl border border-line">
          {rosterQ.data!.map((r) => {
            const st = submissionStatus(r.status) ?? { label: r.status, tone: 'neutral' as BadgeTone };
            const justGraded = grade.isSuccess && grade.variables?.submissionId === r.submissionId;
            return (
              <li key={r.studentId} className="px-4 py-3">
                <div className="flex items-center gap-3">
                  <span className="w-7 shrink-0 text-right text-xs font-medium tabular-nums text-slate-400">{r.rollNumber}</span>
                  <span className="min-w-0 flex-1 truncate text-sm font-semibold text-slate-900 dark:text-white">{r.fullName}</span>
                  {/* Re-keyed on status so the new "Graded" pops in right after grading */}
                  <Badge key={r.status} tone={st.tone} dot className={justGraded ? 'cd-pop' : ''}>{st.label}</Badge>
                </div>
                {r.submissionId && (
                  <div className="ml-10 mt-2.5 space-y-2">
                    {r.answerText && (
                      <p className="rounded-lg bg-surface-2 px-3 py-2 text-[13px] leading-relaxed text-slate-700 dark:text-slate-200">{r.answerText}</p>
                    )}
                    <div className="flex flex-wrap items-center gap-2">
                      {r.attachmentId && (
                        <Button size="sm" variant="secondary" onClick={() => downloadFile(`/homework/attachments/${r.attachmentId}`, r.attachmentName ?? 'submission')}>
                          <Download className="h-3.5 w-3.5" /> <span className="max-w-[10rem] truncate">{r.attachmentName ?? tr('Attachment')}</span>
                        </Button>
                      )}
                      <div className="relative">
                        <Input
                          type="number"
                          placeholder={tr('Marks')}
                          value={marks[r.submissionId] ?? (r.marksObtained?.toString() ?? '')}
                          onChange={(e) => setMarks((p) => ({ ...p, [r.submissionId!]: e.target.value }))}
                          className={`w-28 ${hw.maxMarks ? 'pr-10' : ''}`}
                          aria-label={tr('Marks for {name}', { name: r.fullName })}
                        />
                        {hw.maxMarks ? (
                          <span className="pointer-events-none absolute right-3 top-1/2 -translate-y-1/2 text-xs text-slate-400">/ {hw.maxMarks}</span>
                        ) : null}
                      </div>
                      <Input
                        placeholder={tr('Feedback (optional)')}
                        value={feedback[r.submissionId] ?? (r.feedback ?? '')}
                        onChange={(e) => setFeedback((p) => ({ ...p, [r.submissionId!]: e.target.value }))}
                        className="min-w-[140px] flex-1"
                        aria-label={tr('Feedback for {name}', { name: r.fullName })}
                      />
                      <Button size="sm" loading={grade.isPending && grade.variables?.submissionId === r.submissionId} onClick={() => grade.mutate({
                        submissionId: r.submissionId!,
                        m: marks[r.submissionId!] ?? (r.marksObtained?.toString() ?? ''),
                        f: feedback[r.submissionId!] ?? (r.feedback ?? ''),
                      })}>
                        <CheckCircle2 className="h-3.5 w-3.5" /> {r.status === 'GRADED' ? tr('Update') : tr('Grade::verb')}
                      </Button>
                    </div>
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </Modal>
  );
}
