import { useLayoutEffect, useMemo, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient, type UseQueryResult } from '@tanstack/react-query';
import { Bell, CalendarDays, CheckCheck, ChevronDown, Download, Megaphone, Pin } from 'lucide-react';
import { useAuth, useTerms, useToast } from '../../app/providers';
import { Badge, Button, Card, EmptyState, ErrorState, PageHeader, SegmentedControl, Skeleton, Tabs, type BadgeTone } from '../../components/ui';
import { apiRequest, downloadFile } from '../../lib/api';
import { fmtDate, fmtDateTime, localDateInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { useReducedMotion } from '../../lib/motion';
import { daysText, errorText, inclusiveDays, LivePill } from './familyParts';
import type { FamilyCalendarEvent, FamilyNotice } from './familyTypes';

type Tab = 'notices' | 'calendar';

export function FamilyNoticesPage() {
  const T = useTerms();
  const { user } = useAuth();
  const [tab, setTab] = useState<Tab>('notices');
  const noticesKey = ['family', 'notices', user?.id ?? 'none'];
  const noticesQ = useQuery({ queryKey: noticesKey, queryFn: () => apiRequest<FamilyNotice[]>('/notices/my') });
  const unread = (noticesQ.data ?? []).filter((n) => !n.isRead).length;

  return (
    <div>
      <PageHeader
        title={tr('Notices & Calendar')}
        subtitle={tr('Announcements from your {institute}, plus holidays, exams and events for the year.', { institute: T.institute })}
      />
      <Tabs
        tabs={[
          { value: 'notices', label: tr('Notices'), icon: <Megaphone className="h-4 w-4" />, count: unread > 0 ? unread : undefined },
          { value: 'calendar', label: tr('Academic calendar'), icon: <CalendarDays className="h-4 w-4" /> },
        ]}
        value={tab}
        onChange={setTab}
      />
      {tab === 'notices' ? <NoticesTab queryKey={noticesKey} query={noticesQ} /> : <CalendarTab />}
    </div>
  );
}

/* ---------------------------------------------------------------- Notices */

function NoticesTab({ queryKey, query }: { queryKey: readonly unknown[]; query: UseQueryResult<FamilyNotice[]> }) {
  const T = useTerms();
  const qc = useQueryClient();
  const { push } = useToast();
  const [filter, setFilter] = useState<'all' | 'unread'>('all');
  const [open, setOpen] = useState<Set<string>>(() => new Set());

  const setRead = (ids: string[], isRead: boolean) =>
    qc.setQueryData<FamilyNotice[]>(queryKey, (old) => old?.map((n) => (ids.includes(n.id) ? { ...n, isRead } : n)));

  const markRead = useMutation({
    mutationFn: (id: string) => apiRequest(`/notices/${id}/read`, { method: 'POST' }),
    onMutate: (id) => setRead([id], true),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['family', 'home'] }),
    // Reading still worked for the person; quietly show it as unread again so the count stays honest.
    onError: (_e, id) => setRead([id], false),
  });

  const markAll = useMutation({
    mutationFn: async (ids: string[]) => {
      const results = await Promise.allSettled(ids.map((id) => apiRequest(`/notices/${id}/read`, { method: 'POST' })));
      const failed = results.find((r): r is PromiseRejectedResult => r.status === 'rejected');
      if (failed) throw failed.reason;
    },
    onMutate: (ids) => setRead(ids, true),
    onSuccess: () => push('success', tr('All notices marked as read.')),
    onError: (e) => {
      push('error', e);
      qc.invalidateQueries({ queryKey });
    },
    onSettled: () => qc.invalidateQueries({ queryKey: ['family', 'home'] }),
  });

  const notices = query.data ?? [];
  const unreadIds = notices.filter((n) => !n.isRead).map((n) => n.id);
  const shown = filter === 'unread' ? notices.filter((n) => !n.isRead || open.has(n.id)) : notices;

  const toggle = (n: FamilyNotice) => {
    setOpen((prev) => {
      const next = new Set(prev);
      if (next.has(n.id)) next.delete(n.id);
      else next.add(n.id);
      return next;
    });
    if (!n.isRead) markRead.mutate(n.id);
  };

  const download = async (n: FamilyNotice) => {
    if (!n.attachmentId) return;
    if (!n.isRead) markRead.mutate(n.id);
    try {
      await downloadFile(`/homework/attachments/${n.attachmentId}`, n.attachmentName ?? 'notice-file');
    } catch (e) {
      push('error', e, tr('Could not download the file. Please try again.'));
    }
  };

  if (query.isError) return <ErrorState message={errorText(query.error)} onRetry={() => query.refetch()} />;
  if (!query.data) {
    return (
      <div className="space-y-3" aria-busy="true">
        {Array.from({ length: 3 }).map((_, i) => (
          <Card key={i} className="p-5">
            <Skeleton className="h-4 w-56" />
            <Skeleton className="mt-3 h-3 w-full" />
            <Skeleton className="mt-2 h-3 w-2/3" />
          </Card>
        ))}
      </div>
    );
  }
  if (notices.length === 0) {
    return (
      <EmptyState
        icon={<Bell className="h-5 w-5" />}
        title={tr('No notices yet')}
        description={tr('Announcements from your {institute} will appear here.', { institute: T.institute })}
      />
    );
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <SegmentedControl<'all' | 'unread'>
          ariaLabel={tr('Show')}
          options={[
            { value: 'all', label: `${tr('All')} · ${notices.length}` },
            { value: 'unread', label: `${tr('Unread')} · ${unreadIds.length}` },
          ]}
          value={filter}
          onChange={setFilter}
        />
        {unreadIds.length > 0 && (
          <Button size="sm" variant="ghost" loading={markAll.isPending} onClick={() => markAll.mutate(unreadIds)}>
            {!markAll.isPending && <CheckCheck className="h-4 w-4" />} {tr('Mark all as read')}
          </Button>
        )}
      </div>

      {shown.length === 0 ? (
        <p key="all-read" className="cd-rise rounded-2xl border border-dashed border-line bg-surface-2 px-4 py-10 text-center text-[13px] text-slate-500 dark:text-slate-400">
          {tr('You have read every notice.')}
        </p>
      ) : (
        // Keyed by the filter so switching All / Unread brings the list in again, one notice after another.
        <ul key={filter} className="cd-stagger space-y-3">
          {shown.map((n) => (
            <NoticeItem key={n.id} notice={n} expanded={open.has(n.id)} onToggle={() => toggle(n)} onDownload={() => download(n)} />
          ))}
        </ul>
      )}
    </div>
  );
}

