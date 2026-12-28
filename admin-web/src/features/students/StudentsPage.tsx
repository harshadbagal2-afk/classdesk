import { useEffect, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Camera, Download, Edit2, Eye, FileSpreadsheet, GraduationCap, Plus, Power, Search, Upload,
} from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Avatar, Badge, Button, Card, EmptyState, ErrorState, Field, Input, Modal, PageHeader, Select, Spinner, StatusBadge,
} from '../../components/ui';
import { apiRequest, apiUrl, ApiClientError, downloadFile, ensureAccessToken } from '../../lib/api';
import { fmtDate } from '../../lib/format';
import { tr } from '../../lib/i18n';
import { translateServerMessage } from '../../lib/serverMessages';
import { AnimatedNumber } from '../../lib/motion';
import type { ClassRoom, PagedResult, StudentDetail, StudentImportResult, StudentListItem } from '../../types/api';

/** Gender values from the API, shown in the current language. */
function genderLabel(g: string | null | undefined): string | null {
  switch (g) {
    case 'Male': return tr('Male');
    case 'Female': return tr('Female');
    case 'Other': return tr('Other');
    case 'Unspecified': return tr('Unspecified');
    default: return g ?? null;
  }
}

/** Enrollment status values from the API, shown in the current language. */
function enrollmentStatusLabel(s: string): string {
  switch (s) {
    case 'Active': return tr('Active');
    case 'Promoted': return tr('Promoted');
    case 'Detained': return tr('Detained');
    case 'Transferred': return tr('Transferred');
    case 'Graduated': return tr('Graduated');
    default: return s;
  }
}

/** Parent relation is free text; the usual values are shown translated, anything else as typed. */
function relationLabel(r: string | null): string {
  switch ((r ?? '').trim().toLowerCase()) {
    case '': return tr('Parent');
    case 'father': return tr('Father');
    case 'mother': return tr('Mother');
    case 'guardian': return tr('Guardian');
    default: return r as string;
  }
}

