import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Check, CalendarCheck2, X } from 'lucide-react';
import { useAuth, useToast } from '../../app/providers';
import { Avatar, Badge, Button, Card, EmptyState, PageHeader, Select, Spinner, type BadgeTone } from '../../components/ui';
import { apiRequest, ApiClientError } from '../../lib/api';
import { fmtDate } from '../../lib/format';
import { tr } from '../../lib/i18n';
import type { LeaveRequestItem } from '../../types/api';

export function LeavesPage() {
  const { isAdmin, isTeacher } = useAuth();
  const { push } = useToast();
  const qc = useQueryClient();
  const canReview = isAdmin || isTeacher;
  const [statusFilter, setStatusFilter] = useState('');
  // The request that was just reviewed gets a soft green/red tint for a moment.
  const [flash, setFlash] = useState<{ id: string; approve: boolean } | null>(null);

  useEffect(() => {
    if (!flash) return;
    const t = window.setTimeout(() => setFlash(null), 2200);
    return () => window.clearTimeout(t);
  }, [flash]);

  const leavesQ = useQuery({
    queryKey: ['leaves', statusFilter],
    queryFn: () => apiRequest<LeaveRequestItem[]>(`/leaves${statusFilter ? `?status=${statusFilter}` : ''}`),
  });

  const review = useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) =>
      apiRequest(`/leaves/${id}/review`, { method: 'POST', body: JSON.stringify({ approve, reviewNote: approve ? 'Approved' : 'Rejected' }) }),
    onSuccess: (_, vars) => {
      qc.invalidateQueries({ queryKey: ['leaves'] });
      qc.invalidateQueries({ queryKey: ['attendance-session'] });
      setFlash({ id: vars.id, approve: vars.approve });
      push('success', vars.approve ? tr('Leave approved — attendance marked as leave.') : tr('Leave request rejected.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const pendingCount = (leavesQ.data ?? []).filter((l) => l.status === 'Pending').length;

  return (
    <div>
      <PageHeader
        title={tr('Leave Requests')}
        subtitle={tr('Approving a request marks the student as on leave in attendance automatically.')}
        actions={
          <Select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} aria-label={tr('Status')}>
            <option value="">{tr('All requests')}</option>
            <option value="Pending">{tr('Pending')}</option>
            <option value="Approved">{tr('Approved')}</option>
            <option value="Rejected">{tr('Rejected')}</option>
          </Select>
        }
      />

      {leavesQ.isLoading ? <Spinner /> : (leavesQ.data?.length ?? 0) === 0 ? (
        <EmptyState icon={<CalendarCheck2 className="h-5 w-5" />} title={tr('No leave requests')} description={tr('Requests from students and parents will appear here for approval.')} />
      ) : (
        <Card className="overflow-hidden">
          {!statusFilter && pendingCount > 0 && (
            <div className="flex items-center gap-2 border-b border-line bg-amber-50/60 px-5 py-2.5 text-xs font-medium text-amber-800 dark:bg-amber-500/[0.07] dark:text-amber-300">
              <span className="h-1.5 w-1.5 rounded-full bg-amber-500" />
              {pendingCount === 1
                ? tr('{n} request waiting for review', { n: pendingCount })
                : tr('{n} requests waiting for review', { n: pendingCount })}
            </div>
          )}
          <ul className="cd-stagger divide-y divide-line">
            {leavesQ.data!.map((l) => {
              const days = Math.round((new Date(l.toDate).getTime() - new Date(l.fromDate).getTime()) / 86_400_000) + 1;
              const flashed = flash?.id === l.id;
              const tint = flashed ? (flash.approve ? 'bg-emerald-50/70 dark:bg-emerald-500/[0.07]' : 'bg-rose-50/60 dark:bg-rose-500/[0.06]') : '';
              return (
                <li key={l.id} className={`flex flex-col gap-3 px-5 py-4 transition-colors duration-300 @2xl:flex-row @2xl:items-center @2xl:gap-5 ${tint}`}>
                  <div className="flex min-w-0 flex-1 items-start gap-3.5">
                    <Avatar name={l.studentName} size="md" />
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                        <span className="text-sm font-semibold text-slate-900 dark:text-white">{l.studentName}</span>
                        <span className="text-xs text-slate-500">{l.classRoomName} {l.sectionName}</span>
                        {/* Re-keyed on status so the new status pops in right after a review */}
                        <Badge key={l.status} tone={LEAVE_TONE[l.status] ?? 'neutral'} dot className={flashed ? 'cd-pop' : ''}>{leaveStatusLabel(l.status)}</Badge>
                      </div>
                      <div className="mt-1 flex flex-wrap items-center gap-x-2 text-xs">
                        <span className="font-semibold tabular-nums text-slate-700 dark:text-slate-200">
                          {fmtDate(l.fromDate)}{l.toDate !== l.fromDate ? ` – ${fmtDate(l.toDate)}` : ''}
                        </span>
                        <span className="text-slate-400">· {days === 1 ? tr('{n} day', { n: days }) : tr('{n} days', { n: days })}</span>
                      </div>
                      <p className="mt-1.5 text-[13px] leading-relaxed text-slate-600 dark:text-slate-300">{l.reason}</p>
                      <p className="mt-1 text-xs text-slate-400">
                        {tr('Requested by {name}', { name: l.requestedByName })}{l.reviewedByName ? ` · ${tr('reviewed by {name}', { name: l.reviewedByName })}` : ''}
                      </p>
                    </div>
                  </div>

                  {canReview && l.status === 'Pending' && (
                    <div className="flex shrink-0 gap-2 pl-[3.125rem] @2xl:pl-0">
                      <Button size="sm" variant="secondary" loading={review.isPending && review.variables?.id === l.id && !review.variables.approve} onClick={() => review.mutate({ id: l.id, approve: false })}>
                        <X className="h-3.5 w-3.5" /> {tr('Reject')}
                      </Button>
                      <Button size="sm" loading={review.isPending && review.variables?.id === l.id && review.variables.approve} onClick={() => review.mutate({ id: l.id, approve: true })}>
                        <Check className="h-3.5 w-3.5" /> {tr('Approve')}
                      </Button>
                    </div>
                  )}
                </li>
              );
            })}
          </ul>
        </Card>
      )}
    </div>
  );
}

const LEAVE_TONE: Record<string, BadgeTone> = { Pending: 'warning', Approved: 'success', Rejected: 'danger' };

/** Translated leave status (the API value stays English). Call at render time. */
function leaveStatusLabel(status: string): string {
  switch (status) {
    case 'Pending': return tr('Pending');
    case 'Approved': return tr('Approved');
    case 'Rejected': return tr('Rejected');
    case 'Cancelled': return tr('Cancelled');
    default: return status;
  }
}
