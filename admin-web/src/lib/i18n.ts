/**
 * ClassDesk translations — English, Hindi (hi) and Marathi (mr).
 *
 * How it works
 * - Write UI text in plain English and wrap it: `tr('Add student')`.
 * - Values go in `{braces}`: `tr('{n} students', { n: 12 })`, `tr('Add {section}', { section: T.section })`.
 * - The English text is the key. Hindi/Marathi live in `src/locales/*.json`, one file per area:
 *     { "hi": { "Add student": "छात्र जोड़ें" }, "mr": { "Add student": "विद्यार्थी जोडा" } }
 * - A missing translation falls back to English, so nothing ever shows blank.
 * - Same English word, different meaning? Add a context after "::" — it never shows in English:
 *     tr('Grade::verb') → "Grade" / "अंक दें" / "गुण द्या", while tr('Grade') stays the noun.
 * - Changing the language re-mounts the pages (see App.tsx), so calling `tr()` during render is enough —
 *   but never at module level (a constant built when the file loads would stay in the old language).
 *
 * Check coverage with:  node scripts/i18n-check.mjs
 */

export type SupportedLang = 'en' | 'hi' | 'mr';

export const LANGUAGES: { value: SupportedLang; label: string; native: string; short: string }[] = [
  { value: 'en', label: 'English', native: 'English', short: 'EN' },
  { value: 'hi', label: 'Hindi', native: 'हिन्दी', short: 'हि' },
  { value: 'mr', label: 'Marathi', native: 'मराठी', short: 'म' },
];

export const LANG_STORAGE_KEY = 'classdesk_lang';

export function isSupportedLang(v: unknown): v is SupportedLang {
  return v === 'en' || v === 'hi' || v === 'mr';
}

type Dict = Record<string, string>;
type LocaleFile = { hi?: Dict; mr?: Dict };

const dictionaries: Record<'hi' | 'mr', Dict> = { hi: {}, mr: {} };
const files = import.meta.glob<LocaleFile>('../locales/*.json', { eager: true, import: 'default' });
for (const path of Object.keys(files).sort()) {
  const f = files[path];
  Object.assign(dictionaries.hi, f.hi ?? {});
  Object.assign(dictionaries.mr, f.mr ?? {});
}

function readStoredLang(): SupportedLang {
  try {
    const v = localStorage.getItem(LANG_STORAGE_KEY);
    return isSupportedLang(v) ? v : 'en';
  } catch {
    return 'en';
  }
}

let current: SupportedLang = readStoredLang();

export function getLang(): SupportedLang {
  return current;
}

/** Called by I18nProvider only. */
export function setCurrentLang(lang: SupportedLang) {
  current = lang;
  if (typeof document !== 'undefined') document.documentElement.lang = lang;
}

/** Whether a language was ever chosen on this browser (otherwise the account's saved choice is used). */
export function hasStoredLang(): boolean {
  try {
    return isSupportedLang(localStorage.getItem(LANG_STORAGE_KEY));
  } catch {
    return false;
  }
}

/** "Grade::verb" → "Grade" (the part after "::" only tells translations apart). */
function withoutContext(text: string): string {
  const i = text.indexOf('::');
  return i > 0 ? text.slice(0, i) : text;
}

/** Translate English UI text into the current language. */
export function tr(text: string, vars?: Record<string, string | number>): string {
  const template = (current === 'en' ? undefined : dictionaries[current][text]) ?? withoutContext(text);
  if (!vars) return template;
  return template.replace(/\{(\w+)\}/g, (m, k: string) => (k in vars ? String(vars[k]) : m));
}

/** True when the text has a translation in the current language (English always counts). */
export function hasTranslation(text: string): boolean {
  return current === 'en' || text in dictionaries[current];
}

/** BCP-47 tag for dates and numbers. Marathi keeps 0-9 digits, which people expect in apps and receipts. */
export function localeTag(lang: SupportedLang = current): string {
  return lang === 'hi' ? 'hi-IN' : lang === 'mr' ? 'mr-IN-u-nu-latn' : 'en-IN';
}

/* ---------- Legacy keyed lookups (AppShell's `t('dashboard')`) ---------- */
const LEGACY: Record<string, string> = {
  appName: 'ClassDesk',
  schoolTagline: 'Smart Class Management',
  dashboard: 'Dashboard',
  academics: 'Academics',
  students: 'Students',
  teachers: 'Teachers',
  timetable: 'Timetable',
  attendance: 'Attendance',
  homework: 'Homework',
  exams: 'Online Exams',
  marks: 'Marks & Results',
  notices: 'Notices',
  materials: 'Study Material',
  fees: 'Fees & Payments',
  reports: 'Reports',
  audit: 'Audit Log',
  settings: 'Settings',
  searchPlaceholder: 'Search students, teachers, invoices...',
  signOut: 'Sign out',
  signOutAll: 'Sign out all devices',
  academicYear: 'Academic Year',
  active: 'Active',
  inactive: 'Inactive',
  add: 'Add',
  edit: 'Edit',
  delete: 'Delete',
  cancel: 'Cancel',
  save: 'Save',
  exportExcel: 'Export Excel',
  importExcel: 'Import Excel/CSV',
};

export type LegacyKey = keyof typeof LEGACY;

export function translate(lang: SupportedLang, key: LegacyKey): string {
  const text = LEGACY[key] ?? String(key);
  return lang === 'en' ? text : dictionaries[lang][text] ?? text;
}
