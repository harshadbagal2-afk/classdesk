import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowRightLeft, CheckCircle2, Plus, Trash2 } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Avatar, Button, Card, CardHeader, EmptyState, Field, IconButton, Input, Modal, PageHeader, Select, Spinner, StatusBadge, Tabs, type TabItem,
} from '../../components/ui';
import { apiRequest, ApiClientError } from '../../lib/api';
import { fmtDate } from '../../lib/format';
import { tr } from '../../lib/i18n';
import { delayStyle } from '../../lib/motion';
import type {
  AcademicYear, ClassRoom, ClassSubject, PagedResult, StudentListItem, Subject, TeacherAssignment, TeacherListItem,
} from '../../types/api';

type Tab = 'years' | 'classes' | 'subjects' | 'assignments' | 'promotion';

export function AcademicsPage() {
  const { isAdmin } = useAuth();
  const { selectedYearId, selectedYear, years } = useAcademicYear();
  const [tab, setTab] = useState<Tab>('years');
  const T = useTerms();

  const tabs: TabItem<Tab>[] = [
    { value: 'years', label: T.AcademicYears },
    { value: 'classes', label: tr('{Classes} & {sections}', { Classes: T.Classes, sections: T.sections }) },
    { value: 'subjects', label: tr('Subjects') },
    { value: 'assignments', label: tr('{Teacher} assignments', { Teacher: T.Teacher }) },
    { value: 'promotion', label: tr('Promotion') },
  ];

  return (
    <div>
      <PageHeader
        title={tr('Academic Setup')}
        subtitle={tr('{AcademicYears}, {classes}, subjects, {teacher} mapping and year-end promotion{year}.', {
          AcademicYears: T.AcademicYears,
          classes: T.classes,
          teacher: T.teacher,
          year: selectedYear?.name ? ` · ${selectedYear.name}` : '',
        })}
      />

      <Tabs tabs={tabs} value={tab} onChange={setTab} />

      {tab === 'years' && <YearsTab canEdit={isAdmin} />}
      {tab === 'classes' && <ClassesTab yearId={selectedYearId} canEdit={isAdmin} />}
      {tab === 'subjects' && <SubjectsTab yearId={selectedYearId} canEdit={isAdmin} />}
      {tab === 'assignments' && <AssignmentsTab yearId={selectedYearId} canEdit={isAdmin} />}
      {tab === 'promotion' && <PromotionTab years={years} defaultYearId={selectedYearId} canEdit={isAdmin} />}
    </div>
  );
}

