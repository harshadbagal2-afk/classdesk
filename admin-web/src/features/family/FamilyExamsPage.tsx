/**
 * Student: online exams (`/me/exams`). Lists the exams published for the student's section, grouped as
 * live now / upcoming / completed, and starts or resumes an attempt in the full-screen runner
 * (`/me/exams/:examId/take`) after the student has read the rules.
 */
import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import {
  CalendarClock, CheckCircle2, Clock, Hourglass, Laptop, ListChecks, Lock, MinusCircle, Play, Radio, RotateCw, Save, Send,
  ShieldAlert, Target, Timer,
} from 'lucide-react';
import { useTerms, useToast } from '../../app/providers';
import { Badge, Button, Card, EmptyState, ErrorState, Modal, PageHeader, Skeleton, type BadgeTone } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle } from '../../lib/motion';
import {
  attemptStatusBadge, examPhase, fmtExamWindow, fmtNum, fmtTime, minutesText, MY_EXAMS_QUERY_KEY, opensInText, type ExamPhase,
} from './examHelpers';
import type { MyExam } from './examTypes';
import { LIVE_DOT_SETTLE, LivePill, useLastNonNull } from './familyParts';

export function FamilyExamsPage() {
  const T = useTerms();
  const navigate = useNavigate();
  const { push } = useToast();
  const examsQ = useQuery({
    queryKey: MY_EXAMS_QUERY_KEY,
    queryFn: () => apiRequest<MyExam[]>('/exams/my'),
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  });

  // A one-second clock drives the countdowns and moves exams from "Upcoming" to "Live now" on time.
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(id);
  }, []);

  const [confirmExam, setConfirmExam] = useState<MyExam | null>(null);
  // Keeps the last exam so the "Ready to start?" dialog can animate closed instead of vanishing.
  const shownExam = useLastNonNull(confirmExam);

  const groups = useMemo(() => {
    const live: { exam: MyExam; phase: ExamPhase }[] = [];
    const upcoming: { exam: MyExam; phase: ExamPhase }[] = [];
    const completed: { exam: MyExam; phase: ExamPhase }[] = [];
    for (const exam of examsQ.data ?? []) {
      const phase = examPhase(exam, now);
      if (phase === 'live' || phase === 'inProgress') live.push({ exam, phase });
      else if (phase === 'upcoming') upcoming.push({ exam, phase });
      else completed.push({ exam, phase });
    }
    live.sort((a, b) => Date.parse(a.exam.endsAtUtc) - Date.parse(b.exam.endsAtUtc));
    upcoming.sort((a, b) => Date.parse(a.exam.startsAtUtc) - Date.parse(b.exam.startsAtUtc));
    completed.sort((a, b) => Date.parse(b.exam.startsAtUtc) - Date.parse(a.exam.startsAtUtc));
    return { live, upcoming, completed };
  }, [examsQ.data, now]);

  const openExam = (exam: MyExam) => navigate(`/me/exams/${exam.id}/take`);

  const startConfirmed = () => {
    const exam = confirmExam;
    setConfirmExam(null);
    if (!exam) return;
    if (Date.now() >= Date.parse(exam.endsAtUtc)) {
      push('error', tr('The exam window has ended.'));
      return;
    }
    openExam(exam);
  };

  const total = examsQ.data?.length ?? 0;

  return (
    <div>
      <PageHeader
        title={tr('Online Exams')}
        subtitle={tr('Take the online exams set by your {teachers}. Start an exam when it is live — your answers are saved as you go.', {
          teachers: T.teachers,
        })}
        actions={
          total > 0 && (
            <Button size="sm" variant="secondary" onClick={() => examsQ.refetch()}>
              <RotateCw className={`h-3.5 w-3.5 ${examsQ.isFetching ? 'animate-spin' : ''}`} /> {tr('Refresh')}
            </Button>
          )
        }
      />

      {examsQ.isLoading ? (
        <div className="grid grid-cols-1 gap-4 @2xl:grid-cols-2 @6xl:grid-cols-3">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="space-y-3 p-5">
              <Skeleton className="h-3 w-28" />
              <Skeleton className="h-5 w-3/4" />
              <Skeleton className="h-16 w-full" />
              <Skeleton className="h-3 w-2/3" />
              <Skeleton className="h-9 w-32" />
            </Card>
          ))}
        </div>
      ) : examsQ.isError ? (
        <ErrorState message={tr('Could not load your exams. Check your internet connection and try again.')} onRetry={() => examsQ.refetch()} />
      ) : total === 0 ? (
        <EmptyState
          icon={<Laptop className="h-5 w-5" />}
          title={tr('No online exams yet')}
          description={tr('When your {teacher} publishes an online exam, it will show up here.', { teacher: T.teacher })}
        />
      ) : (
        <div className="space-y-8">
          {groups.live.length > 0 && (
            <ExamSection icon={<Radio className="h-4 w-4" />} tone="text-emerald-600 dark:text-emerald-400" title={tr('Live now')} count={groups.live.length} live>
              {groups.live.map(({ exam, phase }) => (
                <ExamCard
                  key={exam.id}
                  exam={exam}
                  phase={phase}
                  now={now}
                  onStart={() => setConfirmExam(exam)}
                  onResume={() => openExam(exam)}
                />
              ))}
            </ExamSection>
          )}
          {groups.upcoming.length > 0 && (
            <ExamSection icon={<CalendarClock className="h-4 w-4" />} tone="text-indigo-600 dark:text-indigo-400" title={tr('Upcoming')} count={groups.upcoming.length}>
              {groups.upcoming.map(({ exam, phase }) => (
                <ExamCard key={exam.id} exam={exam} phase={phase} now={now} />
              ))}
            </ExamSection>
          )}
          {groups.completed.length > 0 && (
            <ExamSection icon={<CheckCircle2 className="h-4 w-4" />} tone="text-slate-500 dark:text-slate-400" title={tr('Completed')} count={groups.completed.length}>
              {groups.completed.map(({ exam, phase }) => (
                <ExamCard key={exam.id} exam={exam} phase={phase} now={now} />
              ))}
            </ExamSection>
          )}
        </div>
      )}

      {shownExam && <StartExamModal open={confirmExam !== null} exam={shownExam} onClose={() => setConfirmExam(null)} onStart={startConfirmed} />}
    </div>
  );
}

