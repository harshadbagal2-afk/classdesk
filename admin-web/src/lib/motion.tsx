/**
 * ClassDesk motion kit — small, dependency-free helpers for premium motion.
 *
 * Pairs with the CSS classes in index.css ("Motion kit"):
 *   .cd-page-enter   page sections rise in one after another (AppShell applies it on every page change)
 *   .cd-stagger      children rise in one after another (grids, lists)             → <Stagger>
 *   .cd-rise         one element rises in (timing via --cd-delay)                   → <Rise>
 *   .cd-pop          small scale-in for badges, icons, counters
 *   .cd-fade         plain fade-in
 *   .cd-bar-grow     progress bars grow from the left on first paint (-y: from the bottom)
 *   .cd-ring-draw    SVG progress rings draw in (set --cd-ring-from to the circumference)
 *   .cd-reveal       fade up when scrolled into view                                → <Reveal>
 *   .cd-spotlight    soft glow + border light that follow the pointer (installPointerSpotlight)
 *   .cd-shine        light sweep on hover (primary buttons, hero tiles)
 *   .cd-live-dot     pulsing "happening now" dot (colour = currentColor)
 *   .cd-aurora       slowly drifting colour glows for hero banners                 → <Aurora>
 *   .cd-top-progress slim moving bar for "loading"
 *   .cd-wiggle / .cd-shake   one-shot attention (bell, form error)
 *   .cd-msg-in / .cd-delayed-in / .cd-float   chat-style entrance · show after a pause · gentle bob
 *   .cd-canvas-glow / .cd-dot-pattern          quiet background surfaces
 *
 * Open / close pairs (put data-state="closed" on the element while it leaves)   → usePresence
 *   .cd-overlay      dimmed backdrop fade
 *   .cd-dialog       dialog scale-in (+ .cd-dialog-sheet: slides up from the bottom on phones)
 *   .cd-menu         dropdowns and popovers
 *   .cd-drawer       side drawer slides in from the left
 *   .cd-toast        toast slide-in (+ .cd-toast-timer: countdown line, --cd-toast-ms)
 *
 * Moving highlights                                                             → useSlidingIndicator
 *   .cd-nav-indicator  one highlight that glides between items (sidebar, tabs, segmented controls)
 *
 * Charts (components/charts.tsx): chartMotion(delay), chartActiveDot(color), chartBarCursor,
 * <ChartGradient id color/> give every recharts chart the same draw-in timing and gradient fills.
 *
 * Timing: micro 120–160ms · UI 200–260ms · entrances 450–600ms · stagger 40–60ms (capped) ·
 * counters ~900ms · exits faster than entrances. Animate transform / opacity / colours only.
 *
 * Everything is switched off automatically when the device asks for reduced motion
 * (CSS media query + useReducedMotion), and entrances never leave styles behind.
 */
import { createElement, useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type ReactNode, type RefObject } from 'react';
import { flushSync } from 'react-dom';
import { fmtMoney } from './format';

/* -------------------------------------------------------------------------- */
/* Reduced motion                                                              */
/* -------------------------------------------------------------------------- */

const REDUCED_QUERY = '(prefers-reduced-motion: reduce)';

export function prefersReducedMotion(): boolean {
  return typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia(REDUCED_QUERY).matches;
}

/** True when the device asks for less motion. Updates live if the setting changes. */
export function useReducedMotion(): boolean {
  const [reduced, setReduced] = useState(prefersReducedMotion);
  useEffect(() => {
    if (typeof window.matchMedia !== 'function') return;
    const mq = window.matchMedia(REDUCED_QUERY);
    const onChange = () => setReduced(mq.matches);
    mq.addEventListener?.('change', onChange);
    return () => mq.removeEventListener?.('change', onChange);
  }, []);
  return reduced;
}

/* -------------------------------------------------------------------------- */
/* Presence (exit animations)                                                  */
/* -------------------------------------------------------------------------- */

/**
 * Keeps something on screen for a short exit animation after it is closed.
 *   const { mounted, closing } = usePresence(open);
 *   mounted → render it · closing → it's on its way out: put data-state="closed" on it
 *   (.cd-overlay / .cd-dialog / .cd-menu / .cd-drawer / .cd-toast then play their exit).
 */
