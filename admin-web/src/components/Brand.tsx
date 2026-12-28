import { useId } from 'react';

/**
 * ClassDesk monogram: an open "C" with a spark — the same mark is used for the
 * favicon (index.html) and drawn natively in the Flutter app (BrandMark widget).
 */
export function BrandMark({
  size = 32,
  className = '',
  animate = false,
}: {
  size?: number;
  className?: string;
  /** Draw the "C" in and pop the spark when the mark first appears (e.g. on the sign-in page). */
  animate?: boolean;
}) {
  const id = useId().replace(/:/g, '');
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 32 32"
      fill="none"
      aria-hidden="true"
      className={`shrink-0 drop-shadow-[0_6px_14px_rgba(68,83,226,0.35)] ${className}`}
    >
      <defs>
        <linearGradient id={`cd-g-${id}`} x1="0" y1="0" x2="32" y2="32" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#7E95F5" />
          <stop offset="0.55" stopColor="#4453E2" />
          <stop offset="1" stopColor="#2F379A" />
        </linearGradient>
        <linearGradient id={`cd-h-${id}`} x1="16" y1="0" x2="16" y2="16" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#fff" stopOpacity="0.28" />
          <stop offset="1" stopColor="#fff" stopOpacity="0" />
        </linearGradient>
      </defs>
      <rect width="32" height="32" rx="9" fill={`url(#cd-g-${id})`} />
      <rect width="32" height="16" rx="9" fill={`url(#cd-h-${id})`} />
      <rect x="0.5" y="0.5" width="31" height="31" rx="8.5" stroke="#fff" strokeOpacity="0.16" />
      {animate ? (
        <>
          {/* pathLength=1 lets the stroke draw from empty (offset 1) to full (offset 0). */}
          <path
            d="M21.1 11.2A7 7 0 1 0 21.1 20.8"
            stroke="#fff"
            strokeWidth="2.6"
            strokeLinecap="round"
            pathLength={1}
            strokeDasharray="1 1"
            strokeDashoffset={0}
            className="cd-ring-draw"
            style={{ ['--cd-ring-from' as string]: 1, ['--cd-delay' as string]: '150ms' }}
          />
          <circle
            cx="22.4"
            cy="16"
            r="1.9"
            fill="#C7D2FE"
            className="cd-pop"
            style={{ transformBox: 'fill-box', transformOrigin: 'center', ['--cd-delay' as string]: '950ms' }}
          />
        </>
      ) : (
        <>
          <path d="M21.1 11.2A7 7 0 1 0 21.1 20.8" stroke="#fff" strokeWidth="2.6" strokeLinecap="round" />
          <circle cx="22.4" cy="16" r="1.9" fill="#C7D2FE" />
        </>
      )}
    </svg>
  );
}

export function BrandLogo({
  subtitle,
  tone = 'default',
  size = 32,
  animate = false,
}: {
  subtitle?: string;
  tone?: 'default' | 'inverse';
  size?: number;
  animate?: boolean;
}) {
  const inverse = tone === 'inverse';
  return (
    <div className="flex min-w-0 items-center gap-2.5">
      <BrandMark size={size} animate={animate} />
      <div className="min-w-0 leading-tight">
        <div
          className={`font-display text-[15px] font-extrabold tracking-[-0.02em] ${inverse ? 'text-white' : 'text-slate-900 dark:text-white'}`}
        >
          ClassDesk
        </div>
        {subtitle && (
          <div className={`truncate text-[11px] font-medium ${inverse ? 'text-white/60' : 'text-slate-500 dark:text-slate-400'}`}>
            {subtitle}
          </div>
        )}
      </div>
    </div>
  );
}
