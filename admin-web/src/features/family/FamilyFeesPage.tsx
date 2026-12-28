/**
 * Fees for students (`GET /fees/my-fees`) and parents (`GET /parent/children/{id}/fees`): totals, invoices
 * with line items, and payment history with receipt PDFs. There is no online payment here — families pay
 * at the office or in the ClassDesk app.
 */
import { AlertTriangle, CalendarClock, Download, FileText, Receipt, Wallet } from 'lucide-react';
import { useTerms } from '../../app/providers';
import { Badge, Card, CardHeader, EmptyState, ErrorState, PageHeader, Spinner, StatCard, type BadgeTone } from '../../components/ui';
import { fmtDate, fmtMoney } from '../../lib/format';
import { tr } from '../../lib/i18n';
import { delayStyle, Stagger } from '../../lib/motion';
import { NoChildLinked, useChildSwitch, useFamily, useFamilyQuery } from './family';
import { DownloadButton, friendlyError, InlineNote, useFileDownload } from './recordsShared';
import type { FeeInvoice, FeeLedger, FeePayment } from './recordsTypes';

/** Invoice status from the API → badge. Call at render time. */
function invoiceStatus(inv: FeeInvoice): { label: string; tone: BadgeTone } {
  switch (inv.status) {
    case 'Paid': return { label: tr('Paid'), tone: 'success' };
    case 'Partial': return inv.daysOverdue > 0 ? { label: tr('Overdue'), tone: 'danger' } : { label: tr('Partly paid'), tone: 'warning' };
    case 'Unpaid': return inv.daysOverdue > 0 ? { label: tr('Overdue'), tone: 'danger' } : { label: tr('Unpaid'), tone: 'warning' };
    case 'Overdue': return { label: tr('Overdue'), tone: 'danger' };
    case 'Cancelled': return { label: tr('Cancelled'), tone: 'neutral' };
    default: return { label: inv.status, tone: 'neutral' };
  }
}

/** Payment mode from the API → label. Call at render time. */
function paymentModeLabel(mode: string): string {
  switch (mode) {
    case 'Razorpay': return tr('Online');
    case 'Cash': return tr('Cash');
    case 'Cheque': return tr('Cheque');
    case 'BankTransfer': return tr('Bank transfer');
    case 'Upi': return 'UPI';
    default: return mode;
  }
}

/** Unpaid invoices first (earliest due first), then settled ones (latest first). */
function sortInvoices(list: FeeInvoice[]): FeeInvoice[] {
  const open = list.filter((i) => i.dueMinor > 0 && i.status !== 'Cancelled').sort((a, b) => a.dueDate.localeCompare(b.dueDate));
  const rest = list.filter((i) => !(i.dueMinor > 0 && i.status !== 'Cancelled')).sort((a, b) => b.dueDate.localeCompare(a.dueDate));
  return [...open, ...rest];
}

