import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Building2, CalendarCheck, Check, Database, Download, Laptop, Save, Settings, Wallet } from 'lucide-react';
import { useAuth, useTerms, useToast } from '../../app/providers';
import { Badge, Button, Card, CardHeader, Input, inputClass, PageHeader, Select, Spinner, Switch } from '../../components/ui';
import { apiRequest, ApiClientError, downloadFile } from '../../lib/api';
import { tr } from '../../lib/i18n';
import type { ModuleCode } from '../../lib/modules';
import type { Terms } from '../../lib/terms';
import type { SettingItem } from '../../types/api';

/* -------------------------------------------------------------------------- */
/* Setting metadata — turns raw keys / JSON values into friendly controls.     */
/* Values are always stored back as the same JSON strings the API expects.     */
/* -------------------------------------------------------------------------- */

type Control =
  | { kind: 'switch' }
  | { kind: 'number'; suffix?: string; min?: number; max?: number }
  | { kind: 'rupees' } // stored in paise
  | { kind: 'select'; options: { value: string; label: string }[] }
  | { kind: 'profile' };

interface SettingMeta {
  label: string;
  description?: string;
  control: Control;
}

const metaFor = (T: Terms): Record<string, SettingMeta> => ({
  'school.profile': { label: tr('{Institute} profile', { Institute: T.Institute }), control: { kind: 'profile' } },
  'attendance.mode': {
    label: tr('Attendance mode'),
    description: tr('How {teachers} take the roll each day.', { teachers: T.teachers }),
    control: {
      kind: 'select',
      options: [
        { value: 'DAILY', label: tr('Once a day') },
        { value: 'PERIOD_WISE', label: tr('Every period') },
        { value: 'BOTH', label: tr('Both — {teacher} chooses', { teacher: T.teacher }) },
      ],
    },
  },
  'attendance.lowThresholdPercent': {
    label: tr('Low-attendance alert'),
    description: tr('Students below this level are flagged and their parents notified.'),
    control: { kind: 'number', suffix: '%', min: 1, max: 100 },
  },
  'attendance.teacherEditWindowHours': {
    label: tr('{Teacher} edit window', { Teacher: T.Teacher }),
    description: tr('How long {teachers} can change attendance after submitting it.', { teachers: T.teachers }),
    control: { kind: 'number', suffix: tr('hours'), min: 0, max: 720 },
  },
  'fees.partialPaymentEnabled': {
    label: tr('Allow part payments'),
    description: tr('Parents and the fee desk can pay less than the full invoice amount.'),
    control: { kind: 'switch' },
  },
  'fees.lateFinePerDayMinor': {
    label: tr('Late fine per day'),
    description: tr('Added to an invoice for each day it stays unpaid after the due date.'),
    control: { kind: 'rupees' },
  },
  'fees.makerCheckerDiscountThresholdMinor': {
    label: tr('Discount approval limit'),
    description: tr('Concessions at or above this amount must be approved by an admin.'),
    control: { kind: 'rupees' },
  },
  'exam.requireAdminApproval': {
    label: tr('Approve exams before publishing'),
    description: tr('Online exams created by {teachers} wait for an admin to approve them.', { teachers: T.teachers }),
    control: { kind: 'switch' },
  },
});

const categoriesFor = (T: Terms): Record<string, { label: string; subtitle: string; icon: ReactNode }> => ({
  SCHOOL: { label: T.Institute, subtitle: tr('Name and location shown on reports and receipts'), icon: <Building2 className="h-4 w-4" /> },
  ATTENDANCE: { label: tr('Attendance'), subtitle: tr('Roll-call rules and alerts'), icon: <CalendarCheck className="h-4 w-4" /> },
  FEES: { label: tr('Fees'), subtitle: tr('Payments, fines and approvals'), icon: <Wallet className="h-4 w-4" /> },
  EXAM: { label: tr('Online exams'), subtitle: tr('Publishing rules'), icon: <Laptop className="h-4 w-4" /> },
});