/**
 * When `open` turns true, the newly shown lines of the element unroll from the top (a quick clip-path
 * reveal) instead of appearing all at once. Nothing is left on the element afterwards.
 */
function useUnroll<T extends HTMLElement>(open: boolean) {
  const ref = useRef<T>(null);
  const collapsedHeight = useRef(0);
  const reduced = useReducedMotion();
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    if (!open) {
      collapsedHeight.current = el.offsetHeight;
      return;
    }
    const from = collapsedHeight.current;
    const to = el.offsetHeight;
    if (reduced || !from || to <= from + 2 || typeof el.animate !== 'function') return;
    const anim = el.animate([{ clipPath: `inset(0 0 ${to - from}px 0)` }, { clipPath: 'inset(0 0 0 0)' }], {
      duration: Math.min(420, 220 + (to - from) * 0.6),
      easing: 'cubic-bezier(0.22, 1, 0.36, 1)',
    });
    // Closed again before it finished: stop, so the collapsed text is never clipped.
    return () => anim.cancel();
  }, [open, reduced]);
  return ref;
}

function NoticeItem({
  notice: n, expanded, onToggle, onDownload,
}: { notice: FamilyNotice; expanded: boolean; onToggle: () => void; onDownload: () => void }) {
  const bodyId = `notice-body-${n.id}`;
  const bodyRef = useUnroll<HTMLParagraphElement>(expanded);
  const unread = !n.isRead;
  return (
    <li>
      <Card
        className={`relative overflow-hidden hover:border-line-strong ${
          unread ? 'border-indigo-200 dark:border-indigo-400/25' : ''
        } ${expanded ? 'bg-surface' : ''}`}
      >
        {/* Unread marker along the left edge; fades away once the notice is read. */}
        <span
          className={`pointer-events-none absolute inset-y-0 left-0 w-1 bg-linear-to-b from-indigo-400 to-indigo-600 transition-opacity duration-500 dark:from-indigo-300 dark:to-indigo-500 ${
            unread ? 'opacity-100' : 'opacity-0'
          }`}
          aria-hidden="true"
        />
        <button
          type="button"
          onClick={onToggle}
          aria-expanded={expanded}
          aria-controls={bodyId}
          className="group flex w-full cursor-pointer items-start gap-4 p-5 text-left transition-colors duration-150 hover:bg-slate-50/60 focus:outline-none focus-visible:bg-slate-50 dark:hover:bg-white/[0.015] dark:focus-visible:bg-white/[0.03]"
        >
          <span
            className={`relative mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl transition-transform duration-200 ease-spring group-hover:scale-105 ${
              n.isPinned
                ? 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300'
                : 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300'
            }`}
          >
            {n.isPinned ? <Pin className="h-4 w-4" /> : <Bell className="h-4 w-4" />}
            {/* A gentle dot for unread notices (no pulsing — just a soft halo). */}
            <span
              className={`absolute -right-0.5 -top-0.5 h-2.5 w-2.5 rounded-full bg-indigo-500 ring-2 ring-surface shadow-[0_0_0_4px_rgb(90_112_245/0.16)] transition-[opacity,scale] duration-300 ease-premium dark:bg-indigo-400 ${
                unread ? 'scale-100 opacity-100' : 'scale-50 opacity-0'
              }`}
              aria-hidden="true"
            />
          </span>
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-1.5">
              <h3 className={`mr-1 text-[15px] text-slate-900 transition-[font-weight] dark:text-white ${n.isRead ? 'font-semibold' : 'font-bold'}`}>{n.title}</h3>
              {unread && <Badge tone="brand" dot>{tr('New')}</Badge>}
              {n.isPinned && <Badge tone="warning">{tr('Pinned')}</Badge>}
            </div>
            <p
              ref={bodyRef}
              id={bodyId}
              className={`mt-1 whitespace-pre-line text-[13.5px] leading-relaxed text-slate-600 dark:text-slate-300 ${expanded ? '' : 'line-clamp-2'}`}
            >
              {n.body}
            </p>
            <div className="mt-2 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-slate-400">
              <span>{n.authorName}</span>
              <span aria-hidden="true">·</span>
              <span>{fmtDateTime(n.publishedAtUtc)}</span>
            </div>
          </div>
          <ChevronDown
            className={`mt-1 h-4 w-4 shrink-0 text-slate-400 transition-[rotate,color] duration-200 ease-premium group-hover:text-slate-600 dark:group-hover:text-slate-300 ${expanded ? 'rotate-180' : ''}`}
            aria-hidden="true"
          />
        </button>
        {n.attachmentId && (
          <div className="-mt-2 px-5 pb-5 pl-[4.75rem]">
            <Button size="sm" variant="secondary" onClick={onDownload}>
              <Download className="h-3.5 w-3.5" />
              <span className="max-w-[16rem] truncate">{n.attachmentName ?? tr('Download attachment')}</span>
            </Button>
          </div>
        )}
      </Card>
    </li>
  );
}

