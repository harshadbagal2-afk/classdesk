/**
 * Who can open which page of the website.
 *
 * - Platform owner (SUPER_ADMIN, not inside an institute) → the institutes console only.
 * - Staff (admin, accountant, teacher) → the management pages their role can use.
 * - Students and parents → their own section under `/me` (plus study material).
 *
 * Pages of a feature the platform owner switched off for the institute (lib/modules.ts) are hidden too.
 *
 * This only decides what the menu shows and where people land. The server still checks every
 * request, so hiding a page here is about a clean experience, not security.
 */
import { PAGE_MODULES, type ModuleCode } from './modules';

export type RoleCode = 'SUPER_ADMIN' | 'ADMIN' | 'ACCOUNTANT' | 'TEACHER' | 'STUDENT' | 'PARENT';

/** Which part of the website a person uses. */
export type Portal = 'platform' | 'staff' | 'family';

type PageRole = 'admin' | 'accountant' | 'teacher' | 'student' | 'parent';

/** Every page and the roles that may open it. Paths are matched by prefix ("/me/exams/123/take" → "/me/exams"). */
const PAGE_ROLES: Record<string, PageRole[]> = {
  // Staff
  '/dashboard': ['admin', 'accountant', 'teacher'],
  '/academics': ['admin'],
  '/students': ['admin', 'accountant', 'teacher'],
  '/teachers': ['admin'],
  '/timetable': ['admin', 'teacher'],
  '/attendance': ['admin', 'teacher'],
  '/homework': ['admin', 'teacher'],
  '/leaves': ['admin', 'teacher'],
  '/notices': ['admin', 'teacher'],
  '/marks': ['admin', 'teacher'],
  '/exams': ['admin', 'teacher'],
  '/fees': ['admin', 'accountant'],
  '/reports': ['admin', 'accountant'],
  '/audit': ['admin'],
  '/settings': ['admin'],
  '/meetings': ['admin', 'teacher'],
  '/online-classes': ['admin', 'teacher'],
  // Shared
  '/materials': ['admin', 'teacher', 'student', 'parent'],
  // The video call screen (who may join a particular call is checked by the server)
  '/live/meetings': ['admin', 'teacher', 'parent'],
  '/live/online-classes': ['admin', 'teacher', 'student'],
  // Students and parents
  '/me': ['student', 'parent'],
  '/me/timetable': ['student', 'parent'],
  '/me/attendance': ['student', 'parent'],
  '/me/homework': ['student', 'parent'],
  '/me/results': ['student', 'parent'],
  '/me/exams': ['student'],
  '/me/fees': ['student', 'parent'],
  '/me/notices': ['student', 'parent'],
  '/me/leaves': ['student', 'parent'],
  '/me/meetings': ['parent'],
  '/me/online-classes': ['student'],
};

export interface Access {
  portal: Portal;
  /** Where this person lands after signing in (and when a page isn't for them). */
  homePath: string;
  isStudent: boolean;
  isParent: boolean;
  /** Can this person open the page at `pathname`? */
  canOpen: (pathname: string) => boolean;
  /** Is this feature switched on for the institute? */
  hasModule: (code: ModuleCode) => boolean;
  /**
   * The switched-off feature behind the page at `pathname` — only for pages this person could otherwise
   * open, so they can be told why it's missing. Null when nothing is switched off.
   */
  moduleOffFor: (pathname: string) => ModuleCode | null;
}

/** The page entry that governs `pathname` (longest matching prefix), or null. */
function pageFor(pathname: string): string | null {
  let best: string | null = null;
  for (const page of Object.keys(PAGE_ROLES)) {
    if (pathname === page || pathname.startsWith(page + '/')) {
      if (!best || page.length > best.length) best = page;
    }
  }
  return best;
}

/**
 * @param enabledModules features switched on for the institute (from the server). When the server
 *   doesn't say (platform console, older server), every feature counts as on.
 */
export function accessFor(
  roles: readonly string[] | undefined,
  insideInstitute: boolean,
  enabledModules?: readonly string[] | null,
): Access {
  const has = (r: RoleCode) => (roles ?? []).includes(r);
  const superAdmin = has('SUPER_ADMIN');
  const admin = has('ADMIN') || (superAdmin && insideInstitute);
  const accountant = has('ACCOUNTANT');
  const teacher = has('TEACHER');
  const student = has('STUDENT');
  const parent = has('PARENT');

  const portal: Portal = superAdmin && !insideInstitute
    ? 'platform'
    : admin || accountant || teacher
      ? 'staff'
      : 'family';

  // Staff who are also parents keep the staff pages (one menu per person keeps things simple).
  const mine = new Set<PageRole>();
  if (portal === 'staff') {
    if (admin) mine.add('admin');
    if (accountant) mine.add('accountant');
    if (teacher) mine.add('teacher');
  } else if (portal === 'family') {
    if (student) mine.add('student');
    if (parent) mine.add('parent');
  }

  const hasModule = (code: ModuleCode) =>
    portal === 'platform' || !Array.isArray(enabledModules) || enabledModules.includes(code);

  /** The role check alone. */
  const roleAllows = (pathname: string) => {
    if (portal === 'platform') return pathname === '/super-admin' || pathname.startsWith('/super-admin/');
    if (pathname === '/super-admin' || pathname.startsWith('/super-admin/')) return superAdmin;
    const page = pageFor(pathname);
    return page !== null && PAGE_ROLES[page].some((r) => mine.has(r));
  };

  const moduleOffFor = (pathname: string): ModuleCode | null => {
    const page = pageFor(pathname);
    const module = page ? PAGE_MODULES[page] : undefined;
    return module && !hasModule(module) && roleAllows(pathname) ? module : null;
  };

  const canOpen = (pathname: string) => roleAllows(pathname) && moduleOffFor(pathname) === null;

  // An account with no usable role (e.g. roles removed) gets a friendly page instead of a redirect loop.
  const homePath = portal === 'platform'
    ? '/super-admin'
    : mine.size === 0
      ? '/no-access'
      : portal === 'family'
        ? '/me'
        : '/dashboard';

  return {
    portal,
    homePath,
    isStudent: student && portal === 'family',
    isParent: parent && portal === 'family',
    canOpen,
    hasModule,
    moduleOffFor,
  };
}
