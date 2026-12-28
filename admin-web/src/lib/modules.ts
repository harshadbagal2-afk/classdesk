/**
 * Features the platform owner (super admin) can switch on or off for each institute — the server's
 * InstituteModules. A switched-off feature disappears from that institute's menus, pages and dashboards,
 * and the server refuses its requests. Core pages (dashboard, classes, students, teachers, reports,
 * settings) are always there.
 */
import { tr } from './i18n';
import type { Terms } from './terms';

export type ModuleCode =
  | 'ATTENDANCE'
  | 'TIMETABLE'
  | 'HOMEWORK'
  | 'LEAVES'
  | 'NOTICES'
  | 'MATERIALS'
  | 'MARKS'
  | 'EXAMS'
  | 'FEES'
  | 'PARENT_MEETINGS'
  | 'ONLINE_CLASSES';

/** Every switchable feature, in the order the super admin sees them. */
export const MODULE_CODES: readonly ModuleCode[] = [
  'ATTENDANCE',
  'TIMETABLE',
  'HOMEWORK',
  'LEAVES',
  'NOTICES',
  'MATERIALS',
  'MARKS',
  'EXAMS',
  'FEES',
  'PARENT_MEETINGS',
  'ONLINE_CLASSES',
];

/** Features that cost money each time they're used (live video). */
export const PAID_MODULES: readonly ModuleCode[] = ['PARENT_MEETINGS', 'ONLINE_CLASSES'];

/** Features whose screens aren't ready yet — the super admin sees them, but can't turn them on. */
export const COMING_SOON_MODULES: readonly ModuleCode[] = [];

/** The feature's name, as the menus show it. Call at render time. */
export function moduleName(code: ModuleCode): string {
  switch (code) {
    case 'ATTENDANCE': return tr('Attendance');
    case 'TIMETABLE': return tr('Timetable');
    case 'HOMEWORK': return tr('Homework');
    case 'LEAVES': return tr('Leave Requests');
    case 'NOTICES': return tr('Notices');
    case 'MATERIALS': return tr('Study Material');
    case 'MARKS': return tr('Marks & Results');
    case 'EXAMS': return tr('Online Exams');
    case 'FEES': return tr('Fees & Payments');
    case 'PARENT_MEETINGS': return tr('Parent–teacher meetings');
    case 'ONLINE_CLASSES': return tr('Online classes');
  }
}

/** What the feature covers, in one line (super admin's switches). */
export function moduleDescription(code: ModuleCode, T: Terms): string {
  switch (code) {
    case 'ATTENDANCE': return tr('Daily and period attendance, QR check-in and attendance reports.');
    case 'TIMETABLE': return tr('Weekly timetable, substitutes and cancelled periods.');
    case 'HOMEWORK': return tr('Homework, submissions and due-date reminders.');
    case 'LEAVES': return tr('Leave requests from students and parents.');
    case 'NOTICES': return tr('Notices and announcements.');
    case 'MATERIALS': return tr('Notes, PDFs and lecture videos.');
    case 'MARKS': return tr('Marks entry, results and {reportCards}.', { reportCards: T.reportCards });
    case 'EXAMS': return tr('Online tests with automatic marking.');
    case 'FEES': return tr('Fee structures, invoices, payments and receipts.');
    case 'PARENT_MEETINGS': return tr('Video or voice calls between parents and {teachers}.', { teachers: T.teachers });
    case 'ONLINE_CLASSES': return tr('Live video classes for students.');
  }
}

/** The English feature names the server uses in its messages → the feature. */
const SERVER_NAMES: Record<string, ModuleCode> = {
  'Attendance': 'ATTENDANCE',
  'Timetable': 'TIMETABLE',
  'Homework': 'HOMEWORK',
  'Leave requests': 'LEAVES',
  'Notices': 'NOTICES',
  'Study material': 'MATERIALS',
  'Marks and results': 'MARKS',
  'Online exams': 'EXAMS',
  'Fees and payments': 'FEES',
  'Parent-teacher meetings': 'PARENT_MEETINGS',
  'Online classes': 'ONLINE_CLASSES',
};

/** "Fees and payments" (server wording) → "Fees & Payments" in the user's language. */
export function moduleNameFromServer(serverName: string): string {
  const code = SERVER_NAMES[serverName];
  return code ? moduleName(code) : serverName;
}

/** Which feature a page belongs to. Pages not listed are always available. */
export const PAGE_MODULES: Readonly<Record<string, ModuleCode>> = {
  '/timetable': 'TIMETABLE',
  '/attendance': 'ATTENDANCE',
  '/homework': 'HOMEWORK',
  '/leaves': 'LEAVES',
  '/notices': 'NOTICES',
  '/materials': 'MATERIALS',
  '/marks': 'MARKS',
  '/exams': 'EXAMS',
  '/fees': 'FEES',
  '/meetings': 'PARENT_MEETINGS',
  '/online-classes': 'ONLINE_CLASSES',
  '/live/meetings': 'PARENT_MEETINGS',
  '/live/online-classes': 'ONLINE_CLASSES',
  '/me/meetings': 'PARENT_MEETINGS',
  '/me/online-classes': 'ONLINE_CLASSES',
  '/me/timetable': 'TIMETABLE',
  '/me/attendance': 'ATTENDANCE',
  '/me/homework': 'HOMEWORK',
  '/me/results': 'MARKS',
  '/me/exams': 'EXAMS',
  '/me/fees': 'FEES',
  '/me/notices': 'NOTICES',
  '/me/leaves': 'LEAVES',
};