function ExamSection({
  icon, tone, title, count, live = false, children,
}: { icon: ReactNode; tone: string; title: string; count: number; live?: boolean; children: ReactNode }) {
  return (
    <section>
      <h2 className="mb-3 flex items-center gap-2 font-display text-[15px] font-bold text-slate-900 dark:text-white">
        <span className={`relative ${tone}`}>
          {icon}
          {live && <span className={`cd-live-dot absolute -right-0.5 -top-0.5 h-1.5 w-1.5 ${LIVE_DOT_SETTLE}`} aria-hidden="true" />}
        </span>
        {title}
        <span className="rounded-full bg-slate-100 px-1.5 py-px text-[11px] font-semibold tabular-nums text-slate-500 dark:bg-white/[0.06] dark:text-slate-400">
          {count}
        </span>
      </h2>
      {/* Cards rise in one after another. */}
      <div className="cd-stagger grid grid-cols-1 gap-4 @2xl:grid-cols-2 @6xl:grid-cols-3">{children}</div>
    </section>
  );
}

function phaseBadge(exam: MyExam, phase: ExamPhase): { label: string; tone: BadgeTone } {
  switch (phase) {
    case 'live': return { label: tr('Live now'), tone: 'success' };
    case 'inProgress': return { label: tr('In progress'), tone: 'info' };
    case 'upcoming': return { label: tr('Upcoming'), tone: 'neutral' };
    case 'missed': return { label: tr('Missed'), tone: 'danger' };
    case 'closed': return { label: tr('Closed'), tone: 'neutral' };
    default: return exam.myAttemptStatus ? attemptStatusBadge(exam.myAttemptStatus) : { label: tr('Completed'), tone: 'neutral' };
  }
}

