import { Fragment, useEffect, useState, type FormEvent, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis,
} from 'recharts';
import {
  AlertTriangle, Bell, Check, Clock, CreditCard, Download, FileSpreadsheet, FileText, Plus, Receipt, Search, Wallet, X,
} from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import { axisTick, categoricalPalette, chartBarCursor, chartColors, chartMotion, ChartTooltip } from '../../components/charts';
import {
  Avatar, Badge, Button, Card, CardHeader, EmptyState, Field, IconButton, Input, Modal, PageHeader, Select, Spinner, StatCard, Tabs,
  type BadgeTone,
} from '../../components/ui';
import { apiRequest, ApiClientError, downloadFile } from '../../lib/api';
import { fmtDate } from '../../lib/format';
import { tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle } from '../../lib/motion';
import type {
  ClassRoom, DefaulterItem, DiscountItem, FeeHeadItem, FeeReport, FeeStructureItem, InvoiceItem,
  PagedResult, RefundItem, StudentFeeLedgerDto, StudentListItem,
} from '../../types/api';

const fmtInr = (minor: number) =>
  `₹${(minor / 100).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

/** Payment mode from the API → label in the current language. Call at render time. */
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

/** Invoice status from the API → badge label and tone. Call at render time. */
function invoiceStatus(status: string): { label: string; tone: BadgeTone } {
  switch (status) {
    case 'Paid': return { label: tr('Paid'), tone: 'success' };
    case 'Partial': return { label: tr('Partly paid'), tone: 'warning' };
    case 'Unpaid': return { label: tr('Unpaid'), tone: 'neutral' };
    case 'Overdue': return { label: tr('Overdue'), tone: 'danger' };
    case 'Cancelled': return { label: tr('Cancelled'), tone: 'neutral' };
    default: return { label: status, tone: 'neutral' };
  }
}

/** Payment status from the API → label. Call at render time. */
function paymentStatusLabel(status: string): string {
  switch (status) {
    case 'Pending': return tr('Pending');
    case 'Succeeded': return tr('Succeeded');
    case 'Failed': return tr('Failed');
    case 'Reversed': return tr('Reversed');
    default: return status;
  }
}

/** Puts React nodes (e.g. a bold number) into a translated sentence in place of its {placeholders}. */
function richText(text: string, nodes: Record<string, ReactNode>): ReactNode {
  return text.split(/(\{\w+\})/g).filter(Boolean).map((part, i) => {
    const key = /^\{(\w+)\}$/.exec(part)?.[1];
    return <Fragment key={i}>{key && key in nodes ? nodes[key] : part}</Fragment>;
  });
}

/** Shows paise only when the amount actually has them (₹12,000 vs ₹12,345.50) — for dense tables. */
const fmtInrTight = (minor: number) =>
  minor % 100 === 0 ? `₹${(minor / 100).toLocaleString('en-IN')}` : fmtInr(minor);

/** Whole rupees, no decimals — for headline numbers. */
const fmtInrShort = (minor: number) => `₹${Math.round(minor / 100).toLocaleString('en-IN')}`;
/** Compact Indian notation (k / L / Cr) — for chart axes. Takes rupees. */
const fmtRupeesCompact = (rupees: number) =>
  rupees >= 1_00_00_000 ? `₹${(rupees / 1_00_00_000).toFixed(1)}Cr`
    : rupees >= 1_00_000 ? `₹${(rupees / 1_00_000).toFixed(1)}L`
    : rupees >= 1000 ? `₹${(rupees / 1000).toFixed(0)}k`
    : `₹${Math.round(rupees)}`;

type Tab = 'overview' | 'invoices' | 'defaulters' | 'approvals' | 'setup';

export function FeesPage() {
  const { selectedYearId } = useAcademicYear();
  const [tab, setTab] = useState<Tab>('overview');
  const yearQs = selectedYearId ? `?academicYearId=${selectedYearId}` : '';
  return (
    <div>
      <PageHeader
        title={tr('Fees & Payments')}
        subtitle={tr('Invoices, online and counter payments, approvals, defaulters and collection reports.')}
      />

      <Tabs
        tabs={[
          { value: 'overview', label: tr('Overview') },
          { value: 'invoices', label: tr('Invoices & payments') },
          { value: 'defaulters', label: tr('Defaulters') },
          { value: 'approvals', label: tr('Approvals') },
          { value: 'setup', label: tr('Fee setup') },
        ]}
        value={tab}
        onChange={setTab}
        trailing={tab === 'overview' && (
          <>
            <Button size="sm" variant="secondary" onClick={() => downloadFile(`/fees/reports/export/excel${yearQs}`, 'classdesk-fee-report.xlsx')}>
              <FileSpreadsheet className="h-4 w-4" /> {tr('Excel')}
            </Button>
            <Button size="sm" variant="secondary" onClick={() => downloadFile(`/fees/reports/export/pdf${yearQs}`, 'classdesk-fee-report.pdf')}>
              <FileText className="h-4 w-4" /> PDF
            </Button>
          </>
        )}
      />

      {tab === 'overview' && <OverviewTab />}
      {tab === 'invoices' && <InvoicesTab />}
      {tab === 'defaulters' && <DefaultersTab />}
      {tab === 'approvals' && <ApprovalsTab />}
      {tab === 'setup' && <SetupTab />}
    </div>
  );
}

function OverviewTab() {
  const T = useTerms();
  const { selectedYearId } = useAcademicYear();
  const reportQ = useQuery({
    queryKey: ['fee-report', selectedYearId],
    queryFn: () => apiRequest<FeeReport>(`/fees/reports${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });

  if (reportQ.isLoading || !reportQ.data) return <Spinner />;
  const r = reportQ.data;
  const pct = (part: number) => (r.expectedMinor > 0 ? Math.round((part / r.expectedMinor) * 100) : 0);
  const monthly = r.monthlyCollections.map((m) => ({ month: m.month, amount: m.collectedMinor / 100 }));
  const modeTotal = r.byPaymentMode.reduce((sum, m) => sum + m.collectedMinor, 0);

  return (
    <div className="space-y-4">
      <div className="cd-stagger grid grid-cols-1 gap-4 @md:grid-cols-2 @3xl:grid-cols-4" style={{ ['--cd-step' as string]: '55ms' }}>
        <StatCard label={tr('Total billed')} value={fmtInrShort(r.expectedMinor)} icon={<Receipt className="h-4 w-4" />} tone="brand" caption={tr('All invoices this year')} />
        <StatCard
          label={tr('Collected')}
          value={fmtInrShort(r.collectedMinor)}
          icon={<Wallet className="h-4 w-4" />}
          tone="emerald"
          progress={pct(r.collectedMinor)}
          caption={tr('{pct}% of billed', { pct: pct(r.collectedMinor) })}
          captionTone="positive"
        />
        <StatCard
          label={tr('Pending')}
          value={fmtInrShort(r.pendingMinor)}
          icon={<Clock className="h-4 w-4" />}
          tone="amber"
          caption={tr('{pct}% still to collect', { pct: pct(r.pendingMinor) })}
        />
        <StatCard
          label={tr('Overdue')}
          value={fmtInrShort(r.overdueMinor)}
          icon={<AlertTriangle className="h-4 w-4" />}
          tone="rose"
          caption={r.overdueMinor > 0 ? tr('Past the due date') : tr('Nothing overdue')}
          captionTone={r.overdueMinor > 0 ? 'negative' : 'positive'}
        />
      </div>

      <div className="grid grid-cols-1 gap-4 @3xl:grid-cols-3">
        <Card className="p-5 @3xl:col-span-2">
          <CardHeader title={tr('Monthly collections')} subtitle={tr('Amount received each month')} />
          <div className="h-64">
            {monthly.length === 0 ? (
              <ChartEmpty text={tr('No payments recorded yet.')} />
            ) : (
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={monthly} margin={{ top: 8, right: 8, left: -6, bottom: 0 }}>
                  <defs>
                    <linearGradient id="cdFeeBarGrad" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor={chartColors.brand} />
                      <stop offset="100%" stopColor={chartColors.brandDeep} stopOpacity={0.85} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="4 4" stroke={chartColors.grid} vertical={false} />
                  <XAxis dataKey="month" tick={axisTick} axisLine={false} tickLine={false} />
                  <YAxis tick={axisTick} axisLine={false} tickLine={false} tickFormatter={(v: number) => fmtRupeesCompact(v)} width={56} />
                  <Tooltip
                    content={<ChartTooltip valueFormatter={(v) => `₹${v.toLocaleString('en-IN')}`} />}
                    cursor={chartBarCursor}
                  />
                  <Bar dataKey="amount" name={tr('Collected')} fill="url(#cdFeeBarGrad)" radius={[7, 7, 2, 2]} maxBarSize={44} {...chartMotion(120)} />
                </BarChart>
              </ResponsiveContainer>
            )}
          </div>
        </Card>

        <Card className="@container p-5">
          <CardHeader title={tr('Payment modes')} subtitle={tr('Share of collections')} />
          {r.byPaymentMode.length === 0 ? (
            <div className="h-64"><ChartEmpty text={tr('No payments yet.')} /></div>
          ) : (
            <div className="flex flex-col gap-4 @md:flex-row @md:items-center @md:gap-8">
              <div className="relative h-44 @md:w-56 @md:shrink-0">
                <ResponsiveContainer width="100%" height="100%">
                  <PieChart>
                    <Pie
                      data={r.byPaymentMode.map((m) => ({ name: paymentModeLabel(m.mode), value: m.collectedMinor / 100 }))}
                      dataKey="value"
                      nameKey="name"
                      innerRadius={58}
                      outerRadius={80}
                      paddingAngle={2}
                      cornerRadius={5}
                      stroke="none"
                      {...chartMotion(120)}
                    >
                      {r.byPaymentMode.map((_, i) => <Cell key={i} fill={categoricalPalette[i % categoricalPalette.length]} />)}
                    </Pie>
                    <Tooltip content={<ChartTooltip valueFormatter={(v) => `₹${v.toLocaleString('en-IN')}`} />} />
                  </PieChart>
                </ResponsiveContainer>
                <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center">
                  <span className="text-[10.5px] font-medium uppercase tracking-[0.08em] text-slate-400">{tr('Total')}</span>
                  <span className="font-display text-lg font-extrabold tabular-nums text-slate-900 dark:text-white">
                    <AnimatedNumber value={modeTotal / 100} format={fmtRupeesCompact} />
                  </span>
                </div>
              </div>
              <ul className="cd-stagger min-w-0 flex-1 space-y-2.5">
                {r.byPaymentMode.map((m, i) => (
                  <li key={m.mode} className="flex items-center gap-2.5 text-xs">
                    <span className="h-2.5 w-2.5 shrink-0 rounded-[3px]" style={{ background: categoricalPalette[i % categoricalPalette.length] }} />
                    <span className="flex-1 truncate font-medium text-slate-700 dark:text-slate-300">{paymentModeLabel(m.mode)}</span>
                    <span className="w-10 text-right font-semibold tabular-nums text-slate-900 dark:text-white">
                      {modeTotal > 0 ? Math.round((m.collectedMinor / modeTotal) * 100) : 0}%
                    </span>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </Card>
      </div>

      <Card className="overflow-hidden">
        <div className="px-5 pt-5">
          <CardHeader title={tr('Dues by {cls}', { cls: T.cls })} subtitle={tr('Billed, collected and pending per {cls}', { cls: T.cls })} />
        </div>
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="border-y border-line bg-surface-2 text-xs text-slate-500 dark:text-slate-400">
              <tr>
                <th className="px-5 py-2.5 font-semibold">{T.Cls}</th>
                <th className="px-4 py-2.5 text-right font-semibold">{tr('Billed')}</th>
                <th className="px-4 py-2.5 text-right font-semibold">{tr('Collected')}</th>
                <th className="px-4 py-2.5 text-right font-semibold">{tr('Pending')}</th>
                <th className="w-[28%] px-5 py-2.5 font-semibold">{tr('Collection rate')}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {r.byClass.map((c, i) => {
                const rate = c.expectedMinor > 0 ? Math.round((c.collectedMinor / c.expectedMinor) * 100) : 0;
                return (
                  <tr key={c.classRoomName} className="transition-colors hover:bg-surface-2">
                    <td className="px-5 py-3 font-semibold text-slate-900 dark:text-white">{c.classRoomName}</td>
                    <td className="px-4 py-3 text-right text-slate-600 dark:text-slate-300">{fmtInr(c.expectedMinor)}</td>
                    <td className="px-4 py-3 text-right text-emerald-700 dark:text-emerald-400">{fmtInr(c.collectedMinor)}</td>
                    <td className={`px-4 py-3 text-right ${c.pendingMinor > 0 ? 'text-rose-600 dark:text-rose-400' : 'text-slate-400'}`}>{fmtInr(c.pendingMinor)}</td>
                    <td className="px-5 py-3">
                      <div className="flex items-center gap-3">
                        <div className="h-1.5 flex-1 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                          <div
                            className={`cd-bar-grow h-full rounded-full ${rate >= 80 ? 'bg-emerald-500' : rate >= 50 ? 'bg-amber-500' : 'bg-rose-500'}`}
                            style={delayStyle(200 + Math.min(i, 8) * 40, { width: `${Math.min(100, rate)}%` })}
                          />
                        </div>
                        <span className="w-9 text-right text-xs font-semibold tabular-nums text-slate-700 dark:text-slate-200">{rate}%</span>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </Card>
    </div>
  );
}

function ChartEmpty({ text }: { text: string }) {
  return (
    <div className="flex h-full items-center justify-center rounded-xl border border-dashed border-line text-xs text-slate-400">
      {text}
    </div>
  );
}

function InvoicesTab() {
  const T = useTerms();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [payOpen, setPayOpen] = useState<InvoiceItem | null>(null);
  const [ledgerStudentId, setLedgerStudentId] = useState<string | null>(null);
  const [genOpen, setGenOpen] = useState(false);
  // The invoice that was just paid glows green for a moment so the change is easy to spot.
  const [paidId, setPaidId] = useState<string | null>(null);

  useEffect(() => {
    if (!paidId) return;
    const t = window.setTimeout(() => setPaidId(null), 2200);
    return () => window.clearTimeout(t);
  }, [paidId]);

  const classesQ = useQuery({ queryKey: ['classes', selectedYearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const invQ = useQuery({
    queryKey: ['invoices', selectedYearId, search, status],
    queryFn: () => {
      const p = new URLSearchParams();
      if (selectedYearId) p.set('academicYearId', selectedYearId);
      if (search.trim()) p.set('search', search.trim());
      if (status) p.set('status', status);
      return apiRequest<InvoiceItem[]>(`/fees/invoices?${p}`);
    },
  });

  const [genClassId, setGenClassId] = useState('');
  const generate = useMutation({
    mutationFn: () => apiRequest<{ generatedCount: number; skippedCount: number }>('/fees/invoices/generate', {
      method: 'POST',
      body: JSON.stringify({ academicYearId: selectedYearId, classRoomId: genClassId || classesQ.data?.[0]?.id }),
    }),
    onSuccess: (res) => {
      qc.invalidateQueries({ queryKey: ['invoices'] });
      qc.invalidateQueries({ queryKey: ['fee-report'] });
      push('success', tr('Generated {generated} invoice(s), skipped {skipped}.', { generated: res.generatedCount, skipped: res.skippedCount }));
      setGenOpen(false);
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-col gap-2.5 border-b border-line p-3 @3xl:flex-row @3xl:items-center">
        <div className="relative min-w-0 flex-1 @3xl:max-w-sm">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
          <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder={tr('Search invoice no. or student')} className="pl-9" />
        </div>
        <div className="flex items-center gap-2">
          <Select value={status} onChange={(e) => setStatus(e.target.value)} className="@3xl:w-40" aria-label={tr('Status')}>
            <option value="">{tr('All statuses')}</option>
            <option value="Unpaid">{tr('Unpaid')}</option>
            <option value="Partial">{tr('Partly paid')}</option>
            <option value="Overdue">{tr('Overdue')}</option>
            <option value="Paid">{tr('Paid')}</option>
          </Select>
          {invQ.data && (
            <span className="hidden shrink-0 text-xs font-medium tabular-nums text-slate-500 @3xl:inline dark:text-slate-400">
              {invQ.data.length === 1 ? tr('{n} invoice', { n: invQ.data.length }) : tr('{n} invoices', { n: invQ.data.length })}
            </span>
          )}
        </div>
        <Button size="sm" className="@3xl:ml-auto" onClick={() => setGenOpen(true)}><Plus className="h-4 w-4" /> {tr('Generate invoices')}</Button>
      </div>

      {invQ.isLoading ? <Spinner /> : (invQ.data?.length ?? 0) === 0 ? (
        <div className="p-6">
          <EmptyState icon={<Receipt className="h-5 w-5" />} title={tr('No invoices found')} description={tr('Change the filters, or generate invoices for any {cls} from its fee structure.', { cls: T.cls })} />
        </div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-line bg-surface-2 text-xs text-slate-500 dark:text-slate-400">
              <tr>
                <th className="px-4 py-2.5 font-semibold">{tr('Invoice')}</th>
                <th className="px-4 py-2.5 font-semibold">{tr('Student')}</th>
                <th className="px-4 py-2.5 font-semibold">{tr('Due')}</th>
                <th className="px-4 py-2.5 text-right font-semibold">{tr('Total')}</th>
                <th className="px-4 py-2.5 text-right font-semibold">{tr('Balance')}</th>
                <th className="px-4 py-2.5 font-semibold">{tr('Status')}</th>
                <th className="px-4 py-2.5 text-right font-semibold"><span className="sr-only">{tr('Actions')}</span></th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line text-[13px]">
              {(invQ.data ?? []).map((inv) => {
                const st = invoiceStatus(inv.status);
                const justPaid = paidId === inv.id;
                return (
                  <tr
                    key={inv.id}
                    className={`transition-colors ${justPaid ? 'bg-emerald-50/80 duration-300 dark:bg-emerald-500/[0.08]' : 'hover:bg-surface-2'}`}
                  >
                    <td className="whitespace-nowrap px-4 py-3 text-[12.5px] font-medium text-slate-600 dark:text-slate-300">{inv.invoiceNumber}</td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <button onClick={() => setLedgerStudentId(inv.studentId)} className="text-left font-semibold text-slate-900 hover:text-indigo-600 dark:text-white dark:hover:text-indigo-400 cursor-pointer">
                        {inv.studentName}
                      </button>
                      <div className="text-xs text-slate-500">{inv.classRoomName} {inv.sectionName}</div>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <div className="text-slate-700 dark:text-slate-200">{fmtDate(inv.dueDate)}</div>
                      {inv.daysOverdue > 0 && <div className="text-xs font-medium text-rose-600 dark:text-rose-400">{tr('{n} days late', { n: inv.daysOverdue })}</div>}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-right text-slate-600 dark:text-slate-300">
                      {fmtInrTight(inv.totalMinor)}
                      {inv.paidMinor > 0 && <div className="text-xs text-emerald-600 dark:text-emerald-400">{tr('{amount} paid', { amount: fmtInrTight(inv.paidMinor) })}</div>}
                    </td>
                    <td className={`whitespace-nowrap px-4 py-3 text-right font-semibold ${inv.dueMinor > 0 ? 'text-slate-900 dark:text-white' : 'text-slate-400'}`}>{fmtInrTight(inv.dueMinor)}</td>
                    <td className="px-4 py-3">
                      {/* Re-keyed on status so a fresh "Paid" pops in after collecting */}
                      <Badge key={inv.status} tone={st.tone} dot className={justPaid ? 'cd-pop' : ''}>{st.label}</Badge>
                    </td>
                    <td className="py-3 pl-2 pr-3 text-right">
                      <div className="flex items-center justify-end gap-1">
                        {inv.dueMinor > 0 && (
                          <Button size="xs" variant="secondary" onClick={() => setPayOpen(inv)}><CreditCard className="h-3.5 w-3.5" /> {tr('Collect')}</Button>
                        )}
                        <IconButton label={tr('Ledger & receipts')} onClick={() => setLedgerStudentId(inv.studentId)}>
                          <Receipt className="h-4 w-4" />
                        </IconButton>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {payOpen && (
        <RecordPaymentModal invoice={payOpen} onClose={() => setPayOpen(null)} onSaved={() => {
          qc.invalidateQueries({ queryKey: ['invoices'] });
          qc.invalidateQueries({ queryKey: ['fee-report'] });
          qc.invalidateQueries({ queryKey: ['defaulters'] });
          setPaidId(payOpen.id);
          setPayOpen(null);
        }} />
      )}

      {ledgerStudentId && <StudentLedgerModal studentId={ledgerStudentId} onClose={() => setLedgerStudentId(null)} />}

      <Modal open={genOpen} onClose={() => setGenOpen(false)} title={tr('Generate invoices')} subtitle={tr('Bills every student in the {cls} from its fee structure.', { cls: T.cls })}>
        <div className="space-y-4">
          <Field label={T.Cls}>
            <Select value={genClassId || classesQ.data?.[0]?.id || ''} onChange={(e) => setGenClassId(e.target.value)}>
              {(classesQ.data ?? []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </Select>
          </Field>
          <p className="rounded-lg bg-surface-2 px-3 py-2.5 text-xs leading-relaxed text-slate-500 dark:text-slate-400">
            {tr("Approved discounts are applied automatically. Instalments that were already billed are skipped, so it's safe to run again.")}
          </p>
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={() => setGenOpen(false)}>{tr('Cancel')}</Button>
            <Button loading={generate.isPending} onClick={() => generate.mutate()}>{tr('Generate')}</Button>
          </div>
        </div>
      </Modal>
    </Card>
  );
}

function RecordPaymentModal({ invoice, onClose, onSaved }: { invoice: InvoiceItem; onClose: () => void; onSaved: () => void }) {
  const { push } = useToast();
  const [mode, setMode] = useState<'Cash' | 'Cheque' | 'BankTransfer' | 'Upi'>('Cash');
  const [amountRupees, setAmountRupees] = useState((invoice.dueMinor / 100).toFixed(2));
  const [reference, setReference] = useState('');

  const save = useMutation({
    mutationFn: () => apiRequest('/fees/payments/offline', {
      method: 'POST',
      body: JSON.stringify({
        studentId: invoice.studentId,
        mode,
        amountMinor: Math.round(Number(amountRupees) * 100),
        invoiceIds: [invoice.id],
        referenceNumber: reference || null,
        idempotencyKey: null,
        notes: `Recorded for ${invoice.invoiceNumber}`,
      }),
    }),
    onSuccess: () => { push('success', tr('Payment recorded and receipt issued.')); onSaved(); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Modal open onClose={onClose} title={tr('Collect payment')} subtitle={`${invoice.studentName} · ${invoice.invoiceNumber}`}>
      <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate(); }} className="space-y-4">
        <div className="flex items-center justify-between rounded-xl border border-line bg-surface-2 px-4 py-3">
          <span className="text-xs font-medium text-slate-500 dark:text-slate-400">{tr('Balance due')}</span>
          <span className="font-display text-lg font-extrabold tabular-nums text-slate-900 dark:text-white">{fmtInr(invoice.dueMinor)}</span>
        </div>
        <Field label={tr('Payment mode')}>
          <Select value={mode} onChange={(e) => setMode(e.target.value as typeof mode)}>
            <option value="Cash">{paymentModeLabel('Cash')}</option>
            <option value="Cheque">{paymentModeLabel('Cheque')}</option>
            <option value="BankTransfer">{paymentModeLabel('BankTransfer')}</option>
            <option value="Upi">{paymentModeLabel('Upi')}</option>
          </Select>
        </Field>
        <Field label={tr('Amount (₹)')} hint={tr('Part payments are fine. Anything above the balance is kept as advance credit.')}>
          <Input type="number" step="0.01" min="1" value={amountRupees} onChange={(e) => setAmountRupees(e.target.value)} required />
        </Field>
        <Field label={tr('Reference or cheque no.')} hint={tr('Optional')}><Input value={reference} onChange={(e) => setReference(e.target.value)} /></Field>
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button type="submit" loading={save.isPending}>{tr('Record & issue receipt')}</Button>
        </div>
      </form>
    </Modal>
  );
}

function StudentLedgerModal({ studentId, onClose }: { studentId: string; onClose: () => void }) {
  const { selectedYearId } = useAcademicYear();
  const ledgerQ = useQuery({
    queryKey: ['student-ledger', studentId, selectedYearId],
    queryFn: () => apiRequest<StudentFeeLedgerDto>(`/fees/student/${studentId}${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });

  return (
    <Modal open onClose={onClose} title={tr('Fee ledger')} subtitle={tr('Totals for this year and every payment received')} maxWidth="max-w-2xl">
      {ledgerQ.isLoading || !ledgerQ.data ? <Spinner /> : (
        <div className="space-y-5">
          <dl className="grid grid-cols-3 divide-x divide-line rounded-xl border border-line bg-surface-2">
            {([
              [tr('Billed'), ledgerQ.data.totalExpectedMinor, 'text-slate-900 dark:text-white'],
              [tr('Paid'), ledgerQ.data.totalPaidMinor, 'text-emerald-700 dark:text-emerald-400'],
              [tr('Pending'), ledgerQ.data.totalPendingMinor, ledgerQ.data.totalPendingMinor > 0 ? 'text-rose-600 dark:text-rose-400' : 'text-slate-400'],
            ] as const).map(([k, v, cls]) => (
              <div key={k} className="px-4 py-3">
                <dt className="text-xs font-medium text-slate-500 dark:text-slate-400">{k}</dt>
                <dd className={`mt-0.5 font-display text-base font-extrabold tabular-nums ${cls}`}><AnimatedNumber value={v} format={fmtInr} /></dd>
              </div>
            ))}
          </dl>
          <div>
            <h4 className="mb-2 text-xs font-semibold text-slate-500 dark:text-slate-400">{tr('Payments')}</h4>
            {ledgerQ.data.payments.length === 0 ? (
              <p className="rounded-xl border border-dashed border-line px-4 py-6 text-center text-xs text-slate-400">{tr('No payments yet.')}</p>
            ) : (
              <ul className="cd-stagger divide-y divide-line rounded-xl border border-line">
                {ledgerQ.data.payments.map((p) => (
                  <li key={p.id} className="flex items-center justify-between gap-3 px-4 py-3">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="text-sm font-semibold tabular-nums text-slate-900 dark:text-white">{fmtInr(p.amountMinor)}</span>
                        <Badge>{paymentModeLabel(p.mode)}</Badge>
                        {p.status !== 'Succeeded' && <Badge tone={p.status === 'Pending' ? 'warning' : 'danger'}>{paymentStatusLabel(p.status)}</Badge>}
                      </div>
                      <div className="mt-0.5 truncate text-xs text-slate-500">
                        {p.receiptNumber ?? tr('No receipt')}{p.referenceNumber ? ` · ${tr('Ref {ref}', { ref: p.referenceNumber })}` : ''}
                      </div>
                    </div>
                    <Button size="sm" variant="secondary" onClick={() => downloadFile(`/fees/receipts/${p.id}/pdf`, `${p.receiptNumber ?? 'receipt'}.pdf`)}>
                      <Download className="h-3.5 w-3.5" /> {tr('Receipt')}
                    </Button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </Modal>
  );
}

function DefaultersTab() {
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const [minDays, setMinDays] = useState(0);
  const defQ = useQuery({
    queryKey: ['defaulters', selectedYearId, minDays],
    queryFn: () => apiRequest<DefaulterItem[]>(`/fees/defaulters?minDaysOverdue=${minDays}${selectedYearId ? `&academicYearId=${selectedYearId}` : ''}`),
  });

  const remindAll = useMutation({
    mutationFn: () => apiRequest<{ sentCount: number }>(`/fees/defaulters/send-reminders${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`, { method: 'POST' }),
    onSuccess: (res) => push('success', res.sentCount === 1
      ? tr('Sent {n} reminder. Parents get at most one per day.', { n: res.sentCount })
      : tr('Sent {n} reminders. Parents get at most one per day.', { n: res.sentCount })),
    onError: (e: ApiClientError) => push('error', e),
  });

  const total = (defQ.data ?? []).reduce((sum, d) => sum + d.overdueAmountMinor, 0);

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center gap-3 border-b border-line p-3">
        <label className="flex items-center gap-2.5 pl-1 text-xs font-semibold text-slate-500 dark:text-slate-400">
          {richText(tr('At least {days} overdue'), {
            days: (
              <div className="relative">
                <Input type="number" min={0} value={minDays} onChange={(e) => setMinDays(Number(e.target.value) || 0)} className="w-24 pr-11" />
                <span className="pointer-events-none absolute right-3 top-1/2 -translate-y-1/2 text-xs font-medium text-slate-400">{tr('days')}</span>
              </div>
            ),
          })}
        </label>
        {(defQ.data?.length ?? 0) > 0 && (
          <span className="text-xs text-slate-500 dark:text-slate-400">
            {richText(tr('{n} students · {amount} overdue'), {
              n: <strong className="font-semibold text-slate-800 dark:text-slate-100">{defQ.data!.length}</strong>,
              amount: <strong className="font-semibold tabular-nums text-rose-600 dark:text-rose-400">{fmtInrShort(total)}</strong>,
            })}
          </span>
        )}
        <Button size="sm" className="ml-auto" loading={remindAll.isPending} disabled={(defQ.data?.length ?? 0) === 0} onClick={() => remindAll.mutate()}>
          <Bell className="h-4 w-4" /> {tr('Remind all')}
        </Button>
      </div>
      {defQ.isLoading ? <Spinner /> : (defQ.data?.length ?? 0) === 0 ? (
        <div className="p-6">
          <EmptyState icon={<Check className="h-5 w-5" />} title={tr('No defaulters')} description={tr('Every due invoice has been settled.')} />
        </div>
      ) : (
        <ul className="cd-stagger divide-y divide-line">
          {defQ.data!.map((d) => (
            <li key={d.studentId} className="flex items-center gap-4 px-5 py-3.5 transition-colors hover:bg-surface-2">
              <Avatar name={d.studentName} size="sm" />
              <div className="min-w-0 flex-1">
                <div className="flex flex-wrap items-center gap-x-2">
                  <span className="text-sm font-semibold text-slate-900 dark:text-white">{d.studentName}</span>
                  <span className="text-xs text-slate-500">{d.classRoomName} {d.sectionName}</span>
                </div>
                <div className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                  {d.overdueInvoiceCount === 1
                    ? tr('{n} overdue invoice · oldest due {date}', { n: d.overdueInvoiceCount, date: fmtDate(d.oldestDueDate) })
                    : tr('{n} overdue invoices · oldest due {date}', { n: d.overdueInvoiceCount, date: fmtDate(d.oldestDueDate) })}
                </div>
              </div>
              <div className="shrink-0 text-right">
                <div className="text-sm font-bold tabular-nums text-rose-600 dark:text-rose-400">{fmtInr(d.overdueAmountMinor)}</div>
                <Badge tone={d.maxDaysOverdue > 30 ? 'danger' : 'warning'} className="mt-1">{tr('{n} days late', { n: d.maxDaysOverdue })}</Badge>
              </div>
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}

function ApprovalsTab() {
  const { isAdmin } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();

  const discountsQ = useQuery({
    queryKey: ['fee-discounts', selectedYearId],
    queryFn: () => apiRequest<DiscountItem[]>(`/fees/discounts${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });
  const refundsQ = useQuery({ queryKey: ['fee-refunds'], queryFn: () => apiRequest<RefundItem[]>('/fees/refunds') });
  const studentsQ = useQuery({ queryKey: ['students-picker', selectedYearId], queryFn: () => apiRequest<PagedResult<StudentListItem>>('/students?pageSize=100') });

  const [studentId, setStudentId] = useState('');
  const [amountRupees, setAmountRupees] = useState('6000');
  const [reason, setReason] = useState(() => tr('Sibling concession'));

  const reqDisc = useMutation({
    mutationFn: () => apiRequest('/fees/discounts', {
      method: 'POST',
      body: JSON.stringify({
        academicYearId: selectedYearId,
        studentId: studentId || studentsQ.data?.items[0]?.id,
        feeHeadId: null, kind: 'Concession', valueType: 'Fixed',
        fixedAmountMinor: Math.round(Number(amountRupees) * 100), percentValue: 0, reason,
      }),
    }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['fee-discounts'] }); push('success', tr('Discount request submitted.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const reviewDisc = useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) =>
      apiRequest(`/fees/discounts/${id}/review`, { method: 'POST', body: JSON.stringify({ approve }) }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['fee-discounts'] }); push('success', tr('Discount reviewed.')); },
  });

  const reviewRefund = useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) =>
      apiRequest(`/fees/refunds/${id}/review`, { method: 'POST', body: JSON.stringify({ approve }) }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['fee-refunds'] }); qc.invalidateQueries({ queryKey: ['fee-report'] }); push('success', tr('Refund reviewed.')); },
  });

  return (
    <div className="grid grid-cols-1 gap-4 @3xl:grid-cols-2">
      <Card className="p-5">
        <CardHeader
          title={tr('Discounts & concessions')}
          subtitle={tr("Concessions of ₹5,000 or more need an admin's approval.")}
          icon={<Receipt className="h-4 w-4" />}
        />
        <form onSubmit={(e) => { e.preventDefault(); reqDisc.mutate(); }} className="mb-4 space-y-2 rounded-xl border border-line bg-surface-2 p-3">
          <div className="grid grid-cols-1 gap-2 @md:grid-cols-[1fr_8rem]">
            <Select value={studentId || studentsQ.data?.items[0]?.id || ''} onChange={(e) => setStudentId(e.target.value)} aria-label={tr('Student')}>
              {(studentsQ.data?.items ?? []).map((s) => <option key={s.id} value={s.id}>{s.fullName}</option>)}
            </Select>
            <div className="relative">
              <span className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-xs text-slate-400">₹</span>
              <Input type="number" value={amountRupees} onChange={(e) => setAmountRupees(e.target.value)} placeholder={tr('Amount')} className="pl-7" aria-label={tr('Amount')} />
            </div>
          </div>
          <div className="flex gap-2">
            <Input value={reason} onChange={(e) => setReason(e.target.value)} placeholder={tr('Reason, e.g. sibling concession')} className="flex-1" aria-label={tr('Reason')} />
            <Button type="submit" size="md" loading={reqDisc.isPending}>{tr('Request')}</Button>
          </div>
        </form>
        {(discountsQ.data?.length ?? 0) === 0 ? (
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No discount requests yet.')}</p>
        ) : (
          <ul className="cd-stagger divide-y divide-line">
            {discountsQ.data!.map((d) => (
              <li key={d.id} className="py-3 first:pt-0 last:pb-0">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <div className="truncate text-sm font-semibold text-slate-900 dark:text-white">{d.studentName}</div>
                    <div className="mt-0.5 line-clamp-2 text-xs text-slate-500 dark:text-slate-400">{d.reason} · {tr('requested by {name}', { name: d.requestedByName })}</div>
                  </div>
                  <div className="shrink-0 text-right">
                    <div className="text-sm font-semibold tabular-nums text-slate-900 dark:text-white">
                      {d.valueType === 'Fixed' ? fmtInr(d.fixedAmountMinor) : `${d.percentValue}%`}
                    </div>
                    <Badge tone={APPROVAL_TONE[d.approvalStatus] ?? 'neutral'} dot className="mt-1">{approvalLabel(d.approvalStatus)}</Badge>
                  </div>
                </div>
                {isAdmin && d.approvalStatus === 'Pending' && (
                  <ReviewButtons onReject={() => reviewDisc.mutate({ id: d.id, approve: false })} onApprove={() => reviewDisc.mutate({ id: d.id, approve: true })} />
                )}
              </li>
            ))}
          </ul>
        )}
      </Card>

      <Card className="p-5">
        <CardHeader
          title={tr('Refund requests')}
          subtitle={tr('Approving a refund reverses the paid amount on the invoice.')}
          icon={<Wallet className="h-4 w-4" />}
        />
        {(refundsQ.data?.length ?? 0) === 0 ? (
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No refund requests yet.')}</p>
        ) : (
          <ul className="cd-stagger divide-y divide-line">
            {refundsQ.data!.map((rf) => (
              <li key={rf.id} className="py-3 first:pt-0 last:pb-0">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <div className="truncate text-sm font-semibold text-slate-900 dark:text-white">{rf.studentName}</div>
                    <div className="mt-0.5 line-clamp-2 text-xs text-slate-500 dark:text-slate-400">
                      {rf.reason}{rf.receiptNumber ? ` · ${rf.receiptNumber}` : ''}
                    </div>
                  </div>
                  <div className="shrink-0 text-right">
                    <div className="text-sm font-semibold tabular-nums text-slate-900 dark:text-white">{fmtInr(rf.amountMinor)}</div>
                    <Badge tone={APPROVAL_TONE[rf.status] ?? 'neutral'} dot className="mt-1">{approvalLabel(rf.status)}</Badge>
                  </div>
                </div>
                {isAdmin && rf.status === 'PendingApproval' && (
                  <ReviewButtons onReject={() => reviewRefund.mutate({ id: rf.id, approve: false })} onApprove={() => reviewRefund.mutate({ id: rf.id, approve: true })} />
                )}
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  );
}

const APPROVAL_TONE: Record<string, BadgeTone> = {
  Pending: 'warning', PendingApproval: 'warning', Approved: 'success', Processing: 'info', Processed: 'success', Rejected: 'danger', Failed: 'danger',
};

/** Concession approval / refund status from the API → label. Call at render time. */
function approvalLabel(status: string): string {
  switch (status) {
    case 'Pending':
    case 'PendingApproval': return tr('Pending');
    case 'Approved': return tr('Approved');
    case 'Processing': return tr('Processing');
    case 'Processed': return tr('Processed');
    case 'Rejected': return tr('Rejected');
    case 'Failed': return tr('Failed');
    default: return status;
  }
}

function ReviewButtons({ onApprove, onReject }: { onApprove: () => void; onReject: () => void }) {
  return (
    <div className="mt-2.5 flex gap-1.5">
      <Button size="xs" onClick={onApprove}><Check className="h-3.5 w-3.5" /> {tr('Approve')}</Button>
      <Button size="xs" variant="secondary" onClick={onReject}><X className="h-3.5 w-3.5" /> {tr('Reject')}</Button>
    </div>
  );
}

function SetupTab() {
  const T = useTerms();
  const { isAdmin } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const headsQ = useQuery({ queryKey: ['fee-heads'], queryFn: () => apiRequest<FeeHeadItem[]>('/fees/heads') });
  const structsQ = useQuery({
    queryKey: ['fee-structures', selectedYearId],
    queryFn: () => apiRequest<FeeStructureItem[]>(`/fees/structures${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });
  const [code, setCode] = useState('');
  const [name, setName] = useState('');

  const addHead = useMutation({
    mutationFn: () => apiRequest('/fees/heads', { method: 'POST', body: JSON.stringify({ code, name, isRecurring: true, isActive: true }) }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['fee-heads'] }); setCode(''); setName(''); push('success', tr('Fee head created.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <div className="grid grid-cols-1 items-start gap-4 @3xl:grid-cols-2">
      <Card className="p-5">
        <CardHeader title={tr('Fee heads')} subtitle={tr('The categories that make up a fee — tuition, transport, lab…')} />
        {isAdmin && (
          <form onSubmit={(e) => { e.preventDefault(); addHead.mutate(); }} className="mb-4 flex gap-2">
            <Input value={code} onChange={(e) => setCode(e.target.value.toUpperCase())} placeholder={tr('Code')} className="w-20 uppercase placeholder:normal-case" aria-label={tr('Code')} required />
            <Input value={name} onChange={(e) => setName(e.target.value)} placeholder={tr('Name, e.g. Tuition fee')} className="min-w-0 flex-1" aria-label={tr('Name')} required />
            <Button type="submit" size="md" loading={addHead.isPending}><Plus className="h-4 w-4" /> {tr('Add')}</Button>
          </form>
        )}
        {(headsQ.data?.length ?? 0) === 0 ? (
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No fee heads yet.')}</p>
        ) : (
          <ul className="divide-y divide-line rounded-xl border border-line">
            {headsQ.data!.map((h) => (
              <li key={h.id} className="flex items-center gap-3 px-3.5 py-2.5 text-sm">
                <div className="min-w-0 flex-1">
                  <div className="truncate font-medium text-slate-800 dark:text-slate-100">{h.name}</div>
                  <div className="truncate text-[11px] font-semibold tracking-wide text-slate-400">{h.code}</div>
                </div>
                <Badge tone={h.isRecurring ? 'info' : 'neutral'}>{h.isRecurring ? tr('Recurring') : tr('One-time')}</Badge>
              </li>
            ))}
          </ul>
        )}
      </Card>

      <Card className="p-5">
        <CardHeader title={tr('{Cls} fee structures', { Cls: T.Cls })} subtitle={tr('Instalments and due dates for each {cls} this year', { cls: T.cls })} />
        {(structsQ.data?.length ?? 0) === 0 ? (
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No fee structures for this year.')}</p>
        ) : (
          <div className="space-y-3">
            {structsQ.data!.map((fs) => (
              <div key={fs.id} className="overflow-hidden rounded-xl border border-line">
                <div className="flex items-center justify-between gap-3 bg-surface-2 px-4 py-2.5">
                  <span className="text-sm font-semibold text-slate-900 dark:text-white">{fs.classRoomName}</span>
                  <span className="text-sm font-bold tabular-nums text-slate-900 dark:text-white">{fmtInr(fs.totalMinor)}</span>
                </div>
                <ul className="divide-y divide-line text-xs">
                  {fs.instalments.map((inst) => (
                    <li key={inst.id} className="flex items-center justify-between gap-3 px-4 py-2">
                      <span className="min-w-0 truncate text-slate-700 dark:text-slate-200">{inst.label}</span>
                      <span className="ml-auto shrink-0 text-slate-400">{tr('Due {date}', { date: fmtDate(inst.dueDate) })}</span>
                      <span className="w-24 shrink-0 text-right font-medium tabular-nums text-slate-700 dark:text-slate-200">{fmtInr(inst.amountMinor)}</span>
                    </li>
                  ))}
                </ul>
              </div>
            ))}
          </div>
        )}
      </Card>
    </div>
  );
}
