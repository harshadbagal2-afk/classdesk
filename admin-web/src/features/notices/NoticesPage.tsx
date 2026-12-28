import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bell, CalendarDays, Download, Pin, Plus, Trash2 } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Badge, Button, Card, EmptyState, Field, IconButton, Input, inputClass, Modal, PageHeader, Select, Spinner, Tabs,
} from '../../components/ui';
import { apiRequest, ApiClientError, downloadFile } from '../../lib/api';
import { fmtDate, fmtDateTime, localDateInput } from '../../lib/format';
import { tr } from '../../lib/i18n';
import type { Terms } from '../../lib/terms';
import type { CalendarEventItem, ClassRoom, NoticeItem } from '../../types/api';

const audienceLabels = (T: Terms): Record<string, string> => ({ All: tr('Everyone'), Role: tr('By role'), Class: T.Cls, Section: T.Section });

/** Translated calendar event type (the API value stays English). Call at render time. */
function eventTypeLabel(type: string): string {
  switch (type) {
    case 'Event': return tr('Event');
    case 'Holiday': return tr('Holiday');
    case 'Exam': return tr('Exam');
    default: return type;
  }
}

export function NoticesPage() {
  const T = useTerms();
  const { isAdmin, isTeacher } = useAuth();
  const [tab, setTab] = useState<'notices' | 'calendar'>('notices');
  const [composeOpen, setComposeOpen] = useState(false);
  const canPost = isAdmin || isTeacher;
  return (
    <div>
      <PageHeader
        title={tr('Notices & Calendar')}
        subtitle={tr('Announcements for the whole {institute}, a role, {cls} or {section} — plus holidays and events.', { institute: T.institute, cls: T.cls, section: T.section })}
      />
      <Tabs
        tabs={[
          { value: 'notices', label: tr('Announcements'), icon: <Bell className="h-4 w-4" /> },
          { value: 'calendar', label: tr('Academic calendar'), icon: <CalendarDays className="h-4 w-4" /> },
        ]}
        value={tab}
        onChange={setTab}
        trailing={tab === 'notices' && canPost && (
          <Button size="sm" onClick={() => setComposeOpen(true)}><Plus className="h-4 w-4" /> {tr('Post notice')}</Button>
        )}
      />
      {tab === 'notices' ? <NoticesTab open={composeOpen} setOpen={setComposeOpen} /> : <CalendarTab />}
    </div>
  );
}