function ExamCard({
  exam,
  phase,
  now,
  onStart,
  onResume,
}: {
  exam: MyExam;
  phase: ExamPhase;
  now: number;
  onStart?: () => void;
  onResume?: () => void;
}) {
  const T = useTerms();
  const badge = phaseBadge(exam, phase);
  const isLive = phase === 'live' || phase === 'inProgress';
  const hasScore = exam.myFinalScore !== null && exam.myFinalScore !== undefined;
  const percent = hasScore && exam.totalMarks > 0 ? Math.round((exam.myFinalScore! / exam.totalMarks) * 100) : null;

  return (
    <Card className={`relative flex flex-col overflow-hidden p-5 hover:border-line-strong ${isLive ? 'border-emerald-200/80 dark:border-emerald-400/20' : ''}`}>
      {isLive && (
        // A thin green line along the top marks the exams that can be taken right now.
        <span className="pointer-events-none absolute inset-x-0 top-0 h-0.5 bg-linear-to-r from-emerald-400 via-emerald-500 to-teal-400" aria-hidden="true" />
      )}
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="truncate text-xs font-semibold text-indigo-600 dark:text-indigo-400">
            {exam.subjectName} · {exam.examTypeName}
          </p>
          <h3 className="mt-0.5 line-clamp-2 text-[15px] font-bold leading-snug text-slate-900 dark:text-white">{exam.title}</h3>
        </div>
        {isLive ? (
          <LivePill tone={badge.tone} className="shrink-0">{badge.label}</LivePill>
        ) : (
          <Badge tone={badge.tone} dot className="shrink-0">
            {badge.label}
          </Badge>
        )}
      </div>

      <dl className="mt-4 grid grid-cols-3 divide-x divide-line rounded-xl border border-line bg-surface-2 text-center">
        {[
          [tr('Duration'), tr('{n} min', { n: exam.durationMinutes })],
          [tr('Questions'), String(exam.questionCount)],
          [tr('Marks'), fmtNum(exam.totalMarks)],
        ].map(([k, v]) => (
          <div key={k} className="min-w-0 px-2 py-2.5">
            <dd className="truncate font-display text-[15px] font-bold tabular-nums text-slate-900 dark:text-white">{v}</dd>
            <dt className="mt-0.5 truncate text-[10.5px] font-medium text-slate-500 dark:text-slate-400">{k}</dt>
          </div>
        ))}
      </dl>

      <ul className="mt-3 space-y-1.5 text-xs text-slate-500 dark:text-slate-400">
        <li className="flex items-start gap-1.5">
          <CalendarClock className="mt-px h-3.5 w-3.5 shrink-0 text-slate-400" />
          <span className="tabular-nums">{fmtExamWindow(exam.startsAtUtc, exam.endsAtUtc)}</span>
        </li>
        <li className="flex items-start gap-1.5">
          <Target className="mt-px h-3.5 w-3.5 shrink-0 text-slate-400" />
          <span>{tr('Pass mark {pass} of {total}', { pass: fmtNum(exam.passingMarks), total: fmtNum(exam.totalMarks) })}</span>
        </li>
        {exam.negativeMarkingEnabled && (
          <li className="flex items-start gap-1.5 font-medium text-amber-700 dark:text-amber-400">
            <MinusCircle className="mt-px h-3.5 w-3.5 shrink-0" />
            <span>{tr('Negative marking')} · {tr('wrong answers lose marks')}</span>
          </li>
        )}
      </ul>

      <div className="mt-auto pt-4">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-2 border-t border-line pt-4">
          {phase === 'live' && (
            <>
              <Button onClick={onStart} className="w-full sm:w-auto">
                <Play className="h-4 w-4" /> {tr('Start exam')}
              </Button>
              <span className="text-xs text-slate-500 dark:text-slate-400">{tr('Open until {time}', { time: fmtTime(exam.endsAtUtc) })}</span>
            </>
          )}
          {phase === 'inProgress' && (
            <>
              <Button onClick={onResume} className="w-full sm:w-auto">
                <Play className="h-4 w-4" /> {tr('Resume exam')}
              </Button>
              <span className="flex items-center gap-1.5 text-xs font-medium text-sky-700 dark:text-sky-300">
                <Timer className="h-3.5 w-3.5" /> {tr('Your timer is running')}
              </span>
            </>
          )}
          {phase === 'upcoming' && (
            <span className="inline-flex items-center gap-1.5 rounded-lg bg-indigo-50 px-2.5 py-1.5 text-xs font-semibold tabular-nums text-indigo-700 dark:bg-indigo-500/12 dark:text-indigo-300">
              <Clock className="h-3.5 w-3.5" /> {opensInText(Date.parse(exam.startsAtUtc) - now)}
            </span>
          )}
          {phase === 'done' && (
            hasScore ? (
              <div className="flex w-full items-end justify-between gap-3">
                <div>
                  <div className="text-[11px] font-medium text-slate-500 dark:text-slate-400">{tr('Your score')}</div>
                  <div className="font-display text-xl font-extrabold tabular-nums leading-tight text-slate-900 dark:text-white">
                    <AnimatedNumber value={exam.myFinalScore ?? 0} format={fmtNum} />
                    <span className="text-sm font-semibold text-slate-400"> / {fmtNum(exam.totalMarks)}</span>
                  </div>
                </div>
                {percent !== null && (
                  <span
                    style={delayStyle(420)}
                    className={`cd-pop rounded-lg px-2 py-1 text-xs font-bold tabular-nums ${
                      exam.myFinalScore! >= exam.passingMarks
                        ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-500/12 dark:text-emerald-300'
                        : 'bg-rose-50 text-rose-700 dark:bg-rose-500/12 dark:text-rose-300'
                    }`}
                  >
                    {percent}%
                  </span>
                )}
              </div>
            ) : (
              <p className="flex items-start gap-1.5 text-xs text-slate-600 dark:text-slate-300">
                <Hourglass className="mt-px h-3.5 w-3.5 shrink-0 text-amber-500" />
                {tr('Waiting for your {teacher} to check the written answers. Your score will appear here.', { teacher: T.teacher })}
              </p>
            )
          )}
          {phase === 'missed' && <p className="text-xs text-slate-500 dark:text-slate-400">{tr('You did not take this exam.')}</p>}
          {phase === 'closed' && <p className="text-xs text-slate-500 dark:text-slate-400">{tr('This exam is closed.')}</p>}
        </div>
      </div>
    </Card>
  );
}