const CATEGORY_ORDER = ['SCHOOL', 'ATTENDANCE', 'FEES', 'EXAM'];

/** Setting groups that belong to a switchable feature — hidden while it's switched off. */
const CATEGORY_MODULE: Record<string, ModuleCode> = { ATTENDANCE: 'ATTENDANCE', FEES: 'FEES', EXAM: 'EXAMS' };
const categoryRank = (cat: string) => {
  const i = CATEGORY_ORDER.indexOf(cat);
  return i === -1 ? CATEGORY_ORDER.length : i;
};

const LANGUAGES = [
  { code: 'en', label: 'English' },
  { code: 'hi', label: 'हिन्दी' },
  { code: 'mr', label: 'मराठी' },
];

/** "attendance.someThingHere" → "Some thing here" */
function humanizeKey(key: string) {
  const last = key.split('.').pop() ?? key;
  const words = last.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[_-]+/g, ' ').toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

function parse(json: string): unknown {
  try { return JSON.parse(json); } catch { return json; }
}

/** Infer a control for settings we don't have metadata for. */
function inferControl(valueJson: string): Control | null {
  const v = parse(valueJson);
  if (typeof v === 'boolean') return { kind: 'switch' };
  if (typeof v === 'number') return { kind: 'number' };
  return null;
}