export function FamilyFeesPage() {
  const T = useTerms();
  const family = useFamily();
  const feesQ = useFamilyQuery<FeeLedger>('fees', '/fees/my-fees', (id) => `/parent/children/${id}/fees`);
  const sw = useChildSwitch(feesQ);
  const { download, busyKey, doneKey } = useFileDownload();

  if (family.noChild) return <NoChildLinked />;

  const childName = family.activeChild?.fullName ?? '';
  const header = (
    <PageHeader
      title={tr('Fees')}
      subtitle={
        family.isParent
          ? tr("{name}'s fee invoices, payments and receipts for this {academicYear}.", { name: childName, academicYear: T.academicYear })
          : tr('Your fee invoices, payments and receipts for this {academicYear}.', { academicYear: T.academicYear })
      }
    />
  );

  if (feesQ.isPending) return <>{header}<Spinner /></>;
  if (feesQ.isError) return <>{header}<ErrorState message={friendlyError(feesQ.error)} onRetry={() => feesQ.refetch()} /></>;

  const ledger = feesQ.data;
  const invoices = sortInvoices(ledger.invoices);
  // Only completed payments (and later reversals) — abandoned or failed online attempts are not payments.
  const payments = ledger.payments.filter((p) => p.status === 'Succeeded' || p.status === 'Reversed');

  if (invoices.length === 0 && payments.length === 0) {
    return (
      <>
        {header}
        <EmptyState
          icon={<Receipt className="h-5 w-5" />}
          title={tr('No fees yet')}
          description={tr('Fee invoices and receipts will appear here once the {institute} issues them.', { institute: T.institute })}
        />
      </>
    );
  }

  const paidPct = ledger.totalExpectedMinor > 0 ? Math.round((ledger.totalPaidMinor / ledger.totalExpectedMinor) * 100) : 0;
  const open = invoices.filter((i) => i.dueMinor > 0 && i.status !== 'Cancelled');
  const openCount = open.length;
  // Invoices are sorted by due date, so the first not-yet-late one is the next date to remember.
  const upcoming = open.find((i) => i.daysOverdue <= 0);
  const oldestLate = open.find((i) => i.daysOverdue > 0);
  const balanceCaption =
    ledger.totalPendingMinor <= 0
      ? tr('Nothing to pay')
      : upcoming
        ? tr('Next due {date}', { date: fmtDate(upcoming.dueDate) })
        : oldestLate
          ? tr('Was due {date}', { date: fmtDate(oldestLate.dueDate) })
          : ledger.nextDueDate
            ? tr('Next due {date}', { date: fmtDate(ledger.nextDueDate) })
            : undefined;

  return (
    // Keyed by the child shown, so switching child brings the page in again with that child's fees.
    <div key={sw.key} className={sw.className} aria-busy={sw.busy || undefined}>
      {header}

      {ledger.totalPendingMinor > 0 ? (
        <InlineNote tone={ledger.totalOverdueMinor > 0 ? 'warning' : 'info'} className="mb-4">
          {tr('To pay, visit the {institute} office or use the ClassDesk app.', { institute: T.institute })}
        </InlineNote>
      ) : (
        <InlineNote tone="success" className="mb-4">
          {tr('All fees are paid. Nothing is due right now.')}
        </InlineNote>
      )}

      <Stagger className="mb-6 grid grid-cols-2 gap-3 @3xl:grid-cols-4 @3xl:gap-4">
        <StatCard
          label={tr('Total fees')}
          value={fmtMoney(ledger.totalExpectedMinor)}
          icon={<Receipt className="h-4 w-4" />}
          tone="brand"
          caption={ledger.invoices.length === 1 ? tr('{n} invoice', { n: ledger.invoices.length }) : tr('{n} invoices', { n: ledger.invoices.length })}
        />
        <StatCard
          label={tr('Paid')}
          value={fmtMoney(ledger.totalPaidMinor)}
          icon={<Wallet className="h-4 w-4" />}
          tone="emerald"
          progress={paidPct}
          caption={
            ledger.advanceCreditMinor > 0
              ? tr('{amount} extra paid in advance', { amount: fmtMoney(ledger.advanceCreditMinor) })
              : tr('{pct}% of total fees', { pct: paidPct })
          }
          captionTone={ledger.totalPaidMinor > 0 ? 'positive' : 'neutral'}
        />
        <StatCard
          label={tr('Balance due')}
          value={fmtMoney(ledger.totalPendingMinor)}
          icon={<CalendarClock className="h-4 w-4" />}
          tone={ledger.totalPendingMinor > 0 ? 'amber' : 'slate'}
          caption={balanceCaption}
          captionTone={ledger.totalPendingMinor <= 0 ? 'positive' : upcoming ? 'warning' : 'negative'}
        />
        <StatCard
          label={tr('Overdue')}
          value={fmtMoney(ledger.totalOverdueMinor)}
          icon={<AlertTriangle className="h-4 w-4" />}
          tone={ledger.totalOverdueMinor > 0 ? 'rose' : 'slate'}
          caption={ledger.totalOverdueMinor > 0 ? tr('Past the due date') : tr('Nothing overdue')}
          captionTone={ledger.totalOverdueMinor > 0 ? 'negative' : 'positive'}
        />
      </Stagger>

      <div className="grid grid-cols-1 items-start gap-4 @4xl:grid-cols-5">
        <Card className="overflow-hidden @4xl:col-span-3">
          <div className="px-5 pt-5">
            <CardHeader
              title={tr('Invoices')}
              subtitle={openCount > 0 ? tr('Unpaid invoices are shown first') : tr('Every fee invoice for this {academicYear}', { academicYear: T.academicYear })}
              icon={<FileText className="h-4 w-4" />}
            />
          </div>
          {invoices.length === 0 ? (
            <p className="mx-5 mb-5 rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No invoices yet.')}</p>
          ) : (
            <ul className="cd-stagger divide-y divide-line border-t border-line">
              {invoices.map((inv, i) => (
                <InvoiceRow key={inv.id} invoice={inv} index={i} />
              ))}
            </ul>
          )}
        </Card>

        <Card className="overflow-hidden @4xl:col-span-2">
          <div className="px-5 pt-5">
            <CardHeader title={tr('Payment history')} subtitle={tr('Download a receipt for any payment')} icon={<Wallet className="h-4 w-4" />} />
          </div>
          {payments.length === 0 ? (
            <p className="mx-5 mb-5 rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No payments yet.')}</p>
          ) : (
            <ul className="cd-stagger divide-y divide-line border-t border-line">
              {payments.map((p) => (
                <PaymentRow
                  key={p.id}
                  payment={p}
                  downloading={busyKey === p.id}
                  downloaded={doneKey === p.id}
                  onDownload={() =>
                    download(p.id, `/fees/receipts/${p.id}/pdf`, `receipt-${p.receiptNumber ?? p.id.slice(0, 8)}.pdf`, {
                      notFound: tr('This receipt is not available.'),
                    })
                  }
                />
              ))}
            </ul>
          )}
        </Card>
      </div>
    </div>
  );
}