function StartExamModal({
  open = true, exam, onClose, onStart,
}: { open?: boolean; exam: MyExam; onClose: () => void; onStart: () => void }) {
  const T = useTerms();
  const endMs = Date.parse(exam.endsAtUtc);
  // The attempt ends at "start + duration" or when the exam window closes, whichever comes first.
  const minutesLeftInWindow = Math.floor((endMs - Date.now()) / 60_000);
  const windowCutsShort = minutesLeftInWindow < exam.durationMinutes;
  const maxWarnings = exam.maxViolationsBeforeAutoSubmit;

  return (
    <Modal open={open} onClose={onClose} title={tr('Ready to start?')} subtitle={exam.title} maxWidth="max-w-lg">
      <div className="space-y-5">
        <dl className="grid grid-cols-3 divide-x divide-line rounded-xl border border-line bg-surface-2 text-center">
          {[
            [tr('Time limit'), tr('{n} min', { n: exam.durationMinutes })],
            [tr('Questions'), String(exam.questionCount)],
            [tr('Marks'), fmtNum(exam.totalMarks)],
          ].map(([k, v]) => (
            <div key={k} className="min-w-0 px-2 py-2.5">
              <dd className="truncate font-display text-base font-bold tabular-nums text-slate-900 dark:text-white">{v}</dd>
              <dt className="mt-0.5 truncate text-[11px] font-medium text-slate-500 dark:text-slate-400">{k}</dt>
            </div>
          ))}
        </dl>

        {exam.instructions?.trim() && (
          <div>
            <p className="mb-1.5 text-xs font-semibold text-slate-700 dark:text-slate-300">{tr('Instructions from your {teacher}', { teacher: T.teacher })}</p>
            <p className="whitespace-pre-wrap rounded-xl border border-line bg-surface-2 p-3 text-[13px] leading-relaxed text-slate-700 dark:text-slate-200">
              {exam.instructions}
            </p>
          </div>
        )}

        <div>
          <p className="mb-2 text-xs font-semibold text-slate-700 dark:text-slate-300">{tr('Before you begin')}</p>
          <ul className="cd-stagger space-y-2.5" style={{ ['--cd-step' as string]: '40ms' }}>
            <Rule icon={<Timer className="h-4 w-4" />}>
              {tr('You have {time} to finish. The timer starts when you begin and keeps running even if you close the page.', {
                time: minutesText(exam.durationMinutes),
              })}
            </Rule>
            {windowCutsShort && (
              <Rule icon={<CalendarClock className="h-4 w-4" />} tone="amber">
                {tr('The exam closes at {time}, so you must finish before then.', { time: fmtTime(exam.endsAtUtc) })}
              </Rule>
            )}
            <Rule icon={<Send className="h-4 w-4" />}>{tr('When the time is up, your answers are submitted automatically.')}</Rule>
            <Rule icon={<ShieldAlert className="h-4 w-4" />} tone="amber">
              {maxWarnings <= 1
                ? tr('Stay on the exam page. Switching to another tab or app even once submits your exam automatically.')
                : tr('Stay on the exam page. Switching to another tab or app counts as a warning — after {max} warnings your exam is submitted automatically.', {
                    max: maxWarnings,
                  })}
            </Rule>
            <Rule icon={<Save className="h-4 w-4" />}>
              {tr('Your answers are saved as you go. If the internet drops, keep answering — they are sent when you are back online.')}
            </Rule>
            {exam.negativeMarkingEnabled && (
              <Rule icon={<MinusCircle className="h-4 w-4" />} tone="rose">
                {tr('Negative marking is on: wrong answers lose marks.')}
              </Rule>
            )}
            <Rule icon={<Lock className="h-4 w-4" />}>{tr('You can submit only once. After that you cannot change your answers.')}</Rule>
            <Rule icon={<ListChecks className="h-4 w-4" />}>{tr('You can move between questions and mark any question to come back to it later.')}</Rule>
          </ul>
        </div>

        <div className="flex flex-col-reverse gap-2 border-t border-line pt-4 sm:flex-row sm:justify-end">
          <Button variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button onClick={onStart}>
            <Play className="h-4 w-4" /> {tr('Start now')}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

function Rule({ icon, tone = 'slate', children }: { icon: ReactNode; tone?: 'slate' | 'amber' | 'rose'; children: ReactNode }) {
  const iconCls = {
    slate: 'bg-slate-100 text-slate-600 dark:bg-white/[0.06] dark:text-slate-300',
    amber: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
    rose: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300',
  }[tone];
  return (
    <li className="flex items-start gap-3">
      <span className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg ${iconCls}`}>{icon}</span>
      <span className="pt-1 text-[13px] leading-relaxed text-slate-700 dark:text-slate-200">{children}</span>
    </li>
  );
}
