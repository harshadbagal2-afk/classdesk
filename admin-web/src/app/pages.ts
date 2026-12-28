/**
 * Page code is downloaded only when it's needed. The router (App.tsx) and the menus share these
 * loaders, so the menus can start the download a moment early: when a link is hovered, focused or
 * touched, and (on a good connection) for the person's own menu pages once the app is idle.
 * By the time a link is clicked, the page is usually already here and opens instantly.
 *
 * Loading code early never changes what anyone can see: every page still checks the person's
 * role when it opens (lib/access.ts).
 */
export const pageLoaders = {
  superAdmin: () => import('../features/super-admin/SuperAdminPage'),
  dashboard: () => import('../features/dashboard/DashboardPage'),
  teacherDashboard: () => import('../features/dashboard/TeacherDashboardPage'),
  academics: () => import('../features/academics/AcademicsPage'),
  students: () => import('../features/students/StudentsPage'),
  teachers: () => import('../features/teachers/TeachersPage'),
  timetable: () => import('../features/timetable/TimetablePage'),
  attendance: () => import('../features/attendance/AttendancePage'),
  homework: () => import('../features/homework/HomeworkPage'),
  leaves: () => import('../features/leaves/LeavesPage'),
  notices: () => import('../features/notices/NoticesPage'),
  materials: () => import('../features/materials/MaterialsPage'),
  marks: () => import('../features/marks/MarksPage'),
  exams: () => import('../features/exams/ExamsPage'),
  fees: () => import('../features/fees/FeesPage'),
  reports: () => import('../features/reports/ReportsPage'),
  audit: () => import('../features/audit/AuditLogPage'),
  settings: () => import('../features/settings/SettingsPage'),
  familyHome: () => import('../features/family/FamilyHomePage'),
  familyTimetable: () => import('../features/family/FamilyTimetablePage'),
  familyAttendance: () => import('../features/family/FamilyAttendancePage'),
  familyHomework: () => import('../features/family/FamilyHomeworkPage'),
  familyResults: () => import('../features/family/FamilyResultsPage'),
  familyExams: () => import('../features/family/FamilyExamsPage'),
  familyExamTake: () => import('../features/family/FamilyExamTakePage'),
  familyFees: () => import('../features/family/FamilyFeesPage'),
  familyNotices: () => import('../features/family/FamilyNoticesPage'),
  familyLeaves: () => import('../features/family/FamilyLeavesPage'),
  // Meetings and online classes share one page; the call screen (with the video library) loads only when joining.
  liveSessions: () => import('../features/live/LiveSessionsPage'),
  liveRoom: () => import('../features/live/LiveRoomPage'),
};

type Loader = () => Promise<unknown>;

/** Which code each menu address needs. "/dashboard" shows one of two pages depending on the role, so it fetches both (they're small). */
const PAGE_CODE: Record<string, Loader[]> = {
  '/super-admin': [pageLoaders.superAdmin],
  '/dashboard': [pageLoaders.dashboard, pageLoaders.teacherDashboard],
  '/academics': [pageLoaders.academics],
  '/students': [pageLoaders.students],
  '/teachers': [pageLoaders.teachers],
  '/timetable': [pageLoaders.timetable],
  '/attendance': [pageLoaders.attendance],
  '/homework': [pageLoaders.homework],
  '/leaves': [pageLoaders.leaves],
  '/notices': [pageLoaders.notices],
  '/materials': [pageLoaders.materials],
  '/marks': [pageLoaders.marks],
  '/exams': [pageLoaders.exams],
  '/fees': [pageLoaders.fees],
  '/reports': [pageLoaders.reports],
  '/audit': [pageLoaders.audit],
  '/settings': [pageLoaders.settings],
  '/me': [pageLoaders.familyHome],
  '/me/timetable': [pageLoaders.familyTimetable],
  '/me/attendance': [pageLoaders.familyAttendance],
  '/me/homework': [pageLoaders.familyHomework],
  '/me/results': [pageLoaders.familyResults],
  '/me/exams': [pageLoaders.familyExams, pageLoaders.familyExamTake], // so starting an exam is instant too
  '/me/fees': [pageLoaders.familyFees],
  '/me/notices': [pageLoaders.familyNotices],
  '/me/leaves': [pageLoaders.familyLeaves],
  '/meetings': [pageLoaders.liveSessions],
  '/online-classes': [pageLoaders.liveSessions],
  '/me/meetings': [pageLoaders.liveSessions],
  '/me/online-classes': [pageLoaders.liveSessions],
};

const requested = new Set<string>();

/** "/students?focus=1" → "/students" */
const pageKey = (path: string) => path.split(/[?#]/)[0].replace(/\/+$/, '') || '/';

/** Start downloading a page's code (safe to call often; each page is fetched once). */
export function prefetchPage(path: string) {
  const key = pageKey(path);
  const loaders = PAGE_CODE[key];
  if (!loaders || requested.has(key)) return;
  requested.add(key);
  // If the download fails (offline, new version on the server), forget it so a later attempt can retry.
  for (const load of loaders) load().catch(() => requested.delete(key));
}

/** Like prefetchPage, but the promise settles once the page's code is here. Never rejects. */
export function preloadPage(path: string): Promise<void> {
  const key = pageKey(path);
  const loaders = PAGE_CODE[key];
  if (!loaders) return Promise.resolve();
  requested.add(key);
  return Promise.all(loaders.map((load) => load())).then(
    () => undefined,
    () => {
      requested.delete(key);
    },
  );
}

interface NetworkInfo {
  saveData?: boolean;
  effectiveType?: string;
}

/** True when background downloads would be unwelcome: data saver is on, or the connection is very slow. */
function onSlowOrMeteredConnection() {
  const conn = (navigator as Navigator & { connection?: NetworkInfo }).connection;
  if (!conn) return false;
  return conn.saveData === true || conn.effectiveType === 'slow-2g' || conn.effectiveType === '2g';
}

/**
 * Once the app has settled, fetch the given pages one at a time while the browser is idle.
 * Skipped on data saver / very slow connections (those still get the hover/touch prefetch).
 * Returns a cleanup function that stops any pending work.
 */
export function prefetchPagesWhenIdle(paths: string[], startAfterMs = 2500): () => void {
  if (typeof window === 'undefined' || onSlowOrMeteredConnection()) return () => {};
  const queue = paths.filter((p) => PAGE_CODE[p] && !requested.has(p));
  let cancelled = false;
  let timer = 0;
  let idleHandle = 0;
  const hasIdle = typeof window.requestIdleCallback === 'function';

  const next = () => {
    if (cancelled) return;
    const path = queue.shift();
    if (!path) return;
    prefetchPage(path);
    schedule(400);
  };
  const schedule = (delay: number) => {
    timer = window.setTimeout(() => {
      if (cancelled) return;
      if (hasIdle) idleHandle = window.requestIdleCallback(next, { timeout: 4000 });
      else next();
    }, delay);
  };

  schedule(startAfterMs);
  return () => {
    cancelled = true;
    window.clearTimeout(timer);
    if (hasIdle && idleHandle) window.cancelIdleCallback(idleHandle);
  };
}
