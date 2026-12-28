/**
 * Shared pieces for the student & parent section of the website (`/me/...`).
 *
 * Students see their own records. Parents pick one of their linked children (switcher in the top
 * bar) and every page shows that child's records. Pages don't need to care which one it is:
 *
 *   const homeworkQ = useFamilyQuery<HomeworkItem[]>('homework', '/homework', (id) => `/parent/children/${id}/homework`);
 *
 * The query refetches automatically when a parent switches child.
 */
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { keepPreviousData, useQuery, type UseQueryResult } from '@tanstack/react-query';
import { Users } from 'lucide-react';
import { useAuth, useTerms } from '../../app/providers';
import { Avatar, EmptyState } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { tr } from '../../lib/i18n';

/** `GET /parent/children` item. */
export interface ParentChild {
  studentId: string;
  fullName: string;
  admissionNumber: string;
  classRoomName: string;
  sectionName: string;
  rollNumber: string;
  isPrimaryContact: boolean;
  isActive: boolean;
}

interface FamilyValue {
  isStudent: boolean;
  isParent: boolean;
  /** Parent's linked children (empty for students). */
  children: ParentChild[];
  childrenLoading: boolean;
  /** The child a parent is looking at. */
  activeChild: ParentChild | null;
  setActiveChildId: (studentId: string) => void;
  /** Student whose records are shown: the student themself, or the parent's chosen child. Null until known. */
  studentId: string | null;
  /** True when a parent has no linked child — pages should show <NoChildLinked />. */
  noChild: boolean;
  /**
   * The API path for the current person: `studentPath` for students, `parentPath(childId)` for parents.
   * Null while a parent's children are still loading (or none are linked).
   */
  path: (studentPath: string, parentPath: (childId: string) => string) => string | null;
  /** Include in react-query keys so data reloads when a parent switches child. */
  scopeKey: string;
}

const FamilyContext = createContext<FamilyValue | null>(null);
const ACTIVE_CHILD_KEY = 'classdesk_active_child';

export function FamilyProvider({ children }: { children: ReactNode }) {
  const { user, isStudent, isParent } = useAuth();
  const [chosenId, setChosenId] = useState<string | null>(() => localStorage.getItem(ACTIVE_CHILD_KEY));

  const childrenQ = useQuery({
    queryKey: ['family', 'children', user?.id],
    queryFn: () => apiRequest<ParentChild[]>('/parent/children'),
    enabled: Boolean(user && isParent && !user.mustChangePassword),
    staleTime: 5 * 60_000,
  });

  const kids = useMemo(() => (isParent ? childrenQ.data ?? [] : []), [isParent, childrenQ.data]);
  const activeChild = kids.find((c) => c.studentId === chosenId) ?? kids[0] ?? null;

  // Forget a remembered child that no longer belongs to this account.
  useEffect(() => {
    if (activeChild && activeChild.studentId !== chosenId) setChosenId(activeChild.studentId);
  }, [activeChild, chosenId]);

  const setActiveChildId = useCallback((id: string) => {
    setChosenId(id);
    try {
      localStorage.setItem(ACTIVE_CHILD_KEY, id);
    } catch {
      /* private mode */
    }
  }, []);

  const studentId = isParent ? activeChild?.studentId ?? null : isStudent ? user?.studentId ?? null : null;
  const noChild = isParent && !childrenQ.isLoading && kids.length === 0;

  const path = useCallback(
    (studentPath: string, parentPath: (childId: string) => string) => {
      if (isParent) return activeChild ? parentPath(activeChild.studentId) : null;
      return isStudent ? studentPath : null;
    },
    [isParent, isStudent, activeChild],
  );

  const value: FamilyValue = {
    isStudent,
    isParent,
    children: kids,
    childrenLoading: isParent && childrenQ.isLoading,
    activeChild,
    setActiveChildId,
    studentId,
    noChild,
    path,
    scopeKey: isParent ? `child:${activeChild?.studentId ?? 'none'}` : `student:${user?.id ?? 'none'}`,
  };

  return <FamilyContext.Provider value={value}>{children}</FamilyContext.Provider>;
}