/* ---------------------------------------------------------------- Calendar */

type EventFilter = 'all' | 'Holiday' | 'Exam' | 'Event';

function eventTypeLabel(type: string): string {
  switch (type) {
    case 'Holiday': return tr('Holiday');
    case 'Exam': return tr('Exam');
    case 'Event': return tr('Event');
    default: return type;
  }
}

const EVENT_TONE: Record<string, BadgeTone> = { Holiday: 'success', Exam: 'danger', Event: 'info' };
const EVENT_TILE: Record<string, string> = {
  Holiday: 'border-emerald-200 bg-emerald-50 text-emerald-700 dark:border-emerald-400/20 dark:bg-emerald-500/10 dark:text-emerald-300',
  Exam: 'border-rose-200 bg-rose-50 text-rose-700 dark:border-rose-400/20 dark:bg-rose-500/10 dark:text-rose-300',
  Event: 'border-sky-200 bg-sky-50 text-sky-700 dark:border-sky-400/20 dark:bg-sky-500/10 dark:text-sky-300',
};

function monthTitle(iso: string): string {
  return new Date(`${iso.slice(0, 7)}-01T00:00:00`).toLocaleDateString(localeTag(), { month: 'long', year: 'numeric' });
}

function CalendarTab() {
  const T = useTerms();
  const [filter, setFilter] = useState<EventFilter>('all');
  const [showPast, setShowPast] = useState(false);
  const eventsQ = useQuery({ queryKey: ['family', 'calendar'], queryFn: () => apiRequest<FamilyCalendarEvent[]>('/calendar') });
  const today = localDateInput();

  const { upcoming, past } = useMemo(() => {
    const list = (eventsQ.data ?? [])
      .filter((e) => filter === 'all' || e.type === filter)
      .sort((a, b) => a.startDate.localeCompare(b.startDate));
    return {
      upcoming: list.filter((e) => e.endDate >= today),
      past: list.filter((e) => e.endDate < today).reverse(),
    };
  }, [eventsQ.data, filter, today]);

  if (eventsQ.isError) return <ErrorState message={errorText(eventsQ.error)} onRetry={() => eventsQ.refetch()} />;
  if (!eventsQ.data) {
    return (
      <Card className="space-y-4 p-5" aria-busy="true">
        {Array.from({ length: 4 }).map((_, i) => (
          <div key={i} className="flex items-center gap-4">
            <Skeleton className="h-12 w-12 rounded-xl" />
            <div className="flex-1 space-y-2">
              <Skeleton className="h-3.5 w-48" />
              <Skeleton className="h-3 w-32" />
            </div>
          </div>
        ))}
      </Card>
    );
  }
  if (eventsQ.data.length === 0) {
    return (
      <EmptyState
        icon={<CalendarDays className="h-5 w-5" />}
        title={tr('No holidays or events yet')}
        description={tr('Your {institute} has not added holidays or events for this {academicYear} yet.', {
          institute: T.institute,
          academicYear: T.academicYear,
        })}
      />
    );
  }

  const holidaysAhead = eventsQ.data.filter((e) => e.type === 'Holiday' && e.endDate >= today).length;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <SegmentedControl<EventFilter>
          ariaLabel={tr('Show')}
          options={[
            { value: 'all', label: tr('All') },
            { value: 'Holiday', label: tr('Holidays') },
            { value: 'Exam', label: tr('Exams') },
            { value: 'Event', label: tr('Events') },
          ]}
          value={filter}
          onChange={setFilter}
        />
        <p className="text-xs text-slate-500 dark:text-slate-400">
          {holidaysAhead === 0
            ? tr('No more holidays this year')
            : holidaysAhead === 1
              ? tr('1 holiday coming up')
              : tr('{n} holidays coming up', { n: holidaysAhead })}
        </p>
      </div>

      {/* Keyed by the filter so switching it brings the dates in again. */}
      <Card key={filter} className="p-5">
        {upcoming.length === 0 ? (
          <p className="cd-fade rounded-xl border border-dashed border-line bg-surface-2 px-4 py-8 text-center text-[13px] text-slate-500 dark:text-slate-400">
            {tr('Nothing coming up.')}
          </p>
        ) : (
          <EventList events={upcoming} today={today} />
        )}
      </Card>

      {past.length > 0 && (
        <div>
          <Button variant="ghost" size="sm" onClick={() => setShowPast((v) => !v)} aria-expanded={showPast}>
            <ChevronDown className={`h-4 w-4 transition-transform ${showPast ? 'rotate-180' : ''}`} />
            {showPast ? tr('Hide past dates') : tr('Show past dates ({n})', { n: past.length })}
          </Button>
          {showPast && (
            <Card className="cd-rise mt-2 p-5 opacity-90">
              <EventList events={past} today={today} />
            </Card>
          )}
        </div>
      )}
    </div>
  );
}

