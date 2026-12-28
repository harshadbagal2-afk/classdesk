/** Human-friendly date/time formatting shared across the admin web, in the chosen language (en/hi/mr, India). */
import { localeTag } from './i18n';

function toDate(value: string | Date | null | undefined): Date | null {
  if (!value) return null;
  // Plain dates ("2026-04-01") are calendar days — parse as local midnight, not UTC.
  const d = typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value) ? new Date(`${value}T00:00:00`) : new Date(value);
  return Number.isNaN(d.getTime()) ? null : d;
}

/** 1 Apr 2026 */
export function fmtDate(value: string | Date | null | undefined, fallback = '—'): string {
  const d = toDate(value);
  return d ? d.toLocaleDateString(localeTag(), { day: 'numeric', month: 'short', year: 'numeric' }) : fallback;
}

/** 1 Apr */
export function fmtDayMonth(value: string | Date | null | undefined, fallback = '—'): string {
  const d = toDate(value);
  return d ? d.toLocaleDateString(localeTag(), { day: 'numeric', month: 'short' }) : fallback;
}

/** 19 Dec 2026, 11:38 am */
export function fmtDateTime(value: string | Date | null | undefined, fallback = '—'): string {
  const d = toDate(value);
  return d
    ? d.toLocaleString(localeTag(), { day: 'numeric', month: 'short', year: 'numeric', hour: 'numeric', minute: '2-digit' })
    : fallback;
}

/** 1 Apr 2026 – 31 Mar 2027 */
export function fmtDateRange(from: string | null | undefined, to: string | null | undefined): string {
  return `${fmtDate(from)} – ${fmtDate(to)}`;
}

/** Amount in paise → "₹12,000", or "₹12,345.50" when there are paise. Indian digit grouping in every language. */
export function fmtMoney(minor: number | null | undefined, fallback = '—'): string {
  if (minor === null || minor === undefined || Number.isNaN(minor)) return fallback;
  const rupees = minor / 100;
  const hasPaise = minor % 100 !== 0;
  return `₹${rupees.toLocaleString('en-IN', { minimumFractionDigits: hasPaise ? 2 : 0, maximumFractionDigits: 2 })}`;
}

/* ---- Values for <input type="date"> / <input type="datetime-local"> ---------------------------------
 * These inputs work in the user's local time. `toISOString()` is UTC, so slicing it gives the wrong
 * day before 05:30 IST and a time 5½ hours off — always build the string from local components. */

function localIso(d: Date): string {
  return new Date(d.getTime() - d.getTimezoneOffset() * 60_000).toISOString();
}

/** "2026-12-22" in local time (for <input type="date">). Pass an offset in days for relative defaults. */
export function localDateInput(offsetDays = 0, from: Date = new Date()): string {
  return localIso(new Date(from.getTime() + offsetDays * 86_400_000)).slice(0, 10);
}

/** "2026-12-22T15:30" in local time (for <input type="datetime-local">), offset in milliseconds. */
export function localDateTimeInput(offsetMs = 0, from: Date = new Date()): string {
  return localIso(new Date(from.getTime() + offsetMs)).slice(0, 16);
}
