import {
  useEffect,
  useId,
  useRef,
  useState,
  type ButtonHTMLAttributes,
  type InputHTMLAttributes,
  type ReactNode,
  type SelectHTMLAttributes,
} from 'react';
import { createPortal } from 'react-dom';
import { AlertCircle, AlertTriangle, Loader2, RotateCw, X } from 'lucide-react';
import { listenForDialogErrors, type ShownError } from '../lib/dialogErrors';
import { tr } from '../lib/i18n';
import { AnimatedNumber, prefersReducedMotion, usePresence, useSlidingIndicator } from '../lib/motion';

/* -------------------------------------------------------------------------- */
/* Button                                                                      */
/* -------------------------------------------------------------------------- */

export type ButtonVariant = 'primary' | 'secondary' | 'danger' | 'ghost' | 'soft';
export type ButtonSize = 'xs' | 'sm' | 'md' | 'lg';

// Tailwind v4 scale-* / translate-* set the individual `scale` / `translate` properties,
// so they're listed in the transitions alongside `transform`.
const buttonBase =
  'relative inline-flex select-none items-center justify-center gap-2 rounded-xl border border-transparent font-semibold tracking-[-0.006em] ' +
  'transition-[background-color,border-color,color,box-shadow,transform,scale,opacity] duration-150 ease-out ' +
  'focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 active:scale-[0.97] ' +
  'disabled:cursor-not-allowed disabled:opacity-50 disabled:active:scale-100 cursor-pointer';

const buttonSizes: Record<ButtonSize, string> = {
  xs: 'h-7 px-2.5 text-[11.5px] rounded-lg gap-1.5',
  sm: 'h-8 px-3 text-xs rounded-lg gap-1.5',
  md: 'h-9 px-3.5 text-[13px] rounded-[10px]',
  lg: 'h-11 px-5 text-[14.5px]',
};

const buttonVariants: Record<ButtonVariant, string> = {
  primary:
    'cd-btn-primary cd-shine bg-linear-to-b from-indigo-500 to-indigo-600 text-white hover:from-indigo-500 hover:to-indigo-500 ' +
    'dark:from-indigo-500 dark:to-indigo-600 dark:hover:from-indigo-400 dark:hover:to-indigo-500',
  secondary:
    'border-slate-200 bg-white text-slate-700 shadow-xs hover:border-slate-300 hover:bg-slate-50 hover:text-slate-900 hover:shadow-sm ' +
    'dark:border-white/10 dark:bg-white/[0.04] dark:text-slate-200 dark:hover:border-white/15 dark:hover:bg-white/[0.08] dark:hover:text-white',
  danger:
    'cd-shine bg-linear-to-b from-rose-500 to-rose-600 text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.16),0_1px_2px_rgb(136_19_55/0.25),0_4px_12px_-4px_rgb(225_29_72/0.45)] ' +
    'hover:from-rose-500 hover:to-rose-500 hover:shadow-[inset_0_1px_0_rgb(255_255_255/0.2),0_1px_2px_rgb(136_19_55/0.25),0_8px_20px_-6px_rgb(225_29_72/0.55)]',
  ghost:
    'text-slate-600 hover:bg-slate-100 hover:text-slate-900 dark:text-slate-300 dark:hover:bg-white/[0.06] dark:hover:text-white',
  soft:
    'bg-indigo-50 text-indigo-700 hover:bg-indigo-100 dark:bg-indigo-500/12 dark:text-indigo-300 dark:hover:bg-indigo-500/20',
};

export function Button({
  variant = 'primary',
  size = 'md',
  loading = false,
  className = '',
  children,
  disabled,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: ButtonVariant;
  size?: ButtonSize;
  loading?: boolean;
}) {
  return (
    <button
      disabled={disabled || loading}
      aria-busy={loading || undefined}
      className={`${buttonBase} ${buttonSizes[size]} ${buttonVariants[variant]} ${className}`}
      {...props}
    >
      {loading && (
        <span className="cd-pop inline-flex" aria-hidden="true">
          <Loader2 className="h-4 w-4 animate-spin" />
        </span>
      )}
      {children}
    </button>
  );
}

export function IconButton({
  label,
  className = '',
  children,
  active = false,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { label: string; active?: boolean }) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      className={`relative inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-xl text-slate-500 transition-[background-color,color,scale] duration-150 ease-out cursor-pointer hover:bg-slate-100 hover:text-slate-900 active:scale-[0.92] focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 dark:text-slate-400 dark:hover:bg-white/[0.06] dark:hover:text-white ${
        active ? 'bg-slate-100 text-slate-900 dark:bg-white/[0.08] dark:text-white' : ''
      } ${className}`}
      {...props}
    >
      {children}
    </button>
  );
}

/* -------------------------------------------------------------------------- */
/* Form controls                                                               */
/* -------------------------------------------------------------------------- */

