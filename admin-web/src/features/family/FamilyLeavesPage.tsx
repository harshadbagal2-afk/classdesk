import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { CalendarCheck2, Clock3, MessageSquareText, Plus } from 'lucide-react';
import { useAuth, useTerms, useToast } from '../../app/providers';
import {
  Avatar, Badge, Button, Card, EmptyState, ErrorState, Field, Input, inputClass, Modal, PageHeader, SegmentedControl, Skeleton,
} from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { fmtDate, fmtDateTime, localDateInput } from '../../lib/format';
import { localeTag, tr } from '../../lib/i18n';
import { NoChildLinked, useChildSwitch, useFamily } from './family';
import { classLine, daysText, errorText, firstName, inclusiveDays, LEAVE_TONE, leaveLabel } from './familyParts';
import type { FamilyLeave, LeaveStatus } from './familyTypes';

const REASON_MAX = 500;
type Filter = 'all' | 'Pending' | 'Approved' | 'Rejected';

export function FamilyLeavesPage() {
  const f = useFamily();
  const T = useTerms();
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();
  const [applyOpen, setApplyOpen] = useState(() => params.get('apply') === '1');
  const [filter, setFilter] = useState<Filter>('all');
  const sw = useChildSwitch();

  // "Apply for leave" on the home page links here with ?apply=1 — open the form once, then tidy the address.
  useEffect(() => {
    if (params.has('apply')) {
      const next = new URLSearchParams(params);
      next.delete('apply');
      setParams(next, { replace: true });
    }
  }, [params, setParams]);

  const leavesQ = useQuery({
    queryKey: ['family', 'leaves', user?.id ?? 'none'],
    queryFn: () => apiRequest<FamilyLeave[]>('/leaves'),
    enabled: !f.noChild,
  });

  // Parents see the requests of the child picked in the top bar.
  const mine = useMemo(
    () => (leavesQ.data ?? []).filter((l) => !f.isParent || l.studentId === f.activeChild?.studentId),
    [leavesQ.data, f.isParent, f.activeChild],
  );
  const count = (s: LeaveStatus) => mine.filter((l) => l.status === s).length;
  const shown = filter === 'all' ? mine : mine.filter((l) => l.status === filter);

  const childName = f.activeChild ? firstName(f.activeChild.fullName) : '';
  const who = f.isParent && f.activeChild ? classLine(T, f.activeChild.classRoomName, f.activeChild.sectionName) : '';
  const canApply = !f.noChild && (!f.isParent || Boolean(f.activeChild));

  const header = (
    <PageHeader
      eyebrow={f.isParent && f.activeChild ? `${f.activeChild.fullName}${who ? ` · ${who}` : ''}` : undefined}
      title={tr('Leave Requests')}
      subtitle={
        f.isParent
          ? tr('Leave requests for {name}. Approved leave is marked in attendance automatically.', { name: childName })
          : tr('Ask for leave and follow its status. Approved leave is marked in attendance automatically.')
      }
      actions={
        canApply && (
          <Button onClick={() => setApplyOpen(true)}>
            <Plus className="h-4 w-4" /> {tr('Apply for leave')}
          </Button>
        )
      }
    />
  );

  if (f.noChild) {
    return (
      <div>
        {header}
        <NoChildLinked />
      </div>
    );
  }

  return (
    <div>
      {header}

      {leavesQ.isError ? (
        <ErrorState message={errorText(leavesQ.error)} onRetry={() => leavesQ.refetch()} />
      ) : !leavesQ.data || (f.isParent && !f.activeChild) ? (
        <Card className="divide-y divide-line" aria-busy="true">
          {Array.from({ length: 3 }).map((_, i) => (
            <div key={i} className="flex gap-4 p-5">
              <Skeleton className="h-12 w-12 rounded-xl" />
              <div className="flex-1 space-y-2">
                <Skeleton className="h-4 w-48" />
                <Skeleton className="h-3 w-full max-w-md" />
              </div>
            </div>
          ))}
        </Card>
      ) : mine.length === 0 ? (
        <EmptyState
          icon={<CalendarCheck2 className="h-5 w-5" />}
          title={tr('No leave requests yet')}
          description={
            f.isParent
              ? tr('When {name} needs to miss classes, apply for leave here so the {teacher} knows in advance.', { name: childName, teacher: T.teacher })
              : tr('Going to miss classes? Apply for leave here so your {teacher} knows in advance.', { teacher: T.teacher })
          }
          action={
            <Button size="sm" onClick={() => setApplyOpen(true)}>
              <Plus className="h-4 w-4" /> {tr('Apply for leave')}
            </Button>
          }
        />
      ) : (
        <div className="space-y-4">
          <SegmentedControl<Filter>
            ariaLabel={tr('Status')}
            options={[
              { value: 'all', label: `${tr('All')} · ${mine.length}` },
              { value: 'Pending', label: `${tr('Pending')} · ${count('Pending')}` },
              { value: 'Approved', label: `${tr('Approved')} · ${count('Approved')}` },
              { value: 'Rejected', label: `${tr('Rejected')} · ${count('Rejected')}` },
            ]}
            value={filter}
            onChange={setFilter}
          />
          {/* Keyed by child and filter: switching either brings the requests in again, one after another. */}
          {shown.length === 0 ? (
            <p key={`none-${filter}`} className="cd-rise rounded-2xl border border-dashed border-line bg-surface-2 px-4 py-10 text-center text-[13px] text-slate-500 dark:text-slate-400">
              {tr('No requests with this status.')}
            </p>
          ) : (
            <Card key={`${sw.key}-${filter}`} className="overflow-hidden">
              <ul className="cd-stagger divide-y divide-line">
                {shown.map((l) => <LeaveRow key={l.id} leave={l} ownName={f.isParent ? null : user?.fullName ?? null} />)}
              </ul>
            </Card>
          )}
        </div>
      )}

      {canApply && <ApplyLeaveModal open={applyOpen} onClose={() => setApplyOpen(false)} />}
    </div>
  );
}

