/**
 * Homework for students (`GET /homework`, submit answers) and parents (`GET /parent/children/{id}/homework`,
 * read-only). Grouped into to do / submitted / checked.
 */
import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import {
  AlertTriangle, CalendarClock, CheckCircle2, FileText, Hourglass, Image as ImageIcon, MessageSquareText, Paperclip,
  PenSquare, RotateCcw, Send, Trophy, UploadCloud, UserRound, X,
} from 'lucide-react';
import { useTerms, useToast } from '../../app/providers';
import {
  Badge, Button, Card, EmptyState, ErrorState, Field, IconButton, inputClass, Modal, PageHeader, Select, Spinner, StatCard, Tabs,
  type BadgeTone,
} from '../../components/ui';
import { uploadWithProgress } from '../../lib/api';
import { fmtDateTime, fmtDayMonth } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { delayStyle } from '../../lib/motion';
import { NoChildLinked, useChildSwitch, useFamily, useFamilyQuery } from './family';
import { useLastNonNull } from './familyParts';
import { DownloadButton, firstName, fmtNumber, fmtPercent, friendlyError, InlineNote, useFileDownload } from './recordsShared';
import type { FamilyAssignment, HomeworkSubmissionResult } from './recordsTypes';

type Filter = 'todo' | 'submitted' | 'checked' | 'all';
type Group = 'todo' | 'submitted' | 'checked';

const MAX_FILE_BYTES = 15 * 1024 * 1024;
const ALLOWED_EXT = ['.pdf', '.doc', '.docx', '.ppt', '.pptx', '.xls', '.xlsx', '.csv', '.txt', '.png', '.jpg', '.jpeg', '.webp', '.zip'];
const ACCEPT = ALLOWED_EXT.join(',');
const MAX_ANSWER = 4000;

function groupOf(hw: FamilyAssignment): Group {
  switch (hw.myStatus) {
    case 'GRADED': return 'checked';
    case 'SUBMITTED':
    case 'LATE': return 'submitted';
    default: return 'todo';
  }
}

const isOverdue = (hw: FamilyAssignment) => groupOf(hw) === 'todo' && new Date(hw.dueAtUtc).getTime() < Date.now();
const dueTime = (hw: FamilyAssignment) => new Date(hw.dueAtUtc).getTime();

/** Status badge for the student's own state. Builds translated labels, so call it at render time. */
function statusBadge(hw: FamilyAssignment): { label: string; tone: BadgeTone } {
  switch (hw.myStatus) {
    case 'GRADED': return { label: tr('Checked'), tone: 'success' };
    case 'SUBMITTED': return { label: tr('Submitted'), tone: 'info' };
    case 'LATE': return { label: tr('Submitted late'), tone: 'warning' };
    default: return isOverdue(hw) ? { label: tr('Overdue'), tone: 'danger' } : { label: tr('Not submitted'), tone: 'neutral' };
  }
}

/** Whole calendar days from today to the date (0 = today, 1 = tomorrow, negative = past). */
function daysFromToday(d: Date): number {
  const a = new Date();
  a.setHours(0, 0, 0, 0);
  const b = new Date(d);
  b.setHours(0, 0, 0, 0);
  return Math.round((b.getTime() - a.getTime()) / 86_400_000);
}

