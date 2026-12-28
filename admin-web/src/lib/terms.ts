/**
 * Institute-aware wording. ClassDesk serves Indian schools and coaching classes with the same
 * features — only the words differ:
 *
 *   School:   class · section · teacher · class teacher · academic year · report card
 *   Coaching: course · batch · faculty · batch in-charge · session · progress report
 *
 * Words also follow the chosen language (English / Hindi / Marathi). Use `useTerms()` (app/providers)
 * in components and put terms into translated text through placeholders:
 *   tr('Add {section}', { section: T.section })   →  "Add batch" / "बैच जोड़ें" / "बॅच जोडा"
 * Every term comes lowercase and Capitalised (Hindi/Marathi have no capitals, so both are the same).
 * Keep this file in sync with mobile-app/lib/app/terms.dart.
 */

import { getLang, type SupportedLang } from './i18n';

export type InstituteType = 'School' | 'Coaching';

interface Word {
  one: string;
  many: string;
}

type TermKey = 'institute' | 'cls' | 'section' | 'teacher' | 'classTeacher' | 'academicYear' | 'reportCard';
type WordSet = Record<TermKey, Word>;

const WORDS: Record<SupportedLang, Record<InstituteType, WordSet>> = {
  en: {
    School: {
      institute: { one: 'school', many: 'schools' },
      cls: { one: 'class', many: 'classes' },
      section: { one: 'section', many: 'sections' },
      teacher: { one: 'teacher', many: 'teachers' },
      classTeacher: { one: 'class teacher', many: 'class teachers' },
      academicYear: { one: 'academic year', many: 'academic years' },
      reportCard: { one: 'report card', many: 'report cards' },
    },
    Coaching: {
      institute: { one: 'institute', many: 'institutes' },
      cls: { one: 'course', many: 'courses' },
      section: { one: 'batch', many: 'batches' },
      // Indian coaching usage: "our faculty", "Physics faculty", "3 faculty".
      teacher: { one: 'faculty', many: 'faculty' },
      classTeacher: { one: 'batch in-charge', many: 'batch in-charges' },
      academicYear: { one: 'session', many: 'sessions' },
      reportCard: { one: 'progress report', many: 'progress reports' },
    },
  },
  hi: {
    School: {
      institute: { one: 'स्कूल', many: 'स्कूल' },
      cls: { one: 'कक्षा', many: 'कक्षाएँ' },
      section: { one: 'सेक्शन', many: 'सेक्शन' },
      teacher: { one: 'शिक्षक', many: 'शिक्षक' },
      classTeacher: { one: 'कक्षा शिक्षक', many: 'कक्षा शिक्षक' },
      academicYear: { one: 'शैक्षणिक वर्ष', many: 'शैक्षणिक वर्ष' },
      reportCard: { one: 'रिपोर्ट कार्ड', many: 'रिपोर्ट कार्ड' },
    },
    Coaching: {
      institute: { one: 'संस्थान', many: 'संस्थान' },
      cls: { one: 'कोर्स', many: 'कोर्स' },
      section: { one: 'बैच', many: 'बैच' },
      teacher: { one: 'फ़ैकल्टी', many: 'फ़ैकल्टी' },
      classTeacher: { one: 'बैच प्रभारी', many: 'बैच प्रभारी' },
      academicYear: { one: 'सत्र', many: 'सत्र' },
      reportCard: { one: 'प्रगति रिपोर्ट', many: 'प्रगति रिपोर्ट' },
    },
  },
  mr: {
    School: {
      institute: { one: 'शाळा', many: 'शाळा' },
      cls: { one: 'इयत्ता', many: 'इयत्ता' },
      section: { one: 'तुकडी', many: 'तुकड्या' },
      teacher: { one: 'शिक्षक', many: 'शिक्षक' },
      classTeacher: { one: 'वर्गशिक्षक', many: 'वर्गशिक्षक' },
      academicYear: { one: 'शैक्षणिक वर्ष', many: 'शैक्षणिक वर्षे' },
      reportCard: { one: 'प्रगतीपुस्तक', many: 'प्रगतीपुस्तके' },
    },
    Coaching: {
      institute: { one: 'संस्था', many: 'संस्था' },
      cls: { one: 'कोर्स', many: 'कोर्सेस' },
      section: { one: 'बॅच', many: 'बॅचेस' },
      teacher: { one: 'फॅकल्टी', many: 'फॅकल्टी' },
      classTeacher: { one: 'बॅच प्रमुख', many: 'बॅच प्रमुख' },
      academicYear: { one: 'सत्र', many: 'सत्रे' },
      reportCard: { one: 'प्रगती अहवाल', many: 'प्रगती अहवाल' },
    },
  },
};

