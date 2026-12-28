import type { ReactNode } from 'react';
import { tr } from '../../lib/i18n';
import { Aurora } from '../../lib/motion';

/** Soft drifting glows behind the greeting: calm on white, a gentle bloom in dark mode. */
const HERO_AURORA: [string, string, string] = ['rgb(90 112 245 / 0.2)', 'rgb(125 104 240 / 0.16)', 'rgb(56 189 248 / 0.14)'];

export function greeting() {
  const h = new Date().getHours();
  return h < 12 ? tr('Good morning') : h < 17 ? tr('Good afternoon') : tr('Good evening');
}

/**
 * Dashboard greeting: date line, "Good morning, Asha" and a short summary on a quiet surface with
 * slowly drifting glows. `actions` sit on the right on wide screens (e.g. the date-range switch).
 */
export function GreetingHero({
  eyebrow,
  name,
  subtitle,
  actions,
}: {
  eyebrow: ReactNode;
  name: string;
  subtitle: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <section className="relative overflow-hidden rounded-2xl border border-line bg-surface shadow-[var(--cd-shadow-card)]">
      <Aurora colors={HERO_AURORA} opacity={1} />
      {/* Hairline highlight along the top edge */}
      <div aria-hidden="true" className="pointer-events-none absolute inset-x-6 top-0 h-px bg-linear-to-r from-transparent via-indigo-400/40 to-transparent" />
      <div className="relative flex flex-col gap-4 px-5 py-5 sm:px-6 sm:py-6 @3xl:flex-row @3xl:items-end @3xl:justify-between">
        <div className="min-w-0">
          <p className="text-xs font-semibold text-indigo-600 dark:text-indigo-400">{eyebrow}</p>
          <h1 className="mt-1.5 font-display text-[26px] font-extrabold leading-tight tracking-[-0.03em] text-slate-900 @md:text-[28px] dark:text-white">
            {greeting()},{' '}
            <span className="bg-linear-to-r from-indigo-700 to-violet-600 bg-clip-text pr-1 font-serif text-[31px] font-normal italic tracking-[-0.01em] text-transparent @md:text-[33px] dark:from-indigo-200 dark:to-violet-300">
              {name}
            </span>
          </h1>
          <p className="mt-1 text-[13.5px] text-slate-500 dark:text-slate-400">{subtitle}</p>
        </div>
        {actions && <div className="flex shrink-0 flex-col items-start gap-2 @3xl:items-end">{actions}</div>}
      </div>
    </section>
  );
}