export function SettingsPage() {
  const T = useTerms();
  const { access } = useAuth();
  const CATEGORY = categoriesFor(T);
  const { push } = useToast();
  const qc = useQueryClient();
  const settingsQ = useQuery({ queryKey: ['settings'], queryFn: () => apiRequest<SettingItem[]>('/settings') });
  const [draft, setDraft] = useState<Record<string, string>>({});
  // Brief "Saved" tick on the button after a successful save.
  const [justSaved, setJustSaved] = useState(false);

  useEffect(() => {
    if (!settingsQ.data) return;
    const map: Record<string, string> = {};
    settingsQ.data.forEach((s) => { map[s.key] = s.valueJson; });
    setDraft(map);
  }, [settingsQ.data]);

  const dirtyCount = useMemo(
    () => (settingsQ.data ?? []).filter((s) => draft[s.key] !== undefined && draft[s.key] !== s.valueJson).length,
    [settingsQ.data, draft],
  );

  const save = useMutation({
    mutationFn: () => apiRequest('/settings', {
      method: 'PUT',
      body: JSON.stringify({ items: Object.entries(draft).map(([key, valueJson]) => ({ key, valueJson })) }),
    }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['settings'] }); setJustSaved(true); push('success', tr('Settings saved.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  useEffect(() => {
    if (!justSaved) return;
    const t = window.setTimeout(() => setJustSaved(false), 1800);
    return () => window.clearTimeout(t);
  }, [justSaved]);

  if (settingsQ.isLoading) return <Spinner />;

  const grouped = (settingsQ.data ?? []).reduce<Record<string, SettingItem[]>>((acc, s) => {
    (acc[s.category] ??= []).push(s);
    return acc;
  }, {});

  const set = (key: string, valueJson: string) => setDraft((p) => ({ ...p, [key]: valueJson }));

  return (
    <div>
      <PageHeader
        title={tr('Settings')}
        subtitle={tr('{Institute} details, attendance rules, fee policies and exam publishing.', { Institute: T.Institute })}
        actions={
          <>
            {/* Pops in the moment the first change is made */}
            {dirtyCount > 0 && <Badge tone="warning" dot className="cd-pop">{dirtyCount === 1 ? tr('{n} unsaved change', { n: dirtyCount }) : tr('{n} unsaved changes', { n: dirtyCount })}</Badge>}
            <Button size="sm" loading={save.isPending} disabled={dirtyCount === 0} onClick={() => save.mutate()}>
              {!save.isPending && (justSaved ? <Check className="cd-pop h-4 w-4" /> : <Save className="h-4 w-4" />)}
              {justSaved ? tr('Saved') : tr('Save changes')}
            </Button>
          </>
        }
      />

      <div className="cd-stagger space-y-4" style={{ ['--cd-step' as string]: '55ms' }}>
        {Object.entries(grouped)
          .filter(([cat]) => !CATEGORY_MODULE[cat] || access.hasModule(CATEGORY_MODULE[cat]))
          .sort(([a], [b]) => categoryRank(a) - categoryRank(b))
          .map(([cat, items]) => {
          const c = CATEGORY[cat] ?? { label: humanizeKey(cat), subtitle: '', icon: <Settings className="h-4 w-4" /> };
          return (
            <Card key={cat} className="p-5">
              <CardHeader title={c.label} subtitle={c.subtitle || undefined} icon={c.icon} className="mb-2" />
              <div className="divide-y divide-line">
                {items.map((item) => (
                  <SettingRow key={item.key} item={item} value={draft[item.key] ?? item.valueJson} onChange={(v) => set(item.key, v)} />
                ))}
              </div>
            </Card>
          );
        })}

        <Card className="p-5">
          <div className="flex flex-wrap items-center justify-between gap-4">
            <div className="flex min-w-0 items-start gap-3">
              <span className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300">
                <Database className="h-4 w-4" />
              </span>
              <div className="min-w-0">
                <h2 className="font-display text-[15px] font-bold text-slate-900 dark:text-white">{tr('Data backup')}</h2>
                <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                  {tr("Download a complete copy of your {institute}'s data. Store it somewhere safe.", { institute: T.institute })}
                </p>
              </div>
            </div>
            <Button size="sm" variant="secondary" onClick={() => downloadFile('/settings/backup-export', 'classdesk-backup-snapshot.json')}>
              <Download className="h-4 w-4" /> {tr('Download backup')}
            </Button>
          </div>
        </Card>
      </div>
    </div>
  );
}

function SettingRow({ item, value, onChange }: { item: SettingItem; value: string; onChange: (valueJson: string) => void }) {
  const T = useTerms();
  const meta = metaFor(T)[item.key];
  const control = meta?.control ?? inferControl(item.valueJson);
  const label = meta?.label ?? humanizeKey(item.key);
  const description = meta?.description ?? (item.description && !/[|_]|^[A-Z_ ]+$/.test(item.description) ? item.description : undefined);

  if (control?.kind === 'profile') return <ProfileEditor value={value} onChange={onChange} />;

  if (control?.kind === 'switch') {
    return (
      <div className="py-3.5">
        <Switch checked={parse(value) === true} onChange={(on) => onChange(on ? 'true' : 'false')} label={label} description={description} />
      </div>
    );
  }

  let field: ReactNode;
  if (control?.kind === 'number') {
    field = (
      <Suffixed suffix={control.suffix}>
        <Input
          type="number"
          min={control.min}
          max={control.max}
          value={String(parse(value) ?? '')}
          onChange={(e) => onChange(e.target.value === '' ? '0' : String(Number(e.target.value)))}
          aria-label={label}
        />
      </Suffixed>
    );
  } else if (control?.kind === 'rupees') {
    const paise = Number(parse(value)) || 0;
    field = (
      <div className="relative">
        <span className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-[13px] text-slate-400">₹</span>
        <Input
          type="number"
          min={0}
          step="1"
          value={paise / 100}
          onChange={(e) => onChange(String(Math.round((Number(e.target.value) || 0) * 100)))}
          className="pl-7"
          aria-label={label}
        />
      </div>
    );
  } else if (control?.kind === 'select') {
    const current = String(parse(value) ?? '');
    field = (
      <Select value={current} onChange={(e) => onChange(JSON.stringify(e.target.value))} aria-label={label}>
        {!control.options.some((o) => o.value === current) && <option value={current}>{current}</option>}
        {control.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
      </Select>
    );
  } else {
    // Unknown shape — fall back to the raw value so nothing becomes uneditable.
    const v = parse(value);
    field = typeof v === 'string' ? (
      <Input value={v} onChange={(e) => onChange(JSON.stringify(e.target.value))} aria-label={label} />
    ) : (
      <textarea value={value} onChange={(e) => onChange(e.target.value)} rows={3} className={`${inputClass} font-mono text-xs`} aria-label={label} />
    );
  }

  return (
    <div className="grid grid-cols-1 items-center gap-2 py-3.5 @2xl:grid-cols-[1fr_15rem] @2xl:gap-8">
      <div className="min-w-0">
        <div className="text-[13.5px] font-medium text-slate-800 dark:text-slate-100">{label}</div>
        {description && <p className="mt-0.5 text-xs leading-relaxed text-slate-500 dark:text-slate-400">{description}</p>}
      </div>
      {field}
    </div>
  );
}

function Suffixed({ suffix, children }: { suffix?: string; children: ReactNode }) {
  if (!suffix) return <>{children}</>;
  return (
    <div className="relative [&_input]:pr-14">
      {children}
      <span className="pointer-events-none absolute right-3 top-1/2 -translate-y-1/2 text-xs font-medium text-slate-400">{suffix}</span>
    </div>
  );
}

type Profile = { name?: string; city?: string; state?: string; country?: string; currency?: string; supportedLanguages?: string[]; [k: string]: unknown };

function ProfileEditor({ value, onChange }: { value: string; onChange: (valueJson: string) => void }) {
  const T = useTerms();
  const parsed = parse(value);
  const profile: Profile = parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? (parsed as Profile) : {};
  const update = (patch: Partial<Profile>) => onChange(JSON.stringify({ ...profile, ...patch }));
  const langs = profile.supportedLanguages ?? [];

  return (
    <div className="space-y-4 py-3.5">
      <div className="grid grid-cols-1 gap-3 @2xl:grid-cols-3">
        <label className="block @2xl:col-span-3">
          <span className="mb-1.5 block text-xs font-semibold text-slate-600 dark:text-slate-300">{tr('{Institute} name', { Institute: T.Institute })}</span>
          <Input value={profile.name ?? ''} onChange={(e) => update({ name: e.target.value })} />
        </label>
        <label className="block">
          <span className="mb-1.5 block text-xs font-semibold text-slate-600 dark:text-slate-300">{tr('City')}</span>
          <Input value={profile.city ?? ''} onChange={(e) => update({ city: e.target.value })} />
        </label>
        <label className="block">
          <span className="mb-1.5 block text-xs font-semibold text-slate-600 dark:text-slate-300">{tr('State')}</span>
          <Input value={profile.state ?? ''} onChange={(e) => update({ state: e.target.value })} />
        </label>
        <label className="block">
          <span className="mb-1.5 block text-xs font-semibold text-slate-600 dark:text-slate-300">{tr('Country')}</span>
          <Input value={profile.country ?? ''} onChange={(e) => update({ country: e.target.value })} />
        </label>
      </div>
      <div>
        <span className="mb-1.5 block text-xs font-semibold text-slate-600 dark:text-slate-300">{tr('App languages')}</span>
        <div className="flex flex-wrap gap-2">
          {LANGUAGES.map((l) => {
            const on = langs.includes(l.code);
            return (
              <button
                key={l.code}
                type="button"
                aria-pressed={on}
                onClick={() => update({ supportedLanguages: on ? langs.filter((x) => x !== l.code) : [...langs, l.code] })}
                className={`rounded-full border px-3 py-1.5 text-xs font-semibold transition cursor-pointer ${
                  on
                    ? 'border-indigo-200 bg-indigo-50 text-indigo-700 dark:border-indigo-400/30 dark:bg-indigo-500/15 dark:text-indigo-200'
                    : 'border-line bg-surface text-slate-500 hover:text-slate-800 dark:hover:text-slate-200'
                }`}
              >
                {l.label}
              </button>
            );
          })}
        </div>
        {profile.currency && <p className="mt-2 text-xs text-slate-400">{tr('Currency: {currency}', { currency: profile.currency })}</p>}
      </div>
    </div>
  );
}