/* ---------------------------------------------------------------- One request */

function LeaveRow({ leave: l, ownName }: { leave: FamilyLeave; ownName: string | null }) {
  const T = useTerms();
  const days = inclusiveDays(l.fromDate, l.toDate);
  const from = new Date(`${l.fromDate}T00:00:00`);
  // Admin quick actions save "Approved"/"Rejected" as the note — not worth repeating.
  const note = l.reviewNote && !['approved', 'rejected'].includes(l.reviewNote.trim().toLowerCase()) ? l.reviewNote.trim() : null;
  const appliedBySelf = ownName !== null && l.requestedByName === ownName;

  return (
    <li className="group flex gap-4 px-5 py-4 transition-colors duration-150 hover:bg-surface-2/60">
      <div className="flex w-12 shrink-0 flex-col items-center self-start rounded-xl border border-line bg-surface-2 py-1.5 shadow-[inset_0_1px_0_rgb(255_255_255/0.6)] transition-transform duration-200 ease-spring group-hover:-translate-y-0.5 dark:shadow-none">
        <span className="text-[10px] font-semibold uppercase text-slate-400">{from.toLocaleDateString(localeTag(), { month: 'short' })}</span>
        <span className="font-display text-base font-extrabold leading-none text-slate-900 dark:text-white">{from.getDate()}</span>
      </div>
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
          <span className="text-[14px] font-semibold tabular-nums text-slate-900 dark:text-white">
            {fmtDate(l.fromDate)}
            {l.toDate !== l.fromDate && ` – ${fmtDate(l.toDate)}`}
          </span>
          <span className="text-xs text-slate-400">· {daysText(days)}</span>
          <Badge tone={LEAVE_TONE[l.status] ?? 'neutral'} dot>{leaveLabel(l.status)}</Badge>
        </div>
        <p className="mt-1.5 whitespace-pre-line break-words text-[13.5px] leading-relaxed text-slate-600 dark:text-slate-300">{l.reason}</p>
        <p className="mt-1.5 text-xs text-slate-400">
          {appliedBySelf || !l.requestedByName
            ? tr('Applied on {date}', { date: fmtDateTime(l.createdAtUtc) })
            : tr('Applied by {name} on {date}', { name: l.requestedByName, date: fmtDateTime(l.createdAtUtc) })}
        </p>

        {l.status === 'Pending' && (
          <p className="mt-2 flex items-center gap-1.5 text-xs font-medium text-amber-700 dark:text-amber-400">
            <Clock3 className="h-3.5 w-3.5" /> {tr('Waiting for the {teacher} to review.', { teacher: T.teacher })}
          </p>
        )}

        {(l.status === 'Approved' || l.status === 'Rejected') && (l.reviewedByName || note) && (
          <div className="mt-2.5 rounded-xl border border-line bg-surface-2 px-3 py-2.5 text-xs">
            {l.reviewedByName && (
              <p className="font-medium text-slate-700 dark:text-slate-200">
                {l.status === 'Approved'
                  ? l.reviewedAtUtc
                    ? tr('Approved by {name} on {date}', { name: l.reviewedByName, date: fmtDate(l.reviewedAtUtc) })
                    : tr('Approved by {name}', { name: l.reviewedByName })
                  : l.reviewedAtUtc
                    ? tr('Rejected by {name} on {date}', { name: l.reviewedByName, date: fmtDate(l.reviewedAtUtc) })
                    : tr('Rejected by {name}', { name: l.reviewedByName })}
              </p>
            )}
            {note && (
              <p className="mt-1 flex items-start gap-1.5 text-slate-600 dark:text-slate-300">
                <MessageSquareText className="mt-px h-3.5 w-3.5 shrink-0 text-slate-400" />
                <span className="min-w-0 break-words">{note}</span>
              </p>
            )}
          </div>
        )}
      </div>
    </li>
  );
}

