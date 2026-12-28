import { useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../app/providers';
import { apiRequest } from './api';
import type { ClassRoom, SectionSummary, TeacherAssignment } from '../types/api';

export interface MySections {
  /** Every section for admins; for a teacher, the sections they are class teacher of or teach a subject in. */
  sections: SectionSummary[];
  /** The section to show first: a teacher's own class, otherwise the first one in the list. */
  defaultSectionId: string;
  /** The chosen section if this person may use it, otherwise the default. */
  pick: (wanted: string) => string;
  /** Whether this person may use a subject in a section. Class teachers may use every subject of their class. */
  teaches: (sectionId: string, subjectCode: string) => boolean;
  /** Codes of the subjects a teacher is assigned in a section (upper case), to show their own subject first. */
  ownSubjects: (sectionId: string) => string[];
  isLoading: boolean;
}

/**
 * The sections someone can work with on attendance, marks, homework and exams pages. A teacher only gets the
 * classes they teach — the same rule the server applies — so they never land on a class they can't open.
 * Admins see every section, exactly as before.
 */
export function useMySections(yearId: string | null | undefined): MySections {
  const { user, isAdmin } = useAuth();
  const teacherId = user?.teacherId ?? null;
  const scoped = !isAdmin && !!teacherId;

  const classesQ = useQuery({ queryKey: ['classes', yearId], queryFn: () => apiRequest<ClassRoom[]>('/academics/classes') });
  const assignmentsQ = useQuery({
    queryKey: ['teacher-assignments', yearId, teacherId],
    queryFn: () =>
      apiRequest<TeacherAssignment[]>(`/academics/teacher-assignments?academicYearId=${yearId ?? ''}&teacherId=${teacherId ?? ''}`),
    enabled: scoped && !!yearId,
  });

  return useMemo(() => {
    const all = (classesQ.data ?? []).flatMap((c) => c.sections);
    const assignments = scoped ? (assignmentsQ.data ?? []) : [];
    const ownClass = new Set(scoped ? all.filter((s) => s.classTeacherId === teacherId).map((s) => s.id) : []);
    const taught = new Set(assignments.map((a) => a.sectionId));
    const sections = scoped ? all.filter((s) => ownClass.has(s.id) || taught.has(s.id)) : all;
    const defaultSectionId = (sections.find((s) => ownClass.has(s.id)) ?? sections[0])?.id ?? '';
    const ownSubjects = (sectionId: string) =>
      assignments.filter((a) => a.sectionId === sectionId).map((a) => a.subjectCode.toUpperCase());

    return {
      sections,
      defaultSectionId,
      pick: (wanted: string) => (wanted && sections.some((s) => s.id === wanted) ? wanted : defaultSectionId),
      teaches: (sectionId: string, subjectCode: string) =>
        !scoped || ownClass.has(sectionId) || ownSubjects(sectionId).includes(subjectCode.toUpperCase()),
      ownSubjects,
      isLoading: classesQ.isLoading || (scoped && assignmentsQ.isLoading),
    };
  }, [classesQ.data, classesQ.isLoading, assignmentsQ.data, assignmentsQ.isLoading, scoped, teacherId]);
}

/** The subjects this person may use in a section, in the usual order. */
export function subjectsFor<S extends { code: string }>(subjects: S[], mine: MySections, sectionId: string): S[] {
  return subjects.filter((s) => mine.teaches(sectionId, s.code));
}

/** The chosen subject if it is in the list, otherwise the teacher's own subject, otherwise the first one. */
export function pickSubject<S extends { id: string; code: string }>(options: S[], wanted: string, mine: MySections, sectionId: string): string {
  if (wanted && options.some((s) => s.id === wanted)) return wanted;
  const own = mine.ownSubjects(sectionId);
  return (options.find((s) => own.includes(s.code.toUpperCase())) ?? options[0])?.id ?? '';
}
