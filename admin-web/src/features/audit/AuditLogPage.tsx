import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ChevronLeft, ChevronRight, Eye, History, Search } from 'lucide-react';
import { Avatar, Badge, Button, Card, EmptyState, ErrorState, IconButton, Input, Modal, PageHeader, Spinner, type BadgeTone } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { fmtDateTime } from '../../lib/format';
import { tr } from '../../lib/i18n';
import type { AuditLogItem, PagedResult } from '../../types/api';

/** English labels for known action codes — translated at render time in humanizeAction(). */
const ACTION_LABEL: Record<string, string> = {
  AUTH_LOGIN: 'Signed in',
  AUTH_LOGOUT: 'Signed out',
  AUTH_LOGOUT_ALL: 'Signed out everywhere',
  AUTH_PASSWORD_CHANGED: 'Password changed',
  AUTH_PASSWORD_RESET_REQUESTED: 'Password reset requested',
  AUTH_PASSWORD_RESET_COMPLETED: 'Password reset',
  AUTH_REFRESH_REUSE_DETECTED: 'Suspicious sign-in blocked',
  SYSTEM_SEEDED: 'Demo data loaded',
};

/** "STUDY_MATERIAL_ADDED" → "Study material added" */
function humanizeAction(action: string) {
  if (ACTION_LABEL[action]) return tr(ACTION_LABEL[action]);
  const s = action.replace(/[._]+/g, ' ').trim().toLowerCase();
  return s.charAt(0).toUpperCase() + s.slice(1);
}

/** "StudyMaterial" → "Study material" */
function humanizeEntity(entity: string) {
  const s = entity.replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase();
  return s.charAt(0).toUpperCase() + s.slice(1);
}

function actionTone(action: string): BadgeTone {
  const a = action.toUpperCase();
  if (/DELET|REMOV|REJECT|REVERS|FAIL|LOCK|REUSE/.test(a)) return 'danger';
  if (/CREAT|ADD|APPROV|PUBLISH|SEED/.test(a)) return 'success';
  if (/LOGIN|LOGOUT|PASSWORD|AUTH|TOKEN/.test(a)) return 'brand';
  if (/PAY|FEE|REFUND|INVOICE|DISCOUNT/.test(a)) return 'warning';
  if (/UPDAT|EDIT|CHANG/.test(a)) return 'info';
  return 'neutral';
}

function prettyJson(json: string) {
  try { return JSON.stringify(JSON.parse(json), null, 2); } catch { return json; }
}

