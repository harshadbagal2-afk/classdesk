import { useMemo, useState, type ButtonHTMLAttributes, type FormEvent, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  ArrowRight, BookOpen, Building2, Edit3, GraduationCap, HeartHandshake, KeyRound, Layers, MapPin,
  PauseCircle, PlayCircle, Plus, RefreshCw, School, Search, ShieldCheck, UserPlus, Users, Wallet,
} from 'lucide-react';
import { useAuth, useToast } from '../../app/providers';
import {
  Avatar, Badge, Button, Card, EmptyState, Field, Input, Modal, PageHeader, Select, Spinner, StatusBadge, Tabs, type BadgeTone,
} from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { tr } from '../../lib/i18n';
import { AnimatedNumber, delayStyle } from '../../lib/motion';
import { INSTITUTE_TYPE_LABEL, termsFor, type InstituteType } from '../../lib/terms';
import type {
  PlatformOverview, TenantDetail, TenantSummary, TenantUser,
} from '../../types/api';
import { FeaturesRow, InstituteFeaturesModal } from './InstituteFeatures';

function formatInr(minor: number) {
  const rupees = minor / 100;
  return new Intl.NumberFormat('en-IN', {
    style: 'currency',
    currency: 'INR',
    maximumFractionDigits: 0,
  }).format(rupees);
}

const ROLE_TABS = ['ALL', 'ADMIN', 'ACCOUNTANT', 'TEACHER', 'STUDENT', 'PARENT'] as const;
type RoleTab = (typeof ROLE_TABS)[number];

const ROLE_TAB_LABEL: Record<RoleTab, string> = {
  ALL: 'Everyone',
  ADMIN: 'Admins',
  ACCOUNTANT: 'Accountants',
  TEACHER: 'Teachers',
  STUDENT: 'Students',
  PARENT: 'Parents',
};

const ROLE_LABEL: Record<string, string> = {
  SUPER_ADMIN: 'Super admin',
  ADMIN: 'Admin',
  ACCOUNTANT: 'Accountant',
  TEACHER: 'Teacher',
  STUDENT: 'Student',
  PARENT: 'Parent',
};

const ROLE_TONE: Record<string, BadgeTone> = {
  ADMIN: 'brand',
  ACCOUNTANT: 'success',
  TEACHER: 'info',
  STUDENT: 'neutral',
  PARENT: 'warning',
};

const PLAN_TONE: Record<string, BadgeTone> = {
  Enterprise: 'brand',
  Pro: 'brand',
  Standard: 'neutral',
  Trial: 'warning',
};