export const cap = (s: string) => (s ? s.charAt(0).toUpperCase() + s.slice(1) : s);

export interface Terms {
  type: InstituteType;
  isCoaching: boolean;
  lang: SupportedLang;
  /** "school" / "institute" */
  institute: string; Institute: string; institutes: string; Institutes: string;
  /** "class" / "course" — `cls` because `class` is awkward as an identifier */
  cls: string; Cls: string; classes: string; Classes: string;
  /** "section" / "batch" */
  section: string; Section: string; sections: string; Sections: string;
  /** "teacher" / "faculty" */
  teacher: string; Teacher: string; teachers: string; Teachers: string;
  /** "class teacher" / "batch in-charge" */
  classTeacher: string; ClassTeacher: string; classTeachers: string; ClassTeachers: string;
  /** "academic year" / "session" */
  academicYear: string; AcademicYear: string; academicYears: string; AcademicYears: string;
  /** "report card" / "progress report" */
  reportCard: string; ReportCard: string; reportCards: string; ReportCards: string;
  /** Counted phrases: count(3, 'section') → "3 batches"; count(1, 'teacher') → "1 faculty". */
  count: (n: number, word: TermKey) => string;
  /**
   * A section/batch name for display: short codes get the word ("A" → "Section A" / "Batch A"),
   * names that already say it or are descriptive stay as typed ("Batch A", "Morning JEE").
   */
  sectionLabel: (name: string) => string;
}

export type { TermKey };

const cache = new Map<string, Terms>();

let currentType: InstituteType = 'School';

/** Called by AuthProvider when the signed-in (or entered) institute changes. */
export function setCurrentInstituteType(type: InstituteType | null | undefined) {
  currentType = type === 'Coaching' ? 'Coaching' : 'School';
}

/** The current institute's wording outside React (e.g. for messages from the server). Inside components use useTerms(). */
export function currentTerms(): Terms {
  return termsFor(currentType);
}

export function termsFor(type: InstituteType | null | undefined, lang: SupportedLang = getLang()): Terms {
  const t: InstituteType = type === 'Coaching' ? 'Coaching' : 'School';
  const cacheKey = `${t}:${lang}`;
  const hit = cache.get(cacheKey);
  if (hit) return hit;
  const w = WORDS[lang][t];
  const pair = (word: Word) => [word.one, cap(word.one), word.many, cap(word.many)] as const;
  const [institute, Institute, institutes, Institutes] = pair(w.institute);
  const [cls, Cls, classes, Classes] = pair(w.cls);
  const [section, Section, sections, Sections] = pair(w.section);
  const [teacher, Teacher, teachers, Teachers] = pair(w.teacher);
  const [classTeacher, ClassTeacher, classTeachers, ClassTeachers] = pair(w.classTeacher);
  const [academicYear, AcademicYear, academicYears, AcademicYears] = pair(w.academicYear);
  const [reportCard, ReportCard, reportCards, ReportCards] = pair(w.reportCard);
  const terms: Terms = {
    type: t,
    isCoaching: t === 'Coaching',
    lang,
    institute, Institute, institutes, Institutes,
    cls, Cls, classes, Classes,
    section, Section, sections, Sections,
    teacher, Teacher, teachers, Teachers,
    classTeacher, ClassTeacher, classTeachers, ClassTeachers,
    academicYear, AcademicYear, academicYears, AcademicYears,
    reportCard, ReportCard, reportCards, ReportCards,
    count: (n, word) => `${n} ${n === 1 ? w[word].one : w[word].many}`,
    sectionLabel: (name) => {
      const n = (name ?? '').trim();
      if (!n) return Section;
      const lower = n.toLowerCase();
      if (n.length > 3 || lower.includes('section') || lower.includes('batch') || lower.includes('div')) return n;
      return `${Section} ${n}`;
    },
  };
  cache.set(cacheKey, terms);
  return terms;
}

/** Labels for the institute type itself (shown to super admins). Call at render time. */
export const INSTITUTE_TYPE_LABEL: Record<InstituteType, string> = {
  School: 'School',
  Coaching: 'Coaching class',
};