/* ---------- Years Tab ---------- */
function YearsTab({ canEdit }: { canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const { data: years = [], isLoading } = useQuery({
    queryKey: ['academic-years'],
    queryFn: () => apiRequest<AcademicYear[]>('/academics/years'),
  });
  const [open, setOpen] = useState(false);
  const [name, setName] = useState('');
  const [startDate, setStartDate] = useState('2027-04-01');
  const [endDate, setEndDate] = useState('2028-03-31');

  const create = useMutation({
    mutationFn: () =>
      apiRequest('/academics/years', { method: 'POST', body: JSON.stringify({ name, startDate, endDate, setActive: false }) }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['academic-years'] });
      push('success', tr('{AcademicYear} created.', { AcademicYear: T.AcademicYear }));
      setOpen(false);
      setName('');
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const activate = useMutation({
    mutationFn: (id: string) => apiRequest(`/academics/years/${id}/activate`, { method: 'POST' }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['academic-years'] });
      qc.invalidateQueries({ queryKey: ['system-info'] });
      push('success', tr('Active {academicYear} updated.', { academicYear: T.academicYear }));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  if (isLoading) return <Spinner />;

  return (
    <Card className="p-5">
      <CardHeader
        title={T.AcademicYears}
        subtitle={tr('Only one {academicYear} can be active at a time.', { academicYear: T.academicYear })}
        action={canEdit && (
          <Button size="sm" onClick={() => setOpen(true)}>
            <Plus className="h-4 w-4" /> {tr('Add {academicYear}', { academicYear: T.academicYear })}
          </Button>
        )}
      />

      <div className="overflow-x-auto">
        <table className="w-full text-left text-sm">
          <thead className="border-b border-slate-200 text-xs uppercase text-slate-500 dark:border-slate-800">
            <tr>
              <th className="py-2.5 pr-4">{tr('Name')}</th>
              <th className="py-2.5 pr-4">{tr('Start date')}</th>
              <th className="py-2.5 pr-4">{tr('End date')}</th>
              <th className="py-2.5 pr-4">{tr('Status')}</th>
              {canEdit && <th className="py-2.5 text-right">{tr('Action')}</th>}
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
            {years.map((y) => (
              <tr key={y.id}>
                <td className="py-3 pr-4 font-semibold">{y.name}</td>
                <td className="py-3 pr-4 tabular-nums text-slate-600 dark:text-slate-300">{fmtDate(y.startDate)}</td>
                <td className="py-3 pr-4 tabular-nums text-slate-600 dark:text-slate-300">{fmtDate(y.endDate)}</td>
                <td className="py-3 pr-4"><StatusBadge active={y.isActive} label={y.isActive ? tr('Active {academicYear}', { academicYear: T.academicYear }) : tr('Archived')} /></td>
                {canEdit && (
                  <td className="py-3 text-right">
                    {!y.isActive && (
                      <Button size="sm" variant="secondary" loading={activate.isPending} onClick={() => activate.mutate(y.id)}>
                        <CheckCircle2 className="h-3.5 w-3.5" /> {tr('Set active')}
                      </Button>
                    )}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <Modal open={open} onClose={() => setOpen(false)} title={tr('Create {academicYear}', { academicYear: T.academicYear })}>
        <form onSubmit={(e: FormEvent) => { e.preventDefault(); create.mutate(); }} className="space-y-4">
          <Field label={tr('{AcademicYear} name', { AcademicYear: T.AcademicYear })} hint={tr('Example: {example}', { example: '2027-28' })}>
            <Input value={name} onChange={(e) => setName(e.target.value)} required placeholder="2027-28" />
          </Field>
          <div className="grid grid-cols-2 gap-3">
            <Field label={tr('Start date')}><Input type="date" value={startDate} onChange={(e) => setStartDate(e.target.value)} required /></Field>
            <Field label={tr('End date')}><Input type="date" value={endDate} onChange={(e) => setEndDate(e.target.value)} required /></Field>
          </div>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setOpen(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={create.isPending}>{tr('Create {academicYear}', { academicYear: T.academicYear })}</Button>
          </div>
        </form>
      </Modal>
    </Card>
  );
}

/* ---------- Classes & Sections Tab ---------- */
function ClassesTab({ yearId, canEdit }: { yearId: string | null; canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const classesQ = useQuery({
    queryKey: ['classes', yearId],
    queryFn: () => apiRequest<ClassRoom[]>(`/academics/classes${yearId ? `?academicYearId=${yearId}` : ''}`),
  });
  const teachersQ = useQuery({
    queryKey: ['teachers-dropdown'],
    queryFn: () => apiRequest<PagedResult<TeacherListItem>>('/teachers?isActive=true&pageSize=100'),
  });

  const [classModal, setClassModal] = useState(false);
  const [clsName, setClsName] = useState('');
  const [clsOrder, setClsOrder] = useState(11);

  const [secModal, setSecModal] = useState<string | null>(null);
  const [secName, setSecName] = useState('B');
  const [secCap, setSecCap] = useState(40);
  const [secTeacher, setSecTeacher] = useState('');

  const addClass = useMutation({
    mutationFn: () => apiRequest('/academics/classes', { method: 'POST', body: JSON.stringify({ name: clsName, sortOrder: Number(clsOrder) }) }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['classes'] }); push('success', tr('{Cls} added.', { Cls: T.Cls })); setClassModal(false); setClsName(''); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const addSection = useMutation({
    mutationFn: () =>
      apiRequest('/academics/sections', {
        method: 'POST',
        body: JSON.stringify({ classRoomId: secModal, name: secName, capacity: Number(secCap), classTeacherId: secTeacher || null }),
      }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['classes'] }); push('success', tr('{Section} added.', { Section: T.Section })); setSecModal(null); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const delSection = useMutation({
    mutationFn: (id: string) => apiRequest(`/academics/sections/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['classes'] }); push('success', tr('{Section} removed.', { Section: T.Section })); },
    onError: (e: ApiClientError) => push('error', e),
  });

  if (classesQ.isLoading) return <Spinner />;

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between gap-3">
        <p className="text-[13px] text-slate-500 dark:text-slate-400">
          <strong className="font-semibold text-slate-800 dark:text-slate-100">{classesQ.data?.length ?? 0}</strong> {(classesQ.data?.length ?? 0) === 1 ? T.cls : T.classes} · {tr('add {sections} and assign {classTeachers}', { sections: T.sections, classTeachers: T.classTeachers })}
        </p>
        {canEdit && (
          <Button size="sm" onClick={() => setClassModal(true)}>
            <Plus className="h-4 w-4" /> {tr('Add {cls}', { cls: T.cls })}
          </Button>
        )}
      </div>

      <div className="cd-stagger grid grid-cols-1 gap-4 @2xl:grid-cols-2" style={{ ['--cd-step' as string]: '50ms' }}>
        {(classesQ.data ?? []).map((cls, ci) => {
          const students = cls.sections.reduce((n, s) => n + s.studentCount, 0);
          return (
            <Card key={cls.id} className="p-5">
              <div className="mb-3.5 flex items-center justify-between gap-3">
                <div className="min-w-0">
                  <h3 className="truncate text-[15px] font-bold text-slate-900 dark:text-white">{cls.name}</h3>
                  <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                    {T.count(cls.sections.length, 'section')} · {students === 1 ? tr('{n} student', { n: students }) : tr('{n} students', { n: students })}
                  </p>
                </div>
                {canEdit && (
                  <Button size="sm" variant="secondary" onClick={() => { setSecModal(cls.id); setSecName(''); }}>
                    <Plus className="h-3.5 w-3.5" /> {T.Section}
                  </Button>
                )}
              </div>

              {cls.sections.length === 0 ? (
                <p className="rounded-xl border border-dashed border-line px-3 py-5 text-center text-xs text-slate-400">
                  {tr('No {sections} yet — add {example} to start enrolling.', { sections: T.sections, example: T.sectionLabel('A') })}
                </p>
              ) : (
                <ul className="divide-y divide-line rounded-xl border border-line">
                  {cls.sections.map((s, si) => {
                    const fill = s.capacity > 0 ? Math.min(100, Math.round((s.studentCount / s.capacity) * 100)) : 0;
                    return (
                      <li key={s.id} className="group flex items-center gap-3 px-3.5 py-2.5">
                        {/* Square for short codes ("A"), widens for names like "Batch A" or "Morning JEE". */}
                        <span title={s.name} className="h-8 min-w-8 max-w-[7.5rem] shrink-0 truncate whitespace-nowrap rounded-lg bg-indigo-50 px-2 text-center font-display text-sm font-bold leading-8 text-indigo-700 dark:bg-indigo-500/15 dark:text-indigo-200">
                          {s.name}
                        </span>
                        <div className="min-w-0 flex-1">
                          <div className="truncate text-[13px] font-medium text-slate-800 dark:text-slate-100">
                            {s.classTeacherName ?? <span className="text-slate-400">{tr('No {classTeacher}', { classTeacher: T.classTeacher })}</span>}
                          </div>
                          <div className="mt-1 flex items-center gap-2">
                            <div className="h-1 w-20 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
                              {/* Fills after its card has risen in; the delay is capped so long lists don't drag. */}
                              <div
                                className={`cd-bar-grow h-full rounded-full ${fill >= 95 ? 'bg-amber-500' : 'bg-indigo-500'}`}
                                style={delayStyle(Math.min(450, 220 + ci * 50 + si * 40), { width: `${fill}%` })}
                              />
                            </div>
                            <span className="text-[11px] tabular-nums text-slate-500">{s.studentCount} / {s.capacity}</span>
                          </div>
                        </div>
                        {canEdit && (
                          <IconButton label={tr('Delete {section} {name}', { section: T.section, name: s.name })} onClick={() => delSection.mutate(s.id)} className="opacity-60 hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 dark:hover:bg-rose-500/10">
                            <Trash2 className="h-4 w-4" />
                          </IconButton>
                        )}
                      </li>
                    );
                  })}
                </ul>
              )}
            </Card>
          );
        })}
      </div>

      <Modal open={classModal} onClose={() => setClassModal(false)} title={tr('Add {cls}', { cls: T.cls })}>
        <form onSubmit={(e) => { e.preventDefault(); addClass.mutate(); }} className="space-y-4">
          <Field label={tr('{Cls} name', { Cls: T.Cls })}><Input value={clsName} onChange={(e) => setClsName(e.target.value)} placeholder={T.isCoaching ? tr('e.g. JEE 2027 or Class 12 Science') : tr('e.g. Class 11')} required /></Field>
          <Field label={tr('Display order')}><Input type="number" value={clsOrder} onChange={(e) => setClsOrder(Number(e.target.value))} required /></Field>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setClassModal(false)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={addClass.isPending}>{tr('Save {cls}', { cls: T.cls })}</Button>
          </div>
        </form>
      </Modal>

      <Modal open={Boolean(secModal)} onClose={() => setSecModal(null)} title={tr('Add {section}', { section: T.section })}>
        <form onSubmit={(e) => { e.preventDefault(); addSection.mutate(); }} className="space-y-4">
          <Field label={tr('{Section} name', { Section: T.Section })}><Input value={secName} onChange={(e) => setSecName(e.target.value)} placeholder={T.isCoaching ? tr('e.g. Morning batch') : tr('e.g. B')} required /></Field>
          <Field label={tr('Capacity')}><Input type="number" value={secCap} onChange={(e) => setSecCap(Number(e.target.value))} required /></Field>
          <Field label={tr('{ClassTeacher} (optional)', { ClassTeacher: T.ClassTeacher })}>
            <Select value={secTeacher} onChange={(e) => setSecTeacher(e.target.value)}>
              <option value="">{tr('— Unassigned —')}</option>
              {(teachersQ.data?.items ?? []).map((t) => <option key={t.id} value={t.id}>{t.fullName} ({t.employeeCode})</option>)}
            </Select>
          </Field>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setSecModal(null)}>{tr('Cancel')}</Button>
            <Button type="submit" loading={addSection.isPending}>{tr('Save {section}', { section: T.section })}</Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}

/* ---------- Subjects & Curriculum Tab ---------- */
function SubjectsTab({ yearId, canEdit }: { yearId: string | null; canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects') });
  const classesQ = useQuery({ queryKey: ['classes', yearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const mapQ = useQuery({
    queryKey: ['class-subjects', yearId],
    queryFn: () => apiRequest<ClassSubject[]>(`/academics/class-subjects?academicYearId=${yearId}`),
    enabled: Boolean(yearId),
  });

  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [mapClassId, setMapClassId] = useState('');
  const [mapSubjectId, setMapSubjectId] = useState('');

  const addSubject = useMutation({
    mutationFn: () => apiRequest('/academics/subjects', { method: 'POST', body: JSON.stringify({ code, name, isActive: true }) }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['subjects'] }); push('success', tr('Subject created.')); setCode(''); setName(''); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const addMap = useMutation({
    mutationFn: () =>
      apiRequest('/academics/class-subjects', {
        method: 'POST',
        body: JSON.stringify({ academicYearId: yearId, classRoomId: mapClassId, subjectId: mapSubjectId }),
      }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['class-subjects'] }); push('success', tr('Subject mapped to {cls}.', { cls: T.cls })); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const delMap = useMutation({
    mutationFn: (id: string) => apiRequest(`/academics/class-subjects/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['class-subjects'] }); push('success', tr('Mapping removed.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  if (subjectsQ.isLoading || mapQ.isLoading) return <Spinner />;

  return (
    <div className="grid grid-cols-1 items-start gap-4 @3xl:grid-cols-2">
      <Card className="p-5">
        <CardHeader title={tr('Subjects')} subtitle={tr('Every subject taught in the {institute}', { institute: T.institute })} />
        {canEdit && (
          <form onSubmit={(e) => { e.preventDefault(); addSubject.mutate(); }} className="mb-4 flex gap-2">
            <Input value={code} onChange={(e) => setCode(e.target.value.toUpperCase())} placeholder={tr('Code')} className="w-24 uppercase" aria-label={tr('Subject code')} required />
            <Input value={name} onChange={(e) => setName(e.target.value)} placeholder={tr('Name, e.g. Geography')} className="min-w-0 flex-1" aria-label={tr('Subject name')} required />
            <Button type="submit" size="md" loading={addSubject.isPending}><Plus className="h-4 w-4" /> {tr('Add')}</Button>
          </form>
        )}
        <ul className="cd-stagger divide-y divide-line rounded-xl border border-line">
          {(subjectsQ.data ?? []).map((s) => (
            <li key={s.id} className="flex items-center gap-3 px-3.5 py-2.5 text-sm">
              <span className="w-14 shrink-0 truncate text-[11px] font-bold tracking-wide text-indigo-600 dark:text-indigo-400">{s.code}</span>
              <span className="min-w-0 flex-1 truncate font-medium text-slate-800 dark:text-slate-100">{s.name}</span>
              <StatusBadge active={s.isActive} />
            </li>
          ))}
        </ul>
      </Card>

      <Card className="p-5">
        <CardHeader
          title={tr('Subjects by {cls}', { cls: T.cls })}
          subtitle={tr('Which subjects each {cls} studies this {academicYear}', { cls: T.cls, academicYear: T.academicYear })}
        />
        {canEdit && yearId && (
          <form onSubmit={(e) => { e.preventDefault(); addMap.mutate(); }} className="mb-4 flex flex-wrap gap-2">
            <Select value={mapClassId} onChange={(e) => setMapClassId(e.target.value)} className="min-w-0 flex-1" aria-label={T.Cls} required>
              <option value="">{T.Cls}…</option>
              {(classesQ.data ?? []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </Select>
            <Select value={mapSubjectId} onChange={(e) => setMapSubjectId(e.target.value)} className="min-w-0 flex-1" aria-label={tr('Subject')} required>
              <option value="">{tr('Subject…')}</option>
              {(subjectsQ.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name} ({s.code})</option>)}
            </Select>
            <Button type="submit" size="md" loading={addMap.isPending}><Plus className="h-4 w-4" /> {tr('Add')}</Button>
          </form>
        )}
        {(mapQ.data?.length ?? 0) === 0 ? (
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No subjects mapped to {classes} yet.', { classes: T.classes })}</p>
        ) : (
          <ul className="max-h-[26rem] divide-y divide-line overflow-y-auto rounded-xl border border-line">
            {mapQ.data!.map((m) => (
              <li key={m.id} className="group flex items-center gap-3 px-3.5 py-2 text-[13px]">
                <span className="w-24 shrink-0 truncate font-semibold text-slate-800 dark:text-slate-100">{m.classRoomName}</span>
                <span className="min-w-0 flex-1 truncate text-slate-600 dark:text-slate-300">{m.subjectName}</span>
                <span className="text-[11px] font-semibold text-slate-400">{m.subjectCode}</span>
                {canEdit && (
                  <IconButton label={tr('Remove {subject} from {className}', { subject: m.subjectName, className: m.classRoomName })} onClick={() => delMap.mutate(m.id)} className="opacity-60 hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 dark:hover:bg-rose-500/10">
                    <Trash2 className="h-3.5 w-3.5" />
                  </IconButton>
                )}
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  );
}

/* ---------- Teacher Assignments Tab ---------- */
function AssignmentsTab({ yearId, canEdit }: { yearId: string | null; canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const assignQ = useQuery({
    queryKey: ['teacher-assignments', yearId],
    queryFn: () => apiRequest<TeacherAssignment[]>(`/academics/teacher-assignments?academicYearId=${yearId}`),
    enabled: Boolean(yearId),
  });
  const teachersQ = useQuery({ queryKey: ['teachers-dropdown'], queryFn: () => apiRequest<PagedResult<TeacherListItem>>('/teachers?isActive=true&pageSize=100') });
  const classesQ = useQuery({ queryKey: ['classes', yearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const csQ = useQuery({
    queryKey: ['class-subjects', yearId],
    queryFn: () => apiRequest<ClassSubject[]>(`/academics/class-subjects?academicYearId=${yearId}`),
    enabled: Boolean(yearId),
  });

  const [teacherId, setTeacherId] = useState('');
  const [sectionId, setSectionId] = useState('');
  const [classSubjectId, setClassSubjectId] = useState('');

  const allSections = (classesQ.data ?? []).flatMap((c) => c.sections);
  const pickedSection = allSections.find((s) => s.id === sectionId);
  const eligibleSubjects = (csQ.data ?? []).filter((cs) => !pickedSection || cs.classRoomId === pickedSection.classRoomId);

  const add = useMutation({
    mutationFn: () =>
      apiRequest('/academics/teacher-assignments', {
        method: 'POST',
        body: JSON.stringify({ academicYearId: yearId, teacherId, sectionId, classSubjectId }),
      }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['teacher-assignments'] }); push('success', tr('{Teacher} assigned.', { Teacher: T.Teacher })); },
    onError: (e: ApiClientError) => push('error', e),
  });

  const del = useMutation({
    mutationFn: (id: string) => apiRequest(`/academics/teacher-assignments/${id}`, { method: 'DELETE' }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['teacher-assignments'] }); push('success', tr('Assignment removed.')); },
    onError: (e: ApiClientError) => push('error', e),
  });

  if (assignQ.isLoading) return <Spinner />;

  return (
    <Card className="overflow-hidden">
      <div className="p-5 pb-0">
        <CardHeader
          title={tr('{Teacher} assignments', { Teacher: T.Teacher })}
          subtitle={tr('Who teaches which subject in each {section}', { section: T.section })}
        />
        {canEdit && yearId && (
          <form onSubmit={(e) => { e.preventDefault(); add.mutate(); }} className="mb-5 grid grid-cols-1 gap-2 rounded-xl border border-line bg-surface-2 p-3 @2xl:grid-cols-[1fr_1fr_1fr_auto]">
            <Select value={teacherId} onChange={(e) => setTeacherId(e.target.value)} aria-label={T.Teacher} required>
              <option value="">{T.Teacher}…</option>
              {(teachersQ.data?.items ?? []).map((t) => <option key={t.id} value={t.id}>{t.fullName}</option>)}
            </Select>
            <Select value={sectionId} onChange={(e) => { setSectionId(e.target.value); setClassSubjectId(''); }} aria-label={T.Section} required>
              <option value="">{T.Section}…</option>
              {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
            </Select>
            <Select value={classSubjectId} onChange={(e) => setClassSubjectId(e.target.value)} aria-label={tr('Subject')} required>
              <option value="">{tr('Subject…')}</option>
              {eligibleSubjects.map((cs) => <option key={cs.id} value={cs.id}>{cs.subjectName} ({cs.subjectCode})</option>)}
            </Select>
            <Button type="submit" loading={add.isPending}><Plus className="h-4 w-4" /> {tr('Assign')}</Button>
          </form>
        )}
      </div>

      {(assignQ.data?.length ?? 0) === 0 ? (
        <div className="px-5 pb-5">
          <p className="rounded-xl border border-dashed border-line px-4 py-8 text-center text-xs text-slate-400">{tr('No {teachers} assigned yet.', { teachers: T.teachers })}</p>
        </div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="border-y border-line bg-surface-2">
              <tr>
                <th className="px-5 py-2.5">{T.Teacher}</th>
                <th className="px-4 py-2.5">{T.Section}</th>
                <th className="px-4 py-2.5">{tr('Subject')}</th>
                {canEdit && <th className="px-5 py-2.5 text-right"><span className="sr-only">{tr('Actions')}</span></th>}
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {assignQ.data!.map((a) => (
                <tr key={a.id} className="group transition-colors hover:bg-surface-2">
                  <td className="px-5 py-2.5">
                    <div className="flex items-center gap-2.5">
                      <Avatar name={a.teacherName} size="xs" tone="emerald" />
                      <span className="font-medium text-slate-900 dark:text-white">{a.teacherName}</span>
                    </div>
                  </td>
                  <td className="px-4 py-2.5 text-slate-600 dark:text-slate-300">{a.classRoomName} {a.sectionName}</td>
                  <td className="px-4 py-2.5">
                    <span className="text-slate-800 dark:text-slate-100">{a.subjectName}</span>
                    <span className="ml-1.5 text-[11px] font-semibold text-slate-400">{a.subjectCode}</span>
                  </td>
                  {canEdit && (
                    <td className="px-5 py-2.5 text-right">
                      <IconButton label={tr('Remove {name} from {subject}', { name: a.teacherName, subject: a.subjectName })} onClick={() => del.mutate(a.id)} className="opacity-60 hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 dark:hover:bg-rose-500/10">
                        <Trash2 className="h-4 w-4" />
                      </IconButton>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
}

/* ---------- Student Promotion Tab ---------- */
function PromotionTab({ years, defaultYearId, canEdit }: { years: AcademicYear[]; defaultYearId: string | null; canEdit: boolean }) {
  const qc = useQueryClient();
  const { push } = useToast();
  const T = useTerms();
  const [sourceYearId, setSourceYearId] = useState(defaultYearId ?? '');
  const [targetYearId, setTargetYearId] = useState('');
  const [sourceSectionId, setSourceSectionId] = useState('');
  const [targetSectionId, setTargetSectionId] = useState('');
  const [outcome, setOutcome] = useState<'Promoted' | 'Detained' | 'Graduated' | 'Transferred'>('Promoted');
  const [selected, setSelected] = useState<Record<string, boolean>>({});

  const classesQ = useQuery({ queryKey: ['classes', sourceYearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const allSections = (classesQ.data ?? []).flatMap((c) => c.sections);

  const studentsQ = useQuery({
    queryKey: ['promotion-students', sourceYearId, sourceSectionId],
    queryFn: () => apiRequest<PagedResult<StudentListItem>>(`/students?academicYearId=${sourceYearId}&sectionId=${sourceSectionId}&pageSize=100`),
    enabled: Boolean(sourceYearId && sourceSectionId),
  });

  const promote = useMutation({
    mutationFn: () => {
      const items = Object.entries(selected)
        .filter(([, v]) => v)
        .map(([studentId]) => ({
          studentId,
          outcome,
          targetSectionId: outcome === 'Graduated' || outcome === 'Transferred' ? null : targetSectionId,
        }));
      return apiRequest('/academics/promote-students', {
        method: 'POST',
        body: JSON.stringify({ sourceAcademicYearId: sourceYearId, targetAcademicYearId: targetYearId, items }),
      });
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['students'] });
      qc.invalidateQueries({ queryKey: ['classes'] });
      setSelected({});
      push('success', tr('Students promoted successfully.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });

  const selectedCount = Object.values(selected).filter(Boolean).length;

  const markLabel = (n: number) => {
    switch (outcome) {
      case 'Promoted': return tr('Mark {n} as promoted', { n });
      case 'Detained': return tr('Mark {n} as detained', { n });
      case 'Graduated': return tr('Mark {n} as graduated', { n });
      default: return tr('Mark {n} as transferred', { n });
    }
  };

  return (
    <Card className="p-5">
      <CardHeader
        title={tr('Year-end promotion')}
        subtitle={tr("Move students into next {academicYear}'s {classes}. Past records are kept.", { academicYear: T.academicYear, classes: T.classes })}
      />

      <div className="mb-5 grid grid-cols-1 gap-3 rounded-xl border border-line bg-surface-2 p-3 @xl:grid-cols-2 @3xl:grid-cols-5">
        <Field label={tr('From {academicYear}', { academicYear: T.academicYear })}>
          <Select value={sourceYearId} onChange={(e) => setSourceYearId(e.target.value)}>
            <option value="">{tr('Select...')}</option>
            {years.map((y) => <option key={y.id} value={y.id}>{y.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('From {section}', { section: T.section })}>
          <Select value={sourceSectionId} onChange={(e) => { setSourceSectionId(e.target.value); setSelected({}); }}>
            <option value="">{tr('Select...')}</option>
            {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('Outcome')}>
          <Select value={outcome} onChange={(e) => setOutcome(e.target.value as typeof outcome)}>
            <option value="Promoted">{tr('Promoted')}</option>
            <option value="Detained">{tr('Detained')}</option>
            <option value="Graduated">{tr('Graduated')}</option>
            <option value="Transferred">{tr('Transferred')}</option>
          </Select>
        </Field>
        <Field label={tr('To {academicYear}', { academicYear: T.academicYear })}>
          <Select value={targetYearId} onChange={(e) => setTargetYearId(e.target.value)}>
            <option value="">{tr('Select...')}</option>
            {years.map((y) => <option key={y.id} value={y.id}>{y.name}</option>)}
          </Select>
        </Field>
        <Field label={tr('To {section}', { section: T.section })}>
          <Select value={targetSectionId} onChange={(e) => setTargetSectionId(e.target.value)} disabled={outcome === 'Graduated' || outcome === 'Transferred'}>
            <option value="">{tr('Select...')}</option>
            {allSections.map((s) => <option key={s.id} value={s.id}>{s.classRoomName} {s.name}</option>)}
          </Select>
        </Field>
      </div>

      {!sourceSectionId ? (
        <EmptyState
          icon={<ArrowRightLeft className="h-5 w-5" />}
          title={tr('Choose the {section} to start', { section: T.section })}
          description={tr('Pick the {academicYear} and {section} students are moving from to list them here.', { academicYear: T.academicYear, section: T.section })}
        />
      ) : studentsQ.isLoading ? (
        <Spinner />
      ) : (
        <>
          <div className="mb-3 flex items-center justify-between text-xs">
            <label className="flex items-center gap-2 font-medium text-slate-700 dark:text-slate-200 cursor-pointer">
              <input
                type="checkbox"
                checked={selectedCount > 0 && selectedCount === (studentsQ.data?.items.length ?? 0)}
                onChange={(e) => {
                  const next: Record<string, boolean> = {};
                  if (e.target.checked) (studentsQ.data?.items ?? []).forEach((s) => { next[s.id] = true; });
                  setSelected(next);
                }}
              />
              {tr('Select all')} <span className="font-normal text-slate-400">· {tr('{n} selected', { n: selectedCount })}</span>
            </label>
            {canEdit && (
              <Button
                size="sm"
                loading={promote.isPending}
                disabled={selectedCount === 0 || !targetYearId || ((outcome === 'Promoted' || outcome === 'Detained') && !targetSectionId)}
                onClick={() => promote.mutate()}
              >
                {markLabel(selectedCount)}
              </Button>
            )}
          </div>
          <div className="grid grid-cols-1 gap-2 @xl:grid-cols-2 @3xl:grid-cols-3">
            {(studentsQ.data?.items ?? []).map((st) => (
              <label
                key={st.id}
                className={`flex items-center gap-2.5 rounded-xl border px-3 py-2.5 text-xs transition-colors cursor-pointer ${
                  selected[st.id]
                    ? 'border-indigo-200 bg-indigo-50/60 dark:border-indigo-400/30 dark:bg-indigo-500/[0.08]'
                    : 'border-line hover:bg-surface-2'
                }`}
              >
                <input
                  type="checkbox"
                  checked={Boolean(selected[st.id])}
                  onChange={(e) => setSelected((prev) => ({ ...prev, [st.id]: e.target.checked }))}
                />
                <div className="min-w-0 flex-1">
                  <div className="truncate font-semibold text-slate-900 dark:text-white">{st.fullName}</div>
                  <div className="text-slate-500">{tr('Roll {roll}', { roll: st.rollNumber ?? '' })} · {st.admissionNumber}</div>
                </div>
              </label>
            ))}
          </div>
        </>
      )}
    </Card>
  );
}