export function StudentsPage() {
  const { isAdmin, isAccountant } = useAuth();
  // Teachers can look students up; exporting the whole list is for admins and accountants.
  const canExport = isAdmin || isAccountant;
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const T = useTerms();

  const [search, setSearch] = useState('');
  const [classRoomId, setClassRoomId] = useState('');
  const [sectionId, setSectionId] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(1);

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<StudentDetail | null>(null);
  const [viewingId, setViewingId] = useState<string | null>(null);
  const [importOpen, setImportOpen] = useState(false);

  const classesQ = useQuery({
    queryKey: ['classes', selectedYearId],
    queryFn: () => apiRequest<ClassRoom[]>(`/academics/classes${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });

  const sectionsForFilter = classRoomId
    ? (classesQ.data ?? []).find((c) => c.id === classRoomId)?.sections ?? []
    : (classesQ.data ?? []).flatMap((c) => c.sections);

  const studentsQ = useQuery({
    queryKey: ['students', selectedYearId, search, classRoomId, sectionId, statusFilter, page],
    queryFn: () => {
      const p = new URLSearchParams();
      if (selectedYearId) p.set('academicYearId', selectedYearId);
      if (search.trim()) p.set('search', search.trim());
      if (classRoomId) p.set('classRoomId', classRoomId);
      if (sectionId) p.set('sectionId', sectionId);
      if (statusFilter) p.set('isActive', statusFilter);
      p.set('page', String(page));
      p.set('pageSize', '15');
      return apiRequest<PagedResult<StudentListItem>>(`/students?${p}`);
    },
  });

  const toggleStatus = useMutation({
    mutationFn: ({ id, isActive }: { id: string; isActive: boolean }) =>
      apiRequest(`/students/${id}/status`, { method: 'PATCH', body: JSON.stringify({ isActive }) }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['students'] });
      qc.invalidateQueries({ queryKey: ['classes'] });
      push('success', tr('Student status updated.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const openEdit = async (id: string) => {
    try {
      const detail = await apiRequest<StudentDetail>(`/students/${id}`);
      setEditing(detail);
      setFormOpen(true);
    } catch (e) {
      push('error', e, tr('Failed to load student.'));
    }
  };

  const handleExport = async () => {
    try {
      const p = new URLSearchParams();
      if (selectedYearId) p.set('academicYearId', selectedYearId);
      if (search.trim()) p.set('search', search.trim());
      if (classRoomId) p.set('classRoomId', classRoomId);
      if (sectionId) p.set('sectionId', sectionId);
      if (statusFilter) p.set('isActive', statusFilter);
      await downloadFile(`/students/export?${p}`, 'classdesk-students.xlsx');
      push('success', tr('Exported students to Excel.'));
    } catch (e) {
      push('error', e, tr('Export failed.'));
    }
  };

  return (
    <div>
      <PageHeader
        title={tr('Students')}
        subtitle={tr('Admissions, {cls} placement and parent contacts for every student.', { cls: T.cls })}
        actions={
          <>
            {canExport && (
              <Button variant="secondary" size="sm" onClick={handleExport}>
                <Download className="h-4 w-4" /> {tr('Export')}
              </Button>
            )}
            {isAdmin && (
              <>
                <Button variant="secondary" size="sm" onClick={() => setImportOpen(true)}>
                  <Upload className="h-4 w-4" /> {tr('Import')}
                </Button>
                <Button size="sm" onClick={() => { setEditing(null); setFormOpen(true); }}>
                  <Plus className="h-4 w-4" /> {tr('Add student')}
                </Button>
              </>
            )}
          </>
        }
      />

      <Card className="overflow-hidden">
        <div className="flex flex-col gap-2.5 border-b border-line p-3 @3xl:flex-row @3xl:items-center">
          <div className="relative min-w-0 flex-1 @3xl:max-w-sm">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
            <Input
              value={search}
              onChange={(e) => { setSearch(e.target.value); setPage(1); }}
              placeholder={tr('Search name, admission no., roll or phone')}
              className="pl-9"
            />
          </div>
          <div className="grid grid-cols-3 gap-2 @3xl:flex @3xl:[&_select]:w-40">
            <Select value={classRoomId} onChange={(e) => { setClassRoomId(e.target.value); setSectionId(''); setPage(1); }} aria-label={T.Cls}>
              <option value="">{tr('All {classes}', { classes: T.classes })}</option>
              {(classesQ.data ?? []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </Select>
            <Select value={sectionId} onChange={(e) => { setSectionId(e.target.value); setPage(1); }} aria-label={T.Section}>
              <option value="">{tr('All {sections}', { sections: T.sections })}</option>
              {sectionsForFilter.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
            </Select>
            <Select value={statusFilter} onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }} aria-label={tr('Status')}>
              <option value="">{tr('All statuses')}</option>
              <option value="true">{tr('Active')}</option>
              <option value="false">{tr('Inactive')}</option>
            </Select>
          </div>
          {studentsQ.data && (
            <span className="shrink-0 text-xs font-medium text-slate-500 tabular-nums @3xl:ml-auto dark:text-slate-400">
              {studentsQ.data.totalCount === 1
                ? tr('{n} student', { n: studentsQ.data.totalCount })
                : tr('{n} students', { n: studentsQ.data.totalCount })}
            </span>
          )}
        </div>
        {studentsQ.isLoading ? (
          <Spinner />
        ) : studentsQ.isError ? (
          <div className="p-4"><ErrorState message={studentsQ.error.message} onRetry={() => studentsQ.refetch()} /></div>
        ) : (studentsQ.data?.items.length ?? 0) === 0 ? (
          <div className="p-6">
            <EmptyState
              icon={<GraduationCap className="h-5 w-5" />}
              title={tr('No students match your filters')}
              description={tr('Try clearing search filters, admit a new student, or bulk-import students from an Excel/CSV file.')}
              action={isAdmin && <Button size="sm" onClick={() => { setEditing(null); setFormOpen(true); }}><Plus className="h-4 w-4" /> {tr('Add student')}</Button>}
            />
          </div>
        ) : (
          <>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="border-b border-slate-200 bg-slate-50/80 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:border-slate-800 dark:bg-slate-800/40">
                  <tr>
                    <th className="px-4 py-3">{tr('Student')}</th>
                    <th className="px-4 py-3">{tr('Admission #')}</th>
                    <th className="px-4 py-3">{tr('{Cls} / Roll', { Cls: T.Cls })}</th>
                    <th className="px-4 py-3">{tr('Parent contact')}</th>
                    <th className="px-4 py-3">{tr('Status')}</th>
                    <th className="px-4 py-3 text-right">{tr('Actions')}</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                  {studentsQ.data!.items.map((st) => (
                    <tr key={st.id} className="hover:bg-indigo-50/40 dark:hover:bg-indigo-950/20">
                      <td className="px-4 py-3.5">
                        <div className="flex items-center gap-3">
                          <Avatar name={st.fullName} size="sm" tone={st.gender === 'Female' ? 'violet' : 'indigo'} />
                          <div>
                            <div className="font-semibold text-slate-900 dark:text-white">{st.fullName}</div>
                            <div className="text-xs text-slate-500">{st.email ?? st.phone ?? '—'}</div>
                          </div>
                        </div>
                      </td>
                      <td className="whitespace-nowrap px-4 py-3.5 text-[12.5px] font-medium text-slate-600 dark:text-slate-300">{st.admissionNumber}</td>
                      <td className="px-4 py-3 text-xs">
                        <span className="font-medium text-slate-800 dark:text-slate-200">{st.classRoomName} {st.sectionName}</span>
                        <div className="text-slate-500 tabular-nums">{tr('Roll {roll}', { roll: st.rollNumber ?? '—' })}</div>
                      </td>
                      <td className="px-4 py-3 text-xs">
                        <div className="text-slate-700 dark:text-slate-200">{st.primaryParentName ?? '—'}</div>
                        <div className="text-slate-500 tabular-nums">{st.primaryParentPhone ?? ''}</div>
                      </td>
                      <td className="px-4 py-3"><StatusBadge active={st.isActive} /></td>
                      <td className="px-4 py-3">
                        <div className="flex justify-end gap-1">
                          <button onClick={() => setViewingId(st.id)} className="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 hover:text-indigo-600 dark:hover:bg-slate-800 cursor-pointer" title={tr('View profile')}>
                            <Eye className="h-4 w-4" />
                          </button>
                          {isAdmin && (
                            <>
                              <button onClick={() => openEdit(st.id)} className="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 hover:text-indigo-600 dark:hover:bg-slate-800 cursor-pointer" title={tr('Edit')}>
                                <Edit2 className="h-4 w-4" />
                              </button>
                              <button
                                onClick={() => toggleStatus.mutate({ id: st.id, isActive: !st.isActive })}
                                className={`rounded-lg p-1.5 cursor-pointer ${st.isActive ? 'text-slate-500 hover:bg-rose-50 hover:text-rose-600' : 'text-emerald-600 hover:bg-emerald-50'}`}
                                title={st.isActive ? tr('Deactivate') : tr('Activate')}
                              >
                                <Power className="h-4 w-4" />
                              </button>
                            </>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <div className="flex items-center justify-between border-t border-slate-200 px-4 py-3 text-xs text-slate-500 dark:border-slate-800">
              <span className="tabular-nums">
                {tr('Page {page} of {pages} ({total} total students)', {
                  page: studentsQ.data!.page,
                  pages: Math.max(1, studentsQ.data!.totalPages),
                  total: studentsQ.data!.totalCount,
                })}
              </span>
              <div className="flex gap-2">
                <Button size="sm" variant="secondary" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>{tr('Previous')}</Button>
                <Button size="sm" variant="secondary" disabled={page >= studentsQ.data!.totalPages} onClick={() => setPage((p) => p + 1)}>{tr('Next')}</Button>
              </div>
            </div>
          </>
        )}
      </Card>

      {formOpen && selectedYearId && (
        <StudentFormModal
          open={formOpen}
          onClose={() => setFormOpen(false)}
          yearId={selectedYearId}
          classes={classesQ.data ?? []}
          editing={editing}
          onSaved={() => {
            qc.invalidateQueries({ queryKey: ['students'] });
            qc.invalidateQueries({ queryKey: ['classes'] });
            qc.invalidateQueries({ queryKey: ['system-info'] });
            setFormOpen(false);
          }}
        />
      )}

      {viewingId && (
        <StudentDetailModal studentId={viewingId} canEdit={isAdmin} onClose={() => setViewingId(null)} />
      )}

      {importOpen && selectedYearId && (
        <StudentImportModal
          open={importOpen}
          yearId={selectedYearId}
          onClose={() => setImportOpen(false)}
          onImported={() => {
            qc.invalidateQueries({ queryKey: ['students'] });
            qc.invalidateQueries({ queryKey: ['classes'] });
            qc.invalidateQueries({ queryKey: ['system-info'] });
          }}
        />
      )}
    </div>
  );
}

/* ---------- Student Form Modal ---------- */
function StudentFormModal({
  open, onClose, yearId, classes, editing, onSaved,
}: {
  open: boolean; onClose: () => void; yearId: string; classes: ClassRoom[]; editing: StudentDetail | null; onSaved: () => void;
}) {
  const { push } = useToast();
  const T = useTerms();
  const activeEnroll = editing?.enrollments.find((e) => e.academicYearId === yearId) ?? editing?.enrollments[0];
  const primaryParent = editing?.parents[0];
  const allSections = classes.flatMap((c) => c.sections);

  const [form, setForm] = useState({
    admissionNumber: editing?.admissionNumber ?? '',
    fullName: editing?.fullName ?? '',
    email: editing?.email ?? '',
    phone: editing?.phone ?? '',
    temporaryPassword: '',
    gender: editing?.gender ?? 'Male',
    dateOfBirth: editing?.dateOfBirth ?? '',
    address: editing?.address ?? '',
    emergencyContact: editing?.emergencyContact ?? '',
    sectionId: activeEnroll?.sectionId ?? allSections[0]?.id ?? '',
    rollNumber: activeEnroll?.rollNumber ?? '',
    parentName: primaryParent?.fullName ?? '',
    parentPhone: primaryParent?.phone ?? '',
    parentEmail: primaryParent?.email ?? '',
    parentRelation: primaryParent?.relation ?? 'Father',
  });

  const save = useMutation({
    mutationFn: () => {
      const payload = {
        ...form,
        admissionNumber: form.admissionNumber || null,
        email: form.email || null,
        phone: form.phone || null,
        temporaryPassword: form.temporaryPassword || null,
        dateOfBirth: form.dateOfBirth || null,
        address: form.address || null,
        emergencyContact: form.emergencyContact || null,
        parentName: form.parentName || null,
        parentPhone: form.parentPhone || null,
        parentEmail: form.parentEmail || null,
        parentRelation: form.parentRelation || null,
        academicYearId: yearId,
      };
      return editing
        ? apiRequest(`/students/${editing.id}`, { method: 'PUT', body: JSON.stringify(payload) })
        : apiRequest('/students', { method: 'POST', body: JSON.stringify(payload) });
    },
    onSuccess: () => { push('success', editing ? tr('Student updated.') : tr('Student admitted.')); onSaved(); },
    onError: (e: ApiClientError) => push('error', e),
  });

  return (
    <Modal open={open} onClose={onClose} title={editing ? tr('Edit student') : tr('Add student')} maxWidth="max-w-2xl"
      subtitle={editing
        ? tr('Admission #{number}', { number: editing.admissionNumber })
        : tr('Temporary password: {password} (they set their own at first sign-in).', { password: 'Student@123' })}>
      <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate(); }} className="space-y-4">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label={tr('Full name')}><Input value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} required /></Field>
          <Field label={tr('Admission number')} hint={tr('Leave blank to auto-generate')}>
            <Input value={form.admissionNumber} onChange={(e) => setForm({ ...form, admissionNumber: e.target.value })} disabled={Boolean(editing)} />
          </Field>
          <Field label={tr('Email')}><Input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></Field>
          <Field label={tr('Phone')}><Input value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} placeholder="+9198..." /></Field>
          <Field label={tr('{Cls} & {section}', { Cls: T.Cls, section: T.section })}>
            <Select value={form.sectionId} onChange={(e) => setForm({ ...form, sectionId: e.target.value })} required>
              {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
            </Select>
          </Field>
          <Field label={tr('Roll number')}><Input value={form.rollNumber} onChange={(e) => setForm({ ...form, rollNumber: e.target.value })} required /></Field>
          <Field label={tr('Gender')}>
            <Select value={form.gender} onChange={(e) => setForm({ ...form, gender: e.target.value as typeof form.gender })}>
              <option value="Male">{tr('Male')}</option>
              <option value="Female">{tr('Female')}</option>
              <option value="Other">{tr('Other')}</option>
            </Select>
          </Field>
          <Field label={tr('Date of birth')}><Input type="date" value={form.dateOfBirth} onChange={(e) => setForm({ ...form, dateOfBirth: e.target.value })} /></Field>
        </div>
        <Field label={tr('Address')}><Input value={form.address} onChange={(e) => setForm({ ...form, address: e.target.value })} /></Field>

        <div className="border-t border-slate-200 pt-3 dark:border-slate-800">
          <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500">{tr('Parent / Guardian Details')}</p>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <Field label={tr('Parent name')}><Input value={form.parentName} onChange={(e) => setForm({ ...form, parentName: e.target.value })} /></Field>
            <Field label={tr('Parent phone')}><Input value={form.parentPhone} onChange={(e) => setForm({ ...form, parentPhone: e.target.value })} /></Field>
            <Field label={tr('Parent email')}><Input type="email" value={form.parentEmail} onChange={(e) => setForm({ ...form, parentEmail: e.target.value })} /></Field>
            <Field label={tr('Relation')}><Input value={form.parentRelation} onChange={(e) => setForm({ ...form, parentRelation: e.target.value })} /></Field>
          </div>
        </div>

        <div className="flex justify-end gap-2 pt-2">
          <Button type="button" variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
          <Button type="submit" loading={save.isPending}>{editing ? tr('Save changes') : tr('Add student')}</Button>
        </div>
      </form>
    </Modal>
  );
}

/* ---------- Student Detail & Photo Modal ---------- */
function StudentDetailModal({ studentId, canEdit, onClose }: { studentId: string; canEdit: boolean; onClose: () => void }) {
  const { push } = useToast();
  const qc = useQueryClient();
  const T = useTerms();
  const [photoUrl, setPhotoUrl] = useState<string | null>(null);
  const [uploading, setUploading] = useState(false);

  const detailQ = useQuery({
    queryKey: ['student-detail', studentId],
    queryFn: () => apiRequest<StudentDetail>(`/students/${studentId}`),
  });

  useEffect(() => {
    let active = true;
    let objUrl: string | null = null;
    if (!detailQ.data?.hasPhoto) { setPhotoUrl(null); return; }
    (async () => {
      const token = await ensureAccessToken();
      const res = await fetch(apiUrl(`/students/${studentId}/photo?t=${Date.now()}`), {
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
      });
      if (res.ok && active) {
        objUrl = URL.createObjectURL(await res.blob());
        setPhotoUrl(objUrl);
      }
    })();
    return () => { active = false; if (objUrl) URL.revokeObjectURL(objUrl); };
  }, [detailQ.data?.hasPhoto, studentId]);

  const handlePhotoUpload = async (file: File) => {
    setUploading(true);
    try {
      const fd = new FormData();
      fd.append('file', file);
      await apiRequest(`/students/${studentId}/photo`, { method: 'POST', body: fd });
      push('success', tr('Photo updated.'));
      qc.invalidateQueries({ queryKey: ['student-detail', studentId] });
      qc.invalidateQueries({ queryKey: ['students'] });
    } catch (e) {
      push('error', e, tr('Photo upload failed.'));
    } finally {
      setUploading(false);
    }
  };

  return (
    <Modal open onClose={onClose} title={tr('Student profile')} maxWidth="max-w-xl">
      {detailQ.isLoading || !detailQ.data ? (
        <Spinner />
      ) : (
        <div className="space-y-5 text-sm">
          <div className="flex items-center gap-4">
            <div className="grid h-16 w-16 shrink-0 place-items-center overflow-hidden rounded-2xl bg-indigo-50 ring-1 ring-inset ring-indigo-100 dark:bg-indigo-500/10 dark:ring-indigo-500/20">
              {photoUrl ? (
                <img src={photoUrl} alt={detailQ.data.fullName} className="h-full w-full object-cover" />
              ) : (
                <span className="font-display text-xl font-bold text-indigo-600 dark:text-indigo-300">
                  {detailQ.data.fullName.split(/\s+/).filter(Boolean).slice(0, 2).map((w) => w[0]).join('').toUpperCase()}
                </span>
              )}
            </div>
            <div className="min-w-0 flex-1">
              <h3 className="truncate font-display text-lg font-bold">{detailQ.data.fullName}</h3>
              <div className="mt-1 flex flex-wrap items-center gap-2 text-xs text-slate-500">
                <span>{detailQ.data.admissionNumber}</span>
                <StatusBadge active={detailQ.data.isActive} />
              </div>
            </div>
            {canEdit && (
              <label className={`inline-flex h-8 shrink-0 cursor-pointer items-center gap-1.5 rounded-lg border border-line bg-surface px-3 text-xs font-semibold shadow-xs hover:bg-surface-2 ${uploading ? 'pointer-events-none opacity-60' : ''}`}>
                <Camera className="h-3.5 w-3.5" /> {uploading ? tr('Uploading…') : photoUrl ? tr('Change photo') : tr('Add photo')}
                <input type="file" accept="image/jpeg,image/png,image/webp" className="hidden" onChange={(e) => e.target.files?.[0] && handlePhotoUpload(e.target.files[0])} />
              </label>
            )}
          </div>

          <dl className="grid grid-cols-2 gap-x-6 gap-y-3.5 rounded-xl border border-line bg-surface-2 p-4">
            {[
              { k: tr('Email'), v: detailQ.data.email },
              { k: tr('Phone'), v: detailQ.data.phone },
              { k: tr('Gender'), v: genderLabel(detailQ.data.gender) },
              { k: tr('Date of birth'), v: detailQ.data.dateOfBirth ? fmtDate(detailQ.data.dateOfBirth) : null },
              { k: tr('Address'), v: detailQ.data.address, wide: true },
            ].map((row) => (
              <div key={row.k} className={`min-w-0 ${row.wide ? 'col-span-2' : ''}`}>
                <dt className="text-xs text-slate-500">{row.k}</dt>
                <dd className="mt-0.5 truncate font-medium">{row.v || <span className="text-slate-400">—</span>}</dd>
              </div>
            ))}
          </dl>

          <section>
            <h4 className="mb-2 text-xs font-semibold text-slate-500">{tr('{Cls} history', { Cls: T.Cls })}</h4>
            <div className="divide-y divide-line overflow-hidden rounded-xl border border-line">
              {detailQ.data.enrollments.map((e) => (
                <div key={e.id} className="flex items-center justify-between gap-3 px-3.5 py-2.5">
                  <div className="min-w-0">
                    <div className="font-medium">{e.classRoomName} {e.sectionName}</div>
                    <div className="text-xs text-slate-500">{e.academicYearName} · {tr('Roll {roll}', { roll: e.rollNumber })}</div>
                  </div>
                  <Badge tone={e.status === 'Active' ? 'success' : 'neutral'}>{enrollmentStatusLabel(e.status)}</Badge>
                </div>
              ))}
            </div>
          </section>

          <section>
            <h4 className="mb-2 text-xs font-semibold text-slate-500">{tr('Parents and guardians')}</h4>
            {detailQ.data.parents.length === 0 ? (
              <p className="rounded-xl border border-dashed border-line px-3.5 py-3 text-xs text-slate-500">{tr('No parent contact added yet.')}</p>
            ) : (
              <div className="divide-y divide-line overflow-hidden rounded-xl border border-line">
                {detailQ.data.parents.map((p) => (
                  <div key={p.parentId} className="flex items-center gap-3 px-3.5 py-2.5">
                    <Avatar name={p.fullName} size="xs" tone="violet" />
                    <div className="min-w-0">
                      <div className="font-medium">{p.fullName} <span className="font-normal text-slate-500">· {relationLabel(p.relation)}</span></div>
                      <div className="truncate text-xs text-slate-500">{[p.phone, p.email].filter(Boolean).join(' · ') || tr('No contact details')}</div>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
        </div>
      )}
    </Modal>
  );
}

/* ---------- Bulk Excel/CSV Import Modal ---------- */
function StudentImportModal({
  open, yearId, onClose, onImported,
}: {
  open: boolean; yearId: string; onClose: () => void; onImported: () => void;
}) {
  const { push } = useToast();
  const [file, setFile] = useState<File | null>(null);
  const [result, setResult] = useState<StudentImportResult | null>(null);
  const [busy, setBusy] = useState<'check' | 'import' | null>(null);
  const [dragging, setDragging] = useState(false);

  const pickFile = (f: File | null | undefined) => {
    if (!f) return;
    setFile(f);
    setResult(null);
  };

  const runImport = async (dryRun: boolean) => {
    if (!file) return;
    setBusy(dryRun ? 'check' : 'import');
    try {
      const fd = new FormData();
      fd.append('file', file);
      fd.append('academicYearId', yearId);
      fd.append('dryRun', String(dryRun));
      const res = await apiRequest<StudentImportResult>('/students/import', { method: 'POST', body: fd });
      setResult(res);
      if (!dryRun) {
        push('success', tr('Imported {n} student(s).', { n: res.importedCount }));
        onImported();
      } else {
        push('info', res.failedCount
          ? tr('{ready} row(s) ready, {failed} need fixing.', { ready: res.importedCount, failed: res.failedCount })
          : tr('All {n} row(s) look good.', { n: res.importedCount }));
      }
    } catch (e) {
      push('error', e, tr('Import failed.'));
    } finally {
      setBusy(null);
    }
  };

  const fileSize = file ? (file.size >= 1024 * 1024 ? `${(file.size / 1024 / 1024).toFixed(1)} MB` : `${Math.max(1, Math.round(file.size / 1024))} KB`) : '';

  return (
    <Modal open={open} onClose={onClose} title={tr('Import students')} maxWidth="max-w-2xl"
      subtitle={tr('Add many students at once from an Excel or CSV file.')}>
      <div className="space-y-4">
        {/* Step 1 — template */}
        <div className="flex items-center gap-3 rounded-xl border border-line bg-surface-2 p-3.5">
          <span className="grid h-9 w-9 shrink-0 place-items-center rounded-lg bg-emerald-50 text-emerald-600 dark:bg-emerald-500/10 dark:text-emerald-400">
            <FileSpreadsheet className="h-[18px] w-[18px]" />
          </span>
          <div className="min-w-0 flex-1">
            <div className="text-sm font-semibold">{tr('Start from the template')}</div>
            <div className="text-xs text-slate-500">{tr('It has a sample row and a note on what goes in each column.')}</div>
          </div>
          <Button size="sm" variant="secondary" onClick={() => downloadFile('/students/import/template', 'classdesk-students-template.xlsx')}>
            <Download className="h-3.5 w-3.5" /> {tr('Template')}
          </Button>
        </div>

        {/* Step 2 — file */}
        <label
          onDragOver={(e) => { e.preventDefault(); setDragging(true); }}
          onDragLeave={() => setDragging(false)}
          onDrop={(e) => { e.preventDefault(); setDragging(false); pickFile(e.dataTransfer.files?.[0]); }}
          className={`flex cursor-pointer items-center gap-3 rounded-xl border-2 border-dashed px-4 transition-colors ${
            file ? 'py-3.5' : 'flex-col justify-center py-8 text-center'
          } ${dragging ? 'border-indigo-400 bg-indigo-50/60 dark:bg-indigo-500/10' : 'border-line-strong hover:border-indigo-300 hover:bg-surface-2'}`}
        >
          <span className={`grid shrink-0 place-items-center rounded-lg bg-indigo-50 text-indigo-600 dark:bg-indigo-500/10 dark:text-indigo-300 ${file ? 'h-9 w-9' : 'h-10 w-10'}`}>
            <Upload className="h-[18px] w-[18px]" />
          </span>
          {file ? (
            <>
              <div className="min-w-0 flex-1">
                <div className="truncate text-sm font-semibold">{file.name}</div>
                <div className="text-xs text-slate-500">{fileSize}</div>
              </div>
              <span className="text-xs font-semibold text-indigo-600 dark:text-indigo-300">{tr('Change')}</span>
            </>
          ) : (
            <div>
              <div className="text-sm font-semibold">{tr('Choose a file')} <span className="font-normal text-slate-500">{tr('or drop it here')}</span></div>
              <div className="mt-0.5 text-xs text-slate-500">{tr('Excel (.xlsx) or CSV · up to 10 MB')}</div>
            </div>
          )}
          <input type="file" accept=".xlsx,.csv" className="hidden" onChange={(e) => { pickFile(e.target.files?.[0]); e.target.value = ''; }} />
        </label>

        {/* Result */}
        {result && (
          <div className="cd-rise overflow-hidden rounded-xl border border-line">
            <div className="grid grid-cols-3 divide-x divide-line">
              {[
                { label: tr('Rows in file'), value: result.totalRows, tone: '' },
                { label: result.dryRun ? tr('Ready to import') : tr('Imported'), value: result.importedCount, tone: 'text-emerald-600 dark:text-emerald-400' },
                { label: tr('Need fixing'), value: result.failedCount, tone: result.failedCount ? 'text-rose-600 dark:text-rose-400' : '' },
              ].map((s) => (
                <div key={s.label} className="px-4 py-3">
                  <div className="text-xs text-slate-500">{s.label}</div>
                  <div className={`mt-0.5 font-display text-xl font-bold tabular-nums ${s.tone}`}><AnimatedNumber value={s.value} duration={700} /></div>
                </div>
              ))}
            </div>

            {result.errors.length > 0 && (
              <div className="max-h-52 overflow-y-auto border-t border-line">
                <table className="w-full text-left text-xs">
                  <thead className="sticky top-0 bg-surface-2 text-slate-500">
                    <tr>
                      <th className="w-16 px-4 py-2 font-medium">{tr('Row')}</th>
                      <th className="w-36 px-4 py-2 font-medium">{tr('Column')}</th>
                      <th className="px-4 py-2 font-medium">{tr('What to fix')}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {result.errors.map((err, i) => (
                      <tr key={i}>
                        <td className="px-4 py-2 tabular-nums text-slate-500">{err.rowNumber}</td>
                        <td className="px-4 py-2 font-medium">{err.field}</td>
                        <td className="px-4 py-2 text-rose-700 dark:text-rose-300">{translateServerMessage(err.message)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}

        <div className="flex flex-wrap items-center gap-3 border-t border-line pt-4">
          <p className="min-w-0 flex-1 text-xs text-slate-500">
            {result && !result.dryRun ? tr('Import finished.') : tr('Nothing is saved until you import.')}
          </p>
          <div className="ml-auto flex gap-2">
            <Button variant="ghost" onClick={onClose}>{tr('Close')}</Button>
            <Button variant="secondary" disabled={!file || busy !== null} loading={busy === 'check'} onClick={() => runImport(true)}>{tr('Check file')}</Button>
            <Button disabled={!file || busy !== null} loading={busy === 'import'} onClick={() => runImport(false)}>{tr('Import students')}</Button>
          </div>
        </div>
      </div>
    </Modal>
  );
}
