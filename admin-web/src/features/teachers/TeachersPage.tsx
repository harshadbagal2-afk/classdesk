import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Download, Edit2, Plus, Power, Search, Users } from 'lucide-react';
import { useAuth, useTerms, useToast } from '../../app/providers';
import {
  Avatar, Badge, Button, Card, EmptyState, ErrorState, Field, Input, Modal, PageHeader, Select, Spinner, StatusBadge,
} from '../../components/ui';
import { apiRequest, ApiClientError, downloadFile } from '../../lib/api';
import { localDateInput } from '../../lib/format';
import { tr } from '../../lib/i18n';
import type { PagedResult, TeacherListItem } from '../../types/api';

export function TeachersPage() {
  const { isAdmin } = useAuth();
  const { push } = useToast();
  const qc = useQueryClient();
  const T = useTerms();

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<TeacherListItem | null>(null);

  const teachersQ = useQuery({
    queryKey: ['teachers', search, statusFilter],
    queryFn: () => {
      const p = new URLSearchParams();
      if (search.trim()) p.set('search', search.trim());
      if (statusFilter) p.set('isActive', statusFilter);
      p.set('pageSize', '50');
      return apiRequest<PagedResult<TeacherListItem>>(`/teachers?${p}`);
    },
  });

  const toggleStatus = useMutation({
    mutationFn: ({ id, isActive }: { id: string; isActive: boolean }) =>
      apiRequest(`/teachers/${id}/status`, { method: 'PATCH', body: JSON.stringify({ isActive }) }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['teachers'] }); push('success', tr('{Teacher} status updated.', { Teacher: T.Teacher })); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <div>
      <PageHeader
        title={T.Teachers}
        subtitle={tr('{Teacher} accounts, {classTeacher} roles and subject load.', { Teacher: T.Teacher, classTeacher: T.classTeacher })}
        actions={
          isAdmin && (
            <>
              <Button size="sm" variant="secondary" onClick={() => downloadFile('/teachers/export', 'classdesk-teachers.xlsx')}>
                <Download className="h-4 w-4" /> {tr('Export')}
              </Button>
              <Button size="sm" onClick={() => { setEditing(null); setOpen(true); }}>
                <Plus className="h-4 w-4" /> {tr('Add {teacher}', { teacher: T.teacher })}
              </Button>
            </>
          )
        }
      />

      <Card className="overflow-hidden">
        <div className="flex flex-col gap-2.5 border-b border-line p-3 @2xl:flex-row @2xl:items-center">
          <div className="relative min-w-0 flex-1 @2xl:max-w-sm">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
            <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder={tr('Search name, employee code, email or phone')} className="pl-9" />
          </div>
          <Select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} className="@2xl:w-40" aria-label={tr('Status')}>
            <option value="">{tr('All statuses')}</option>
            <option value="true">{tr('Active')}</option>
            <option value="false">{tr('Inactive')}</option>
          </Select>
          {teachersQ.data && (
            <span className="shrink-0 text-xs font-medium text-slate-500 tabular-nums @2xl:ml-auto dark:text-slate-400">
              {T.count(teachersQ.data.totalCount ?? teachersQ.data.items.length, 'teacher')}
            </span>
          )}
        </div>
        {teachersQ.isLoading ? (
          <Spinner />
        ) : teachersQ.isError ? (
          <div className="p-4"><ErrorState message={teachersQ.error.message} onRetry={() => teachersQ.refetch()} /></div>
        ) : (teachersQ.data?.items.length ?? 0) === 0 ? (
          <div className="p-6">
            <EmptyState
              icon={<Users className="h-5 w-5" />}
              title={tr('No {teachers} found', { teachers: T.teachers })}
              description={tr('Add your first {teacher} account to assign {classes}, subjects, and timetables.', { teacher: T.teacher, classes: T.classes })}
            />
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="border-b border-slate-200 bg-slate-50/80 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:border-slate-800 dark:bg-slate-800/40">
                <tr>
                  <th className="px-4 py-3">{T.Teacher}</th>
                  <th className="px-4 py-3">{tr('Employee code')}</th>
                  <th className="px-4 py-3">{tr('Qualification')}</th>
                  <th className="px-4 py-3">{tr('{ClassTeacher} of', { ClassTeacher: T.ClassTeacher })}</th>
                  <th className="px-4 py-3">{tr('Subjects')}</th>
                  <th className="px-4 py-3">{tr('Status')}</th>
                  {isAdmin && <th className="px-4 py-3 text-right">{tr('Actions')}</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {teachersQ.data!.items.map((t) => {
                  const justToggled = toggleStatus.isSuccess && toggleStatus.variables?.id === t.id;
                  return (
                  <tr key={t.id} className="transition-colors duration-150 hover:bg-indigo-50/40 dark:hover:bg-indigo-950/20">
                    <td className="px-4 py-3.5">
                      <div className="flex items-center gap-3">
                        <Avatar name={t.fullName} size="sm" tone="emerald" />
                        <div>
                          <div className="font-semibold text-slate-900 dark:text-white">{t.fullName}</div>
                          <div className="text-xs text-slate-500">{t.email ?? t.phone ?? '—'}</div>
                        </div>
                      </div>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-[12.5px] font-medium text-slate-600 dark:text-slate-300">{t.employeeCode}</td>
                    <td className="max-w-[220px] px-4 py-3 text-xs leading-relaxed text-slate-600 dark:text-slate-300">{t.qualification ?? '—'}</td>
                    <td className="px-4 py-3 text-xs">
                      {t.classTeacherOf.length === 0 ? <span className="text-slate-400">—</span> : (
                        <div className="flex flex-wrap gap-1">
                          {t.classTeacherOf.map((lbl) => <Badge key={lbl} tone="brand">{lbl}</Badge>)}
                        </div>
                      )}
                    </td>
                    <td className="px-4 py-3 tabular-nums text-xs font-semibold">{t.assignedSubjectsCount}</td>
                    <td className="px-4 py-3">
                      {/* Re-keyed on the status so the new badge pops in after a toggle */}
                      <span key={String(t.isActive)} className={`inline-flex ${justToggled ? 'cd-pop' : ''}`}><StatusBadge active={t.isActive} /></span>
                    </td>
                    {isAdmin && (
                      <td className="px-4 py-3">
                        <div className="flex justify-end gap-1">
                          <button
                            type="button"
                            onClick={() => { setEditing(t); setOpen(true); }}
                            aria-label={tr('Edit {name}', { name: t.fullName })}
                            title={tr('Edit {name}', { name: t.fullName })}
                            className="rounded-lg p-1.5 text-slate-500 transition-[color,background-color,scale] duration-150 hover:bg-slate-100 hover:text-indigo-600 active:scale-90 cursor-pointer dark:hover:bg-white/[0.06]"
                          >
                            <Edit2 className="h-4 w-4" />
                          </button>
                          <button
                            type="button"
                            onClick={() => toggleStatus.mutate({ id: t.id, isActive: !t.isActive })}
                            aria-label={t.isActive ? tr('Deactivate') : tr('Activate')}
                            title={t.isActive ? tr('Deactivate') : tr('Activate')}
                            className={`rounded-lg p-1.5 transition-[color,background-color,scale] duration-150 active:scale-90 cursor-pointer ${t.isActive ? 'text-slate-500 hover:bg-rose-50 hover:text-rose-600 dark:hover:bg-rose-500/10' : 'text-emerald-600 hover:bg-emerald-50 dark:hover:bg-emerald-500/10'}`}
                          >
                            <Power className="h-4 w-4" />
                          </button>
                        </div>
                      </td>
                    )}
                  </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {open && (
        <TeacherFormModal
          open={open}
          editing={editing}
          onClose={() => setOpen(false)}
          onSaved={() => { qc.invalidateQueries({ queryKey: ['teachers'] }); qc.invalidateQueries({ queryKey: ['system-info'] }); setOpen(false); }}
        />
      )}
    </div>
  );
}

function TeacherFormModal({
  open, editing, onClose, onSaved,
}: {
  open: boolean; editing: TeacherListItem | null; onClose: () => void; onSaved: () => void;
}) {
  const { push } = useToast();
  const T = useTerms();
  const [form, setForm] = useState({
    employeeCode: editing?.employeeCode ?? '',
    fullName: editing?.fullName ?? '',
    email: editing?.email ?? '',
    phone: editing?.phone ?? '',
    qualification: editing?.qualification ?? '',
    joinedOn: editing?.joinedOn ?? localDateInput(),
  });

  const save = useMutation({
    mutationFn: () => {
      const payload = {
        ...form,
        employeeCode: form.employeeCode || null,
        email: form.email || null,
        phone: form.phone || null,
        qualification: form.qualification || null,
      };
      return editing
        ? apiRequest(`/teachers/${editing.id}`, { method: 'PUT', body: JSON.stringify(payload) })
        : apiRequest('/teachers', { method: 'POST', body: JSON.stringify(payload) });
    },
    onSuccess: () => {
      push('success', editing ? tr('{Teacher} updated.', { Teacher: T.Teacher }) : tr('{Teacher} created.', { Teacher: T.Teacher }));
      onSaved();
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Modal open={open} onClose={onClose} title={editing ? tr('Edit {teacher}', { teacher: T.teacher }) : tr('Add {teacher}', { teacher: T.teacher })}
      subtitle={editing
        ? tr('Code: {code}', { code: editing.employeeCode })
        : tr('Temporary password: {password} (they set their own at first sign-in).', { password: 'Teacher@123' })}>
      <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate(); }} className="space-y-4">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label={tr('Full name')}><Input value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} required /></Field>
          <Field label={tr('Employee code')} hint={tr('Optional — auto-generated if empty')}>
            <Input value={form.employeeCode} onChange={(e) => setForm({ ...form, employeeCode: e.target.value })} disabled={Boolean(editing)} />
          </Field>
          <Field label={tr('Email')}><Input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></Field>
          <Field label={tr('Phone')}><Input value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} placeholder="+9198..." /></Field>
          <Field label={tr('Qualification')}><Input value={form.qualification} onChange={(e) => setForm({ ...form, qualification: e.target.value })} placeholder="M.Sc., B.Ed." /></Field>
          <Field label={tr('Joined on')}><Input type="date" value={form.joinedOn} onChange={(e) => setForm({ ...form, joinedOn: e.target.value })} required /></Field>
        </div>
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button type="submit" loading={save.isPending}>{editing ? tr('Save changes') : tr('Add {teacher}', { teacher: T.teacher })}</Button>
        </div>
      </form>
    </Modal>
  );
}
