/**
 * Messages from the server, in the user's language.
 *
 * The server writes plain English sentences that say exactly what is wrong. Fixed sentences are translated like
 * any other text (src/locales/server.json and the area files). Sentences that carry a name, number or time —
 * "Class 'Grade 9' already exists." — are matched below and rebuilt from a translated sentence, so the exact
 * reason survives translation. They also use the institute's words ("batch", not "section") and show times the
 * way the time boxes do ("11:30 pm", not "23:30"), which makes AM/PM mix-ups easy to spot.
 * Anything not recognised is shown as the server wrote it, so a reason is never lost.
 */
import { fmtDate, fmtDateTime } from './format';
import { getLang, hasTranslation, localeTag, tr } from './i18n';
import { moduleNameFromServer } from './modules';
import { currentTerms } from './terms';

type Groups = Record<string, string>;

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "26 Dec 2026" (how the server writes a date) → the same date the way the website shows dates. */
function serverDate(text: string): string {
  const m = /^(\d{1,2}) (\w{3}) (\d{4})$/.exec(text);
  const month = m ? MONTHS.indexOf(m[2]) : -1;
  return m && month >= 0 ? fmtDate(new Date(Number(m[3]), month, Number(m[1])), text) : text;
}

/** "TEACHER" → "Teacher" in the user's language and the institute's words. */
function roleName(code: string): string {
  switch (code) {
    case 'SUPER_ADMIN': return tr('Super Admin');
    case 'ADMIN': return tr('Admin');
    case 'ACCOUNTANT': return tr('Accountant');
    case 'TEACHER': return currentTerms().Teacher;
    case 'STUDENT': return tr('Student');
    case 'PARENT': return tr('Parent');
    default: return code.replace(/_/g, ' ').toLowerCase();
  }
}