export function useFamily(): FamilyValue {
  const ctx = useContext(FamilyContext);
  if (!ctx) throw new Error('useFamily must be used inside FamilyProvider');
  return ctx;
}

/**
 * Loads data for the student being viewed. `name` is a short cache name ("homework", "fees" …).
 * Stays idle (no request) while a parent's children are loading or none are linked.
 */
export function useFamilyQuery<T>(
  name: string,
  studentPath: string,
  parentPath: (childId: string) => string,
  options: { enabled?: boolean; refetchInterval?: number } = {},
): UseQueryResult<T> {
  const f = useFamily();
  const path = f.path(studentPath, parentPath);
  return useQuery({
    queryKey: ['family', name, f.scopeKey, path],
    queryFn: () => apiRequest<T>(path!),
    enabled: Boolean(path) && (options.enabled ?? true),
    refetchInterval: options.refetchInterval,
    // A parent switching child keeps the last child's records on screen (dimmed, see useChildSwitch) until the
    // new child's arrive, so the page changes over smoothly instead of flashing a loading skeleton.
    placeholderData: f.isParent ? keepPreviousData : undefined,
  });
}

/**
 * Smooth child switching for pages that show one child's records.
 *  - `busy`: the previous child's records are still on screen while the newly picked child's load.
 *  - `key`: changes only once the new child's records are shown. Use it as the React key of the page content
 *    so its sections rise in again for that child (like opening the page).
 *  - `className`: dims the content while busy.
 * Pass the page's `useFamilyQuery` result; pages without one can call it without arguments.
 */
export function useChildSwitch(query?: { isPlaceholderData: boolean }) {
  const f = useFamily();
  const busy = Boolean(query?.isPlaceholderData);
  const shown = useRef(f.scopeKey);
  if (!busy) shown.current = f.scopeKey;
  return {
    busy,
    key: shown.current,
    className: `transition-opacity duration-200 ease-out ${busy ? 'pointer-events-none opacity-55' : ''}`,
  };
}

/** Shown on parent pages when no child is linked to the account yet. */
export function NoChildLinked() {
  const T = useTerms();
  return (
    <EmptyState
      icon={<Users className="h-5 w-5" />}
      title={tr('No child linked yet')}
      description={tr('Ask your {institute} office to link your child to your account. Their records will then appear here.', {
        institute: T.institute,
      })}
    />
  );
}

/** Child picker for parents (top bar). Renders nothing for students or parents with one child. */
export function ChildSwitcher({ compact = false }: { compact?: boolean }) {
  const { isParent, children, activeChild, setActiveChildId } = useFamily();
  const T = useTerms();
  if (!isParent || !activeChild) return null;

  if (children.length === 1) {
    return compact ? null : (
      <div className="mr-1 hidden h-9 items-center gap-2 rounded-lg border border-line bg-surface px-2.5 md:flex">
        <span key={activeChild.studentId} className="cd-pop inline-flex">
          <Avatar name={activeChild.fullName} size="xs" tone="emerald" />
        </span>
        <span className="max-w-[160px] truncate text-[12.5px] font-semibold text-slate-800 dark:text-slate-100">{activeChild.fullName}</span>
      </div>
    );
  }

  return (
    <label
      className={`mr-1 h-9 shrink-0 items-center gap-1.5 rounded-lg border border-line bg-surface pl-2 transition hover:border-line-strong ${
        compact ? 'flex' : 'hidden md:flex'
      }`}
    >
      {/* Re-keyed per child so the picture pops in when a parent switches child. */}
      <span key={activeChild.studentId} className="cd-pop inline-flex">
        <Avatar name={activeChild.fullName} size="xs" tone="emerald" />
      </span>
      <span className="sr-only">{tr('Showing records for')}</span>
      <select
        value={activeChild.studentId}
        onChange={(e) => setActiveChildId(e.target.value)}
        className="cd-select h-full max-w-[260px] cursor-pointer truncate bg-transparent pr-8 text-[12.5px] font-semibold text-slate-800 focus:outline-none dark:text-slate-100"
      >
        {children.map((c) => (
          <option key={c.studentId} value={c.studentId}>
            {c.fullName} · {c.classRoomName} {T.sectionLabel(c.sectionName)}
          </option>
        ))}
      </select>
    </label>
  );
}
