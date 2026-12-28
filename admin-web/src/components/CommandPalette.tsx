import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { ArrowRight, CornerDownLeft, GraduationCap, Receipt, Search, Users } from 'lucide-react';
import { prefetchPage } from '../app/pages';
import { useAuth, useTerms } from '../app/providers';
import { apiRequest } from '../lib/api';
import { tr } from '../lib/i18n';
import { usePresence } from '../lib/motion';
import type { GlobalSearchResult } from '../types/api';
import { Kbd } from './ui';

export interface PaletteNavItem {
  to: string;
  label: string;
  group: string;
  icon: ReactNode;
}

interface PaletteItem {
  key: string;
  group: string;
  title: string;
  subtitle?: string;
  icon: ReactNode;
  route: string;
}

export function CommandPalette({ open, onClose, navItems }: { open: boolean; onClose: () => void; navItems: PaletteNavItem[] }) {
  const navigate = useNavigate();
  const T = useTerms();
  const { access } = useAuth();
  const findsInvoices = access.canOpen('/fees');
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<GlobalSearchResult | null>(null);
  const [searching, setSearching] = useState(false);
  const [active, setActive] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);
  const listRef = useRef<HTMLDivElement>(null);
  // Stays on screen a moment after closing so it can fade away.
  const { mounted, closing } = usePresence(open, 150);

  // Reset & focus every time the palette opens; lock page scroll while open.
  useEffect(() => {
    if (!open) return;
    setQuery('');
    setResults(null);
    setActive(0);
    const raf = requestAnimationFrame(() => inputRef.current?.focus());
    const prev = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    return () => {
      cancelAnimationFrame(raf);
      document.body.style.overflow = prev;
    };
  }, [open]);

  // Debounced record search (students, teachers, invoices).
  useEffect(() => {
    const term = query.trim();
    if (!open || term.length < 2) {
      setResults(null);
      setSearching(false);
      return;
    }
    let cancelled = false;
    setSearching(true);
    const id = setTimeout(async () => {
      try {
        const r = await apiRequest<GlobalSearchResult>(`/dashboard/search?q=${encodeURIComponent(term)}`);
        if (!cancelled) setResults(r);
      } catch {
        if (!cancelled) setResults(null);
      } finally {
        if (!cancelled) setSearching(false);
      }
    }, 180);
    return () => {
      cancelled = true;
      clearTimeout(id);
    };
  }, [open, query]);

  const items = useMemo<PaletteItem[]>(() => {
    const term = query.trim().toLowerCase();
    // Only records whose page this person can open (their role, and the institute's switched-on features).
    const records: PaletteItem[] = results
      ? [
          ...results.students.map((h) => ({ key: `s:${h.id}`, group: tr('Students'), title: h.title, subtitle: h.subtitle, route: h.route, icon: <GraduationCap className="h-4 w-4" /> })),
          ...results.teachers.map((h) => ({ key: `t:${h.id}`, group: T.Teachers, title: h.title, subtitle: h.subtitle, route: h.route, icon: <Users className="h-4 w-4" /> })),
          ...results.invoices.map((h) => ({ key: `i:${h.id}`, group: tr('Invoices'), title: h.title, subtitle: h.subtitle, route: h.route, icon: <Receipt className="h-4 w-4" /> })),
        ].filter((r) => access.canOpen(r.route))
      : [];
    const pages: PaletteItem[] = navItems
      .filter((n) => !term || n.label.toLowerCase().includes(term) || n.group.toLowerCase().includes(term))
      .map((n) => ({ key: `nav:${n.to}`, group: term ? tr('Pages') : tr('Jump to'), title: n.label, subtitle: n.group, route: n.to, icon: n.icon }));
    return [...records, ...pages];
  }, [query, results, navItems, T, access]);

  useEffect(() => setActive(0), [query, results]);

  useEffect(() => {
    listRef.current?.querySelector(`[data-idx="${active}"]`)?.scrollIntoView({ block: 'nearest' });
  }, [active]);

  // Start loading the highlighted page's code, so pressing Enter opens it instantly.
  const activeRoute = open ? items[active]?.route : undefined;
  useEffect(() => {
    if (activeRoute) prefetchPage(activeRoute);
  }, [activeRoute]);

  if (!mounted) return null;

  const go = (item: PaletteItem | undefined) => {
    if (!item) return;
    onClose();
    navigate(item.route);
  };

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActive((i) => (items.length ? (i + 1) % items.length : 0));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActive((i) => (items.length ? (i - 1 + items.length) % items.length : 0));
    } else if (e.key === 'Enter') {
      e.preventDefault();
      go(items[active]);
    } else if (e.key === 'Escape') {
      e.preventDefault();
      onClose();
    }
  };

  const term = query.trim();
  let lastGroup = '';

  return (
    <div
      data-state={closing ? 'closed' : 'open'}
      className="cd-overlay fixed inset-0 z-[60] flex items-start justify-center bg-slate-950/45 px-4 pt-[12vh] backdrop-blur-[6px]"
      onMouseDown={onClose}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-label={tr('Search and quick navigation')}
        data-state={closing ? 'closed' : 'open'}
        onMouseDown={(e) => e.stopPropagation()}
        className="cd-menu w-full max-w-xl origin-top overflow-hidden rounded-2xl border border-line bg-surface shadow-2xl dark:shadow-[0_0_0_1px_rgb(255_255_255/0.06),0_32px_80px_-16px_rgb(0_0_0/0.85)]"
      >
        <div className="flex items-center gap-3 border-b border-line px-4">
          <Search className={`h-[18px] w-[18px] shrink-0 transition-colors duration-200 ${query ? 'text-indigo-500' : 'text-slate-400'}`} />
          <input
            ref={inputRef}
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={onKeyDown}
            placeholder={
              findsInvoices
                ? tr('Search students, {teachers}, invoices or jump to a page…', { teachers: T.teachers })
                : tr('Search students, {teachers} or jump to a page…', { teachers: T.teachers })
            }
            className="h-14 w-full bg-transparent text-[15px] text-slate-900 placeholder:text-slate-400 focus:outline-none dark:text-white"
            role="combobox"
            aria-expanded="true"
            aria-controls="cd-palette-list"
            aria-activedescendant={items[active] ? `cd-pal-${active}` : undefined}
          />
          {searching ? <span className="cd-spinner !h-4 !w-4" aria-hidden="true" /> : <Kbd>Esc</Kbd>}
        </div>

        <div
          ref={listRef}
          id="cd-palette-list"
          role="listbox"
          className="cd-stagger max-h-[min(60vh,420px)] overflow-y-auto p-2"
          style={{ ['--cd-step' as string]: '22ms', ['--cd-rise-y' as string]: '5px' }}
        >
          {items.length === 0 ? (
            <div className="px-4 py-12 text-center">
              <p className="text-sm font-semibold text-slate-700 dark:text-slate-200">
                {searching ? tr('Searching…') : tr('No results for “{term}”', { term })}
              </p>
              {!searching && (
                <p className="mt-1 text-xs text-slate-500">
                  {findsInvoices
                    ? tr('Try a name, admission number, employee code or invoice number.')
                    : tr('Try a name, admission number or employee code.')}
                </p>
              )}
            </div>
          ) : (
            items.map((item, idx) => {
              const header = item.group !== lastGroup ? item.group : null;
              lastGroup = item.group;
              const selected = idx === active;
              return (
                <div key={item.key}>
                  {header && (
                    <div className="px-3 pb-1.5 pt-3 text-[10.5px] font-semibold uppercase tracking-[0.08em] text-slate-400 first:pt-1.5">
                      {header}
                    </div>
                  )}
                  <button
                    type="button"
                    id={`cd-pal-${idx}`}
                    data-idx={idx}
                    role="option"
                    aria-selected={selected}
                    onMouseMove={() => setActive(idx)}
                    onClick={() => go(item)}
                    className={`group relative flex w-full items-center gap-3 rounded-xl px-3 py-2.5 text-left transition-colors duration-150 cursor-pointer ${
                      selected ? 'bg-slate-100 dark:bg-white/[0.06]' : ''
                    }`}
                  >
                    <span
                      className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border transition-[background-color,border-color,color,scale] duration-200 ease-spring ${selected ? 'scale-105' : ''} ${
                        selected
                          ? 'border-indigo-500/25 bg-indigo-50 text-indigo-600 dark:border-indigo-400/25 dark:bg-indigo-500/15 dark:text-indigo-300'
                          : 'border-line bg-surface text-slate-500 dark:text-slate-400'
                      }`}
                    >
                      {item.icon}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-[13.5px] font-semibold text-slate-900 dark:text-white">{item.title}</span>
                      {item.subtitle && <span className="block truncate text-xs text-slate-500 dark:text-slate-400">{item.subtitle}</span>}
                    </span>
                    {selected ? (
                      <CornerDownLeft className="cd-pop h-3.5 w-3.5 shrink-0 text-slate-400" />
                    ) : (
                      <ArrowRight className="h-3.5 w-3.5 shrink-0 text-transparent group-hover:text-slate-300" />
                    )}
                  </button>
                </div>
              );
            })
          )}
        </div>

        <div className="flex items-center justify-between gap-4 border-t border-line bg-surface-2 px-4 py-2.5 text-[11px] text-slate-500 dark:text-slate-400">
          <div className="flex items-center gap-3">
            <span className="inline-flex items-center gap-1.5"><Kbd>↑</Kbd><Kbd>↓</Kbd> {tr('navigate')}</span>
            <span className="inline-flex items-center gap-1.5"><Kbd>↵</Kbd> {tr('open')}</span>
          </div>
          <span className="hidden sm:inline">{term.length < 2 ? tr('Type 2+ characters to search records') : tr('Records & pages')}</span>
        </div>
      </div>
    </div>
  );
}