/* ---------------------------------------------------------------- Apply form */

interface FormErrors { from?: string; to?: string; reason?: string }

function validate(from: string, to: string, reason: string): FormErrors {
  const e: FormErrors = {};
  if (!from) e.from = tr('Choose the first day of leave.');
  if (!to) e.to = tr('Choose the last day of leave.');
  else if (from && to < from) e.to = tr('The last day cannot be before the first day.');
  if (!reason.trim()) e.reason = tr('Please write the reason for leave.');
  else if (reason.trim().length > REASON_MAX) e.reason = tr('Keep the reason within {n} characters.', { n: REASON_MAX });
  return e;
}

function ApplyLeaveModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const f = useFamily();
  const T = useTerms();
  const qc = useQueryClient();
  const { push } = useToast();
  const [from, setFrom] = useState(() => localDateInput());
  const [to, setTo] = useState(() => localDateInput());
  const [reason, setReason] = useState('');
  const [tried, setTried] = useState(false);

  const errors = tried ? validate(from, to, reason) : {};
  const reset = () => {
    setFrom(localDateInput());
    setTo(localDateInput());
    setReason('');
    setTried(false);
  };

  const submit = useMutation({
    mutationFn: () =>
      apiRequest<FamilyLeave>('/leaves', {
        method: 'POST',
        body: JSON.stringify({
          ...(f.isParent && f.activeChild ? { studentId: f.activeChild.studentId } : {}),
          fromDate: from,
          toDate: to,
          reason: reason.trim(),
        }),
      }),
    onSuccess: () => {
      push('success', tr('Leave request sent. You can follow its status here.'));
      qc.invalidateQueries({ queryKey: ['family', 'leaves'] });
      reset();
      onClose();
    },
    onError: (e) => push('error', e),
  });

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    setTried(true);
    if (Object.keys(validate(from, to, reason)).length > 0) return;
    submit.mutate();
  };

  const validRange = from && to && to >= from;
  const len = reason.trim().length;

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={tr('Apply for leave')}
      subtitle={tr('The {teacher} will review your request. Approved leave is marked in attendance automatically.', { teacher: T.teacher })}
    >
      <form onSubmit={onSubmit} noValidate className="space-y-4">
        {f.isParent && f.activeChild && (
          <div className="flex items-center gap-3 rounded-xl border border-line bg-surface-2 p-2.5">
            <Avatar name={f.activeChild.fullName} size="md" tone="emerald" />
            <div className="min-w-0">
              <p className="text-[11px] font-medium text-slate-500 dark:text-slate-400">{tr('Leave for')}</p>
              <p className="truncate text-[13.5px] font-semibold text-slate-900 dark:text-white">{f.activeChild.fullName}</p>
              {classLine(T, f.activeChild.classRoomName, f.activeChild.sectionName) && (
                <p className="truncate text-xs text-slate-500 dark:text-slate-400">{classLine(T, f.activeChild.classRoomName, f.activeChild.sectionName)}</p>
              )}
            </div>
          </div>
        )}

        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label={tr('First day')} error={errors.from}>
            <Input
              type="date"
              value={from}
              onChange={(e) => {
                setFrom(e.target.value);
                if (e.target.value && (!to || to < e.target.value)) setTo(e.target.value);
              }}
              aria-invalid={Boolean(errors.from)}
              required
            />
          </Field>
          <Field label={tr('Last day')} error={errors.to}>
            <Input type="date" value={to} min={from || undefined} onChange={(e) => setTo(e.target.value)} aria-invalid={Boolean(errors.to)} required />
          </Field>
        </div>
        {validRange && (
          <p className="-mt-1 text-xs font-medium text-slate-500 dark:text-slate-400">{tr('Total: {days}', { days: daysText(inclusiveDays(from, to)) })}</p>
        )}

        <Field label={tr('Reason')} error={errors.reason}>
          <textarea
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            rows={4}
            maxLength={REASON_MAX}
            placeholder={tr('For example: fever, family function, travel')}
            aria-invalid={Boolean(errors.reason)}
            className={`${inputClass} resize-y`}
          />
        </Field>
        <p className={`-mt-2 text-right text-[11px] tabular-nums ${len >= REASON_MAX ? 'text-rose-600 dark:text-rose-400' : 'text-slate-400'}`}>
          {len}/{REASON_MAX}
        </p>

        <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
          <Button type="button" variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button type="submit" loading={submit.isPending}>{tr('Send request')}</Button>
        </div>
      </form>
    </Modal>
  );
}
