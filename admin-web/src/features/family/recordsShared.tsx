/** Small helpers shared by the student & parent homework, results and fees pages. */
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { AlertTriangle, Check, CheckCircle2, Info } from 'lucide-react';
import { useToast } from '../../app/providers';
import { Button, type ButtonSize } from '../../components/ui';
import { ApiClientError, downloadFile } from '../../lib/api';
import { localeTag, tr } from '../../lib/i18n';

/**
 * Error text for the user, in their language. Server messages are English sentences with translations
 * in the locale files; a few carry a variable part and are mapped to a fixed sentence first.
 */
export function friendlyError(e: unknown): string {
  const msg = e instanceof Error ? e.message.trim() : '';
  if (!msg) return tr('Request failed. Please try again.');
  if (e instanceof TypeError) return tr('Could not connect. Check your internet connection and try again.');
  if (/^File type '.*' is not allowed/i.test(msg)) return tr('This file type cannot be sent. Use a PDF, Word, PowerPoint, Excel, image, text or ZIP file.');
  if (/^Request failed \(\d+\)/.test(msg)) return tr('Request failed. Please try again.');
  if (/^Could not download file/.test(msg)) return tr('Download failed.');
  return tr(msg);
}

/**
 * Downloads a file with the signed-in user's token, remembering which button is busy (`busyKey`), which one
 * just finished (`doneKey`, for about two seconds) and showing a toast on failure.
 */
export function useFileDownload() {
  const { push } = useToast();
  const [busyKey, setBusyKey] = useState<string | null>(null);
  const [doneKey, setDoneKey] = useState<string | null>(null);
  const doneTimer = useRef<number | undefined>(undefined);
  useEffect(() => () => window.clearTimeout(doneTimer.current), []);

  const download = useCallback(
    async (key: string, path: string, fileName: string, messages: { notFound?: string } = {}) => {
      setBusyKey(key);
      setDoneKey((k) => (k === key ? null : k));
      try {
        await downloadFile(path, fileName);
        window.clearTimeout(doneTimer.current);
        setDoneKey(key);
        doneTimer.current = window.setTimeout(() => setDoneKey((k) => (k === key ? null : k)), 2200);
      } catch (e) {
        const status = e instanceof ApiClientError ? e.status : -1;
        if (status === 404) push('error', messages.notFound ?? tr('This file is no longer available.'));
        else if (status === 403) push('error', tr('You do not have permission to download this file.'));
        // Anything else: the exact reason (no connection, or what the server said).
        else push('error', e, tr('Download failed.'));
      } finally {
        setBusyKey((k) => (k === key ? null : k));
      }
    },
    [push],
  );

  return { download, busyKey, doneKey };
}

/**
 * Secondary button for a file download with clear feedback: a spinner while the file is fetched, then a
 * green tick for a moment once it has been saved.
 */
export function DownloadButton({
  busy, done, onClick, icon, children, title, ariaLabel, size = 'sm', className = '',
}: {
  busy: boolean;
  done: boolean;
  onClick: () => void;
  /** Shown when idle (e.g. a download or paperclip icon). */
  icon: ReactNode;
  children: ReactNode;
  title?: string;
  ariaLabel?: string;
  size?: ButtonSize;
  className?: string;
}) {
  return (
    <>
      <Button
        size={size}
        variant="secondary"
        loading={busy}
        onClick={onClick}
        title={title}
        aria-label={ariaLabel}
        className={`${done ? 'border-emerald-300! text-emerald-700! dark:border-emerald-400/30! dark:text-emerald-300!' : ''} ${className}`}
      >
        {!busy && (done ? <Check key="done" className="cd-pop h-3.5 w-3.5 shrink-0" strokeWidth={2.6} aria-hidden="true" /> : icon)}
        {children}
      </Button>
      <span className="sr-only" role="status">{done ? tr('Downloaded') : ''}</span>
    </>
  );
}

/** 17 → "17", 17.5 → "17.5", 16.666 → "16.67" (digits as the language expects). */
export function fmtNumber(n: number | null | undefined, maxFractionDigits = 2): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return n.toLocaleString(localeTag(), { maximumFractionDigits: maxFractionDigits });
}

/** 55 → "55%", 84.456 → "84.5%". */
export function fmtPercent(n: number | null | undefined): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return `${fmtNumber(n, 1)}%`;
}

/** "Mid-Term 2026" → "mid-term-2026" — safe for file names. */
export function fileSlug(text: string): string {
  return (
    text
      .normalize('NFKD')
      .replace(/[^\w\s-]/g, '')
      .trim()
      .toLowerCase()
      .replace(/[\s_]+/g, '-')
      .replace(/-+/g, '-')
      .slice(0, 40) || 'file'
  );
}

/** First word of a name ("Aarav Desai" → "Aarav"), for friendly sentences and file names. */
export function firstName(fullName: string | null | undefined): string {
  return (fullName ?? '').trim().split(/\s+/)[0] ?? '';
}

type NoteTone = 'info' | 'warning' | 'success';

const noteStyles: Record<NoteTone, { box: string; icon: ReactNode }> = {
  info: {
    box: 'border-indigo-200/80 bg-indigo-50/70 text-indigo-900 dark:border-indigo-400/20 dark:bg-indigo-500/[0.08] dark:text-indigo-100',
    icon: <Info className="h-4 w-4 text-indigo-600 dark:text-indigo-300" />,
  },
  warning: {
    box: 'border-amber-200/80 bg-amber-50/80 text-amber-900 dark:border-amber-400/20 dark:bg-amber-500/[0.08] dark:text-amber-100',
    icon: <AlertTriangle className="h-4 w-4 text-amber-600 dark:text-amber-300" />,
  },
  success: {
    box: 'border-emerald-200/80 bg-emerald-50/70 text-emerald-900 dark:border-emerald-400/20 dark:bg-emerald-500/[0.08] dark:text-emerald-100',
    icon: <CheckCircle2 className="h-4 w-4 text-emerald-600 dark:text-emerald-300" />,
  },
};

/** One-line (or short) highlighted message with an icon. */
export function InlineNote({ tone = 'info', children, className = '' }: { tone?: NoteTone; children: ReactNode; className?: string }) {
  const s = noteStyles[tone];
  return (
    <div className={`flex items-start gap-2.5 rounded-xl border px-3.5 py-2.5 text-[13px] leading-relaxed ${s.box} ${className}`}>
      <span className="mt-0.5 shrink-0">{s.icon}</span>
      <div className="min-w-0 flex-1">{children}</div>
    </div>
  );
}