function NoticesTab({ open, setOpen }: { open: boolean; setOpen: (open: boolean) => void }) {
  const T = useTerms();
  const AUDIENCE_LABEL = audienceLabels(T);
  const { isAdmin, isTeacher } = useAuth();
  const { push } = useToast();
  const qc = useQueryClient();
  const canPost = isAdmin || isTeacher;

  const noticesQ = useQuery({ queryKey: ['notices'], queryFn: () => apiRequest<NoticeItem[]>('/notices') });
  const classesQ = useQuery({ queryKey: ['classes'], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });

  const [title, setTitle] = useState('');
  const [body, setBody] = useState('');
  const [isPinned, setIsPinned] = useState(false);
  const [targetType, setTargetType] = useState<'All' | 'Role' | 'Class' | 'Section'>('All');
  const [targetValue, setTargetValue] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);

  const post = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    try {
      const fd = new FormData();
      fd.append('title', title);
      fd.append('body', body);
      fd.append('isPinned', String(isPinned));
      fd.append('targetsJson', JSON.stringify([{ targetType, targetValue: targetType === 'All' ? null : targetValue }]));
      if (file) fd.append('file', file);
      await apiRequest('/notices', { method: 'POST', body: fd });
      push('success', tr('Notice posted & push notifications queued.'));
      qc.invalidateQueries({ queryKey: ['notices'] });
      setOpen(false);
      setTitle(''); setBody(''); setFile(null);
    } catch (err) {
      push('error', err, tr('Failed to post notice.'));
    } finally {
      setBusy(false);
    }
  };

  const del = useMutation({
    mutationFn: (id: string) => apiRequest(`/notices/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['notices'] }); push('success', tr('Notice deleted.')); },
  });

  const allSections = (classesQ.data ?? []).flatMap((c) => c.sections);

  return (
    <div className="space-y-4">
      {noticesQ.isLoading ? <Spinner /> : (noticesQ.data?.length ?? 0) === 0 ? (
        <EmptyState
          icon={<Bell className="h-5 w-5" />}
          title={tr('No notices posted')}
          description={tr('Share announcements with everyone, a role, {cls}, or {section}.', { cls: T.cls, section: T.section })}
          action={canPost && <Button size="sm" onClick={() => setOpen(true)}><Plus className="h-4 w-4" /> {tr('Post notice')}</Button>}
        />
      ) : (
        <div className="cd-stagger space-y-3" style={{ ['--cd-step' as string]: '50ms' }}>
          {noticesQ.data!.map((n) => (
            <Card key={n.id} className="p-5">
              <div className="flex items-start gap-4">
                <span className={`mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${n.isPinned ? 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300' : 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300'}`}>
                  {n.isPinned ? <Pin className="h-4 w-4" /> : <Bell className="h-4 w-4" />}
                </span>
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-1.5">
                    <h3 className="mr-1 text-[15px] font-bold text-slate-900 dark:text-white">{n.title}</h3>
                    {n.isPinned && <Badge tone="warning">{tr('Pinned')}</Badge>}
                    {n.targets.map((t, i) => <Badge key={i} tone="brand">{AUDIENCE_LABEL[t.targetType] ?? t.targetType}</Badge>)}
                  </div>
                  <p className="mt-1 text-[13.5px] leading-relaxed text-slate-600 dark:text-slate-300">{n.body}</p>
                  <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-slate-400">
                    <span>{n.authorName}</span>
                    <span aria-hidden="true">·</span>
                    <span>{fmtDateTime(n.publishedAtUtc)}</span>
                    <span aria-hidden="true">·</span>
                    <span>{tr('{n} read', { n: n.readCount })}</span>
                  </div>
                </div>
                <div className="flex shrink-0 items-center gap-1">
                  {n.attachmentId && (
                    <IconButton label={tr('Download attachment')} onClick={() => downloadFile(`/homework/attachments/${n.attachmentId}`, n.attachmentName ?? 'notice-file')}>
                      <Download className="h-4 w-4" />
                    </IconButton>
                  )}
                  {canPost && (
                    <IconButton label={tr('Delete notice')} onClick={() => del.mutate(n.id)} className="hover:bg-rose-50 hover:text-rose-600 dark:hover:bg-rose-500/10">
                      <Trash2 className="h-4 w-4" />
                    </IconButton>
                  )}
                </div>
              </div>
            </Card>
          ))}
        </div>
      )}

      <Modal open={open} onClose={() => setOpen(false)} title={tr('Post notice')}>
        <form onSubmit={post} className="space-y-4">
          <Field label={tr('Title')}><Input value={title} onChange={(e) => setTitle(e.target.value)} required /></Field>
          <Field label={tr('Message')}>
            <textarea value={body} onChange={(e) => setBody(e.target.value)} required rows={4} className={inputClass} />
          </Field>
          <div className="grid grid-cols-2 gap-3">
            <Field label={tr('Audience')}>
              <Select value={targetType} onChange={(e) => { setTargetType(e.target.value as typeof targetType); setTargetValue(''); }}>
                <option value="All">{tr('Everyone')}</option>
                <option value="Role">{tr('Specific role')}</option>
                <option value="Class">{tr('Specific {cls}', { cls: T.cls })}</option>
                <option value="Section">{tr('Specific {section}', { section: T.section })}</option>
              </Select>
            </Field>
            {targetType === 'Role' && (
              <Field label={tr('Role')}>
                <Select value={targetValue} onChange={(e) => setTargetValue(e.target.value)} required>
                  <option value="">{tr('Select role...')}</option>
                  <option value="TEACHER">{T.Teachers}</option>
                  <option value="STUDENT">{tr('Students')}</option>
                  <option value="PARENT">{tr('Parents')}</option>
                  <option value="ACCOUNTANT">{tr('Accountants')}</option>
                </Select>
              </Field>
            )}
            {targetType === 'Class' && (
              <Field label={T.Cls}>
                <Select value={targetValue} onChange={(e) => setTargetValue(e.target.value)} required>
                  <option value="">{tr('Select {cls}...', { cls: T.cls })}</option>
                  {(classesQ.data ?? []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                </Select>
              </Field>
            )}
            {targetType === 'Section' && (
              <Field label={T.Section}>
                <Select value={targetValue} onChange={(e) => setTargetValue(e.target.value)} required>
                  <option value="">{tr('Select {section}...', { section: T.section })}</option>
                  {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
                </Select>
              </Field>
            )}
          </div>
          <div className="flex items-center justify-between text-xs">
            <label className="flex items-center gap-2 cursor-pointer">
              <input type="checkbox" checked={isPinned} onChange={(e) => setIsPinned(e.target.checked)} />
              {tr('Pin notice to top')}
            </label>
            <input type="file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} className="text-xs text-slate-500" />
          </div>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setOpen(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={busy}>{tr('Publish notice')}</Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}

function CalendarTab() {
  const T = useTerms();
  const { isAdmin } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();

  const eventsQ = useQuery({
    queryKey: ['calendar', selectedYearId],
    queryFn: () => apiRequest<CalendarEventItem[]>(`/calendar${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });

  const [title, setTitle] = useState('');
  const [type, setType] = useState<'Holiday' | 'Exam' | 'Event'>('Event');
  const [startDate, setStartDate] = useState(() => localDateInput());
  const [endDate, setEndDate] = useState(() => localDateInput());
  const today = localDateInput();

  const add = useMutation({
    mutationFn: () => apiRequest('/calendar', {
      method: 'POST',
      body: JSON.stringify({ academicYearId: selectedYearId, title, type, startDate, endDate }),
    }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['calendar'] }); push('success', tr('Calendar event added.')); setTitle(''); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const del = useMutation({
    mutationFn: (id: string) => apiRequest(`/calendar/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['calendar'] }); push('success', tr('Event deleted.')); },
  });

  return (
    <Card className="p-5">
      {isAdmin && selectedYearId && (
        <form onSubmit={(e) => { e.preventDefault(); add.mutate(); }} className="mb-5 grid grid-cols-1 gap-2 rounded-xl border border-line bg-surface-2 p-3 @2xl:grid-cols-5">
          <Input value={title} onChange={(e) => setTitle(e.target.value)} placeholder={tr('Event or holiday name')} className="@2xl:col-span-2" required />
          <Select value={type} onChange={(e) => setType(e.target.value as typeof type)}>
            <option value="Event">{tr('Event')}</option>
            <option value="Holiday">{tr('Holiday')}</option>
            <option value="Exam">{tr('Exam')}</option>
          </Select>
          <Input type="date" value={startDate} onChange={(e) => { setStartDate(e.target.value); if (endDate < e.target.value) setEndDate(e.target.value); }} required />
          <Button type="submit" loading={add.isPending}><Plus className="h-4 w-4" /> {tr('Add')}</Button>
        </form>
      )}
      {eventsQ.isLoading ? <Spinner /> : (eventsQ.data?.length ?? 0) === 0 ? (
        <EmptyState icon={<CalendarDays className="h-5 w-5" />} title={tr('No calendar events')} description={tr('Add {institute} holidays, exams, and annual events.', { institute: T.institute })} />
      ) : (
        <div className="cd-stagger divide-y divide-line text-sm">
          {eventsQ.data!.map((ev) => {
            // Events running today get an indigo date tile and a quiet live "Today" badge.
            const isToday = ev.startDate.slice(0, 10) <= today && today <= ev.endDate.slice(0, 10);
            return (
            <div key={ev.id} className="flex items-center gap-4 py-3">
              <div className={`flex w-12 shrink-0 flex-col items-center rounded-xl border py-1.5 ${isToday ? 'border-indigo-200 bg-indigo-50 dark:border-indigo-400/30 dark:bg-indigo-500/15' : 'border-line bg-surface-2'}`}>
                <span className={`text-[10px] font-semibold uppercase ${isToday ? 'text-indigo-500 dark:text-indigo-300' : 'text-slate-400'}`}>{fmtDate(ev.startDate).split(' ')[1]?.replace(/,$/, '')}</span>
                <span className={`font-display text-base font-extrabold leading-none ${isToday ? 'text-indigo-700 dark:text-indigo-100' : 'text-slate-900 dark:text-white'}`}>{fmtDate(ev.startDate).split(' ')[0]}</span>
              </div>
              <div className="min-w-0 flex-1">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-semibold text-slate-900 dark:text-white">{ev.title}</span>
                  <Badge tone={ev.type === 'Holiday' ? 'success' : ev.type === 'Exam' ? 'danger' : 'info'}>{eventTypeLabel(ev.type)}</Badge>
                  {isToday && (
                    <Badge tone="brand" live>
                      {tr('Today')}
                    </Badge>
                  )}
                </div>
                <div className="mt-0.5 text-xs tabular-nums text-slate-500">
                  {fmtDate(ev.startDate)}{ev.endDate !== ev.startDate ? ` – ${fmtDate(ev.endDate)}` : ''}
                </div>
              </div>
              {isAdmin && (
                <IconButton label={tr('Delete event')} onClick={() => del.mutate(ev.id)} className="hover:bg-rose-50 hover:text-rose-600 dark:hover:bg-rose-500/10">
                  <Trash2 className="h-4 w-4" />
                </IconButton>
              )}
            </div>
            );
          })}
        </div>
      )}
    </Card>
  );
}