function InvoiceRow({ invoice: inv, index }: { invoice: FeeInvoice; index: number }) {
  const st = invoiceStatus(inv);
  const cancelled = inv.status === 'Cancelled';
  // How much of this invoice is paid, as a thin bar that fills in (green when settled, red when late).
  const paidPct = inv.totalMinor > 0 ? Math.max(0, Math.min(100, (inv.paidMinor / inv.totalMinor) * 100)) : 0;
  const paidBar = inv.dueMinor <= 0 ? 'bg-emerald-500' : inv.daysOverdue > 0 ? 'bg-rose-500' : 'bg-amber-500';
  const summary: { label: string; value: string; cls?: string }[] = [];
  if (inv.discountMinor > 0 || inv.lateFeeMinor > 0) summary.push({ label: tr('Subtotal'), value: fmtMoney(inv.subtotalMinor) });
  if (inv.discountMinor > 0) summary.push({ label: tr('Discount'), value: `− ${fmtMoney(inv.discountMinor)}`, cls: 'text-emerald-700 dark:text-emerald-400' });
  if (inv.lateFeeMinor > 0) summary.push({ label: tr('Late fee'), value: fmtMoney(inv.lateFeeMinor), cls: 'text-rose-600 dark:text-rose-400' });

  return (
    <li className={`px-5 py-4 ${cancelled ? 'opacity-60' : ''}`}>
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-sm font-bold text-slate-900 dark:text-white">{inv.invoiceNumber}</span>
            <Badge tone={st.tone} dot>{st.label}</Badge>
          </div>
          <div className="mt-1 flex flex-wrap gap-x-3 gap-y-0.5 text-xs text-slate-500 dark:text-slate-400">
            <span>{tr('Issued {date}', { date: fmtDate(inv.issueDate) })}</span>
            <span className={inv.daysOverdue > 0 && inv.dueMinor > 0 ? 'font-semibold text-rose-600 dark:text-rose-400' : ''}>
              {tr('Due {date}', { date: fmtDate(inv.dueDate) })}
              {inv.daysOverdue > 0 && inv.dueMinor > 0 ? ` · ${tr('{n} days late', { n: inv.daysOverdue })}` : ''}
            </span>
          </div>
        </div>
        <div className="shrink-0 text-right">
          <div className="font-display text-[15px] font-extrabold tabular-nums text-slate-900 dark:text-white">{fmtMoney(inv.totalMinor)}</div>
          {!cancelled && (
            <div className={`text-xs font-medium tabular-nums ${inv.dueMinor > 0 ? 'text-amber-700 dark:text-amber-400' : 'text-emerald-700 dark:text-emerald-400'}`}>
              {inv.dueMinor > 0 ? tr('{amount} to pay', { amount: fmtMoney(inv.dueMinor) }) : tr('Fully paid')}
            </div>
          )}
        </div>
      </div>

      {!cancelled && inv.totalMinor > 0 && (
        <div
          className="mt-3 h-1 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]"
          role="progressbar"
          aria-label={tr('Paid')}
          aria-valuenow={Math.round(paidPct)}
          aria-valuemin={0}
          aria-valuemax={100}
        >
          <div className={`cd-bar-grow h-full rounded-full ${paidBar}`} style={delayStyle(260 + Math.min(index, 6) * 60, { width: `${paidPct}%` })} />
        </div>
      )}

      <div className="mt-3 rounded-xl border border-line bg-surface-2">
        <ul className="divide-y divide-line text-[13px]">
          {inv.items.map((item) => (
            <li key={item.id} className="flex items-start justify-between gap-3 px-3.5 py-2">
              <div className="min-w-0">
                <span className="text-slate-700 dark:text-slate-200">{item.description}</span>
                {item.itemType === 'LateFine' && <Badge tone="danger" className="ml-2 align-middle">{tr('Late fee')}</Badge>}
                {item.itemType === 'Adjustment' && <Badge className="ml-2 align-middle">{tr('Adjustment')}</Badge>}
                {item.discountMinor > 0 && (
                  <div className="text-xs text-emerald-700 dark:text-emerald-400">{tr('{amount} discount', { amount: fmtMoney(item.discountMinor) })}</div>
                )}
              </div>
              <span className="shrink-0 font-medium tabular-nums text-slate-800 dark:text-slate-100">{fmtMoney(item.amountMinor)}</span>
            </li>
          ))}
        </ul>
        <dl className="space-y-1 border-t border-line px-3.5 py-2.5 text-xs">
          {summary.map((r) => (
            <div key={r.label} className="flex justify-between gap-3">
              <dt className="text-slate-500 dark:text-slate-400">{r.label}</dt>
              <dd className={`tabular-nums ${r.cls ?? 'text-slate-700 dark:text-slate-200'}`}>{r.value}</dd>
            </div>
          ))}
          <div className="flex justify-between gap-3">
            <dt className="font-semibold text-slate-700 dark:text-slate-200">{tr('Total')}</dt>
            <dd className="font-semibold tabular-nums text-slate-900 dark:text-white">{fmtMoney(inv.totalMinor)}</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-slate-500 dark:text-slate-400">{tr('Paid')}</dt>
            <dd className="tabular-nums text-emerald-700 dark:text-emerald-400">{fmtMoney(inv.paidMinor)}</dd>
          </div>
          {!cancelled && (
            <div className="flex justify-between gap-3">
              <dt className="font-semibold text-slate-700 dark:text-slate-200">{tr('Balance due')}</dt>
              <dd className={`font-bold tabular-nums ${inv.dueMinor > 0 ? 'text-slate-900 dark:text-white' : 'text-slate-400'}`}>{fmtMoney(inv.dueMinor)}</dd>
            </div>
          )}
        </dl>
      </div>
    </li>
  );
}