export function usePresence(open: boolean, exitMs = 180): { mounted: boolean; closing: boolean } {
  const [mounted, setMounted] = useState(open);
  useEffect(() => {
    if (open) {
      setMounted(true);
      return;
    }
    if (prefersReducedMotion()) {
      setMounted(false);
      return;
    }
    const t = window.setTimeout(() => setMounted(false), exitMs);
    return () => window.clearTimeout(t);
  }, [open, exitMs]);
  return { mounted: open || mounted, closing: !open && mounted };
}

/* -------------------------------------------------------------------------- */
/* Sliding indicator (menus, tabs, segmented controls)                         */
/* -------------------------------------------------------------------------- */

export interface IndicatorBox {
  x: number;
  y: number;
  w: number;
  h: number;
}

/**
 * Measures the selected item inside `containerRef` (first match of `selector`) so one highlight
 * can glide between items. The container must be `position: relative` and be the items' offsetParent.
 * Re-measures when `deps` change and when the container or any `observeSelector` item resizes
 * (collapse, window size, fonts, language). `animate` is false for the first placement, so the
 * highlight appears in place instead of sliding in from the corner.
 */
export function useSlidingIndicator(
  containerRef: RefObject<HTMLElement>,
  selector: string,
  observeSelector: string,
  deps: readonly unknown[],
): { box: IndicatorBox | null; animate: boolean } {
  const [box, setBox] = useState<IndicatorBox | null>(null);
  const [animate, setAnimate] = useState(false);

  useLayoutEffect(() => {
    const wrap = containerRef.current;
    if (!wrap) return;
    const measure = () => {
      const el = wrap.querySelector<HTMLElement>(selector);
      if (!el || el.offsetWidth === 0) {
        setBox((prev) => (prev === null ? prev : null));
        return;
      }
      const next = { x: el.offsetLeft, y: el.offsetTop, w: el.offsetWidth, h: el.offsetHeight };
      setBox((prev) => (prev && prev.x === next.x && prev.y === next.y && prev.w === next.w && prev.h === next.h ? prev : next));
    };
    measure();
    if (typeof ResizeObserver === 'undefined') return;
    const ro = new ResizeObserver(measure);
    ro.observe(wrap);
    wrap.querySelectorAll<HTMLElement>(observeSelector).forEach((item) => ro.observe(item));
    return () => ro.disconnect();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);

  useEffect(() => {
    if (!box || animate) return;
    const id = requestAnimationFrame(() => setAnimate(true));
    return () => cancelAnimationFrame(id);
  }, [box, animate]);

  return { box, animate };
}

/* -------------------------------------------------------------------------- */
/* Delays                                                                      */
/* -------------------------------------------------------------------------- */

/** Inline style that delays a .cd-rise / .cd-pop / .cd-bar-grow / .cd-reveal element. */
export function delayStyle(ms: number, extra?: CSSProperties): CSSProperties {
  return { ...extra, ['--cd-delay' as string]: `${Math.max(0, Math.round(ms))}ms` } as CSSProperties;
}

/** Delay for the n-th item of a hand-built list: `delayStyle(staggerDelay(i))`. Capped so long lists don't wait. */
export function staggerDelay(index: number, step = 45, start = 0, max = 10): number {
  return start + Math.min(Math.max(index, 0), max) * step;
}

/* -------------------------------------------------------------------------- */
/* Counting numbers                                                            */
/* -------------------------------------------------------------------------- */

/**
 * Animates from the previous value to `value` (from 0 the first time).
 * Returns the in-between number — format/round it for display.
 */
export function useCountUp(value: number, { duration = 900 }: { duration?: number } = {}): number {
  const reduced = useReducedMotion();
  const target = Number.isFinite(value) ? value : 0;
  const [display, setDisplay] = useState(() => (reduced ? target : 0));
  const current = useRef(display);

  useEffect(() => {
    if (reduced || duration <= 0) {
      current.current = target;
      setDisplay(target);
      return;
    }
    const from = current.current;
    if (from === target) return;
    let frame = 0;
    const startedAt = performance.now();
    const tick = (now: number) => {
      // The frame time can be a touch earlier than `startedAt`, so clamp to 0–1 (never below the start value).
      const p = Math.max(0, Math.min(1, (now - startedAt) / duration));
      const eased = 1 - Math.pow(1 - p, 4); // ease-out quart: quick start, gentle landing
      const next = p >= 1 ? target : from + (target - from) * eased;
      current.current = next;
      setDisplay(next);
      if (p < 1) frame = requestAnimationFrame(tick);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [target, duration, reduced]);

  return display;
}

/**
 * A number that counts up to `value`. Default display: Indian digit grouping ("1,23,456").
 * `decimals` keeps that many decimals; `prefix` / `suffix` wrap it ("97.3%").
 * Pass `format` for anything else — it receives the in-between number.
 */
export function AnimatedNumber({
  value,
  decimals = 0,
  prefix = '',
  suffix = '',
  format,
  duration,
  className = '',
}: {
  value: number;
  decimals?: number;
  prefix?: string;
  suffix?: string;
  format?: (n: number) => string;
  duration?: number;
  className?: string;
}) {
  const n = useCountUp(value, { duration });
  const text = format
    ? format(n)
    : `${prefix}${n.toLocaleString('en-IN', { minimumFractionDigits: decimals, maximumFractionDigits: decimals })}${suffix}`;
  return <span className={`tabular-nums ${className}`}>{text}</span>;
}

/** Money (in paise, like fmtMoney) that counts up. Shows whole rupees while moving, exact paise when it lands. */
export function AnimatedMoney({ minor, duration, className = '' }: { minor: number; duration?: number; className?: string }) {
  const n = useCountUp(minor, { duration });
  const landed = n === minor;
  return <span className={`tabular-nums ${className}`}>{fmtMoney(landed ? minor : Math.round(n / 100) * 100)}</span>;
}

/* -------------------------------------------------------------------------- */
/* Entrances                                                                   */
/* -------------------------------------------------------------------------- */

type BlockTag = 'div' | 'section' | 'ul' | 'ol' | 'li' | 'span' | 'tbody';

/** Children rise in one after another. `step` = gap between items in ms. */
export function Stagger({
  as = 'div',
  step = 45,
  className = '',
  style,
  children,
}: {
  as?: BlockTag;
  step?: number;
  className?: string;
  style?: CSSProperties;
  children: ReactNode;
}) {
  return createElement(
    as,
    { className: `cd-stagger ${className}`, style: { ...style, ['--cd-step' as string]: `${step}ms` } as CSSProperties },
    children,
  );
}

/** One block that rises in, optionally after `delay` ms. */
export function Rise({
  as = 'div',
  delay = 0,
  className = '',
  style,
  children,
}: {
  as?: BlockTag;
  delay?: number;
  className?: string;
  style?: CSSProperties;
  children: ReactNode;
}) {
  return createElement(as, { className: `cd-rise ${className}`, style: delay ? delayStyle(delay, style) : style }, children);
}

/** True once the element has been (at least 5%) on screen. */
export function useInView<T extends Element>(ref: RefObject<T>, { once = true, rootMargin = '0px 0px -8% 0px' } = {}): boolean {
  const reduced = useReducedMotion();
  const [inView, setInView] = useState(reduced);
  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    if (reduced || typeof IntersectionObserver === 'undefined') {
      setInView(true);
      return;
    }
    const io = new IntersectionObserver(
      ([entry]) => {
        if (entry.isIntersecting) {
          setInView(true);
          if (once) io.disconnect();
        } else if (!once) {
          setInView(false);
        }
      },
      { rootMargin, threshold: 0.05 },
    );
    io.observe(el);
    return () => io.disconnect();
  }, [ref, once, rootMargin, reduced]);
  return inView;
}

/** Fades up when scrolled into view (once). Use for content below the fold on long pages. */
export function Reveal({
  as = 'div',
  delay = 0,
  className = '',
  children,
}: {
  as?: BlockTag;
  delay?: number;
  className?: string;
  children: ReactNode;
}) {
  const ref = useRef<HTMLElement>(null);
  const visible = useInView(ref);
  return createElement(
    as,
    { ref, className: `cd-reveal ${visible ? 'is-visible' : ''} ${className}`, style: delay ? delayStyle(delay) : undefined },
    children,
  );
}

/* -------------------------------------------------------------------------- */
/* Ambient                                                                     */
/* -------------------------------------------------------------------------- */

/**
 * Slowly drifting colour glows. Place inside a `relative overflow-hidden` hero.
 * `colors` are CSS colours with alpha, e.g. ['rgb(90 112 245 / 0.5)', 'rgb(16 185 129 / 0.3)'].
 */
export function Aurora({ colors, opacity, className = '' }: { colors?: [string, string?, string?]; opacity?: number; className?: string }) {
  const style: Record<string, string | number> = {};
  if (colors?.[0]) style['--cd-a1'] = colors[0];
  if (colors?.[1]) style['--cd-a2'] = colors[1];
  if (colors?.[2]) style['--cd-a3'] = colors[2];
  if (opacity !== undefined) style['--cd-aurora-opacity'] = opacity;
  return (
    <div aria-hidden="true" className={`cd-aurora ${className}`} style={style as CSSProperties}>
      <span />
      <span />
      <span />
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Pointer spotlight                                                           */
/* -------------------------------------------------------------------------- */

let spotlightInstalled = false;

/** One shared listener that feeds --mx / --my to the nearest .cd-spotlight under the pointer. Call once at start-up. */
export function installPointerSpotlight(): void {
  if (spotlightInstalled || typeof window === 'undefined') return;
  spotlightInstalled = true;
  let frame = 0;
  let last: PointerEvent | null = null;
  const apply = () => {
    frame = 0;
    const e = last;
    if (!e || !(e.target instanceof Element)) return;
    const el = e.target.closest<HTMLElement>('.cd-spotlight');
    if (!el) return;
    const r = el.getBoundingClientRect();
    el.style.setProperty('--mx', `${Math.round(e.clientX - r.left)}px`);
    el.style.setProperty('--my', `${Math.round(e.clientY - r.top)}px`);
  };
  window.addEventListener(
    'pointermove',
    (e) => {
      if (e.pointerType === 'touch') return;
      last = e;
      if (!frame) frame = requestAnimationFrame(apply);
    },
    { passive: true },
  );
}

/* -------------------------------------------------------------------------- */
/* View transitions                                                            */
/* -------------------------------------------------------------------------- */

type ViewTransitionLike = { finished: Promise<void> };
type DocumentWithVT = Document & { startViewTransition?: (update: () => void) => ViewTransitionLike };

/**
 * Runs a state change as a smooth screen transition where the browser supports it.
 *   kind 'reveal' — the new look grows as a circle from `origin` (viewport px), e.g. the theme button.
 *   kind 'fade'   — quick cross-fade (e.g. language switch, signing in).
 * The update is applied synchronously (flushSync) so the browser captures the finished screen.
 * `holdMs` keeps the old frame a moment longer after the update, for changes that finish over a few
 * renders (e.g. signing in: the router moves to the home page right after the user is set).
 * Returns a promise that resolves as soon as the update has been applied (immediately without animation).
 * Falls back to a plain update (no animation) when unsupported or when reduced motion is on.
 */
export function withViewTransition(
  update: () => void,
  opts: { kind?: 'reveal' | 'fade'; origin?: { x: number; y: number }; holdMs?: number } = {},
): Promise<void> {
  const doc = typeof document !== 'undefined' ? (document as DocumentWithVT) : null;
  if (!doc || typeof doc.startViewTransition !== 'function' || prefersReducedMotion()) {
    update();
    return Promise.resolve();
  }
  const root = doc.documentElement;
  const kind = opts.kind ?? 'fade';
  root.dataset.cdVt = kind;
  if (opts.origin) {
    root.style.setProperty('--cd-vt-x', `${Math.round(opts.origin.x)}px`);
    root.style.setProperty('--cd-vt-y', `${Math.round(opts.origin.y)}px`);
  }
  return new Promise<void>((resolve) => {
    let applied = false;
    const apply = () => {
      if (applied) return;
      applied = true;
      try {
        flushSync(update);
      } finally {
        resolve();
      }
    };
    // Safety net: if the browser is slow to run the transition (busy or hidden tab), apply the change anyway.
    const guard = window.setTimeout(apply, 1500);
    try {
      const transition = doc.startViewTransition(async () => {
        window.clearTimeout(guard);
        apply();
        if (opts.holdMs) await new Promise((r) => window.setTimeout(r, opts.holdMs));
      });
      transition.finished
        .finally(() => {
          if (root.dataset.cdVt === kind) delete root.dataset.cdVt;
        })
        .catch(() => {});
    } catch {
      window.clearTimeout(guard);
      delete root.dataset.cdVt;
      apply();
    }
  });
}