function EventList({ events, today }: { events: FamilyCalendarEvent[]; today: string }) {
  // Group under month headings.
  const groups: { month: string; items: FamilyCalendarEvent[] }[] = [];
  for (const e of events) {
    const m = e.startDate.slice(0, 7);
    const last = groups[groups.length - 1];
    if (last && last.month === m) last.items.push(e);
    else groups.push({ month: m, items: [e] });
  }

  return (
    <div className="space-y-5">
      {groups.map((g) => (
        <section key={g.month}>
          <h3 className="mb-1 text-[11.5px] font-semibold uppercase tracking-[0.06em] text-slate-400">{monthTitle(g.items[0].startDate)}</h3>
          <ul className="cd-stagger divide-y divide-line" style={{ ['--cd-step' as string]: '40ms' }}>
            {g.items.map((ev) => {
              const start = new Date(`${ev.startDate}T00:00:00`);
              const ongoing = ev.startDate <= today && ev.endDate >= today;
              const days = inclusiveDays(ev.startDate, ev.endDate);
              return (
                <li key={ev.id} className="group flex items-start gap-4 py-3">
                  <div
                    className={`flex w-12 shrink-0 flex-col items-center rounded-xl border py-1.5 shadow-[inset_0_1px_0_rgb(255_255_255/0.5)] transition-transform duration-200 ease-spring group-hover:-translate-y-0.5 dark:shadow-none ${
                      EVENT_TILE[ev.type] ?? 'border-line bg-surface-2 text-slate-600'
                    }`}
                  >
                    <span className="text-[10px] font-semibold uppercase">{start.toLocaleDateString(localeTag(), { month: 'short' })}</span>
                    <span className="font-display text-base font-extrabold leading-none">{start.getDate()}</span>
                  </div>
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-1.5">
                      <span className="mr-1 text-[14px] font-semibold text-slate-900 dark:text-white">{ev.title}</span>
                      <Badge tone={EVENT_TONE[ev.type] ?? 'neutral'}>{eventTypeLabel(ev.type)}</Badge>
                      {ongoing && <LivePill>{ev.startDate === ev.endDate ? tr('Today') : tr('Going on now')}</LivePill>}
                    </div>
                    <p className="mt-0.5 text-xs tabular-nums text-slate-500 dark:text-slate-400">
                      {start.toLocaleDateString(localeTag(), { weekday: 'long' })}, {fmtDate(ev.startDate)}
                      {ev.endDate !== ev.startDate && ` – ${fmtDate(ev.endDate)}`}
                      {days > 1 && ` · ${daysText(days)}`}
                    </p>
                    {ev.description && <p className="mt-1 text-[13px] leading-relaxed text-slate-600 dark:text-slate-300">{ev.description}</p>}
                  </div>
                </li>
              );
            })}
          </ul>
        </section>
      ))}
    </div>
  );
}