export function Field({ label, error, hint, children }: { label: string; error?: string; hint?: string; children: ReactNode }) {
  return (
    <label className="block space-y-1.5">
      <span className="text-[12.5px] font-medium text-slate-700 dark:text-slate-300">{label}</span>
      {children}
      {hint && !error && <p className="text-[11.5px] leading-snug text-slate-500 dark:text-slate-400">{hint}</p>}
      {error && (
        <p key={error} className="cd-msg-in flex items-center gap-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
          <AlertCircle className="h-3.5 w-3.5 shrink-0" />
          {error}
        </p>
      )}
    </label>
  );
}

export const inputClass =
  'w-full rounded-[10px] border border-slate-200 bg-white px-3 py-2 text-[13.5px] text-slate-900 shadow-xs placeholder:text-slate-400 ' +
  'transition-[border-color,box-shadow,background-color] duration-200 ease-out hover:border-slate-300 ' +
  'focus:border-indigo-500 focus:outline-none focus:ring-[3px] focus:ring-indigo-500/15 ' +
  'disabled:cursor-not-allowed disabled:bg-slate-50 disabled:text-slate-500 ' +
  'dark:border-white/10 dark:bg-white/[0.03] dark:text-slate-100 dark:placeholder:text-slate-500 dark:hover:border-white/20 ' +
  'dark:focus:border-indigo-400 dark:focus:bg-white/[0.05] dark:focus:ring-indigo-400/20 dark:disabled:bg-white/[0.02] ' +
  // A field with a problem (aria-invalid) is outlined in red, next to its message.
  'aria-[invalid=true]:border-rose-400 aria-[invalid=true]:hover:border-rose-500 aria-[invalid=true]:focus:border-rose-500 aria-[invalid=true]:focus:ring-rose-500/15 ' +
  'dark:aria-[invalid=true]:border-rose-400/60 dark:aria-[invalid=true]:focus:border-rose-400 dark:aria-[invalid=true]:focus:ring-rose-400/20';

/** Drops the base `w-full` when the caller passes an unprefixed width (e.g. `w-24`), so it reliably wins. */
function fieldClass(className: string) {
  return /(^|\s)w-\S+/.test(className) ? inputClass.replace(/^w-full\s/, '') : inputClass;
}

export function Input({ className = '', ...props }: InputHTMLAttributes<HTMLInputElement>) {
  return <input className={`${fieldClass(className)} ${className}`} {...props} />;
}

export function Select({ className = '', children, ...props }: SelectHTMLAttributes<HTMLSelectElement>) {
  return (
    <select className={`${fieldClass(className)} cd-select cursor-pointer pr-9 ${className}`} {...props}>
      {children}
    </select>
  );
}

/* -------------------------------------------------------------------------- */
/* Surfaces                                                                    */
/* -------------------------------------------------------------------------- */

export function Card({
  children,
  className = '',
  interactive = false,
}: {
  children: ReactNode;
  className?: string;
  interactive?: boolean;
}) {
  return (
    <div
      className={`cd-card rounded-2xl border border-line transition-[box-shadow,transform,translate,scale,border-color] duration-200 ease-out ${
        interactive ? 'cd-card-interactive cd-spotlight' : ''
      } ${className}`}
    >
      {children}
    </div>
  );
}

