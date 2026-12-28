import type { TooltipProps } from 'recharts';
import type { NameType, ValueType } from 'recharts/types/component/DefaultTooltipContent';
import { prefersReducedMotion } from '../lib/motion';

/** Chart palette — hex values mirror the design tokens in index.css. */
export const chartColors = {
  brand: '#5A70F5',
  brandDeep: '#4453E2',
  brandSoft: '#AABBF7',
  violet: '#7D68F0',
  emerald: '#10B981',
  amber: '#F59E0B',
  sky: '#0EA5E9',
  rose: '#F43F5E',
  axis: '#9BA1AC',
  grid: 'rgba(155, 161, 172, 0.22)',
} as const;

export const categoricalPalette = [chartColors.brand, chartColors.emerald, chartColors.amber, chartColors.sky, chartColors.violet];

export const axisTick = { fontSize: 11, fill: chartColors.axis } as const;

/**
 * Shared draw-in timing for recharts series, so every chart animates the same way:
 *   <Area {...chartMotion()} …/>   <Bar {...chartMotion(120)} …/>
 * Turned off when the device asks for reduced motion.
 */
export function chartMotion(delay = 0) {
  const off = prefersReducedMotion();
  return {
    isAnimationActive: !off,
    animationBegin: delay,
    animationDuration: 900,
    animationEasing: 'ease-out' as const,
  };
}

/** Hover dot for line / area charts: a ring in the series colour. */
export function chartActiveDot(color: string = chartColors.brand) {
  return { r: 5, strokeWidth: 2.5, stroke: '#fff', fill: color, className: 'drop-shadow-sm' };
}

/** Cursor for bar charts: a soft column behind the hovered bar. */
export const chartBarCursor = { fill: 'rgba(90, 112, 245, 0.06)', radius: 8 } as const;

/**
 * Vertical gradient for area / bar fills. Put it inside the chart's <defs>:
 *   <defs><ChartGradient id="att" color={chartColors.emerald} /></defs>  →  fill="url(#att)"
 */
export function ChartGradient({ id, color, from = 0.32, to = 0 }: { id: string; color: string; from?: number; to?: number }) {
  return (
    <linearGradient id={id} x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stopColor={color} stopOpacity={from} />
      <stop offset="100%" stopColor={color} stopOpacity={to} />
    </linearGradient>
  );
}

export function ChartTooltip({
  active,
  payload,
  label,
  valueFormatter,
  labelFormatter,
}: TooltipProps<ValueType, NameType> & {
  valueFormatter?: (value: number) => string;
  labelFormatter?: (label: string) => string;
}) {
  if (!active || !payload || payload.length === 0) return null;
  const heading = label !== undefined && label !== '' ? (labelFormatter ? labelFormatter(String(label)) : String(label)) : null;
  return (
    <div className="cd-popover cd-fade min-w-[150px] bg-surface/90 px-3 py-2.5 text-xs backdrop-blur-md backdrop-saturate-150 dark:bg-surface/85">
      {heading && <div className="mb-1.5 font-semibold text-slate-900 dark:text-white">{heading}</div>}
      <div className="space-y-1">
        {payload.map((p, i) => {
          const raw = typeof p.value === 'number' ? p.value : Number(p.value);
          const color = (p.color as string | undefined) ?? (p.payload as { fill?: string } | undefined)?.fill ?? chartColors.brand;
          return (
            <div key={i} className="flex items-center justify-between gap-4">
              <span className="flex items-center gap-1.5 text-slate-500 dark:text-slate-400">
                <span className="h-2 w-2 rounded-full ring-2 ring-white/70 dark:ring-white/10" style={{ background: color }} />
                {p.name}
              </span>
              <span className="font-semibold tabular-nums text-slate-900 dark:text-white">
                {Number.isFinite(raw) && valueFormatter ? valueFormatter(raw) : String(p.value)}
              </span>
            </div>
          );
        })}
      </div>
    </div>
  );
}