/** "23:30" → "11:30 pm" in the user's language. */
function clock(hhmm: string): string {
  const [h, m] = hhmm.split(':').map(Number);
  if (!Number.isInteger(h) || !Number.isInteger(m)) return hhmm;
  return new Date(2000, 0, 1, h, m).toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

/** "Monday" → "सोमवार". */
function weekday(day: string): string {
  switch (day) {
    case 'Monday': return tr('Monday');
    case 'Tuesday': return tr('Tuesday');
    case 'Wednesday': return tr('Wednesday');
    case 'Thursday': return tr('Thursday');
    case 'Friday': return tr('Friday');
    case 'Saturday': return tr('Saturday');
    case 'Sunday': return tr('Sunday');
    default: return day;
  }
}

/** A field name used in a validation message ("Academic year"), in the user's language and the institute's words. */
function fieldName(name: string): string {
  const T = currentTerms();
  switch (name) {
    case 'Class': return T.Cls;
    case 'Section': return T.Section;
    case 'Teacher': return T.Teacher;
    case 'Academic year': return T.AcademicYear;
    case 'From academic year': return tr('From {academicYear}', { academicYear: T.academicYear });
    case 'To academic year': return tr('To {academicYear}', { academicYear: T.academicYear });
    case 'Substitute teacher': return tr('Substitute {teacher}', { teacher: T.teacher });
    // Listed one by one so the translation check (scripts/i18n-check.mjs) makes sure each has hi/mr text.
    case 'Attendance session': return tr('Attendance session');
    case 'Capacity': return tr('Capacity');
    case 'Code': return tr('Code');
    case 'Date': return tr('Date');
    case 'Date of birth': return tr('Date of birth');
    case 'Day of week': return tr('Day');
    case 'Display order': return tr('Display order');
    case 'Due date': return tr('Due date');
    case 'Duration (min)': return tr('Duration (min)');
    case 'Email': return tr('Email');
    case 'Email or phone': return tr('Email or phone');
    case 'End date': return tr('End date');
    case 'End time': return tr('End time');
    case 'Exam type': return tr('Exam type');
    case 'From date': return tr('From date');
    case 'Full name': return tr('Full name');
    case 'Instructions': return tr('Instructions');
    case 'Marks': return tr('Marks');
    case 'Maximum marks': return tr('Maximum marks');
    case 'Message': return tr('Message');
    case 'Name': return tr('Name');
    case 'New password': return tr('New password');
    case 'Parent email': return tr('Parent email');
    case 'Pass marks': return tr('Pass marks');
    case 'Password': return tr('Password');
    case 'Period': return tr('Period');
    case 'Period number': return tr('Period number');
    case 'Phone': return tr('Phone');
    case 'QR code': return tr('QR code');
    case 'Reason': return tr('Reason');
    case 'Roll number': return tr('Roll number');
    case 'Room': return tr('Room');
    case 'Start date': return tr('Start date');
    case 'Start time': return tr('Start time');
    case 'Student': return tr('Student');
    case 'Subject': return tr('Subject');
    case 'Temporary password': return tr('Temporary password');
    case 'Title': return tr('Title');
    case 'To date': return tr('To date');
    case 'Warnings allowed': return tr('Warnings allowed');
    case 'Weightage': return tr('Weightage');
    default: return tr(name);
  }
}

const NUM = String.raw`-?\d+(?:\.\d+)?`;
const TIME = String.raw`\d{1,2}:\d{2}`;
const DASH = '[–-]';

/**
 * Server sentences that carry a value, and how to say them in the user's language.
 * The English text of each tr() matches the server's sentence, so English reads as before.
 * Specific sentences come first; the general validation wording ("{field} is required.") is last, as a catch-all.
 */
const RULES: ReadonlyArray<readonly [RegExp, (g: Groups) => string]> = [
  // ---- Timetable ----
  [new RegExp(`^Clash detected: (?<t>.+) is already teaching (?<s>.+) \\((?<a>${TIME})${DASH}(?<b>${TIME})\\)\\.$`),
    (g) => tr('{teacher} is already teaching {section} from {start} to {end}.', { teacher: g.t, section: g.s, start: clock(g.a), end: clock(g.b) })],
  [new RegExp(`^Room '(?<r>.+)' is already booked for (?<s>.+) \\((?<a>${TIME})${DASH}(?<b>${TIME})\\)\\.$`),
    (g) => tr('Room {room} is already booked for {section} from {start} to {end}.', { room: g.r, section: g.s, start: clock(g.a), end: clock(g.b) })],
  [new RegExp(`^(?<s>.+) already has a class from (?<a>${TIME}) to (?<b>${TIME})\\.$`),
    (g) => tr('{section} already has a class from {start} to {end}.', { section: g.s, start: clock(g.a), end: clock(g.b) })],
  [/^Period (?<n>\d+) is already scheduled for (?<s>.+) on (?<d>\w+)\.$/,
    (g) => tr('Period {n} is already scheduled for {section} on {day}.', { n: g.n, section: g.s, day: weekday(g.d) })],
  [new RegExp(`^(?<t>.+) already has a class or substitution during (?<a>${TIME})${DASH}(?<b>${TIME})\\.$`),
    (g) => tr('{name} already has a class or is covering another period from {start} to {end}.', { name: g.t, start: clock(g.a), end: clock(g.b) })],
  [/^Selected date falls on (?<a>\w+), but this slot is scheduled on (?<b>\w+)\.$/,
    (g) => tr('The selected date is a {day}, but this period is on {slotDay}.', { day: weekday(g.a), slotDay: weekday(g.b) })],
  [/^(?<d>\d{1,2} \w{3} \d{4}) is a (?<a>\w+), but this period is on (?<b>\w+?)s\.$/,
    (g) => tr('{date} is a {day}, but this period is held every {slotDay}.', { date: serverDate(g.d), day: weekday(g.a), slotDay: weekday(g.b) })],
  [/^(?<d>\d{1,2} \w{3} \d{4}) is outside the (?<y>.+) academic year\.$/,
    (g) => tr('{date} is outside the {academicYear} {name}.', { date: serverDate(g.d), academicYear: currentTerms().academicYear, name: g.y })],

  // ---- Access ----
  [/^Role '(?<r>[^']+)' is not assigned to your account\.$/,
    (g) => tr('Your account does not have the {role} role. Ask an admin to check your account.', { role: roleName(g.r) })],
  // A feature the platform owner switched off for the institute (MODULE_DISABLED).
  [/^The (?<m>.+) feature is turned off for this institute\.$/,
    (g) => tr('The {feature} feature is turned off for this {institute}.', { feature: moduleNameFromServer(g.m), institute: currentTerms().institute })],
  [/^'(?<c>[^']+)' is not a feature that can be turned on or off\.$/,
    (g) => tr("'{code}' is not a feature that can be turned on or off.", { code: g.c })],

  // ---- Already taken ----
  [/^Academic year '(?<n>.+)' already exists\.$/, (g) => tr("{academicYear} '{name}' already exists.", { academicYear: currentTerms().AcademicYear, name: g.n })],
  [/^Class '(?<n>.+)' already exists\.$/, (g) => tr("{cls} '{name}' already exists.", { cls: currentTerms().Cls, name: g.n })],
  [/^Section '(?<n>.+)' already exists in this class\.$/, (g) => tr("{section} '{name}' already exists in this {cls}.", { section: currentTerms().Section, cls: currentTerms().cls, name: g.n })],
  [/^Section '(?<n>.+)' already exists in (?<c>.+)\.$/, (g) => tr("{section} '{name}' already exists in {className}.", { section: currentTerms().Section, name: g.n, className: g.c })],
  [/^Subject code '(?<c>.+)' already exists\.$/, (g) => tr("Subject code '{code}' already exists.", { code: g.c })],
  [/^Fee head '(?<c>.+)' already exists\.$/, (g) => tr("Fee head '{code}' already exists.", { code: g.c })],
  [/^Exam type '(?<n>.+)' already exists in this academic year\.$/, (g) => tr("Exam type '{name}' already exists in this {academicYear}.", { name: g.n, academicYear: currentTerms().academicYear })],
  [/^(?:The )?[Ee]mail '(?<e>.+)' is already registered\.$/, (g) => tr("Email '{email}' is already registered.", { email: g.e })],
  [/^(?:Phone|The phone number) '(?<p>.+)' is already registered\.$/, (g) => tr("Phone number '{phone}' is already registered.", { phone: g.p })],
  [/^Roll number '(?<r>.+)' is already assigned in this section\.$/, (g) => tr("Roll number '{roll}' is already used in this {section}.", { roll: g.r, section: currentTerms().section })],
  [/^Admission number '(?<a>.+)' already exists(?: in this institute)?\.$/, (g) => tr("Admission number '{number}' already exists.", { number: g.a })],
  [/^Employee code '(?<c>.+)' already exists(?: in this institute)?\.$/, (g) => tr("Employee code '{code}' already exists.", { code: g.c })],
  [/^An institute with code '(?<c>.+)' already exists\.$/, (g) => tr("An institute with code '{code}' already exists.", { code: g.c })],

  // ---- Student import (one message per spreadsheet row) ----
  [/^Email '(?<e>.+)' is already used by another account or an earlier row\.$/, (g) => tr("Email '{email}' is already used by another account or an earlier row.", { email: g.e })],
  [/^Phone '(?<p>.+)' is already used by another account or an earlier row\.$/, (g) => tr("Phone '{phone}' is already used by another account or an earlier row.", { phone: g.p })],
  [/^Admission number '(?<a>.+)' is already used by another student or an earlier row\.$/, (g) => tr("Admission number '{number}' is already used by another student or an earlier row.", { number: g.a })],
  [/^Roll number '(?<r>.+)' is already used in (?<s>.+)\.$/, (g) => tr("Roll number '{roll}' is already used in {section}.", { roll: g.r, section: g.s })],
  [/^Class '(?<c>.*)' with section '(?<s>.*)' was not found\. Use the names exactly as set up in ClassDesk\.$/,
    (g) => tr("{cls} '{className}' with {section} '{sectionName}' was not found. Use the names exactly as set up in ClassDesk.", {
      cls: currentTerms().Cls, section: currentTerms().section, className: g.c, sectionName: g.s,
    })],

  // ---- Limits ----
  [/^File type '(?<x>[^']*)' is not allowed\./, (g) => tr("File type '{ext}' is not allowed. Use a PDF, Word, Excel, PowerPoint, image, CSV, text or ZIP file.", { ext: g.x })],
  [/^Attendance can only be edited by teachers within (?<h>\d+) hours\. Ask an admin to update it\.$/,
    (g) => tr('Attendance can only be edited by {teachers} within {n} hours. Ask an admin to update it.', { teachers: currentTerms().teachers, n: g.h })],
  [new RegExp(`^Marks for question must be between 0 and (?<m>${NUM})\\.$`), (g) => tr('Marks for this question must be between 0 and {max}.', { max: g.m })],
  [new RegExp(`^Marks must be between 0 and (?<m>${NUM})\\.$`), (g) => tr('Marks must be between 0 and {max}.', { max: g.m })],
  [new RegExp(`^Marks cannot exceed (?<m>${NUM})\\.$`), (g) => tr('Marks cannot be more than {max}.', { max: g.m })],
  [/^Amount must be between 1 paise and (?<m>.+)\.$/, (g) => tr('Amount must be between 1 paise and {max}.', { max: g.m })],
  [/^This exam unlocks at (?<t>\d{4}-\d{2}-\d{2} \d{2}:\d{2}) UTC\.$/,
    (g) => tr('This exam has not started yet. It opens on {time}.', { time: fmtDateTime(`${g.t.replace(' ', 'T')}:00Z`) })],

  // ---- Video calls (meetings and online classes) ----
  [/^Only teachers and admins can book parent meetings\.$/,
    () => tr('Only {teachers} and admins can book parent meetings.', { teachers: currentTerms().teachers })],
  [/^Only teachers and admins can hold online classes\.$/,
    () => tr('Only {teachers} and admins can hold online classes.', { teachers: currentTerms().teachers })],
  [/^You can only book meetings about students in your classes\.$/,
    () => tr('You can only book meetings about students in your {sections}.', { sections: currentTerms().sections })],
  [/^You can only hold online classes for the classes and subjects you teach\.$/,
    () => tr('You can only hold online classes for the {sections} and subjects you teach.', { sections: currentTerms().sections })],
  [/^The (?<k>meeting|class) hasn't started yet\. The Join button turns on when the teacher starts it\.$/,
    (g) => g.k === 'meeting'
      ? tr('The meeting hasn’t started yet. The Join button turns on when it starts.')
      : tr('The class hasn’t started yet. The Join button turns on when the {teacher} starts it.', { teacher: currentTerms().teacher })],
  [/^It's too early to start\. You can start (?<n>\d+) minutes before the start time\.$/,
    (g) => tr('It’s too early to start. You can start up to {n} minutes before the start time.', { n: g.n })],
  [/^Choose a date within the next (?<n>\d+) days\.$/, (g) => tr('Choose a date within the next {n} days.', { n: g.n })],
  [/^A (?<k>meeting|class) can last from (?<a>\d+) to (?<b>\d+) minutes\.$/,
    (g) => g.k === 'meeting'
      ? tr('A meeting can last from {min} to {max} minutes.', { min: g.a, max: g.b })
      : tr('A class can last from {min} to {max} minutes.', { min: g.a, max: g.b })],
  [/^Choose the class and subject\.$/, () => tr('Choose the {section} and subject.', { section: currentTerms().section })],
  [/^Keep the title under (?<n>\d+) characters\.$/, (g) => tr('Keep the title under {n} characters.', { n: g.n })],
  [/^Keep the notes under (?<n>\d+) characters\.$/, (g) => tr('Keep the notes under {n} characters.', { n: g.n })],
  [/^Keep the reason under (?<n>\d+) characters\.$/, (g) => tr('Keep the reason under {n} characters.', { n: g.n })],
  [/^Set up the current academic year first\.$/, () => tr('Set up the current {academicYear} first.', { academicYear: currentTerms().academicYear })],

  // ---- Validation (FriendlyValidation on the server): "<field> <rule>" — general, so last ----
  [new RegExp(`^(?<f>.+) must be between (?<a>${NUM}) and (?<b>${NUM}) characters\\.$`), (g) => tr('{field} must be between {min} and {max} characters.', { field: fieldName(g.f), min: g.a, max: g.b })],
  [new RegExp(`^(?<f>.+) can be at most (?<n>${NUM}) characters\\.$`), (g) => tr('{field} can be at most {n} characters.', { field: fieldName(g.f), n: g.n })],
  [new RegExp(`^(?<f>.+) must be at least (?<n>${NUM}) characters\\.$`), (g) => tr('{field} must be at least {n} characters.', { field: fieldName(g.f), n: g.n })],
  [new RegExp(`^(?<f>.+) must be exactly (?<n>${NUM}) characters\\.$`), (g) => tr('{field} must be exactly {n} characters.', { field: fieldName(g.f), n: g.n })],
  [new RegExp(`^(?<f>.+) must be more than (?<a>${NUM}) and less than (?<b>${NUM})\\.$`), (g) => tr('{field} must be more than {min} and less than {max}.', { field: fieldName(g.f), min: g.a, max: g.b })],
  [new RegExp(`^(?<f>.+) must be between (?<a>${NUM}) and (?<b>${NUM})\\.$`), (g) => tr('{field} must be between {min} and {max}.', { field: fieldName(g.f), min: g.a, max: g.b })],
  [new RegExp(`^(?<f>.+) must be more than (?<n>${NUM})\\.$`), (g) => tr('{field} must be more than {n}.', { field: fieldName(g.f), n: g.n })],
  [new RegExp(`^(?<f>.+) must be (?<n>${NUM}) or more\\.$`), (g) => tr('{field} must be {n} or more.', { field: fieldName(g.f), n: g.n })],
  [new RegExp(`^(?<f>.+) must be less than (?<n>${NUM})\\.$`), (g) => tr('{field} must be less than {n}.', { field: fieldName(g.f), n: g.n })],
  [new RegExp(`^(?<f>.+) must be (?<n>${NUM}) or less\\.$`), (g) => tr('{field} must be {n} or less.', { field: fieldName(g.f), n: g.n })],
  [/^(?<f>.+) must be a valid email address\.$/, (g) => tr('{field} must be a valid email address.', { field: fieldName(g.f) })],
  [/^(?<f>.+) is missing or not valid\.$/, (g) => tr('{field} is missing or not valid.', { field: fieldName(g.f) })],
  [/^(?<f>.+) is not in the right format\.$/, (g) => tr('{field} is not in the right format.', { field: fieldName(g.f) })],
  [/^(?<f>.+) is not a valid option\.$/, (g) => tr('{field} is not a valid option.', { field: fieldName(g.f) })],
  [/^(?<f>.+) is not valid\.$/, (g) => tr('{field} is not valid.', { field: fieldName(g.f) })],
  [/^(?<f>.+) is required\.$/, (g) => tr('{field} is required.', { field: fieldName(g.f) })],
];

/** A message from the server in the user's language, with its exact reason kept. */
export function translateServerMessage(text: string): string {
  const message = (text ?? '').trim();
  if (!message) return message;
  if (getLang() !== 'en' && hasTranslation(message)) return tr(message);
  for (const [pattern, build] of RULES) {
    const m = pattern.exec(message);
    if (m) return build(m.groups ?? {});
  }
  return tr(message);
}