export function CardHeader({
  title,
  subtitle,
  icon,
  action,
  className = '',
}: {
  title: ReactNode;
  subtitle?: ReactNode;
  icon?: ReactNode;
  action?: ReactNode;
  className?: string;
}) {
  return (
    <div className={`mb-4 flex items-start justify-between gap-3 ${className}`}>
      <div className="flex min-w-0 items-start gap-3">
        {icon && (
          <span className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-linear-to-b from-white to-slate-100 text-slate-600 shadow-xs ring-1 ring-inset ring-slate-900/[0.07] dark:from-white/[0.09] dark:to-white/[0.03] dark:text-slate-300 dark:shadow-none dark:ring-white/[0.07]">
            {icon}
          </span>
        )}
        <div className="min-w-0">
          <h2 className="font-display text-[15px] font-bold text-slate-900 dark:text-white">{title}</h2>
          {subtitle && <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">{subtitle}</p>}
        </div>
      </div>
      {action && <div className="shrink-0">{action}</div>}
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Identity & status                                                           */
/* -------------------------------------------------------------------------- */

export function Avatar({ name, size = 'sm', tone = 'indigo' }: { name: string; size?: 'xs' | 'sm' | 'md' | 'lg'; tone?: 'indigo' | 'emerald' | 'violet' | 'amber' }) {
  const initials =
    name
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((p) => p[0]?.toUpperCase())
      .join('') || '?';
  const sz =
    size === 'lg' ? 'h-12 w-12 text-sm rounded-2xl'
      : size === 'md' ? 'h-9 w-9 text-xs rounded-xl'
      : size === 'xs' ? 'h-6 w-6 text-[9.5px] rounded-md'
      : 'h-8 w-8 text-[11px] rounded-lg';
  const tones = {
    indigo: 'from-indigo-50 to-indigo-100/80 text-indigo-700 ring-indigo-500/15 dark:from-indigo-500/20 dark:to-indigo-500/10 dark:text-indigo-200 dark:ring-indigo-400/20',
    emerald: 'from-emerald-50 to-emerald-100/80 text-emerald-700 ring-emerald-500/15 dark:from-emerald-500/20 dark:to-emerald-500/10 dark:text-emerald-200 dark:ring-emerald-400/20',
    violet: 'from-violet-50 to-violet-100/80 text-violet-700 ring-violet-500/15 dark:from-violet-500/20 dark:to-violet-500/10 dark:text-violet-200 dark:ring-violet-400/20',
    amber: 'from-amber-50 to-amber-100/80 text-amber-700 ring-amber-500/20 dark:from-amber-500/20 dark:to-amber-500/10 dark:text-amber-200 dark:ring-amber-400/20',
  }[tone];
  return (
    <div
      className={`flex shrink-0 select-none items-center justify-center bg-linear-to-br font-display font-bold shadow-[inset_0_1px_0_rgb(255_255_255/0.55)] ring-1 ring-inset dark:shadow-[inset_0_1px_0_rgb(255_255_255/0.06)] ${sz} ${tones}`}
    >
      {initials}
    </div>
  );
}

export type BadgeTone = 'neutral' | 'brand' | 'success' | 'warning' | 'danger' | 'info';

const badgeTones: Record<BadgeTone, { pill: string; dot: string; live: string }> = {
  neutral: {
    pill: 'bg-slate-100 text-slate-600 ring-slate-500/15 dark:bg-white/[0.06] dark:text-slate-300 dark:ring-white/10',
    dot: 'bg-slate-400',
    live: 'text-slate-400',
  },
  brand: {
    pill: 'bg-indigo-50 text-indigo-700 ring-indigo-500/20 dark:bg-indigo-500/15 dark:text-indigo-200 dark:ring-indigo-400/25',
    dot: 'bg-indigo-500',
    live: 'text-indigo-500 dark:text-indigo-300',
  },
  success: {
    pill: 'bg-emerald-50 text-emerald-700 ring-emerald-600/20 dark:bg-emerald-500/12 dark:text-emerald-300 dark:ring-emerald-400/20',
    dot: 'bg-emerald-500',
    live: 'text-emerald-500',
  },
  warning: {
    pill: 'bg-amber-50 text-amber-800 ring-amber-600/20 dark:bg-amber-500/12 dark:text-amber-300 dark:ring-amber-400/20',
    dot: 'bg-amber-500',
    live: 'text-amber-500',
  },
  danger: {
    pill: 'bg-rose-50 text-rose-700 ring-rose-600/20 dark:bg-rose-500/12 dark:text-rose-300 dark:ring-rose-400/20',
    dot: 'bg-rose-500',
    live: 'text-rose-500',
  },
  info: {
    pill: 'bg-sky-50 text-sky-700 ring-sky-600/20 dark:bg-sky-500/12 dark:text-sky-300 dark:ring-sky-400/20',
    dot: 'bg-sky-500',
    live: 'text-sky-500',
  },
};

export function Badge({
  tone = 'neutral',
  dot = false,
  live = false,
  children,
  className = '',
}: {
  tone?: BadgeTone;
  dot?: boolean;
  /** A softly pulsing dot for "happening now" (live exam, current class, today). Replaces `dot`. */
  live?: boolean;
  children: ReactNode;
  className?: string;
}) {
  const t = badgeTones[tone];
  return (
    <span
      className={`inline-flex items-center gap-1.5 whitespace-nowrap rounded-full px-2 py-0.5 text-[11px] font-semibold ring-1 ring-inset transition-colors duration-200 ${t.pill} ${className}`}
    >
      {live ? (
        <span className={`cd-live-dot h-1.5 w-1.5 ${t.live}`} aria-hidden="true" />
      ) : (
        dot && <span className={`h-1.5 w-1.5 rounded-full ${t.dot}`} />
      )}
      {children}
    </span>
  );
}

export function StatusBadge({ active, label }: { active: boolean; label?: string }) {
  return (
    <Badge tone={active ? 'success' : 'neutral'} dot>
      {label ?? (active ? tr('Active') : tr('Inactive'))}
    </Badge>
  );
}

export function Kbd({ children, className = '' }: { children: ReactNode; className?: string }) {
  return (
    <kbd
      className={`inline-flex h-5 min-w-5 items-center justify-center rounded-md border border-slate-200 bg-white px-1.5 font-sans text-[10.5px] font-semibold text-slate-500 shadow-[0_1px_0_rgb(16_24_40/0.06)] dark:border-white/10 dark:bg-white/[0.06] dark:text-slate-400 ${className}`}
    >
      {children}
    </kbd>
  );
}

/* -------------------------------------------------------------------------- */
/* Segmented control                                                           */
/* -------------------------------------------------------------------------- */

export function SegmentedControl<T extends string>({
  options,
  value,
  onChange,
  size = 'md',
  className = '',
  ariaLabel,
}: {
  options: readonly { value: T; label: ReactNode }[];
  value: T;
  onChange: (value: T) => void;
  size?: 'xs' | 'md';
  className?: string;
  ariaLabel?: string;
}) {
  const pad = size === 'xs' ? 'px-2 py-1 text-[10.5px]' : 'px-3 py-1.5 text-xs';
  const wrapRef = useRef<HTMLDivElement>(null);
  // One white "thumb" glides to the selected option.
  const { box, animate } = useSlidingIndicator(wrapRef, '[role="radio"][aria-checked="true"]', '[role="radio"]', [
    value,
    options.map((o) => o.value).join('|'),
  ]);
  return (
    <div
      ref={wrapRef}
      role="radiogroup"
      aria-label={ariaLabel}
      className={`relative inline-flex max-w-full items-center gap-0.5 overflow-x-auto rounded-[10px] border border-line bg-slate-100/70 p-0.5 dark:bg-white/[0.04] ${className}`}
    >
      {box && (
        <span
          aria-hidden="true"
          className="pointer-events-none absolute left-0 top-0 rounded-lg bg-white shadow-[0_1px_2px_rgb(16_24_40/0.08),0_0_0_1px_rgb(16_24_40/0.04),0_2px_6px_-2px_rgb(16_24_40/0.08)] dark:bg-white/[0.1] dark:shadow-[inset_0_1px_0_rgb(255_255_255/0.06)]"
          style={{
            width: box.w,
            height: box.h,
            transform: `translate(${box.x}px, ${box.y}px)`,
            transition: animate ? 'transform 300ms var(--ease-premium), width 300ms var(--ease-premium), height 300ms var(--ease-premium)' : 'none',
          }}
        />
      )}
      {options.map((o) => {
        const selected = o.value === value;
        return (
          <button
            key={o.value}
            type="button"
            role="radio"
            aria-checked={selected}
            onClick={() => onChange(o.value)}
            className={`relative shrink-0 whitespace-nowrap rounded-lg font-semibold transition-[color,scale] duration-200 active:scale-[0.96] cursor-pointer ${pad} ${
              selected
                ? 'text-slate-900 dark:text-white'
                : 'text-slate-500 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-100'
            } ${selected && !box ? 'bg-white shadow-[0_1px_2px_rgb(16_24_40/0.08),0_0_0_1px_rgb(16_24_40/0.04)] dark:bg-white/[0.1] dark:shadow-none' : ''}`}
          >
            {o.label}
          </button>
        );
      })}
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Modal                                                                       */
/* -------------------------------------------------------------------------- */

// Only the top-most open modal reacts to Escape.
const modalStack: string[] = [];

/**
 * Dialog with a soft scale-in (a bottom sheet on phones) and a quick fade-out.
 * The closing animation needs the Modal to stay mounted: render it always and switch `open`
 * (`<Modal open={editing !== null} …>`), rather than `{editing && <Modal open …>}`, which removes it
 * at once. It keeps showing the last open title/content while it fades, so clearing page state on
 * close is fine. Give it a fresh `key` per opening if its children hold form state that must reset
 * (see useLastNonNull in features/family/familyParts.tsx for the "last item" pattern).
 */
export function Modal({
  open,
  onClose,
  title,
  subtitle,
  maxWidth = 'max-w-lg',
  children,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  subtitle?: string;
  maxWidth?: string;
  children: ReactNode;
}) {
  const titleId = useId();
  const onCloseRef = useRef(onClose);
  onCloseRef.current = onClose;
  // Stays on screen briefly after closing so it can animate out.
  const { mounted, closing } = usePresence(open, 190);
  // Pages often clear the data a dialog shows as they close it; keep showing the last open
  // content during the exit so the panel doesn't go blank or jump while it fades away.
  const lastView = useRef({ title, subtitle, children });
  if (open) lastView.current = { title, subtitle, children };
  const view = open ? { title, subtitle, children } : lastView.current;

  // Errors raised while this dialog is open (a refused save, a clash…) are shown at its top,
  // where the person is looking, until they submit again or close it.
  const [dialogError, setDialogError] = useState<ShownError | null>(null);
  useEffect(() => {
    if (!open) return;
    const stop = listenForDialogErrors(setDialogError);
    return () => {
      stop();
      setDialogError(null);
    };
  }, [open]);

  useEffect(() => {
    if (!open) return;
    modalStack.push(titleId);
    const prevOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && modalStack[modalStack.length - 1] === titleId) {
        e.preventDefault();
        onCloseRef.current();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('keydown', onKey);
      const idx = modalStack.lastIndexOf(titleId);
      if (idx >= 0) modalStack.splice(idx, 1);
      if (modalStack.length === 0) document.body.style.overflow = prevOverflow;
    };
  }, [open, titleId]);

  if (!mounted) return null;
  const state = closing ? 'closed' : 'open';
  // Portal to <body>: page content sits inside a container-query + animated (transformed) wrapper,
  // which would otherwise become the containing block for `fixed` and trap the dialog inside it.
  return createPortal(
    <div
      data-state={state}
      className="cd-overlay fixed inset-0 z-50 flex items-end justify-center bg-slate-950/45 p-3 backdrop-blur-[6px] sm:items-center sm:p-4"
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        data-state={state}
        className={`cd-dialog cd-dialog-sheet flex max-h-[90vh] w-full ${maxWidth} flex-col overflow-hidden rounded-2xl border border-line bg-surface shadow-2xl dark:shadow-[0_0_0_1px_rgb(255_255_255/0.06),0_32px_80px_-16px_rgb(0_0_0/0.8)]`}
      >
        <div className="flex shrink-0 items-start justify-between gap-4 border-b border-line px-6 py-4">
          <div className="min-w-0">
            <h2 id={titleId} className="font-display text-base font-bold text-slate-900 dark:text-white">
              {view.title}
            </h2>
            {view.subtitle && <p className="mt-0.5 text-xs leading-relaxed text-slate-500 dark:text-slate-400">{view.subtitle}</p>}
          </div>
          <IconButton label={tr('Close')} onClick={onClose} className="group -mr-2 -mt-1">
            <X className="h-[18px] w-[18px] transition-[rotate] duration-300 ease-premium group-hover:rotate-90" />
          </IconButton>
        </div>
        <div className="overflow-y-auto p-6" onSubmitCapture={() => setDialogError(null)}>
          {dialogError && <DialogError key={dialogError.id} error={dialogError} />}
          {view.children}
        </div>
      </div>
    </div>,
    document.body,
  );
}

/** The reasons an action in a dialog failed, shown at the top of the dialog (scrolled into view). */
function DialogError({ error }: { error: ShownError }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    ref.current?.scrollIntoView({ block: 'nearest', behavior: prefersReducedMotion() ? 'auto' : 'smooth' });
  }, []);
  const lines = error.lines.filter((l) => l.trim());
  return (
    <div
      ref={ref}
      role="alert"
      className="cd-msg-in mb-4 flex items-start gap-2.5 rounded-xl border border-rose-200 bg-rose-50/80 px-3.5 py-3 text-[13px] dark:border-rose-500/25 dark:bg-rose-500/[0.08]"
    >
      <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-rose-600 dark:text-rose-400" aria-hidden="true" />
      <div className="min-w-0 leading-relaxed">
        {error.title && <p className="font-semibold text-rose-800 dark:text-rose-200">{error.title}</p>}
        {lines.length > 1 ? (
          <ul className="mt-0.5 list-disc space-y-0.5 pl-4 text-rose-700 marker:text-rose-400 dark:text-rose-300">
            {lines.map((line, i) => <li key={i}>{line}</li>)}
          </ul>
        ) : (
          <p className={error.title ? 'mt-0.5 text-rose-700 dark:text-rose-300' : 'font-medium text-rose-800 dark:text-rose-200'}>{lines[0]}</p>
        )}
      </div>
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* States                                                                      */
/* -------------------------------------------------------------------------- */

export function EmptyState({ icon, title, description, action }: { icon: ReactNode; title: string; description: string; action?: ReactNode }) {
  return (
    <div className="relative flex flex-col items-center justify-center overflow-hidden rounded-2xl border border-dashed border-slate-300/80 bg-surface-2 px-6 py-14 text-center dark:border-white/10">
      <div aria-hidden="true" className="cd-dot-pattern pointer-events-none absolute inset-0" />
      <div className="relative mb-5">
        <div className="absolute inset-0 -m-3 rounded-[22px] bg-indigo-500/[0.07] dark:bg-indigo-400/[0.08]" />
        <div className="absolute inset-0 -m-6 rounded-[28px] bg-indigo-500/[0.035] dark:bg-indigo-400/[0.04]" />
        <div className="cd-float relative flex h-12 w-12 items-center justify-center rounded-2xl border border-line bg-surface text-indigo-600 shadow-[0_1px_2px_rgb(16_24_40/0.05),0_8px_18px_-8px_rgb(68_83_226/0.35)] dark:text-indigo-400 dark:shadow-[0_8px_20px_-8px_rgb(0_0_0/0.7)]">
          {icon}
        </div>
      </div>
      <h3 className="relative font-display text-[15px] font-bold text-slate-900 dark:text-slate-100">{title}</h3>
      <p className="relative mt-1.5 max-w-md text-[13px] leading-relaxed text-slate-500 dark:text-slate-400">{description}</p>
      {action && <div className="relative mt-6">{action}</div>}
    </div>
  );
}

export function ErrorState({ message, onRetry }: { message: string; onRetry?: () => void }) {
  return (
    <div className="cd-rise flex items-start gap-3 rounded-2xl border border-rose-200/80 bg-rose-50/70 p-4 text-sm text-rose-900 dark:border-rose-500/20 dark:bg-rose-500/[0.07] dark:text-rose-200">
      <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-rose-100 text-rose-600 ring-1 ring-inset ring-rose-500/10 dark:bg-rose-500/15 dark:text-rose-300">
        <AlertTriangle className="h-4 w-4" />
      </span>
      <div className="min-w-0 flex-1">
        <p className="font-semibold">{tr('Something went wrong')}</p>
        {/* One reason per line when there are several. */}
        <p className="mt-0.5 whitespace-pre-line text-xs leading-relaxed opacity-90">{message}</p>
      </div>
      {onRetry && (
        <Button size="sm" variant="secondary" onClick={onRetry}>
          <RotateCw className="h-3.5 w-3.5" /> {tr('Retry')}
        </Button>
      )}
    </div>
  );
}

export function PageHeader({
  title,
  subtitle,
  actions,
  eyebrow,
}: {
  title: string;
  subtitle?: string;
  actions?: ReactNode;
  eyebrow?: ReactNode;
}) {
  return (
    <div className="mb-6 flex flex-col gap-4 md:flex-row md:items-start md:justify-between md:gap-8">
      <div className="min-w-0 md:flex-1">
        {eyebrow && <div className="mb-1 text-xs font-semibold text-indigo-600 dark:text-indigo-400">{eyebrow}</div>}
        <h1 className="font-display text-[24px] font-extrabold leading-tight tracking-[-0.025em] text-slate-900 dark:text-white">{title}</h1>
        {subtitle && <p className="mt-1 max-w-2xl text-[13.5px] leading-relaxed text-slate-500 dark:text-slate-400">{subtitle}</p>}
      </div>
      {actions && (
        <div className="flex shrink-0 flex-wrap items-center gap-2 md:justify-end md:pt-0.5 [&_select]:w-auto [&_select]:min-w-[10.5rem]">
          {actions}
        </div>
      )}
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Tabs                                                                        */
/* -------------------------------------------------------------------------- */

export interface TabItem<T extends string> {
  value: T;
  label: ReactNode;
  icon?: ReactNode;
  count?: number;
}

/** Underline tab bar. `trailing` renders page actions on the same row (right side). */
export function Tabs<T extends string>({
  tabs,
  value,
  onChange,
  trailing,
  className = '',
}: {
  tabs: readonly TabItem<T>[];
  value: T;
  onChange: (value: T) => void;
  trailing?: ReactNode;
  className?: string;
}) {
  const listRef = useRef<HTMLDivElement>(null);
  // One underline glides to the selected tab.
  const { box, animate } = useSlidingIndicator(listRef, '[role="tab"][aria-selected="true"]', '[role="tab"]', [
    value,
    tabs.map((t) => t.value).join('|'),
  ]);
  return (
    <div className={`mb-6 flex flex-col-reverse gap-3 border-b border-line sm:flex-row sm:items-end sm:justify-between ${className}`}>
      <div ref={listRef} role="tablist" className="relative -mb-px flex min-w-0 gap-1 overflow-x-auto">
        {tabs.map((t) => {
          const active = t.value === value;
          return (
            <button
              key={t.value}
              type="button"
              role="tab"
              aria-selected={active}
              onClick={() => onChange(t.value)}
              className={`group relative flex shrink-0 items-center gap-2 whitespace-nowrap px-3 pb-3 pt-1.5 text-[13px] font-semibold transition-colors duration-200 cursor-pointer ${
                active ? 'text-slate-900 dark:text-white' : 'text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
              }`}
            >
              {t.icon && (
                <span
                  className={`transition-[color,scale] duration-200 ease-spring ${
                    active ? 'scale-110 text-indigo-600 dark:text-indigo-400' : 'text-slate-400 group-hover:text-slate-500'
                  }`}
                >
                  {t.icon}
                </span>
              )}
              {t.label}
              {t.count !== undefined && (
                <span
                  key={t.count}
                  className={`cd-pop rounded-full px-1.5 py-px text-[10.5px] font-semibold tabular-nums transition-colors duration-200 ${
                    active ? 'bg-indigo-50 text-indigo-700 dark:bg-indigo-500/15 dark:text-indigo-300' : 'bg-slate-100 text-slate-500 dark:bg-white/[0.06] dark:text-slate-400'
                  }`}
                >
                  {t.count}
                </span>
              )}
              <span
                className={`absolute inset-x-2 bottom-0 h-[2px] rounded-full transition-colors ${
                  active && box ? 'bg-transparent' : active ? 'bg-indigo-600 dark:bg-indigo-400' : 'bg-transparent group-hover:bg-slate-300 dark:group-hover:bg-white/15'
                }`}
              />
            </button>
          );
        })}
        {box && (
          <span
            aria-hidden="true"
            className="pointer-events-none absolute bottom-0 left-0 h-[2px] rounded-full bg-indigo-600 shadow-[0_0_10px_rgb(90_112_245/0.45)] dark:bg-indigo-400"
            style={{
              width: Math.max(0, box.w - 16),
              transform: `translateX(${box.x + 8}px)`,
              transition: animate ? 'transform 340ms var(--ease-premium), width 340ms var(--ease-premium)' : 'none',
            }}
          />
        )}
      </div>
      {trailing && <div className="flex shrink-0 flex-wrap items-center gap-2 sm:pb-2.5">{trailing}</div>}
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Stat card                                                                   */
/* -------------------------------------------------------------------------- */

export type StatTone = 'brand' | 'emerald' | 'amber' | 'rose' | 'violet' | 'sky' | 'slate';

export const statTones: Record<StatTone, { icon: string; bar: string }> = {
  brand: {
    icon: 'bg-linear-to-b from-indigo-50 to-indigo-100/70 text-indigo-600 ring-1 ring-inset ring-indigo-500/15 dark:from-indigo-500/20 dark:to-indigo-500/10 dark:text-indigo-300 dark:ring-indigo-400/20',
    bar: 'bg-linear-to-r from-indigo-500 to-violet-500',
  },
  emerald: {
    icon: 'bg-linear-to-b from-emerald-50 to-emerald-100/70 text-emerald-600 ring-1 ring-inset ring-emerald-500/15 dark:from-emerald-500/20 dark:to-emerald-500/10 dark:text-emerald-300 dark:ring-emerald-400/20',
    bar: 'bg-linear-to-r from-emerald-400 to-emerald-500',
  },
  amber: {
    icon: 'bg-linear-to-b from-amber-50 to-amber-100/70 text-amber-600 ring-1 ring-inset ring-amber-500/20 dark:from-amber-500/20 dark:to-amber-500/10 dark:text-amber-300 dark:ring-amber-400/20',
    bar: 'bg-linear-to-r from-amber-400 to-amber-500',
  },
  rose: {
    icon: 'bg-linear-to-b from-rose-50 to-rose-100/70 text-rose-600 ring-1 ring-inset ring-rose-500/15 dark:from-rose-500/20 dark:to-rose-500/10 dark:text-rose-300 dark:ring-rose-400/20',
    bar: 'bg-linear-to-r from-rose-400 to-rose-500',
  },
  violet: {
    icon: 'bg-linear-to-b from-violet-50 to-violet-100/70 text-violet-600 ring-1 ring-inset ring-violet-500/15 dark:from-violet-500/20 dark:to-violet-500/10 dark:text-violet-300 dark:ring-violet-400/20',
    bar: 'bg-linear-to-r from-violet-400 to-violet-500',
  },
  sky: {
    icon: 'bg-linear-to-b from-sky-50 to-sky-100/70 text-sky-600 ring-1 ring-inset ring-sky-500/15 dark:from-sky-500/20 dark:to-sky-500/10 dark:text-sky-300 dark:ring-sky-400/20',
    bar: 'bg-linear-to-r from-sky-400 to-sky-500',
  },
  slate: {
    icon: 'bg-linear-to-b from-slate-50 to-slate-100 text-slate-600 ring-1 ring-inset ring-slate-500/15 dark:from-white/[0.08] dark:to-white/[0.04] dark:text-slate-300 dark:ring-white/10',
    bar: 'bg-slate-500',
  },
};

/* "1,85,000", "₹12,000", "97.3%", "30" — plain numbers (with ₹ in front or % after) count up. */
const COUNTABLE = /^(₹\s?)?(\d{1,3}(?:,\d{2,3})+|\d+)(\.\d+)?(\s?%)?$/;

interface Countable {
  n: number;
  decimals: number;
  prefix: string;
  suffix: string;
  /** Exactly what to show once the count lands. */
  text: string;
}

function toCountable(value: ReactNode): Countable | null {
  if (typeof value === 'number') {
    if (!Number.isFinite(value) || value < 0) return null;
    const decimals = Number.isInteger(value) ? 0 : Math.min(2, String(value).split('.')[1]?.length ?? 0);
    return {
      n: value,
      decimals,
      prefix: '',
      suffix: '',
      text: value.toLocaleString('en-IN', { minimumFractionDigits: decimals, maximumFractionDigits: decimals }),
    };
  }
  if (typeof value !== 'string') return null;
  const m = COUNTABLE.exec(value.trim());
  if (!m) return null;
  const decimals = m[3] ? m[3].length - 1 : 0;
  const n = Number(`${m[2].replace(/,/g, '')}${m[3] ?? ''}`);
  if (!Number.isFinite(n)) return null;
  return { n, decimals, prefix: m[1] ?? '', suffix: m[4] ?? '', text: value };
}

/** Numbers count up when they appear or change; anything else is shown as given. */
function StatValue({ value }: { value: ReactNode }) {
  const c = toCountable(value);
  if (!c) return <>{value}</>;
  return (
    <AnimatedNumber
      value={c.n}
      format={(x) =>
        x === c.n
          ? c.text
          : `${c.prefix}${x.toLocaleString('en-IN', { minimumFractionDigits: c.decimals, maximumFractionDigits: c.decimals })}${c.suffix}`
      }
    />
  );
}

/** Compact KPI tile: label + icon, big value, optional progress bar and caption. */
export function StatCard({
  label,
  value,
  icon,
  tone = 'brand',
  caption,
  captionTone = 'neutral',
  progress,
  className = '',
}: {
  label: ReactNode;
  value: ReactNode;
  icon?: ReactNode;
  tone?: StatTone;
  caption?: ReactNode;
  captionTone?: 'neutral' | 'positive' | 'warning' | 'negative';
  progress?: number;
  className?: string;
}) {
  const t = statTones[tone];
  const captionCls = {
    neutral: 'text-slate-500 dark:text-slate-400',
    positive: 'text-emerald-700 dark:text-emerald-400',
    warning: 'font-medium text-amber-700 dark:text-amber-400',
    negative: 'font-medium text-rose-600 dark:text-rose-400',
  }[captionTone];
  return (
    <Card className={`cd-spotlight group/stat p-4 hover:border-line-strong ${className}`}>
      <div className="flex items-center justify-between gap-3">
        <span className="truncate text-[12.5px] font-medium text-slate-500 dark:text-slate-400">{label}</span>
        {icon && (
          <span
            className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg transition-[scale,rotate] duration-300 ease-spring group-hover/stat:-rotate-6 group-hover/stat:scale-110 ${t.icon}`}
          >
            {icon}
          </span>
        )}
      </div>
      <div className="mt-1.5 truncate font-display text-[24px] font-extrabold leading-tight tracking-[-0.025em] text-slate-900 tabular-nums dark:text-white">
        <StatValue value={value} />
      </div>
      {progress !== undefined && (
        <div className="mt-3 h-1.5 overflow-hidden rounded-full bg-slate-100 dark:bg-white/[0.06]">
          <div
            className={`cd-bar-grow h-full rounded-full ${t.bar} transition-[width] duration-700 ease-out`}
            style={{ width: `${Math.max(0, Math.min(100, progress))}%` }}
          />
        </div>
      )}
      {caption && <p className={`mt-2 truncate text-xs ${captionCls}`}>{caption}</p>}
    </Card>
  );
}

/* -------------------------------------------------------------------------- */
/* Switch                                                                      */
/* -------------------------------------------------------------------------- */

export function Switch({
  checked,
  onChange,
  label,
  description,
  disabled = false,
}: {
  checked: boolean;
  onChange: (checked: boolean) => void;
  label: ReactNode;
  description?: ReactNode;
  disabled?: boolean;
}) {
  const id = useId();
  return (
    <div className="flex items-start justify-between gap-4">
      <div className="min-w-0">
        <label htmlFor={id} className="text-[13.5px] font-medium text-slate-800 dark:text-slate-100 cursor-pointer">
          {label}
        </label>
        {description && <p className="mt-0.5 text-xs leading-relaxed text-slate-500 dark:text-slate-400">{description}</p>}
      </div>
      <button
        id={id}
        type="button"
        role="switch"
        aria-checked={checked}
        disabled={disabled}
        onClick={() => onChange(!checked)}
        className={`group relative mt-0.5 inline-flex h-5 w-9 shrink-0 items-center rounded-full shadow-[inset_0_1px_2px_rgb(16_24_40/0.12)] transition-colors duration-200 cursor-pointer focus:outline-none focus-visible:ring-[3px] focus-visible:ring-indigo-500/30 disabled:cursor-not-allowed disabled:opacity-50 ${
          checked ? 'bg-indigo-600 dark:bg-indigo-500' : 'bg-slate-200 dark:bg-white/15'
        }`}
      >
        {/* The thumb springs across and stretches a little while pressed. */}
        <span
          className={`inline-block h-4 w-4 rounded-full bg-white shadow-[0_1px_2px_rgb(16_24_40/0.2),0_2px_4px_-1px_rgb(16_24_40/0.12)] transition-[translate,width] duration-300 ease-spring group-active:w-5 ${
            checked ? 'translate-x-[18px] group-active:translate-x-[14px]' : 'translate-x-0.5'
          }`}
        />
      </button>
    </div>
  );
}

export function Spinner({ label }: { label?: string }) {
  return (
    <div className="cd-delayed-in flex flex-col items-center justify-center gap-3 py-24" role="status" aria-live="polite">
      <span className="cd-spinner" aria-hidden="true" />
      <span className="text-xs font-medium text-slate-400 dark:text-slate-500">{label ?? tr('Loading…')}</span>
    </div>
  );
}

export function Skeleton({ className = '' }: { className?: string }) {
  return <div className={`cd-skeleton rounded-lg ${className}`} aria-hidden="true" />;
}