function PaymentRow({
  payment: p, downloading, downloaded, onDownload,
}: { payment: FeePayment; downloading: boolean; downloaded: boolean; onDownload: () => void }) {
  const reversed = p.status === 'Reversed';
  return (
    <li className="flex items-center gap-3 px-5 py-3.5">
      <span
        className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${
          reversed ? 'bg-slate-100 text-slate-500 dark:bg-white/[0.06] dark:text-slate-400' : 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300'
        }`}
      >
        <Wallet className="h-4 w-4" />
      </span>
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
          <span className={`text-sm font-bold tabular-nums ${reversed ? 'text-slate-400 line-through' : 'text-slate-900 dark:text-white'}`}>{fmtMoney(p.amountMinor)}</span>
          <Badge>{paymentModeLabel(p.mode)}</Badge>
          {reversed && <Badge tone="danger">{tr('Reversed')}</Badge>}
        </div>
        <div className="mt-0.5 truncate text-xs text-slate-500 dark:text-slate-400">
          {fmtDate(p.paidAtUtc)}
          {p.receiptNumber ? ` · ${p.receiptNumber}` : ''}
        </div>
      </div>
      {p.status === 'Succeeded' && (
        <DownloadButton
          busy={downloading}
          done={downloaded}
          onClick={onDownload}
          icon={<Download className="h-3.5 w-3.5" />}
          title={tr('Download receipt')}
          ariaLabel={tr('Download receipt')}
        >
          {tr('Receipt')}
        </DownloadButton>
      )}
    </li>
  );
}