function fmtTime(d: Date): string {
  return d.toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

function extOf(name: string): string {
  const i = name.lastIndexOf('.');
  return i >= 0 ? name.slice(i).toLowerCase() : '';
}

function fmtBytes(n: number): string {
  if (n >= 1024 * 1024) return `${fmtNumber(n / (1024 * 1024), 1)} MB`;
  return `${fmtNumber(Math.max(1, Math.round(n / 1024)), 0)} KB`;
}

export function FamilyHomeworkPage() {
  const T = useTerms();
  const family = useFamily();
  const qc = useQueryClient();
  const hwQ = useFamilyQuery<FamilyAssignment[]>('homework', '/homework', (id) => `/parent/children/${id}/homework`);
  const sw = useChildSwitch(hwQ);
  const { download, busyKey, doneKey } = useFileDownload();

  const [filter, setFilter] = useState<Filter | null>(null);
  const [subjectId, setSubjectId] = useState('');
  const [submitFor, setSubmitFor] = useState<FamilyAssignment | null>(null);
  // The dialog stays mounted with the last homework so it can animate closed; a new key on every
  // opening makes each one start fresh (empty answer, no file).
  const shownSubmit = useLastNonNull(submitFor);
  const [submitKey, setSubmitKey] = useState(0);
  const openSubmit = (hw: FamilyAssignment) => {
    setSubmitFor(hw);
    setSubmitKey((k) => k + 1);
  };
  // The homework just sent gets a soft green outline for a moment, so the student sees where it went.
  const [justSent, setJustSent] = useState<string | null>(null);
  useEffect(() => {
    if (!justSent) return;
    const id = window.setTimeout(() => setJustSent(null), 2600);
    return () => window.clearTimeout(id);
  }, [justSent]);

  const items = useMemo(() => hwQ.data ?? [], [hwQ.data]);
  const subjects = useMemo(() => {
    const map = new Map<string, string>();
    for (const hw of items) map.set(hw.subjectId, hw.subjectName);
    return [...map.entries()].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
  }, [items]);
  const activeSubject = subjects.some((s) => s.id === subjectId) ? subjectId : '';
  const visible = activeSubject ? items.filter((hw) => hw.subjectId === activeSubject) : items;

  const groups = useMemo(() => {
    const todo = visible.filter((hw) => groupOf(hw) === 'todo').sort((a, b) => dueTime(a) - dueTime(b));
    const submitted = visible.filter((hw) => groupOf(hw) === 'submitted').sort((a, b) => dueTime(b) - dueTime(a));
    const checked = visible.filter((hw) => groupOf(hw) === 'checked').sort((a, b) => dueTime(b) - dueTime(a));
    return { todo, submitted, checked, all: [...todo, ...submitted, ...checked] };
  }, [visible]);

  if (family.noChild) return <NoChildLinked />;

  const childName = family.activeChild?.fullName ?? '';
  const header = (
    <PageHeader
      title={tr('Homework')}
      subtitle={
        family.isParent
          ? tr('Homework given to {name}, with due dates and marks.', { name: childName })
          : tr('Your homework from every subject, with due dates and marks.')
      }
      actions={
        subjects.length > 1 ? (
          <Select value={activeSubject} onChange={(e) => setSubjectId(e.target.value)} aria-label={tr('Subject')}>
            <option value="">{tr('All subjects')}</option>
            {subjects.map((s) => (
              <option key={s.id} value={s.id}>{s.name}</option>
            ))}
          </Select>
        ) : undefined
      }
    />
  );

  if (hwQ.isPending) return <>{header}<Spinner /></>;
  if (hwQ.isError) return <>{header}<ErrorState message={friendlyError(hwQ.error)} onRetry={() => hwQ.refetch()} /></>;

  if (items.length === 0) {
    return (
      <>
        {header}
        <EmptyState
          icon={<PenSquare className="h-5 w-5" />}
          title={tr('No homework yet')}
          description={
            family.isParent
              ? tr('Homework given to {name} will appear here with due dates and marks.', { name: firstName(childName) })
              : tr('Homework from your {teachers} will appear here with due dates and attachments.', { teachers: T.teachers })
          }
        />
      </>
    );
  }

  const effective: Filter = filter ?? (groups.todo.length > 0 ? 'todo' : 'all');
  const shown = groups[effective];

  // Summary numbers (for the chosen subject).
  const overdueCount = groups.todo.filter(isOverdue).length;
  const nextDue = groups.todo.find((hw) => !isOverdue(hw));
  const scored = groups.checked.filter((hw) => hw.myMarks !== null && hw.maxMarks);
  const avgScore = scored.length > 0 ? scored.reduce((sum, hw) => sum + (hw.myMarks! / hw.maxMarks!) * 100, 0) / scored.length : null;

  return (
    // Keyed by the child shown, so switching child brings the page in again with that child's homework.
    <div key={sw.key} className={sw.className} aria-busy={sw.busy || undefined}>
      {header}

      <div className="cd-stagger mb-6 grid grid-cols-1 gap-3 @lg:grid-cols-3 @lg:gap-4">
        <StatCard
          label={tr('Next due')}
          value={nextDue ? fmtDayMonth(nextDue.dueAtUtc) : '—'}
          icon={<CalendarClock className="h-4 w-4" />}
          tone="brand"
          caption={nextDue ? nextDue.title : tr('No homework due')}
        />
        <StatCard
          label={tr('Overdue')}
          value={overdueCount}
          icon={<AlertTriangle className="h-4 w-4" />}
          tone={overdueCount > 0 ? 'rose' : 'slate'}
          caption={overdueCount > 0 ? tr('Past the due date') : tr('Everything is on time')}
          captionTone={overdueCount > 0 ? 'negative' : 'positive'}
        />
        <StatCard
          label={tr('Average homework score')}
          value={avgScore === null ? '—' : fmtPercent(avgScore)}
          icon={<Trophy className="h-4 w-4" />}
          tone="emerald"
          progress={avgScore ?? undefined}
          caption={
            scored.length === 0
              ? tr('No marks yet')
              : scored.length === 1
                ? tr('From {n} checked assignment', { n: scored.length })
                : tr('From {n} checked assignments', { n: scored.length })
          }
        />
      </div>

      <Tabs<Filter>
        tabs={[
          { value: 'todo', label: tr('To do'), count: groups.todo.length },
          { value: 'submitted', label: tr('Submitted'), count: groups.submitted.length },
          { value: 'checked', label: tr('Checked'), count: groups.checked.length },
          { value: 'all', label: tr('All'), count: groups.all.length },
        ]}
        value={effective}
        onChange={setFilter}
      />

      {/* Keyed by tab and subject: switching either brings the cards in again, one after another. */}
      {shown.length === 0 ? (
        <div key={`empty-${effective}`} className="cd-rise">
          <FilterEmpty filter={effective} />
        </div>
      ) : (
        <div key={`${effective}-${activeSubject}`} className="cd-stagger grid grid-cols-1 gap-4 @3xl:grid-cols-2 @6xl:grid-cols-3">
          {shown.map((hw) => (
            <HomeworkCard
              key={hw.id}
              hw={hw}
              canSubmit={family.isStudent}
              highlight={justSent === hw.id}
              downloading={busyKey === hw.id}
              downloaded={doneKey === hw.id}
              onDownload={() => hw.attachmentId && download(hw.id, `/homework/attachments/${hw.attachmentId}`, hw.attachmentName ?? 'homework-file')}
              onSubmit={() => openSubmit(hw)}
            />
          ))}
        </div>
      )}

      {shownSubmit && (
        <SubmitHomeworkModal
          key={submitKey}
          open={submitFor !== null}
          hw={shownSubmit}
          onClose={() => setSubmitFor(null)}
          onDone={() => {
            setJustSent(shownSubmit.id);
            setSubmitFor(null);
            qc.invalidateQueries({ queryKey: ['family', 'homework'] });
          }}
        />
      )}
    </div>
  );
}

function FilterEmpty({ filter }: { filter: Filter }) {
  const T = useTerms();
  const content =
    filter === 'todo'
      ? { icon: <CheckCircle2 className="h-5 w-5" />, title: tr('All caught up!'), text: tr('There is no homework waiting to be submitted.') }
      : filter === 'submitted'
        ? { icon: <Hourglass className="h-5 w-5" />, title: tr('Nothing waiting for a check'), text: tr('Homework that has been sent but not checked yet appears here.') }
        : { icon: <Trophy className="h-5 w-5" />, title: tr('Nothing checked yet'), text: tr('Marks appear here once the {teacher} checks the homework.', { teacher: T.teacher }) };
  return <EmptyState icon={content.icon} title={content.title} description={content.text} />;
}

function HomeworkCard({
  hw, canSubmit, highlight, downloading, downloaded, onDownload, onSubmit,
}: {
  hw: FamilyAssignment;
  canSubmit: boolean;
  highlight: boolean;
  downloading: boolean;
  downloaded: boolean;
  onDownload: () => void;
  onSubmit: () => void;
}) {
  const T = useTerms();
  const status = statusBadge(hw);
  const group = groupOf(hw);
  const overdue = isOverdue(hw);
  const due = new Date(hw.dueAtUtc);
  const dayDiff = daysFromToday(due);

  let dueText = tr('Due {date}', { date: fmtDateTime(due) });
  let dueCls = 'text-slate-600 dark:text-slate-300';
  if (group === 'todo') {
    if (overdue) {
      dueText = tr('Overdue · was due {date}', { date: fmtDateTime(due) });
      dueCls = 'font-semibold text-rose-600 dark:text-rose-400';
    } else if (dayDiff === 0) {
      dueText = tr('Due today, {time}', { time: fmtTime(due) });
      dueCls = 'font-semibold text-amber-700 dark:text-amber-400';
    } else if (dayDiff === 1) {
      dueText = tr('Due tomorrow, {time}', { time: fmtTime(due) });
      dueCls = 'font-semibold text-amber-700 dark:text-amber-400';
    } else {
      dueCls = 'font-medium text-slate-700 dark:text-slate-200';
    }
  }

  const showSubmit = canSubmit && group !== 'checked';
  const hasFooter = Boolean(hw.attachmentId) || showSubmit;

  return (
    <Card
      className={`flex flex-col p-5 hover:border-line-strong ${overdue ? 'border-rose-200 dark:border-rose-500/25' : ''} ${
        highlight ? 'ring-2 ring-emerald-400/60 dark:ring-emerald-400/40' : ''
      }`}
    >
      <div className="flex items-start justify-between gap-3">
        <div className="flex min-w-0 flex-wrap items-center gap-1.5">
          <Badge tone="brand">{hw.subjectName}</Badge>
          {hw.maxMarks ? <Badge>{tr('{n} marks', { n: fmtNumber(hw.maxMarks) })}</Badge> : null}
        </div>
        <Badge tone={status.tone} dot>{status.label}</Badge>
      </div>

      <h3 className="mt-2.5 text-[15px] font-bold leading-snug text-slate-900 dark:text-white">{hw.title}</h3>
      <Description text={hw.description} />

      <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs">
        <span className={`inline-flex items-center gap-1.5 ${dueCls}`}>
          <CalendarClock className="h-3.5 w-3.5 shrink-0" />
          {dueText}
        </span>
        <span className="inline-flex min-w-0 items-center gap-1.5 text-slate-500 dark:text-slate-400">
          <UserRound className="h-3.5 w-3.5 shrink-0" />
          <span className="truncate">{hw.teacherName}</span>
        </span>
      </div>

      {hw.myAnswerText && group !== 'todo' && (
        <div className="mt-3 rounded-xl border border-line bg-surface-2 px-3 py-2.5">
          <p className="text-[11.5px] font-semibold text-slate-500 dark:text-slate-400">{tr('Answer sent')}</p>
          <Description text={hw.myAnswerText} />
        </div>
      )}

      {group === 'checked' && <CheckedResult hw={hw} />}

      {group === 'submitted' && (
        <p className="mt-4 flex items-start gap-2 rounded-xl bg-surface-2 px-3 py-2.5 text-xs leading-relaxed text-slate-600 dark:text-slate-300">
          <Hourglass className="mt-px h-3.5 w-3.5 shrink-0 text-sky-600 dark:text-sky-400" />
          <span>
            {hw.myStatus === 'LATE'
              ? tr('Sent after the due date. Waiting for the {teacher} to check it.', { teacher: T.teacher })
              : tr('Sent on time. Waiting for the {teacher} to check it.', { teacher: T.teacher })}
            {hw.mySubmittedAtUtc ? ` · ${fmtDateTime(hw.mySubmittedAtUtc)}` : ''}
          </span>
        </p>
      )}

      {hasFooter && (
        <div className="mt-auto flex flex-wrap items-center gap-2 pt-4">
          <div className="flex w-full flex-wrap items-center gap-2 border-t border-line pt-4">
            {hw.attachmentId && (
              <DownloadButton
                busy={downloading}
                done={downloaded}
                onClick={onDownload}
                icon={<Paperclip className="h-3.5 w-3.5 shrink-0" />}
                title={tr('Download')}
                className="max-w-full"
              >
                <span className="truncate">{hw.attachmentName ?? tr('Worksheet')}</span>
              </DownloadButton>
            )}
            {showSubmit && (
              <Button
                size="sm"
                variant={group === 'todo' ? 'primary' : 'soft'}
                className="ml-auto"
                onClick={onSubmit}
              >
                {group === 'todo' ? <Send className="h-3.5 w-3.5" /> : <RotateCcw className="h-3.5 w-3.5" />}
                {group === 'todo' ? (overdue ? tr('Submit late') : tr('Submit')) : tr('Submit again')}
              </Button>
            )}
          </div>
        </div>
      )}
    </Card>
  );
}

/** Teacher's instructions; long text folds after a few lines. */
function Description({ text }: { text: string }) {
  const [open, setOpen] = useState(false);
  const long = text.length > 220 || text.split('\n').length > 3;
  return (
    <div className="mt-1">
      <p className={`whitespace-pre-line break-words text-[13px] leading-relaxed text-slate-600 dark:text-slate-300 ${long && !open ? 'line-clamp-3' : ''}`}>
        {text}
      </p>
      {long && (
        <button
          type="button"
          onClick={() => setOpen((v) => !v)}
          className="mt-1 cursor-pointer text-xs font-semibold text-indigo-600 hover:text-indigo-700 dark:text-indigo-400 dark:hover:text-indigo-300"
        >
          {open ? tr('Show less') : tr('Show more')}
        </button>
      )}
    </div>
  );
}

function CheckedResult({ hw }: { hw: FamilyAssignment }) {
  const T = useTerms();
  const pct = hw.myMarks !== null && hw.maxMarks ? Math.max(0, Math.min(100, (hw.myMarks / hw.maxMarks) * 100)) : null;
  const bar = pct === null ? '' : pct >= 75 ? 'bg-emerald-500' : pct >= 40 ? 'bg-indigo-500' : 'bg-amber-500';
  return (
    <div className="mt-4 rounded-xl border border-emerald-200/70 bg-emerald-50/50 p-3.5 dark:border-emerald-400/15 dark:bg-emerald-500/[0.06]">
      {hw.myMarks !== null ? (
        <>
          <div className="flex items-baseline justify-between gap-3">
            <span className="text-xs font-semibold text-emerald-800 dark:text-emerald-300">{tr('Marks')}</span>
            <span className="font-display text-lg font-extrabold tabular-nums text-slate-900 dark:text-white">
              {fmtNumber(hw.myMarks)}
              {hw.maxMarks ? <span className="text-sm font-semibold text-slate-400 dark:text-slate-500"> / {fmtNumber(hw.maxMarks)}</span> : null}
            </span>
          </div>
          {pct !== null && (
            <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-emerald-100 dark:bg-white/[0.08]">
              <div className={`cd-bar-grow h-full rounded-full ${bar}`} style={delayStyle(300, { width: `${pct}%` })} />
            </div>
          )}
        </>
      ) : (
        <p className="flex items-center gap-2 text-xs font-semibold text-emerald-800 dark:text-emerald-300">
          <CheckCircle2 className="h-4 w-4 shrink-0" />
          {tr('Checked by the {teacher}.', { teacher: T.teacher })}
        </p>
      )}
      {hw.myFeedback && (
        <div className="mt-3 border-t border-emerald-200/70 pt-2.5 dark:border-emerald-400/15">
          <p className="flex items-center gap-1.5 text-[11.5px] font-semibold text-emerald-800 dark:text-emerald-300">
            <MessageSquareText className="h-3.5 w-3.5" />
            {tr("{Teacher}'s comment", { Teacher: T.Teacher })}
          </p>
          <p className="mt-1 whitespace-pre-line text-[13px] leading-relaxed text-slate-700 dark:text-slate-200">{hw.myFeedback}</p>
        </div>
      )}
    </div>
  );
}

function SubmitHomeworkModal({
  open = true, hw, onClose, onDone,
}: { open?: boolean; hw: FamilyAssignment; onClose: () => void; onDone: () => void }) {
  const { push } = useToast();
  const qc = useQueryClient();
  const [answer, setAnswer] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [fileError, setFileError] = useState('');
  const [formError, setFormError] = useState('');
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState<{ sent: number; total: number } | null>(null);
  const [dragOver, setDragOver] = useState(false);
  // After a successful send the dialog shows a short "submitted" confirmation, then closes by itself.
  const [sent, setSent] = useState(false);
  const sentTimer = useRef<number | undefined>(undefined);
  useEffect(
    () => () => {
      // Left the page during the short "submitted" confirmation: still refresh the homework list.
      if (sentTimer.current !== undefined) {
        window.clearTimeout(sentTimer.current);
        qc.invalidateQueries({ queryKey: ['family', 'homework'] });
      }
    },
    [qc],
  );
  const abortRef = useRef<AbortController | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  const overdue = new Date(hw.dueAtUtc).getTime() < Date.now();
  const resubmit = groupOf(hw) === 'submitted';

  const close = () => {
    if (sent) {
      window.clearTimeout(sentTimer.current);
      sentTimer.current = undefined;
      onDone();
      return;
    }
    abortRef.current?.abort();
    onClose();
  };

  const pickFile = (f: File | null) => {
    setFileError('');
    setFormError('');
    if (!f) {
      setFile(null);
      return;
    }
    if (!ALLOWED_EXT.includes(extOf(f.name))) {
      setFile(null);
      setFileError(tr('This file type cannot be sent. Use a PDF, Word, PowerPoint, Excel, image, text or ZIP file.'));
      return;
    }
    if (f.size === 0) {
      setFile(null);
      setFileError(tr('The file is empty.'));
      return;
    }
    if (f.size > MAX_FILE_BYTES) {
      setFile(null);
      setFileError(tr('Files can be up to 15 MB.'));
      return;
    }
    setFile(f);
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (busy) return;
    const text = answer.trim();
    if (!text && !file) {
      setFormError(tr('Write an answer or attach a file before submitting.'));
      return;
    }
    const fd = new FormData();
    if (text) fd.append('answerText', text);
    if (file) fd.append('file', file);

    const controller = new AbortController();
    abortRef.current = controller;
    setBusy(true);
    setFormError('');
    setProgress(file ? { sent: 0, total: file.size } : null);
    try {
      await uploadWithProgress<HomeworkSubmissionResult>(`/homework/${hw.id}/submit`, fd, {
        signal: controller.signal,
        onProgress: (sent, total) => setProgress(file ? { sent, total } : null),
      });
      push('success', tr('Homework submitted.'));
      setSent(true);
      sentTimer.current = window.setTimeout(() => {
        sentTimer.current = undefined;
        onDone();
      }, 1300);
    } catch (err) {
      if (err instanceof DOMException && err.name === 'AbortError') push('info', tr('Upload cancelled.'));
      else push('error', friendlyError(err));
    } finally {
      abortRef.current = null;
      setBusy(false);
      setProgress(null);
    }
  };

  const pct = progress && progress.total > 0 ? Math.min(100, Math.round((progress.sent / progress.total) * 100)) : 0;
  const isImage = file ? /\.(png|jpe?g|webp)$/i.test(file.name) : false;

  return (
    <Modal open={open} onClose={close} title={tr('Submit homework')} subtitle={`${hw.subjectName} · ${hw.title}`} maxWidth="max-w-xl">
      {sent ? (
        <div className="flex flex-col items-center px-2 py-8 text-center" role="status">
          <span className="cd-pop flex h-14 w-14 items-center justify-center rounded-full bg-emerald-50 text-emerald-600 ring-8 ring-emerald-500/10 dark:bg-emerald-500/15 dark:text-emerald-300 dark:ring-emerald-400/10">
            <CheckCircle2 className="h-7 w-7" />
          </span>
          <p className="cd-rise mt-5 font-display text-base font-bold text-slate-900 dark:text-white" style={delayStyle(120)}>
            {tr('Homework submitted.')}
          </p>
          <p className="cd-rise mt-1 max-w-sm text-[13px] leading-relaxed text-slate-500 dark:text-slate-400" style={delayStyle(180)}>
            {hw.title}
          </p>
        </div>
      ) : (
      <form onSubmit={submit} className="space-y-4" noValidate>
        {overdue && <InlineNote tone="warning">{tr('The due date has passed. Your homework will be marked as late.')}</InlineNote>}
        {resubmit && <InlineNote tone="info">{tr('You have already sent this homework. Sending it again updates your earlier answer.')}</InlineNote>}

        <Field label={tr('Your answer')} hint={tr('You can type your answer, attach a file, or both.')}>
          <textarea
            value={answer}
            onChange={(e) => {
              setAnswer(e.target.value);
              if (formError) setFormError('');
            }}
            rows={6}
            maxLength={MAX_ANSWER}
            disabled={busy}
            className={inputClass}
            placeholder={tr('Type your answer here…')}
          />
        </Field>

        <Field label={tr('Attach a file')} error={fileError || undefined} hint={tr('PDF, Word, PowerPoint, Excel, image, text or ZIP · up to 15 MB')}>
          <div
            onDragOver={(e) => {
              e.preventDefault();
              if (!busy) setDragOver(true);
            }}
            onDragLeave={() => setDragOver(false)}
            onDrop={(e) => {
              e.preventDefault();
              setDragOver(false);
              if (!busy) pickFile(e.dataTransfer.files?.[0] ?? null);
            }}
            className={`flex items-center gap-3 rounded-xl border border-dashed px-4 py-3.5 transition ${
              dragOver ? 'border-indigo-400 bg-indigo-50/60 dark:bg-indigo-500/10' : 'border-line bg-surface-2'
            }`}
          >
            <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300">
              {file ? isImage ? <ImageIcon className="h-5 w-5" /> : <FileText className="h-5 w-5" /> : <UploadCloud className="h-5 w-5" />}
            </span>
            <div className="min-w-0 flex-1">
              {file ? (
                <>
                  <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{file.name}</p>
                  <p className="text-xs text-slate-500 dark:text-slate-400">{fmtBytes(file.size)}</p>
                </>
              ) : (
                <>
                  <p className="text-[13px] font-semibold text-slate-800 dark:text-slate-100">{tr('Drop a file here')}</p>
                  <p className="text-xs text-slate-500 dark:text-slate-400">{tr('or choose one from your computer')}</p>
                </>
              )}
            </div>
            {file && !busy ? (
              <IconButton label={tr('Remove file')} onClick={() => pickFile(null)}>
                <X className="h-4 w-4" />
              </IconButton>
            ) : (
              <Button type="button" size="sm" variant="secondary" disabled={busy} onClick={() => fileInput.current?.click()}>
                {tr('Choose file')}
              </Button>
            )}
            <input
              ref={fileInput}
              type="file"
              accept={ACCEPT}
              className="hidden"
              onChange={(e) => {
                pickFile(e.target.files?.[0] ?? null);
                e.target.value = '';
              }}
            />
          </div>
        </Field>

        {formError && (
          <p role="alert" className="flex items-center gap-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
            <AlertTriangle className="h-3.5 w-3.5 shrink-0" />
            {formError}
          </p>
        )}

        {progress && (
          <div className="rounded-xl border border-indigo-200 bg-indigo-50/60 p-3.5 dark:border-indigo-500/25 dark:bg-indigo-500/10" aria-live="polite">
            <div className="flex items-center justify-between gap-3 text-xs font-semibold text-indigo-900 dark:text-indigo-200">
              <span>{pct < 100 ? tr('Uploading… {pct}%', { pct }) : tr('Processing…')}</span>
              <span className="tabular-nums">{tr('{sent} of {total}', { sent: fmtBytes(progress.sent), total: fmtBytes(progress.total) })}</span>
            </div>
            <div className="mt-2 h-2 overflow-hidden rounded-full bg-indigo-100 dark:bg-white/10">
              <div className="h-full rounded-full bg-linear-to-r from-indigo-500 to-indigo-600 transition-[width] duration-300 ease-out dark:from-indigo-400 dark:to-indigo-300" style={{ width: `${pct}%` }} />
            </div>
          </div>
        )}

        <div className="flex flex-wrap justify-end gap-2">
          {busy ? (
            <Button type="button" variant="secondary" onClick={() => abortRef.current?.abort()}>
              {tr('Cancel upload')}
            </Button>
          ) : (
            <Button type="button" variant="secondary" onClick={close}>
              {tr('Cancel')}
            </Button>
          )}
          <Button type="submit" loading={busy}>
            {!busy && <Send className="h-4 w-4" />}
            {resubmit ? tr('Submit again') : tr('Submit homework')}
          </Button>
        </div>
      </form>
      )}
    </Modal>
  );
}