export function SuperAdminPage() {
  const { enterTenant } = useAuth();
  const { push } = useToast();
  const navigate = useNavigate();
  const qc = useQueryClient();

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<'all' | 'active' | 'suspended'>('all');

  // Modals
  const [createOpen, setCreateOpen] = useState(false);
  const [editingTenant, setEditingTenant] = useState<TenantSummary | null>(null);
  const [suspendTarget, setSuspendTarget] = useState<TenantSummary | null>(null);
  const [inspectTenantId, setInspectTenantId] = useState<string | null>(null);
  const [inspectTab, setInspectTab] = useState<RoleTab | 'CLASSES'>('ALL');
  const [userSearch, setUserSearch] = useState('');
  const [addUserOpen, setAddUserOpen] = useState(false);
  const [resetTargetUser, setResetTargetUser] = useState<TenantUser | null>(null);
  const [featuresTenant, setFeaturesTenant] = useState<TenantSummary | null>(null);

  // Create Institute form
  const [newForm, setNewForm] = useState({
    instituteType: 'School' as InstituteType,
    code: '', name: '', city: '', state: 'Maharashtra', address: '', contactEmail: '', contactPhone: '',
    planName: 'Standard', maxStudents: '300', notes: '',
    adminFullName: '', adminEmail: '', adminPhone: '', adminTemporaryPassword: 'Password@123',
    academicYearName: '2026-27',
  });

  // Edit Institute form
  const [editForm, setEditForm] = useState({
    instituteType: 'School' as InstituteType,
    name: '', city: '', state: '', address: '', contactEmail: '', contactPhone: '',
    planName: 'Standard', maxStudents: '300', notes: '',
  });

  // Add User form
  const [userForm, setUserForm] = useState({
    roleCode: 'TEACHER', fullName: '', email: '', phone: '', temporaryPassword: 'Password@123',
    employeeCode: '', qualification: '', admissionNumber: '', sectionId: '', rollNumber: '',
    occupation: '', relation: 'Father',
  });

  // Reset Password form
  const [resetPwd, setResetPwd] = useState('ResetPass@123');

  const overviewQuery = useQuery({
    queryKey: ['sa-overview'],
    queryFn: () => apiRequest<PlatformOverview>('/super-admin/overview'),
  });

  const tenantsQuery = useQuery({
    queryKey: ['sa-tenants', search, statusFilter],
    queryFn: () => {
      const qs = new URLSearchParams();
      if (search.trim()) qs.set('search', search.trim());
      if (statusFilter === 'active') qs.set('isActive', 'true');
      if (statusFilter === 'suspended') qs.set('isActive', 'false');
      const queryStr = qs.toString();
      return apiRequest<TenantSummary[]>(`/super-admin/tenants${queryStr ? `?${queryStr}` : ''}`);
    },
  });

  const detailQuery = useQuery({
    queryKey: ['sa-tenant-detail', inspectTenantId],
    queryFn: () => apiRequest<TenantDetail>(`/super-admin/tenants/${inspectTenantId}`),
    enabled: Boolean(inspectTenantId),
  });

  const usersQuery = useQuery({
    queryKey: ['sa-tenant-users', inspectTenantId, inspectTab, userSearch],
    queryFn: () => {
      const qs = new URLSearchParams();
      if (inspectTab !== 'ALL' && inspectTab !== 'CLASSES') qs.set('role', inspectTab);
      if (userSearch.trim()) qs.set('search', userSearch.trim());
      const queryStr = qs.toString();
      return apiRequest<TenantUser[]>(`/super-admin/tenants/${inspectTenantId}/users${queryStr ? `?${queryStr}` : ''}`);
    },
    enabled: Boolean(inspectTenantId) && inspectTab !== 'CLASSES',
  });

  const invalidateAll = () => {
    qc.invalidateQueries({ queryKey: ['sa-overview'] });
    qc.invalidateQueries({ queryKey: ['sa-tenants'] });
    if (inspectTenantId) {
      qc.invalidateQueries({ queryKey: ['sa-tenant-detail', inspectTenantId] });
      qc.invalidateQueries({ queryKey: ['sa-tenant-users', inspectTenantId] });
    }
  };

  const createTenantMut = useMutation({
    mutationFn: () => apiRequest<TenantDetail>('/super-admin/tenants', {
      method: 'POST',
      body: JSON.stringify({
        ...newForm,
        maxStudents: Number(newForm.maxStudents) || 300,
      }),
    }),
    onSuccess: (created) => {
      push('success', tr('{name} created with Admin account ({email}).', { name: created.summary.name, email: newForm.adminEmail }));
      setCreateOpen(false);
      setNewForm({
        instituteType: 'School',
        code: '', name: '', city: '', state: 'Maharashtra', address: '', contactEmail: '', contactPhone: '',
        planName: 'Standard', maxStudents: '300', notes: '',
        adminFullName: '', adminEmail: '', adminPhone: '', adminTemporaryPassword: 'Password@123',
        academicYearName: '2026-27',
      });
      invalidateAll();
    },
    onError: (err) => push('error', err, tr('Failed to create institute.')),
  });

  const updateTenantMut = useMutation({
    mutationFn: () => apiRequest<TenantSummary>(`/super-admin/tenants/${editingTenant!.id}`, {
      method: 'PUT',
      body: JSON.stringify({ ...editForm, maxStudents: Number(editForm.maxStudents) || 300 }),
    }),
    onSuccess: (updated) => {
      push('success', tr('{name} updated.', { name: updated.name }));
      setEditingTenant(null);
      invalidateAll();
    },
    onError: (err) => push('error', err, tr('Failed to update institute.')),
  });

  const toggleStatusMut = useMutation({
    mutationFn: (t: TenantSummary) => apiRequest<TenantSummary>(`/super-admin/tenants/${t.id}/status`, {
      method: 'PATCH',
      body: JSON.stringify({ isActive: !t.isActive }),
    }),
    onSuccess: (updated) => {
      push('success', updated.isActive ? tr('{name} activated.', { name: updated.name }) : tr('{name} suspended.', { name: updated.name }));
      invalidateAll();
    },
    onError: (err) => push('error', err, tr('Could not change institute status.')),
  });

  const createUserMut = useMutation({
    mutationFn: () => apiRequest<TenantUser>(`/super-admin/tenants/${inspectTenantId}/users`, {
      method: 'POST',
      body: JSON.stringify({
        roleCode: userForm.roleCode,
        fullName: userForm.fullName,
        email: userForm.email || null,
        phone: userForm.phone || null,
        temporaryPassword: userForm.temporaryPassword,
        employeeCode: userForm.employeeCode || null,
        qualification: userForm.qualification || null,
        admissionNumber: userForm.admissionNumber || null,
        sectionId: userForm.sectionId || null,
        rollNumber: userForm.rollNumber || null,
        occupation: userForm.occupation || null,
        relation: userForm.relation || null,
      }),
    }),
    onSuccess: (created) => {
      push('success', tr('{name} added as {roles}.', { name: created.fullName, roles: created.roles.join(', ') }));
      setAddUserOpen(false);
      setUserForm({
        roleCode: 'TEACHER', fullName: '', email: '', phone: '', temporaryPassword: 'Password@123',
        employeeCode: '', qualification: '', admissionNumber: '', sectionId: '', rollNumber: '',
        occupation: '', relation: 'Father',
      });
      invalidateAll();
    },
    onError: (err) => push('error', err, tr('Failed to add user.')),
  });

  const toggleUserStatusMut = useMutation({
    mutationFn: (u: TenantUser) => apiRequest<TenantUser>(`/super-admin/users/${u.id}/status`, {
      method: 'PATCH',
      body: JSON.stringify({ isActive: !u.isActive }),
    }),
    onSuccess: (updated) => {
      push('success', updated.isActive ? tr('{name} activated.', { name: updated.fullName }) : tr('{name} deactivated.', { name: updated.fullName }));
      invalidateAll();
    },
    onError: (err) => push('error', err, tr('Could not update user status.')),
  });

  const resetPwdMut = useMutation({
    mutationFn: () => apiRequest(`/super-admin/users/${resetTargetUser!.id}/reset-password`, {
      method: 'POST',
      body: JSON.stringify({ temporaryPassword: resetPwd, mustChangePassword: true }),
    }),
    onSuccess: () => {
      push('success', tr('Temporary password updated for {name}.', { name: resetTargetUser?.fullName ?? '' }));
      setResetTargetUser(null);
      setResetPwd('ResetPass@123');
    },
    onError: (err) => push('error', err, tr('Failed to reset password.')),
  });

  // Wording for the institute open in the directory (sections vs batches, teachers vs faculty).
  const dT = termsFor(detailQuery.data?.summary.instituteType);

  const allSections = useMemo(() => {
    const classes = detailQuery.data?.classes ?? [];
    const terms = termsFor(detailQuery.data?.summary.instituteType);
    return classes.flatMap((c) => c.sections.map((s) => ({
      id: s.sectionId,
      label: `${c.className} · ${terms.sectionLabel(s.name)}`,
    })));
  }, [detailQuery.data]);

  const openEdit = (t: TenantSummary) => {
    setEditForm({
      instituteType: t.instituteType ?? 'School',
      name: t.name,
      city: t.city ?? '',
      state: t.state ?? '',
      address: t.address ?? '',
      contactEmail: t.contactEmail ?? '',
      contactPhone: t.contactPhone ?? '',
      planName: t.planName,
      maxStudents: String(t.maxStudents),
      notes: t.notes ?? '',
    });
    setEditingTenant(t);
  };

  const handleManageWorkspace = (t: TenantSummary) => {
    enterTenant({ id: t.id, name: t.name, code: t.code, instituteType: t.instituteType, enabledModules: t.enabledModules ?? null });
    push('info', tr('Switched into {name} workspace.', { name: t.name }));
    navigate('/dashboard');
  };

  const overview = overviewQuery.data;
  const tenants = tenantsQuery.data ?? [];

  const handleCreateSubmit = (e: FormEvent) => {
    e.preventDefault();
    createTenantMut.mutate();
  };

  const filtered = Boolean(search.trim()) || statusFilter !== 'all';

  return (
    <div className="pb-8">
      <PageHeader
        title={tr('Institutes')}
        subtitle={tr('Every school and coaching class on ClassDesk. Open one to work inside it.')}
        actions={
          <>
            <Button variant="secondary" size="sm" onClick={invalidateAll}>
              <RefreshCw className={`h-3.5 w-3.5 ${overviewQuery.isFetching || tenantsQuery.isFetching ? 'animate-spin' : ''}`} /> {tr('Refresh')}
            </Button>
            <Button size="sm" onClick={() => setCreateOpen(true)}>
              <Plus className="h-4 w-4" /> {tr('Add institute')}
            </Button>
          </>
        }
      />

      {/* Platform totals — one card, hairline dividers at any column count */}
      {overviewQuery.isLoading ? (
        <Spinner />
      ) : overview ? (
        <div className="mb-6 grid grid-cols-2 gap-px overflow-hidden rounded-2xl border border-line bg-line shadow-xs @xl:grid-cols-3 @3xl:grid-cols-6">
          <Metric
            index={0}
            icon={<Building2 className="h-3.5 w-3.5" />}
            label={tr('Institutes')}
            value={<AnimatedNumber value={overview.totalInstitutes} />}
            sub={[
              overview.schoolCount === 1
                ? tr('{n} school', { n: overview.schoolCount ?? 0 })
                : tr('{n} schools', { n: overview.schoolCount ?? 0 }),
              tr('{n} coaching', { n: overview.coachingCount ?? 0 }),
              ...(overview.suspendedInstitutes ? [tr('{n} suspended', { n: overview.suspendedInstitutes })] : []),
            ].join(' · ')}
          />
          <Metric
            index={1}
            icon={<ShieldCheck className="h-3.5 w-3.5" />}
            label={tr('Admins & staff')}
            value={<AnimatedNumber value={overview.totalAdmins + overview.totalAccountants} />}
            sub={overview.totalAccountants === 1
              ? tr('incl. {n} accountant', { n: overview.totalAccountants })
              : tr('incl. {n} accountants', { n: overview.totalAccountants })}
          />
          <Metric index={2} icon={<Users className="h-3.5 w-3.5" />} label={tr('Teaching staff')} value={<AnimatedNumber value={overview.totalTeachers} />} sub={tr('{n} classes & courses', { n: overview.totalClasses })} />
          <Metric index={3} icon={<GraduationCap className="h-3.5 w-3.5" />} label={tr('Students')} value={<AnimatedNumber value={overview.totalStudents} />} sub={tr('Across all institutes')} />
          <Metric index={4} icon={<HeartHandshake className="h-3.5 w-3.5" />} label={tr('Parents')} value={<AnimatedNumber value={overview.totalParents} />} sub={tr('Linked to a child')} />
          <Metric
            index={5}
            icon={<Wallet className="h-3.5 w-3.5" />}
            label={tr('Fees collected')}
            value={<AnimatedNumber value={overview.totalFeesCollectedMinor} format={formatInr} />}
            sub={tr('{amount} pending', { amount: formatInr(overview.totalFeesPendingMinor) })}
          />
        </div>
      ) : null}

      {/* Toolbar */}
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="relative w-full max-w-xs">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
          <Input
            placeholder={tr('Search name, code, city or email')}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="pl-9"
            aria-label={tr('Search institutes')}
          />
        </div>
        <div className="inline-flex rounded-lg border border-line bg-surface-2 p-0.5" role="group" aria-label={tr('Filter by status')}>
          {(['all', 'active', 'suspended'] as const).map((st) => (
            <button
              key={st}
              type="button"
              onClick={() => setStatusFilter(st)}
              aria-pressed={statusFilter === st}
              className={`h-7 cursor-pointer rounded-md px-3 text-xs font-semibold capitalize transition-colors ${
                statusFilter === st
                  ? 'bg-surface text-slate-900 shadow-xs dark:text-white'
                  : 'text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
              }`}
            >
              {st === 'all' ? tr('All') : st === 'active' ? tr('Active') : tr('Suspended')}
            </button>
          ))}
        </div>
        {!tenantsQuery.isLoading && (
          <span className="ml-auto text-xs tabular-nums text-slate-500">
            {tenants.length === 1 ? tr('{n} institute', { n: tenants.length }) : tr('{n} institutes', { n: tenants.length })}
          </span>
        )}
      </div>

      {/* Institutes */}
      {tenantsQuery.isLoading ? (
        <Spinner />
      ) : tenants.length === 0 ? (
        <Card className="p-8">
          <EmptyState
            icon={<Building2 className="h-6 w-6" />}
            title={filtered ? tr('No institutes match') : tr('No institutes yet')}
            description={
              filtered
                ? tr('Try a different search or status filter.')
                : tr('Add your first school or coaching class. It gets its own workspace and an admin login.')
            }
            action={!filtered ? <Button onClick={() => setCreateOpen(true)}><Plus className="h-4 w-4" /> {tr('Add institute')}</Button> : undefined}
          />
        </Card>
      ) : (
        <div className="cd-stagger grid gap-4 @3xl:grid-cols-2" style={{ ['--cd-step' as string]: '50ms' }}>
          {tenants.map((t) => {
            const totalFees = t.feesCollectedMinor + t.feesPendingMinor;
            const feePct = totalFees > 0 ? Math.round((t.feesCollectedMinor / totalFees) * 100) : 0;
            const seatPct = t.maxStudents > 0 ? Math.round((t.studentCount / t.maxStudents) * 100) : 0;
            const toggling = toggleStatusMut.isPending && toggleStatusMut.variables?.id === t.id;
            const tT = termsFor(t.instituteType);
            return (
              <Card key={t.id} className="cd-spotlight group flex flex-col p-5 hover:border-line-strong">
                <div className="flex items-start gap-3">
                  <Avatar name={t.name} size="md" tone={t.isActive ? 'indigo' : 'amber'} />
                  <div className="min-w-0 flex-1">
                    <h2 className="truncate font-display text-[15px] font-bold text-slate-900 dark:text-white">{t.name}</h2>
                    <div className="mt-0.5 flex flex-wrap items-center gap-x-1.5 gap-y-0.5 text-xs text-slate-500">
                      <span className="font-semibold text-slate-600 dark:text-slate-300">{t.code}</span>
                      <span className="text-slate-300 dark:text-slate-600">·</span>
                      <span className="inline-flex items-center gap-1">
                        {tT.isCoaching ? <BookOpen className="h-3 w-3" /> : <School className="h-3 w-3" />}
                        {tr(INSTITUTE_TYPE_LABEL[tT.type])}
                      </span>
                    </div>
                    {(t.city || t.state) && (
                      <div className="mt-0.5 flex items-center gap-1 truncate text-xs text-slate-500">
                        <MapPin className="h-3 w-3 shrink-0" />
                        <span className="truncate">{[t.city, t.state].filter(Boolean).join(', ')}</span>
                      </div>
                    )}
                    {t.contactEmail && <div className="mt-0.5 truncate text-xs text-slate-500">{t.contactEmail}</div>}
                  </div>
                  <div className="flex shrink-0 flex-col items-end gap-1.5">
                    <Badge tone={t.isActive ? 'success' : 'warning'} dot>{t.isActive ? tr('Active') : tr('Suspended')}</Badge>
                    <Badge tone={PLAN_TONE[t.planName] ?? 'neutral'}>{t.planName}</Badge>
                  </div>
                </div>

                <dl className="mt-4 grid grid-cols-5 divide-x divide-line rounded-xl border border-line">
                  {([
                    [tr('Admins'), t.adminCount],
                    [tT.Teachers, t.teacherCount],
                    [tr('Students'), t.studentCount],
                    [tr('Parents'), t.parentCount],
                    [tT.Classes, t.classCount],
                  ] as const).map(([label, value]) => (
                    <div key={label} className="flex flex-col-reverse px-1 py-2 text-center">
                      <dt className="text-[11px] text-slate-500">{label}</dt>
                      <dd className="font-display text-base font-bold tabular-nums text-slate-900 dark:text-white">{value}</dd>
                    </div>
                  ))}
                </dl>

                <div className="mt-4 space-y-3">
                  <ProgressRow
                    label={tr('Fees collected')}
                    detail={totalFees > 0
                      ? tr('{collected} of {total}', { collected: formatInr(t.feesCollectedMinor), total: formatInr(totalFees) })
                      : tr('No invoices yet')}
                    pct={feePct}
                    barClass="bg-emerald-500"
                  />
                  <ProgressRow
                    label={tr('Seats used')}
                    detail={tr('{used} of {max} students', { used: t.studentCount, max: t.maxStudents })}
                    pct={seatPct}
                    barClass={seatPct >= 90 ? 'bg-amber-500' : 'bg-indigo-500'}
                  />
                </div>

                <FeaturesRow tenant={t} onChange={() => setFeaturesTenant(t)} />

                <div className="mt-4 flex items-center gap-1 border-t border-line pt-3.5">
                  <Button
                    size="sm"
                    variant="ghost"
                    className="-ml-2"
                    onClick={() => { setInspectTenantId(t.id); setInspectTab('ALL'); setUserSearch(''); }}
                  >
                    <Users className="h-3.5 w-3.5" /> {tr('People & {classes}', { classes: tT.classes })}
                  </Button>
                  <IconAction label={tr('Edit details')} onClick={() => openEdit(t)}>
                    <Edit3 className="h-4 w-4" />
                  </IconAction>
                  {t.isActive ? (
                    <IconAction label={tr('Suspend {institute}', { institute: tT.institute })} tone="warn" onClick={() => setSuspendTarget(t)}>
                      <PauseCircle className="h-4 w-4" />
                    </IconAction>
                  ) : (
                    <Button size="sm" variant="secondary" loading={toggling} onClick={() => toggleStatusMut.mutate(t)}>
                      {!toggling && <PlayCircle className="h-3.5 w-3.5 text-emerald-600 dark:text-emerald-400" />} {tr('Activate')}
                    </Button>
                  )}
                  <Button size="sm" className="ml-auto" onClick={() => handleManageWorkspace(t)}>
                    {tr('Open workspace')} <ArrowRight className="h-3.5 w-3.5" />
                  </Button>
                </div>
              </Card>
            );
          })}
        </div>
      )}

      {/* Create Institute Modal */}
      <Modal
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        title={tr('Add a school or coaching class')}
        subtitle={tr('It gets its own workspace with starter fee heads, exam types, a grade scale and a first admin login.')}
        maxWidth="max-w-2xl"
      >
        <form onSubmit={handleCreateSubmit} className="space-y-5">
          <InstituteTypePicker value={newForm.instituteType} onChange={(v) => setNewForm({ ...newForm, instituteType: v })} />
          <div className="grid gap-3.5 sm:grid-cols-2">
            <Field label={tr('Short code')} hint={tr('Unique, letters and numbers (e.g. APEX, SUNRISE)')}>
              <Input
                value={newForm.code}
                onChange={(e) => setNewForm({ ...newForm, code: e.target.value.toUpperCase() })}
                placeholder="APEX"
                required
              />
            </Field>
            <Field label={newForm.instituteType === 'Coaching' ? tr('Coaching class name') : tr('School name')}>
              <Input
                value={newForm.name}
                onChange={(e) => setNewForm({ ...newForm, name: e.target.value })}
                placeholder={newForm.instituteType === 'Coaching' ? 'Apex Science Academy' : 'Sunrise Public School'}
                required
              />
            </Field>
            <Field label={tr('City')}>
              <Input value={newForm.city} onChange={(e) => setNewForm({ ...newForm, city: e.target.value })} placeholder="Pune" />
            </Field>
            <Field label={tr('State')}>
              <Input value={newForm.state} onChange={(e) => setNewForm({ ...newForm, state: e.target.value })} placeholder="Maharashtra" />
            </Field>
            <Field label={tr('Plan')}>
              <Select value={newForm.planName} onChange={(e) => setNewForm({ ...newForm, planName: e.target.value })}>
                <option value="Trial">Trial</option>
                <option value="Standard">Standard</option>
                <option value="Pro">Pro</option>
                <option value="Enterprise">Enterprise</option>
              </Select>
            </Field>
            <Field label={tr('Max students')}>
              <Input type="number" min={10} value={newForm.maxStudents} onChange={(e) => setNewForm({ ...newForm, maxStudents: e.target.value })} />
            </Field>
          </div>

          <div className="rounded-xl border border-line bg-surface-2 p-4">
            <div className="mb-3 flex items-center gap-2 text-sm font-semibold text-slate-800 dark:text-slate-200">
              <ShieldCheck className="h-4 w-4 text-indigo-500" /> {tr('First admin account')}
              <span className="text-xs font-normal text-slate-500">· {tr('they’ll set their own password at first sign-in')}</span>
            </div>
            <div className="grid gap-3.5 sm:grid-cols-2">
              <Field label={tr('Admin full name')}>
                <Input value={newForm.adminFullName} onChange={(e) => setNewForm({ ...newForm, adminFullName: e.target.value })} placeholder="Ramesh Kulkarni" required />
              </Field>
              <Field label={tr('Admin email')}>
                <Input type="email" value={newForm.adminEmail} onChange={(e) => setNewForm({ ...newForm, adminEmail: e.target.value })} placeholder="admin@apexacademy.in" required />
              </Field>
              <Field label={tr('Admin phone')}>
                <Input value={newForm.adminPhone} onChange={(e) => setNewForm({ ...newForm, adminPhone: e.target.value })} placeholder="+9198..." />
              </Field>
              <Field label={tr('Temporary password')}>
                <Input value={newForm.adminTemporaryPassword} onChange={(e) => setNewForm({ ...newForm, adminTemporaryPassword: e.target.value })} minLength={8} required />
              </Field>
            </div>
          </div>

          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setCreateOpen(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={createTenantMut.isPending}>
              {newForm.instituteType === 'Coaching' ? tr('Create coaching class') : tr('Create school')}
            </Button>
          </div>
        </form>
      </Modal>

      {/* Edit Institute Modal */}
      <Modal
        open={Boolean(editingTenant)}
        onClose={() => setEditingTenant(null)}
        title={editingTenant ? tr('Edit {name}', { name: editingTenant.name }) : tr('Edit institute')}
        maxWidth="max-w-2xl"
      >
        <form
          onSubmit={(e) => { e.preventDefault(); updateTenantMut.mutate(); }}
          className="space-y-4"
        >
          <InstituteTypePicker
            value={editForm.instituteType}
            onChange={(v) => setEditForm({ ...editForm, instituteType: v })}
            hint={tr('Changes only the words people see. All data stays as it is.')}
          />
          <div className="grid gap-3.5 sm:grid-cols-2">
            <Field label={tr('Name')}>
              <Input value={editForm.name} onChange={(e) => setEditForm({ ...editForm, name: e.target.value })} required />
            </Field>
            <Field label={tr('Plan')}>
              <Select value={editForm.planName} onChange={(e) => setEditForm({ ...editForm, planName: e.target.value })}>
                <option value="Trial">Trial</option>
                <option value="Standard">Standard</option>
                <option value="Pro">Pro</option>
                <option value="Enterprise">Enterprise</option>
              </Select>
            </Field>
            <Field label={tr('City')}>
              <Input value={editForm.city} onChange={(e) => setEditForm({ ...editForm, city: e.target.value })} />
            </Field>
            <Field label={tr('State')}>
              <Input value={editForm.state} onChange={(e) => setEditForm({ ...editForm, state: e.target.value })} />
            </Field>
            <Field label={tr('Contact email')}>
              <Input type="email" value={editForm.contactEmail} onChange={(e) => setEditForm({ ...editForm, contactEmail: e.target.value })} />
            </Field>
            <Field label={tr('Max students')}>
              <Input type="number" min={10} value={editForm.maxStudents} onChange={(e) => setEditForm({ ...editForm, maxStudents: e.target.value })} />
            </Field>
          </div>
          <Field label={tr('Notes')}>
            <Input value={editForm.notes} onChange={(e) => setEditForm({ ...editForm, notes: e.target.value })} />
          </Field>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setEditingTenant(null)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={updateTenantMut.isPending}>{tr('Save changes')}</Button>
          </div>
        </form>
      </Modal>

      {/* Features the institute can use */}
      <InstituteFeaturesModal tenant={featuresTenant} onClose={() => setFeaturesTenant(null)} />

      {/* Suspend confirmation */}
      <Modal
        open={Boolean(suspendTarget)}
        onClose={() => setSuspendTarget(null)}
        title={suspendTarget ? tr('Suspend {name}?', { name: suspendTarget.name }) : tr('Suspend institute?')}
        maxWidth="max-w-md"
      >
        <p className="text-sm leading-relaxed text-slate-600 dark:text-slate-300">
          {tr(
            'No one from this {institute} — staff, students or parents — will be able to sign in until you activate it again. Their records stay exactly as they are.',
            { institute: termsFor(suspendTarget?.instituteType).institute },
          )}
        </p>
        <div className="mt-6 flex justify-end gap-2">
          <Button variant="secondary" onClick={() => setSuspendTarget(null)}>{tr('Cancel')}</Button>
          <Button
            variant="danger"
            loading={toggleStatusMut.isPending}
            onClick={() => suspendTarget && toggleStatusMut.mutate(suspendTarget, { onSuccess: () => setSuspendTarget(null) })}
          >
            {tr('Suspend')}
          </Button>
        </div>
      </Modal>

      {/* Institute directory: people & classes */}
      <Modal
        open={Boolean(inspectTenantId)}
        onClose={() => setInspectTenantId(null)}
        title={detailQuery.data?.summary.name ?? tr('Directory')}
        subtitle={
          detailQuery.data
            ? `${detailQuery.data.summary.code}${detailQuery.data.activeAcademicYear ? ` · ${dT.AcademicYear} ${detailQuery.data.activeAcademicYear}` : ''}`
            : tr('Loading…')
        }
        maxWidth="max-w-5xl"
      >
        <Tabs
          className="!mb-4"
          value={inspectTab}
          onChange={setInspectTab}
          tabs={[
            ...ROLE_TABS.map((tab) => ({ value: tab, label: tab === 'TEACHER' ? dT.Teachers : tr(ROLE_TAB_LABEL[tab]) })),
            { value: 'CLASSES' as const, label: dT.Classes, icon: <Layers className="h-3.5 w-3.5" /> },
          ]}
          trailing={
            <div className="flex items-center gap-2 pb-2">
              <Button size="sm" variant="secondary" onClick={() => setAddUserOpen(true)}>
                <UserPlus className="h-3.5 w-3.5" /> {tr('Add person')}
              </Button>
              {detailQuery.data && (
                <Button size="sm" onClick={() => handleManageWorkspace(detailQuery.data.summary)}>
                  {tr('Open workspace')} <ArrowRight className="h-3.5 w-3.5" />
                </Button>
              )}
            </div>
          }
        />

        {inspectTab === 'CLASSES' ? (
          detailQuery.isLoading ? (
            <Spinner />
          ) : (detailQuery.data?.classes ?? []).length === 0 ? (
            <EmptyState
              icon={<Layers className="h-5 w-5" />}
              title={tr('No {classes} yet', { classes: dT.classes })}
              description={tr('Open the workspace to add {classes}, {sections} and subjects.', { classes: dT.classes, sections: dT.sections })}
            />
          ) : (
            <div className="grid gap-3 sm:grid-cols-2">
              {detailQuery.data!.classes.map((cls) => (
                <div key={cls.classRoomId} className="overflow-hidden rounded-xl border border-line">
                  <div className="flex items-center justify-between border-b border-line bg-surface-2 px-4 py-2.5">
                    <span className="font-display text-sm font-bold text-slate-900 dark:text-white">{cls.className}</span>
                    <span className="text-xs text-slate-500">
                      {dT.count(cls.sections.length, 'section')}
                    </span>
                  </div>
                  {cls.sections.length === 0 ? (
                    <p className="px-4 py-3 text-xs text-slate-500">{tr('No {sections} yet.', { sections: dT.sections })}</p>
                  ) : (
                    <ul className="divide-y divide-line">
                      {cls.sections.map((sec) => {
                        const fill = sec.capacity > 0 ? Math.min(100, Math.round((sec.studentCount / sec.capacity) * 100)) : 0;
                        return (
                          <li key={sec.sectionId} className="flex items-center gap-3 px-4 py-2.5 text-xs">
                            <div className="min-w-0 flex-1">
                              <div className="font-semibold text-slate-800 dark:text-slate-200">
                                {dT.sectionLabel(sec.name)}
                              </div>
                              <div className="truncate text-slate-500">{sec.classTeacherName ?? tr('No {classTeacher}', { classTeacher: dT.classTeacher })}</div>
                            </div>
                            <div className="w-24 shrink-0">
                              <div className="text-right tabular-nums text-slate-600 dark:text-slate-300">
                                {sec.studentCount}<span className="text-slate-400"> / {sec.capacity}</span>
                              </div>
                              <div className="mt-1 h-1 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                                <div className={`cd-bar-grow h-full rounded-full ${fill >= 90 ? 'bg-amber-500' : 'bg-indigo-500'}`} style={{ width: `${fill}%` }} />
                              </div>
                            </div>
                          </li>
                        );
                      })}
                    </ul>
                  )}
                </div>
              ))}
            </div>
          )
        ) : (
          <div className="overflow-hidden rounded-xl border border-line">
            <div className="flex items-center gap-3 border-b border-line p-3">
              <div className="relative w-full max-w-xs">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
                <Input
                  value={userSearch}
                  onChange={(e) => setUserSearch(e.target.value)}
                  placeholder={tr('Search name, email or phone')}
                  className="pl-9"
                  aria-label={tr('Search people')}
                />
              </div>
              {!usersQuery.isLoading && (
                <span className="ml-auto text-xs tabular-nums text-slate-500">
                  {(usersQuery.data ?? []).length === 1
                    ? tr('{n} person', { n: 1 })
                    : tr('{n} people', { n: (usersQuery.data ?? []).length })}
                </span>
              )}
            </div>

            {usersQuery.isLoading ? (
              <Spinner />
            ) : (usersQuery.data ?? []).length === 0 ? (
              <div className="p-5">
                <EmptyState
                  icon={<Users className="h-5 w-5" />}
                  title={tr('No one here yet')}
                  description={userSearch ? tr('Try a different search.') : tr('Add an admin, {teacher}, student or parent.', { teacher: dT.teacher })}
                />
              </div>
            ) : (
              <div className="max-h-[52vh] overflow-auto">
                <table className="min-w-full text-left text-sm">
                  <thead className="sticky top-0 z-[1] bg-surface-2 text-xs text-slate-500">
                    <tr>
                      <th className="px-4 py-2.5 font-medium">{tr('Person')}</th>
                      <th className="px-4 py-2.5 font-medium">{tr('Role')}</th>
                      <th className="px-4 py-2.5 font-medium">{tr('Contact')}</th>
                      <th className="px-4 py-2.5 font-medium">{tr('{Cls} / child', { Cls: dT.Cls })}</th>
                      <th className="px-4 py-2.5 font-medium">{tr('Status')}</th>
                      <th className="px-4 py-2.5"><span className="sr-only">{tr('Actions')}</span></th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {(usersQuery.data ?? []).map((u) => (
                      <tr key={u.id} className="transition-colors hover:bg-surface-2">
                        <td className="px-4 py-2.5">
                          <div className="flex items-center gap-2.5">
                            <Avatar
                              name={u.fullName}
                              size="sm"
                              tone={u.roles.includes('ADMIN') ? 'indigo' : u.roles.includes('TEACHER') ? 'violet' : u.roles.includes('PARENT') ? 'amber' : 'emerald'}
                            />
                            <div className="min-w-0">
                              <div className="truncate font-medium text-slate-900 dark:text-white">{u.fullName}</div>
                              {u.profileCode && <div className="text-xs text-slate-500">{u.profileCode}</div>}
                            </div>
                          </div>
                        </td>
                        <td className="px-4 py-2.5">
                          <div className="flex flex-wrap gap-1">
                            {u.roles.map((r) => (
                              <Badge key={r} tone={ROLE_TONE[r] ?? 'neutral'}>{r === 'TEACHER' ? dT.Teacher : ROLE_LABEL[r] ? tr(ROLE_LABEL[r]) : r}</Badge>
                            ))}
                          </div>
                        </td>
                        <td className="px-4 py-2.5 text-xs">
                          <div className="text-slate-700 dark:text-slate-300">{u.email ?? <span className="text-slate-400">—</span>}</div>
                          {u.phone && <div className="text-slate-500">{u.phone}</div>}
                        </td>
                        <td className="px-4 py-2.5 text-xs text-slate-600 dark:text-slate-300">
                          {u.classSectionLabel && <div>{u.classSectionLabel}</div>}
                          {u.linkedChildren.length > 0 && <div className="text-slate-500">{u.linkedChildren.join(', ')}</div>}
                          {!u.classSectionLabel && u.linkedChildren.length === 0 && <span className="text-slate-400">—</span>}
                        </td>
                        <td className="px-4 py-2.5">
                          <div className="flex flex-col items-start gap-1">
                            <StatusBadge active={u.isActive} />
                            {u.mustChangePassword && <span className="text-[11px] text-amber-700 dark:text-amber-400">{tr('Temporary password')}</span>}
                          </div>
                        </td>
                        <td className="px-4 py-2.5 text-right">
                          <div className="inline-flex items-center gap-0.5">
                            <IconAction label={tr('Reset password')} onClick={() => { setResetTargetUser(u); setResetPwd('ResetPass@123'); }}>
                              <KeyRound className="h-4 w-4" />
                            </IconAction>
                            <IconAction
                              label={u.isActive ? tr('Deactivate account') : tr('Activate account')}
                              onClick={() => toggleUserStatusMut.mutate(u)}
                              tone={u.isActive ? 'warn' : 'success'}
                            >
                              {u.isActive ? <PauseCircle className="h-4 w-4" /> : <PlayCircle className="h-4 w-4" />}
                            </IconAction>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}
      </Modal>

      {/* Add User Modal */}
      <Modal
        open={addUserOpen}
        onClose={() => setAddUserOpen(false)}
        title={tr('Add a person')}
        subtitle={detailQuery.data
          ? tr('Creates their login at {name}, with a profile that matches their role.', { name: detailQuery.data.summary.name })
          : tr('Creates their login at this institute, with a profile that matches their role.')}
      >
        <form onSubmit={(e) => { e.preventDefault(); createUserMut.mutate(); }} className="space-y-4">
          <div className="grid gap-3.5 sm:grid-cols-2">
            <Field label={tr('Role')}>
              <Select value={userForm.roleCode} onChange={(e) => setUserForm({ ...userForm, roleCode: e.target.value })}>
                <option value="ADMIN">{tr('Admin')}</option>
                <option value="ACCOUNTANT">{tr('Accountant')}</option>
                <option value="TEACHER">{dT.Teacher}</option>
                <option value="STUDENT">{tr('Student')}</option>
                <option value="PARENT">{tr('Parent')}</option>
              </Select>
            </Field>
            <Field label={tr('Full name')}>
              <Input value={userForm.fullName} onChange={(e) => setUserForm({ ...userForm, fullName: e.target.value })} required />
            </Field>
            <Field label={tr('Email')}>
              <Input type="email" value={userForm.email} onChange={(e) => setUserForm({ ...userForm, email: e.target.value })} />
            </Field>
            <Field label={tr('Phone')}>
              <Input value={userForm.phone} onChange={(e) => setUserForm({ ...userForm, phone: e.target.value })} placeholder="+9198..." />
            </Field>
          </div>
          <Field label={tr('Temporary password')} hint={tr('They’ll be asked to set a new one when they first sign in.')}>
            <Input value={userForm.temporaryPassword} onChange={(e) => setUserForm({ ...userForm, temporaryPassword: e.target.value })} minLength={8} required />
          </Field>

          {userForm.roleCode === 'TEACHER' && (
            <div className="grid gap-3.5 sm:grid-cols-2">
              <Field label={tr('Employee code (optional)')}>
                <Input value={userForm.employeeCode} onChange={(e) => setUserForm({ ...userForm, employeeCode: e.target.value })} placeholder={tr('Auto-generated if blank')} />
              </Field>
              <Field label={tr('Qualification')}>
                <Input value={userForm.qualification} onChange={(e) => setUserForm({ ...userForm, qualification: e.target.value })} placeholder="M.Sc., B.Ed." />
              </Field>
            </div>
          )}

          {userForm.roleCode === 'STUDENT' && (
            <div className="grid gap-3.5 sm:grid-cols-2">
              <Field label={tr('Admission number (optional)')}>
                <Input value={userForm.admissionNumber} onChange={(e) => setUserForm({ ...userForm, admissionNumber: e.target.value })} placeholder={tr('Auto-generated if blank')} />
              </Field>
              <Field label={tr('{Cls} & {section}', { Cls: dT.Cls, section: dT.section })}>
                <Select value={userForm.sectionId} onChange={(e) => setUserForm({ ...userForm, sectionId: e.target.value })}>
                  <option value="">{tr('Assign later')}</option>
                  {allSections.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}
                </Select>
              </Field>
            </div>
          )}

          {userForm.roleCode === 'PARENT' && (
            <div className="grid gap-3.5 sm:grid-cols-2">
              <Field label={tr('Relation')}>
                <Input value={userForm.relation} onChange={(e) => setUserForm({ ...userForm, relation: e.target.value })} />
              </Field>
              <Field label={tr('Occupation')}>
                <Input value={userForm.occupation} onChange={(e) => setUserForm({ ...userForm, occupation: e.target.value })} />
              </Field>
            </div>
          )}

          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setAddUserOpen(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={createUserMut.isPending}>{tr('Create account')}</Button>
          </div>
        </form>
      </Modal>

      {/* Reset User Password Modal */}
      <Modal
        open={Boolean(resetTargetUser)}
        onClose={() => setResetTargetUser(null)}
        title={tr('Reset password')}
        subtitle={resetTargetUser
          ? tr('{name} will be signed out and asked to choose a new password next time.', { name: resetTargetUser.fullName })
          : tr('They will be signed out and asked to choose a new password next time.')}
      >
        <form onSubmit={(e) => { e.preventDefault(); resetPwdMut.mutate(); }} className="space-y-4">
          <Field label={tr('New temporary password')}>
            <Input value={resetPwd} onChange={(e) => setResetPwd(e.target.value)} minLength={8} required />
          </Field>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setResetTargetUser(null)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={resetPwdMut.isPending}>{tr('Reset password')}</Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}

/** One platform total. The cell stays solid (it draws the hairline grid); only its content rises in, one cell after another. */
function Metric({ icon, label, value, sub, index = 0 }: { icon: ReactNode; label: string; value: ReactNode; sub: string; index?: number }) {
  return (
    <div className="min-w-0 bg-surface px-4 py-3.5">
      <div className="cd-rise" style={delayStyle(60 + index * 50, { ['--cd-rise-y' as string]: '6px' })}>
        <div className="flex items-center gap-1.5 text-xs text-slate-500">
          <span className="text-slate-400">{icon}</span>
          {label}
        </div>
        <div className="mt-1 truncate font-display text-xl font-bold tabular-nums text-slate-900 dark:text-white">{value}</div>
        <div className="mt-0.5 truncate text-[11px] text-slate-500">{sub}</div>
      </div>
    </div>
  );
}

const INSTITUTE_TYPE_OPTIONS: { value: InstituteType; words: string; icon: ReactNode }[] = [
  { value: 'School', words: 'Classes, sections, teachers', icon: <School className="h-4 w-4" /> },
  { value: 'Coaching', words: 'Courses, batches, faculty', icon: <BookOpen className="h-4 w-4" /> },
];

/** School vs coaching class — features are the same; it sets the words used across the web and app. */
function InstituteTypePicker({ value, onChange, hint }: { value: InstituteType; onChange: (v: InstituteType) => void; hint?: string }) {
  return (
    <div className="space-y-1.5">
      <div id="cd-institute-type" className="text-[12.5px] font-medium text-slate-700 dark:text-slate-300">{tr('Type')}</div>
      <div role="radiogroup" aria-labelledby="cd-institute-type" className="grid grid-cols-2 gap-2.5">
        {INSTITUTE_TYPE_OPTIONS.map((o) => {
          const on = value === o.value;
          return (
            <button
              key={o.value}
              type="button"
              role="radio"
              aria-checked={on}
              onClick={() => onChange(o.value)}
              className={`flex cursor-pointer items-center gap-3 rounded-xl border px-3.5 py-3 text-left transition-colors focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 ${
                on
                  ? 'border-indigo-500 bg-indigo-50/70 ring-1 ring-indigo-500 dark:border-indigo-400 dark:bg-indigo-500/10 dark:ring-indigo-400'
                  : 'border-line bg-surface hover:bg-surface-2'
              }`}
            >
              <span
                className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-lg ${
                  on ? 'bg-indigo-600 text-white' : 'bg-surface-2 text-slate-500 dark:text-slate-400'
                }`}
              >
                {o.icon}
              </span>
              <span className="min-w-0">
                <span className="block text-sm font-semibold text-slate-900 dark:text-white">{tr(INSTITUTE_TYPE_LABEL[o.value])}</span>
                <span className="block truncate text-xs text-slate-500">{tr(o.words)}</span>
              </span>
            </button>
          );
        })}
      </div>
      {hint && <p className="text-[11.5px] leading-snug text-slate-500 dark:text-slate-400">{hint}</p>}
    </div>
  );
}

function ProgressRow({ label, detail, pct, barClass }: { label: string; detail: string; pct: number; barClass: string }) {
  return (
    <div>
      <div className="flex items-baseline justify-between gap-3 text-xs">
        <span className="font-medium text-slate-700 dark:text-slate-300">
          {label} <span className="font-normal tabular-nums text-slate-500">· {pct}%</span>
        </span>
        <span className="truncate tabular-nums text-slate-500">{detail}</span>
      </div>
      <div className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
        <div
          className={`cd-bar-grow h-full rounded-full transition-[width] duration-700 ease-out ${barClass}`}
          style={delayStyle(260, { width: `${Math.min(100, Math.max(0, pct))}%` })}
        />
      </div>
    </div>
  );
}

const ICON_ACTION_TONE = {
  default: 'text-slate-500 hover:bg-slate-100 hover:text-slate-900 dark:text-slate-400 dark:hover:bg-white/[0.06] dark:hover:text-white',
  warn: 'text-slate-500 hover:bg-amber-50 hover:text-amber-700 dark:text-slate-400 dark:hover:bg-amber-500/10 dark:hover:text-amber-400',
  success: 'text-emerald-600 hover:bg-emerald-50 hover:text-emerald-700 dark:text-emerald-400 dark:hover:bg-emerald-500/10',
} as const;

/** Compact icon-only action (32px) — matches `Button size="sm"` height in card footers and table rows. */
function IconAction({
  label,
  tone = 'default',
  children,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { label: string; tone?: keyof typeof ICON_ACTION_TONE }) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      className={`inline-flex h-8 w-8 shrink-0 cursor-pointer items-center justify-center rounded-lg transition-colors focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 ${ICON_ACTION_TONE[tone]}`}
      {...props}
    >
      {children}
    </button>
  );
}
