import { lazy, Suspense, type ReactNode } from 'react';
import { BrowserRouter, Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { pageLoaders } from './app/pages';
import { useAuth, useI18n } from './app/providers';
import { AppShell } from './components/AppShell';
import { ErrorBoundary } from './components/ErrorBoundary';
import { Spinner } from './components/ui';
import { ChangePasswordPage, LoginPage } from './features/auth/AuthPages';
import { ModuleOffPage } from './features/auth/ModuleOffPage';
import { NoAccessPage } from './features/auth/NoAccessPage';
import { FamilyProvider } from './features/family/family';

// Page code loads on demand; the loaders live in app/pages.ts so the menus can fetch a page early.
const SuperAdminPage = lazy(() => pageLoaders.superAdmin().then((m) => ({ default: m.SuperAdminPage })));
const DashboardPage = lazy(() => pageLoaders.dashboard().then((m) => ({ default: m.DashboardPage })));
const TeacherDashboardPage = lazy(() => pageLoaders.teacherDashboard().then((m) => ({ default: m.TeacherDashboardPage })));
const AcademicsPage = lazy(() => pageLoaders.academics().then((m) => ({ default: m.AcademicsPage })));
const StudentsPage = lazy(() => pageLoaders.students().then((m) => ({ default: m.StudentsPage })));
const TeachersPage = lazy(() => pageLoaders.teachers().then((m) => ({ default: m.TeachersPage })));
const TimetablePage = lazy(() => pageLoaders.timetable().then((m) => ({ default: m.TimetablePage })));
const AttendancePage = lazy(() => pageLoaders.attendance().then((m) => ({ default: m.AttendancePage })));
const HomeworkPage = lazy(() => pageLoaders.homework().then((m) => ({ default: m.HomeworkPage })));
const LeavesPage = lazy(() => pageLoaders.leaves().then((m) => ({ default: m.LeavesPage })));
const NoticesPage = lazy(() => pageLoaders.notices().then((m) => ({ default: m.NoticesPage })));
const MaterialsPage = lazy(() => pageLoaders.materials().then((m) => ({ default: m.MaterialsPage })));
const MarksPage = lazy(() => pageLoaders.marks().then((m) => ({ default: m.MarksPage })));
const ExamsPage = lazy(() => pageLoaders.exams().then((m) => ({ default: m.ExamsPage })));
const FeesPage = lazy(() => pageLoaders.fees().then((m) => ({ default: m.FeesPage })));
const ReportsPage = lazy(() => pageLoaders.reports().then((m) => ({ default: m.ReportsPage })));
const AuditLogPage = lazy(() => pageLoaders.audit().then((m) => ({ default: m.AuditLogPage })));
const SettingsPage = lazy(() => pageLoaders.settings().then((m) => ({ default: m.SettingsPage })));

// Students & parents (`/me/...`)
const FamilyHomePage = lazy(() => pageLoaders.familyHome().then((m) => ({ default: m.FamilyHomePage })));
const FamilyTimetablePage = lazy(() => pageLoaders.familyTimetable().then((m) => ({ default: m.FamilyTimetablePage })));
const FamilyAttendancePage = lazy(() => pageLoaders.familyAttendance().then((m) => ({ default: m.FamilyAttendancePage })));
const FamilyHomeworkPage = lazy(() => pageLoaders.familyHomework().then((m) => ({ default: m.FamilyHomeworkPage })));
const FamilyResultsPage = lazy(() => pageLoaders.familyResults().then((m) => ({ default: m.FamilyResultsPage })));
const FamilyExamsPage = lazy(() => pageLoaders.familyExams().then((m) => ({ default: m.FamilyExamsPage })));
const FamilyExamTakePage = lazy(() => pageLoaders.familyExamTake().then((m) => ({ default: m.FamilyExamTakePage })));
const FamilyFeesPage = lazy(() => pageLoaders.familyFees().then((m) => ({ default: m.FamilyFeesPage })));
const FamilyNoticesPage = lazy(() => pageLoaders.familyNotices().then((m) => ({ default: m.FamilyNoticesPage })));
const FamilyLeavesPage = lazy(() => pageLoaders.familyLeaves().then((m) => ({ default: m.FamilyLeavesPage })));

// Parent–teacher meetings and online classes (live video)
const MeetingsPage = lazy(() => pageLoaders.liveSessions().then((m) => ({ default: m.MeetingsPage })));
const OnlineClassesPage = lazy(() => pageLoaders.liveSessions().then((m) => ({ default: m.OnlineClassesPage })));
const MeetingRoomPage = lazy(() => pageLoaders.liveRoom().then((m) => ({ default: m.MeetingRoomPage })));
const OnlineClassRoomPage = lazy(() => pageLoaders.liveRoom().then((m) => ({ default: m.OnlineClassRoomPage })));

/**
 * Signed-in pages. Each page checks the person's role (lib/access.ts); a page that isn't for them
 * sends them to their own home instead. `bare` skips the menu/top bar (used while taking an exam).
 */
function ProtectedLayout({ children, requireSuperAdmin = false, bare = false }: { children: ReactNode; requireSuperAdmin?: boolean; bare?: boolean }) {
  const { user, loading, isSuperAdmin, activeTenant, access } = useAuth();
  const { pathname } = useLocation();
  if (loading) return <Spinner />;
  if (!user) return <Navigate to="/login" replace />;
  if (user.mustChangePassword) return <Navigate to="/change-password" replace />;
  if (requireSuperAdmin && !isSuperAdmin) return <Navigate to={access.homePath} replace />;
  if (!requireSuperAdmin && isSuperAdmin && !activeTenant) return <Navigate to="/super-admin" replace />;
  // A feature switched off for the institute: say so instead of silently sending them elsewhere.
  const switchedOff = access.moduleOffFor(pathname);
  if (switchedOff) return bare ? <Navigate to={access.homePath} replace /> : <AppShell><ModuleOffPage module={switchedOff} /></AppShell>;
  if (!access.canOpen(pathname)) return <Navigate to={access.homePath} replace />;
  // A page that fails to draw shows a calm message in its own area; the menu and top bar keep working.
  const page = (
    <ErrorBoundary resetKey={pathname} homePath={access.homePath}>
      <Suspense fallback={<Spinner />}>{children}</Suspense>
    </ErrorBoundary>
  );
  return bare ? page : <AppShell>{page}</AppShell>;
}

/** Admins and accountants get the institute dashboard; teachers get their own day at a glance. */
function DashboardRoute() {
  const { isAdmin, isAccountant, isTeacher } = useAuth();
  return isTeacher && !isAdmin && !isAccountant ? <TeacherDashboardPage /> : <DashboardPage />;
}

function NoAccessRoute() {
  const { user, loading, access } = useAuth();
  if (loading) return <Spinner />;
  if (!user) return <Navigate to="/login" replace />;
  if (access.homePath !== '/no-access') return <Navigate to={access.homePath} replace />;
  return <NoAccessPage />;
}

export function App() {
  const { user, access } = useAuth();
  const { lang } = useI18n();
  const homePath = access.homePath;

  return (
    <BrowserRouter>
      <FamilyProvider>
        {/* Re-mount pages when the language changes so every label is rendered again in the new language. */}
        <Routes key={lang}>
          <Route path="/login" element={user && !user.mustChangePassword ? <Navigate to={homePath} replace /> : <LoginPage />} />
          <Route path="/change-password" element={<ChangePasswordPage />} />
          <Route path="/no-access" element={<NoAccessRoute />} />
          <Route path="/super-admin" element={<ProtectedLayout requireSuperAdmin><SuperAdminPage /></ProtectedLayout>} />

          {/* Staff */}
          <Route path="/dashboard" element={<ProtectedLayout><DashboardRoute /></ProtectedLayout>} />
          <Route path="/academics" element={<ProtectedLayout><AcademicsPage /></ProtectedLayout>} />
          <Route path="/students" element={<ProtectedLayout><StudentsPage /></ProtectedLayout>} />
          <Route path="/teachers" element={<ProtectedLayout><TeachersPage /></ProtectedLayout>} />
          <Route path="/timetable" element={<ProtectedLayout><TimetablePage /></ProtectedLayout>} />
          <Route path="/attendance" element={<ProtectedLayout><AttendancePage /></ProtectedLayout>} />
          <Route path="/homework" element={<ProtectedLayout><HomeworkPage /></ProtectedLayout>} />
          <Route path="/leaves" element={<ProtectedLayout><LeavesPage /></ProtectedLayout>} />
          <Route path="/notices" element={<ProtectedLayout><NoticesPage /></ProtectedLayout>} />
          <Route path="/marks" element={<ProtectedLayout><MarksPage /></ProtectedLayout>} />
          <Route path="/exams" element={<ProtectedLayout><ExamsPage /></ProtectedLayout>} />
          <Route path="/fees" element={<ProtectedLayout><FeesPage /></ProtectedLayout>} />
          <Route path="/reports" element={<ProtectedLayout><ReportsPage /></ProtectedLayout>} />
          <Route path="/audit" element={<ProtectedLayout><AuditLogPage /></ProtectedLayout>} />
          <Route path="/settings" element={<ProtectedLayout><SettingsPage /></ProtectedLayout>} />
          <Route path="/meetings" element={<ProtectedLayout><MeetingsPage /></ProtectedLayout>} />
          <Route path="/online-classes" element={<ProtectedLayout><OnlineClassesPage /></ProtectedLayout>} />

          {/* Staff, students and parents */}
          <Route path="/materials" element={<ProtectedLayout><MaterialsPage /></ProtectedLayout>} />

          {/* Students & parents */}
          <Route path="/me" element={<ProtectedLayout><FamilyHomePage /></ProtectedLayout>} />
          <Route path="/me/timetable" element={<ProtectedLayout><FamilyTimetablePage /></ProtectedLayout>} />
          <Route path="/me/attendance" element={<ProtectedLayout><FamilyAttendancePage /></ProtectedLayout>} />
          <Route path="/me/homework" element={<ProtectedLayout><FamilyHomeworkPage /></ProtectedLayout>} />
          <Route path="/me/results" element={<ProtectedLayout><FamilyResultsPage /></ProtectedLayout>} />
          <Route path="/me/exams" element={<ProtectedLayout><FamilyExamsPage /></ProtectedLayout>} />
          <Route path="/me/exams/:examId/take" element={<ProtectedLayout bare><FamilyExamTakePage /></ProtectedLayout>} />
          <Route path="/me/fees" element={<ProtectedLayout><FamilyFeesPage /></ProtectedLayout>} />
          <Route path="/me/notices" element={<ProtectedLayout><FamilyNoticesPage /></ProtectedLayout>} />
          <Route path="/me/leaves" element={<ProtectedLayout><FamilyLeavesPage /></ProtectedLayout>} />
          <Route path="/me/meetings" element={<ProtectedLayout><MeetingsPage /></ProtectedLayout>} />
          <Route path="/me/online-classes" element={<ProtectedLayout><OnlineClassesPage /></ProtectedLayout>} />

          {/* The video call itself: full screen, for staff, students and parents */}
          <Route path="/live/meetings/:id" element={<ProtectedLayout bare><MeetingRoomPage /></ProtectedLayout>} />
          <Route path="/live/online-classes/:id" element={<ProtectedLayout bare><OnlineClassRoomPage /></ProtectedLayout>} />

          <Route path="*" element={<Navigate to={homePath} replace />} />
        </Routes>
      </FamilyProvider>
    </BrowserRouter>
  );
}