export function AuditLogPage() {
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [detail, setDetail] = useState<AuditLogItem | null>(null);

  const q = useQuery({
    queryKey: ['audit-logs', search, page],
    queryFn: () => {
      const p = new URLSearchParams({ page: String(page), pageSize: '20' });
      if (search.trim()) p.set('search', search.trim());
      return apiRequest<PagedResult<AuditLogItem>>(`/system/audit-logs?${p}`);
    },
  });

  const totalPages = Math.max(1, q.data?.totalPages ?? 1);

  return (
    <div>
      <PageHeader
        title={tr('Audit Log')}
        subtitle={tr('A permanent record of who changed what — sign-ins, academic records and money.')}
      />

      <Card className="overflow-hidden">
        <div className="flex flex-col gap-2.5 border-b border-line p-3 @3xl:flex-row @3xl:items-center">
          <div className="relative min-w-0 flex-1 @3xl:max-w-sm">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
            <Input value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} placeholder={tr('Search action, record type or person')} className="pl-9" />
          </div>
          {q.data && (
            <span className="shrink-0 text-xs font-medium tabular-nums text-slate-500 @3xl:ml-auto dark:text-slate-400">
              {q.data.totalCount === 1
                ? tr('{n} event', { n: q.data.totalCount.toLocaleString('en-IN') })
                : tr('{n} events', { n: q.data.totalCount.toLocaleString('en-IN') })}
            </span>
          )}
        </div>

        {q.isLoading ? <Spinner /> : q.isError ? (
          <div className="p-4"><ErrorState message={q.error.message} onRetry={() => q.refetch()} /></div>
        ) : (q.data?.items.length ?? 0) === 0 ? (
          <div className="p-6">
            <EmptyState icon={<History className="h-5 w-5" />} title={tr('No events found')} description={search ? tr('Try a different search.') : tr('Activity will appear here as people use ClassDesk.')} />
          </div>
        ) : (
          <>
            {/* Each page of results fades in quietly — no row-by-row motion on this long table. */}
            <div className="cd-fade overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="border-b border-line bg-surface-2 text-xs text-slate-500 dark:text-slate-400">
                  <tr>
                    <th className="px-4 py-2.5 font-semibold">{tr('When')}</th>
                    <th className="px-4 py-2.5 font-semibold">{tr('Who')}</th>
                    <th className="px-4 py-2.5 font-semibold">{tr('Action')}</th>
                    <th className="px-4 py-2.5 font-semibold">{tr('Record')}</th>
                    <th className="px-4 py-2.5 text-right font-semibold"><span className="sr-only">{tr('Details')}</span></th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-line text-[13px]">
                  {q.data!.items.map((a) => (
                    <tr key={a.id} className="group transition-colors hover:bg-surface-2">
                      <td className="whitespace-nowrap px-4 py-3 text-xs text-slate-500 dark:text-slate-400">{fmtDateTime(a.occurredAtUtc)}</td>
                      <td className="px-4 py-3">
                        <div className="flex items-center gap-2.5">
                          <Avatar name={a.actorName || tr('System')} size="xs" />
                          <span className="font-semibold text-slate-900 dark:text-white">{a.actorName || tr('System')}</span>
                        </div>
                      </td>
                      <td className="px-4 py-3"><Badge tone={actionTone(a.action)} dot>{humanizeAction(a.action)}</Badge></td>
                      <td className="px-4 py-3 text-slate-600 dark:text-slate-300">{humanizeEntity(a.entityType)}</td>
                      <td className="px-4 py-3 text-right">
                        <IconButton label={tr('View details')} onClick={() => setDetail(a)} className="opacity-60 group-hover:opacity-100">
                          <Eye className="h-4 w-4" />
                        </IconButton>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="flex items-center justify-between border-t border-line px-4 py-2.5 text-xs text-slate-500 dark:text-slate-400">
              <span className="tabular-nums">{tr('Page {page} of {total}', { page: q.data?.page ?? 1, total: totalPages })}</span>
              <div className="flex gap-1.5">
                <Button size="sm" variant="secondary" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                  <ChevronLeft className="h-4 w-4" /> {tr('Previous')}
                </Button>
                <Button size="sm" variant="secondary" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>
                  {tr('Next')} <ChevronRight className="h-4 w-4" />
                </Button>
              </div>
            </div>
          </>
        )}
      </Card>

      <Modal open={Boolean(detail)} onClose={() => setDetail(null)} title={tr('Event details')} subtitle={detail ? fmtDateTime(detail.occurredAtUtc) : undefined} maxWidth="max-w-xl">
        {detail && (
          <div className="space-y-4">
            <dl className="grid grid-cols-2 gap-x-4 gap-y-3 rounded-xl border border-line bg-surface-2 p-4 text-xs">
              <div>
                <dt className="text-slate-500 dark:text-slate-400">{tr('Action')}</dt>
                <dd className="mt-1"><Badge tone={actionTone(detail.action)} dot>{humanizeAction(detail.action)}</Badge></dd>
              </div>
              <div>
                <dt className="text-slate-500 dark:text-slate-400">{tr('By')}</dt>
                <dd className="mt-1 font-semibold text-slate-900 dark:text-white">{detail.actorName || tr('System')}</dd>
              </div>
              <div>
                <dt className="text-slate-500 dark:text-slate-400">{tr('Record')}</dt>
                <dd className="mt-1 font-medium text-slate-800 dark:text-slate-100">{humanizeEntity(detail.entityType)}</dd>
                <dd className="mt-0.5 break-all font-mono text-[10.5px] text-slate-400">{detail.entityId}</dd>
              </div>
              <div>
                <dt className="text-slate-500 dark:text-slate-400">{tr('Request reference')}</dt>
                <dd className="mt-1 break-all font-mono text-[10.5px] text-slate-500">{detail.correlationId ?? '—'}</dd>
              </div>
            </dl>
            {detail.oldValuesJson && (
              <div>
                <p className="mb-1.5 text-xs font-semibold text-slate-500 dark:text-slate-400">{tr('Before')}</p>
                <pre className="max-h-48 overflow-auto rounded-xl border border-rose-200/70 bg-rose-50/60 p-3 text-[11px] leading-relaxed text-rose-900 dark:border-rose-400/15 dark:bg-rose-500/[0.06] dark:text-rose-200">{prettyJson(detail.oldValuesJson)}</pre>
              </div>
            )}
            {detail.newValuesJson && (
              <div>
                <p className="mb-1.5 text-xs font-semibold text-slate-500 dark:text-slate-400">{tr('After')}</p>
                <pre className="max-h-48 overflow-auto rounded-xl border border-emerald-200/70 bg-emerald-50/60 p-3 text-[11px] leading-relaxed text-emerald-900 dark:border-emerald-400/15 dark:bg-emerald-500/[0.06] dark:text-emerald-200">{prettyJson(detail.newValuesJson)}</pre>
              </div>
            )}
          </div>
        )}
      </Modal>
    </div>
  );
}
