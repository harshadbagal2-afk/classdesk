import { createContext, useContext, useEffect, useMemo, useRef, useState, useCallback, type ReactNode } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertCircle, CheckCircle2, Info, X } from 'lucide-react';
import { accessFor, type Access } from '../lib/access';
import { prefersReducedMotion, useReducedMotion, withViewTransition } from '../lib/motion';
import { preloadPage } from './pages';
import {
  ApiClientError, apiRequest, consumeRefreshedUser, ensureAccessToken, getStoredRefreshToken, hasActiveAccessToken,
  readUserHint, saveUserHint, setAuthTokens, setImpersonatedTenantId, setModuleDisabledHandler, setUnauthorizedHandler,
} from '../lib/api';
import { showInOpenDialog } from '../lib/dialogErrors';
import {
  getLang, hasStoredLang, isSupportedLang, LANG_STORAGE_KEY, setCurrentLang, tr, translate, type LegacyKey, type SupportedLang,
} from '../lib/i18n';
import { setCurrentInstituteType, termsFor, type InstituteType, type Terms } from '../lib/terms';
import type { AcademicYear, AuthTokenResponse, UserSummary } from '../types/api';

/* ---------- Theme ---------- */
interface ThemeContextValue {
  dark: boolean;
  toggle: () => void;
}
const ThemeContext = createContext<ThemeContextValue>({ dark: false, toggle: () => {} });

export function ThemeProvider({ children }: { children: ReactNode }) {
  const [dark, setDark] = useState(() => localStorage.getItem('classdesk_theme') === 'dark');

  useEffect(() => {
    document.documentElement.classList.toggle('dark', dark);
    localStorage.setItem('classdesk_theme', dark ? 'dark' : 'light');
  }, [dark]);

  const toggle = useCallback(() => {
    setDark((d) => {
      const next = !d;
      // Apply at once (not after the next paint) so the light/dark screen transition captures the new look.
      document.documentElement.classList.toggle('dark', next);
      return next;
    });
  }, []);

  return (
    <ThemeContext.Provider value={{ dark, toggle }}>
      {children}
    </ThemeContext.Provider>
  );
}
export const useTheme = () => useContext(ThemeContext);

/* ---------- i18n ---------- */
interface I18nValue {
  lang: SupportedLang;
  /** Switch language. `persist: false` applies it without saving it to the account (used when adopting the account's own choice). */
  setLang: (l: SupportedLang, opts?: { persist?: boolean }) => void;
  t: (k: LegacyKey) => string;
}
const I18nContext = createContext<I18nValue>({ lang: 'en', setLang: () => {}, t: (k) => k });

/** Save the choice on the signed-in account so the website and the mobile app follow it everywhere. */
function saveLanguageToAccount(lang: SupportedLang) {
  if (!getStoredRefreshToken()) return;
  apiRequest('/auth/me/language', { method: 'PUT', body: JSON.stringify({ language: lang }) }).catch(() => {});
}

export function I18nProvider({ children }: { children: ReactNode }) {
  const [lang, setLangState] = useState<SupportedLang>(() => getLang());
  // Keep the module-level language (used by tr()) in step before children render.
  if (getLang() !== lang) setCurrentLang(lang);

  useEffect(() => {
    setCurrentLang(lang);
  }, [lang]);

  const setLang = useCallback((l: SupportedLang, opts?: { persist?: boolean }) => {
    setCurrentLang(l);
    localStorage.setItem(LANG_STORAGE_KEY, l);
    setLangState(l);
    if (opts?.persist !== false) saveLanguageToAccount(l);
  }, []);
  const t = useCallback((k: LegacyKey) => translate(lang, k), [lang]);
  return <I18nContext.Provider value={{ lang, setLang, t }}>{children}</I18nContext.Provider>;
}
export const useI18n = () => useContext(I18nContext);

/* ---------- Toast ---------- */
type ToastKind = 'success' | 'error' | 'info';
interface ToastItem {
  id: number;
  kind: ToastKind;
  /** Short heading; null when the text is a plain sentence from the page. */
  title: string | null;
  /** What happened — for errors, every exact reason (already translated). */
  lines: string[];
  /** How long it stays. */
  ms: number;
  leaving?: boolean;
}

/** How long each toast stays (the countdown line shows it; hovering pauses it). */
const TOAST_MS: Record<ToastKind, number> = { success: 4200, info: 4200, error: 6500 };
interface ToastContextValue {
  /**
   * Shows a short message. For a failed request, pass the caught error itself — `push('error', e)` —
   * and the toast names the kind of problem ("Please check", "Not allowed", "No connection"…) and
   * lists the exact reasons. `fallback` is shown only for errors that didn't come from the server.
   * While a dialog is open, errors appear inside that dialog instead (see lib/dialogErrors).
   */
  push: (kind: ToastKind, message: unknown, fallback?: string) => void;
}
const ToastContext = createContext<ToastContextValue>({ push: () => {} });

const TOAST_STYLE: Record<ToastKind, { icon: ReactNode; chip: string; timer: string }> = {
  success: {
    icon: <CheckCircle2 className="h-4 w-4" />,
    chip: 'bg-linear-to-b from-emerald-50 to-emerald-100/70 text-emerald-600 ring-1 ring-inset ring-emerald-500/15 dark:from-emerald-500/20 dark:to-emerald-500/10 dark:text-emerald-300',
    timer: 'bg-emerald-500/60',
  },
  error: {
    icon: <AlertCircle className="h-4 w-4" />,
    chip: 'bg-linear-to-b from-rose-50 to-rose-100/70 text-rose-600 ring-1 ring-inset ring-rose-500/15 dark:from-rose-500/20 dark:to-rose-500/10 dark:text-rose-300',
    timer: 'bg-rose-500/60',
  },
  info: {
    icon: <Info className="h-4 w-4" />,
    chip: 'bg-linear-to-b from-indigo-50 to-indigo-100/70 text-indigo-600 ring-1 ring-inset ring-indigo-500/15 dark:from-indigo-500/20 dark:to-indigo-500/10 dark:text-indigo-300',
    timer: 'bg-indigo-500/60',
  },
};

/** Heading for a failed request: the kind of problem. The reasons below it say exactly what. */
function errorTitle(status: number): string {
  if (status === 0) return tr('No connection');
  if (status === 400 || status === 409 || status === 422) return tr('Please check');
  if (status === 401) return tr('Session expired');
  if (status === 403) return tr('Not allowed');
  if (status === 404) return tr('Not found');
  if (status === 413) return tr('File too large');
  if (status === 429) return tr('Too many attempts');
  return tr('Something went wrong');
}

/** Heading and lines for what was pushed; null for something cancelled on purpose (nothing to show). */
function describeToast(kind: ToastKind, message: unknown, fallback?: string): { title: string | null; lines: string[] } | null {
  if (typeof message === 'string') {
    // A sentence from the page already says what happened, so errors don't get a vague heading on top.
    const title = kind === 'success' ? tr('Done') : kind === 'info' ? tr('Heads up') : null;
    return { title, lines: [tr(message)] };
  }
  if (message instanceof DOMException && message.name === 'AbortError') return null;
  if (message instanceof ApiClientError) return { title: errorTitle(message.status), lines: message.reasons };
  return { title: tr('Something went wrong'), lines: [fallback ? tr(fallback) : tr('Something went wrong. Please try again.')] };
}

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const reduced = useReducedMotion();
  // Slide out first, then remove.
  const dismiss = useCallback((id: number) => {
    setToasts((prev) => prev.map((x) => (x.id === id && !x.leaving ? { ...x, leaving: true } : x)));
    window.setTimeout(() => setToasts((prev) => prev.filter((x) => x.id !== id)), prefersReducedMotion() ? 0 : 200);
  }, []);
  const push = useCallback((kind: ToastKind, message: unknown, fallback?: string) => {
    const shown = describeToast(kind, message, fallback);
    if (!shown) return;
    const id = Date.now() + Math.random();
    // An error while a dialog is open is shown inside it, where the person is looking.
    if (kind === 'error' && showInOpenDialog({ id, ...shown })) return;
    // Several reasons need a little longer to read.
    const ms = Math.min(12_000, TOAST_MS[kind] + Math.max(0, shown.lines.length - 1) * 1500);
    setToasts((prev) => [...prev.slice(-3), { id, kind, ms, ...shown }]);
    // Normally the countdown line closes the toast when it runs out (so hovering pauses it).
    // With reduced motion there is no countdown animation, so use a plain timer.
    if (prefersReducedMotion()) window.setTimeout(() => dismiss(id), ms);
  }, [dismiss]);

  return (
    <ToastContext.Provider value={{ push }}>
      {children}
      <div
        role="region"
        aria-live="polite"
        aria-label={tr('Notifications')}
        className="pointer-events-none fixed bottom-4 right-4 left-4 z-[70] flex flex-col items-end gap-2 sm:left-auto"
      >
        {toasts.map((t) => {
          const style = TOAST_STYLE[t.kind];
          return (
            <div
              key={t.id}
              role={t.kind === 'error' ? 'alert' : 'status'}
              data-state={t.leaving ? 'closed' : 'open'}
              className="cd-popover cd-toast pointer-events-auto relative flex w-full max-w-sm items-start gap-3 overflow-hidden py-3 pl-3 pr-2"
            >
              <span className={`cd-pop mt-px flex h-7 w-7 shrink-0 items-center justify-center rounded-lg ${style.chip}`} style={{ ['--cd-delay' as string]: '90ms' }}>
                {style.icon}
              </span>
              <div className="min-w-0 flex-1 pt-0.5">
                {t.title && <p className="text-[13px] font-semibold text-slate-900 dark:text-white">{t.title}</p>}
                {t.lines.length > 1 ? (
                  <ul className="mt-1 list-disc space-y-0.5 pl-4 text-[12.5px] leading-relaxed text-slate-600 marker:text-slate-400 dark:text-slate-300">
                    {t.lines.map((line, i) => <li key={i}>{line}</li>)}
                  </ul>
                ) : (
                  <p
                    className={
                      t.title
                        ? 'mt-0.5 text-[12.5px] leading-relaxed text-slate-600 dark:text-slate-300'
                        : 'text-[13px] font-medium leading-snug text-slate-800 dark:text-slate-100'
                    }
                  >
                    {t.lines[0]}
                  </p>
                )}
              </div>
              <button
                type="button"
                aria-label={tr('Dismiss')}
                onClick={() => dismiss(t.id)}
                className="rounded-md p-1 text-slate-400 transition-colors hover:bg-slate-100 hover:text-slate-700 dark:hover:bg-white/[0.06] dark:hover:text-slate-200 cursor-pointer"
              >
                <X className="h-3.5 w-3.5" />
              </button>
              <span
                aria-hidden="true"
                className={`cd-toast-timer absolute bottom-0 left-0 h-[2px] w-full ${style.timer}`}
                style={{ ['--cd-toast-ms' as string]: `${t.ms}ms` }}
                onAnimationEnd={reduced ? undefined : () => dismiss(t.id)}
              />
            </div>
          );
        })}
      </div>
    </ToastContext.Provider>
  );
}
export const useToast = () => useContext(ToastContext);

/* ---------- Auth ---------- */
export interface ActiveTenantMeta {
  id: string;
  name: string;
  code: string;
  instituteType?: InstituteType;
  /** The institute's switched-on features when the super admin entered (refreshed from /auth/me right after). */
  enabledModules?: string[] | null;
}
const TENANT_META_KEY = 'cd_impersonated_tenant_meta';

function readStoredTenantMeta(): ActiveTenantMeta | null {
  try {
    const raw = sessionStorage.getItem(TENANT_META_KEY);
    return raw ? (JSON.parse(raw) as ActiveTenantMeta) : null;
  } catch {
    return null;
  }
}

interface AuthContextValue {
  user: UserSummary | null;
  loading: boolean;
  isSuperAdmin: boolean;
  isSchoolAdmin: boolean;
  isAdmin: boolean;
  isAccountant: boolean;
  isTeacher: boolean;
  /** Signed in as a student (and not staff). */
  isStudent: boolean;
  /** Signed in as a parent (and not staff). */
  isParent: boolean;
  /** Which pages this person can open and where they land — see lib/access.ts. */
  access: Access;
  activeTenant: ActiveTenantMeta | null;
  enterTenant: (tenant: ActiveTenantMeta) => void;
  exitTenant: () => void;
  login: (identifier: string, password: string) => Promise<UserSummary>;
  logout: () => Promise<void>;
  logoutAll: () => Promise<void>;
  refreshProfile: () => Promise<void>;
}
const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  // On page refresh (F5), hydrate immediately from the valid tab access token + cached user hint
  // so the workspace paints in 0ms instead of blocking on a serial /auth/refresh -> /auth/me waterfall.
  const initialHydratedUser = useMemo(
    () => (hasActiveAccessToken() ? readUserHint<UserSummary>() : null),
    [],
  );
  const [user, setUser] = useState<UserSummary | null>(() => initialHydratedUser);
  const [activeTenant, setActiveTenant] = useState<ActiveTenantMeta | null>(() => readStoredTenantMeta());
  const [loading, setLoading] = useState(() => !initialHydratedUser);
  const qc = useQueryClient();
  const { setLang } = useI18n();

  // Server messages are translated outside React; they need the institute's words too ("batch", not "section").
  const instituteType = activeTenant?.instituteType ?? user?.instituteType ?? 'School';
  useEffect(() => setCurrentInstituteType(instituteType), [instituteType]);

  /**
   * One language per person across web and app: if this browser never picked one, use the account's;
   * if it did and the account differs, save this browser's choice to the account.
   */
  const syncLanguage = useCallback((u: UserSummary) => {
    const saved = u.preferredLanguage;
    if (!hasStoredLang()) {
      if (isSupportedLang(saved) && saved !== getLang()) setLang(saved, { persist: false });
    } else if (saved !== getLang()) {
      setLang(getLang());
    }
  }, [setLang]);

  const clearSession = useCallback(() => {
    setAuthTokens(null, null);
    saveUserHint(null);
    setImpersonatedTenantId(null);
    sessionStorage.removeItem(TENANT_META_KEY);
    localStorage.removeItem('classdesk_year_id');
    setActiveTenant(null);
    setUser(null);
    qc.clear();
  }, [qc]);

  /**
   * The profile as seen from where the super admin now works — inside an institute it carries that institute's
   * features. Until it answers, the features known on entering are used; only the latest answer counts.
   */
  const profileRequest = useRef(0);
  const reloadProfile = useCallback((switchedInstitute: boolean) => {
    const request = ++profileRequest.current;
    if (switchedInstitute) setUser((u) => (u ? { ...u, enabledModules: null } : u));
    apiRequest<UserSummary>('/auth/me')
      .then((me) => {
        if (request === profileRequest.current) setUser(me);
      })
      .catch(() => {});
  }, []);

  const enterTenant = useCallback((tenant: ActiveTenantMeta) => {
    setImpersonatedTenantId(tenant.id);
    sessionStorage.setItem(TENANT_META_KEY, JSON.stringify(tenant));
    localStorage.removeItem('classdesk_year_id');
    setActiveTenant(tenant);
    qc.clear();
    reloadProfile(true);
  }, [qc, reloadProfile]);

  const exitTenant = useCallback(() => {
    setImpersonatedTenantId(null);
    sessionStorage.removeItem(TENANT_META_KEY);
    localStorage.removeItem('classdesk_year_id');
    setActiveTenant(null);
    qc.clear();
    reloadProfile(true);
  }, [qc, reloadProfile]);

  // A feature switched off while a page was open: fetch the profile again (at most every few seconds),
  // so the menus drop it and the page explains why it's gone.
  useEffect(() => {
    let last = 0;
    setModuleDisabledHandler(() => {
      if (Date.now() - last < 5000) return;
      last = Date.now();
      reloadProfile(false);
    });
    return () => setModuleDisabledHandler(null);
  }, [reloadProfile]);

  useEffect(() => {
    setUnauthorizedHandler(clearSession);
    (async () => {
      const applyUser = (me: UserSummary) => {
        setUser(me);
        saveUserHint(me);
        syncLanguage(me);
        if (!me.roles.includes('SUPER_ADMIN')) {
          setImpersonatedTenantId(null);
          sessionStorage.removeItem(TENANT_META_KEY);
          setActiveTenant(null);
        }
      };

      const hadAccess = hasActiveAccessToken();
      const token = await ensureAccessToken();
      if (token) {
        // When we just ran /auth/refresh, it already returned the fresh user profile — no extra /auth/me needed
        // unless Super Admin is impersonating a tenant (where /auth/me returns that institute's enabledModules).
        const refreshedUser = consumeRefreshedUser();
        const isImpersonating = Boolean(readStoredTenantMeta());
        if (refreshedUser && !isImpersonating) {
          applyUser(refreshedUser);
        } else {
          if (refreshedUser) applyUser(refreshedUser);
          try {
            const me = await apiRequest<UserSummary>('/auth/me');
            applyUser(me);
          } catch (err) {
            // Only drop the session on actual auth failures (401/403) or when we had no hydrated user yet.
            if (!hadAccess || (err instanceof ApiClientError && (err.status === 401 || err.status === 403))) {
              clearSession();
            }
          }
        }
      } else if (initialHydratedUser) {
        clearSession();
      }
      setLoading(false);
    })();
  }, [clearSession, syncLanguage, initialHydratedUser]);

  const login = async (identifier: string, password: string) => {
    setImpersonatedTenantId(null);
    sessionStorage.removeItem(TENANT_META_KEY);
    localStorage.removeItem('classdesk_year_id');
    setActiveTenant(null);
    qc.clear();
    const res = await apiRequest<AuthTokenResponse>('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ identifier, password, deviceInfo: 'admin-web' }),
      retry: false,
    });
    setAuthTokens(res.accessToken, res.refreshToken, res.accessTokenExpiresAtUtc);
    saveUserHint(res.user);
    const enter = () => {
      setUser(res.user);
      syncLanguage(res.user);
    };
    if (res.user.mustChangePassword) {
      enter();
    } else {
      // Fetch the first screen's code while still on the sign-in page (never waits more than 450ms),
      // then cross-fade into the app. Resolves once the user is set, so the caller can navigate as before.
      await Promise.race([preloadPage(accessFor(res.user.roles, false, res.user.enabledModules).homePath), new Promise((r) => window.setTimeout(r, 450))]);
      await withViewTransition(enter, { kind: 'fade', holdMs: 60 });
    }
    return res.user;
  };

  const logout = async () => {
    try {
      const refresh = getStoredRefreshToken();
      if (refresh) {
        await apiRequest('/auth/logout', { method: 'POST', body: JSON.stringify({ refreshToken: refresh }), retry: false });
      }
    } finally {
      clearSession();
    }
  };

  const logoutAll = async () => {
    try {
      await apiRequest('/auth/logout-all', { method: 'POST', retry: false });
    } finally {
      clearSession();
    }
  };

  const refreshProfile = async () => {
    const request = ++profileRequest.current;
    const me = await apiRequest<UserSummary>('/auth/me');
    if (request === profileRequest.current) setUser(me);
  };

  const roles = user?.roles ?? [];
  const isSuperAdmin = roles.includes('SUPER_ADMIN');
  const isSchoolAdmin = roles.includes('ADMIN');
  const isAdmin = isSuperAdmin || isSchoolAdmin;
  const isAccountant = roles.includes('ACCOUNTANT');
  const isTeacher = roles.includes('TEACHER');
  // Features switched on for the institute. A super admin inside one gets that institute's (from /auth/me
  // once it answers, until then from the moment they entered).
  const enabledModules = isSuperAdmin
    ? (activeTenant ? user?.enabledModules ?? activeTenant.enabledModules ?? null : null)
    : user?.enabledModules ?? null;
  // Compared by content ('*' = the server didn't say, so everything counts as on).
  const modulesKey = enabledModules ? enabledModules.join(',') : '*';
  const access = useMemo(
    () => accessFor(user?.roles, Boolean(activeTenant), modulesKey === '*' ? null : modulesKey.split(',').filter(Boolean)),
    [user?.roles, activeTenant, modulesKey],
  );
  const { isStudent, isParent } = access;

  return (
    <AuthContext.Provider value={{ user, loading, isSuperAdmin, isSchoolAdmin, isAdmin, isAccountant, isTeacher, isStudent, isParent, access, activeTenant, enterTenant, exitTenant, login, logout, logoutAll, refreshProfile }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}

/**
 * Wording for the current institute: "section" vs "batch", "teacher" vs "faculty", etc.
 * A super admin working inside an institute gets that institute's words.
 */
export function useTerms(): Terms {
  const { user, activeTenant } = useAuth();
  const { lang } = useI18n();
  return termsFor(activeTenant?.instituteType ?? user?.instituteType ?? 'School', lang);
}

/* ---------- Academic Year ---------- */
interface AcademicYearValue {
  years: AcademicYear[];
  selectedYearId: string | null;
  selectedYear: AcademicYear | null;
  setSelectedYearId: (id: string) => void;
  isLoading: boolean;
}
const AcademicYearContext = createContext<AcademicYearValue>({
  years: [],
  selectedYearId: null,
  selectedYear: null,
  setSelectedYearId: () => {},
  isLoading: false,
});

export function AcademicYearProvider({ children }: { children: ReactNode }) {
  const { user, isSuperAdmin, isAdmin, isAccountant, isTeacher, activeTenant } = useAuth();
  const canLoadYears = Boolean(
    user &&
    !user.mustChangePassword &&
    (isAdmin || isAccountant || isTeacher) &&
    (!isSuperAdmin || Boolean(activeTenant)),
  );
  const [selectedYearId, setSelectedYearIdState] = useState<string | null>(() => localStorage.getItem('classdesk_year_id'));

  const { data: years = [], isLoading } = useQuery({
    queryKey: ['academic-years', activeTenant?.id ?? user?.tenantId ?? 'none'],
    queryFn: () => apiRequest<AcademicYear[]>('/academics/years'),
    enabled: canLoadYears,
  });

  useEffect(() => {
    if (years.length === 0) return;
    const stillValid = years.some((y) => y.id === selectedYearId);
    if (!stillValid) {
      const active = years.find((y) => y.isActive) ?? years[0];
      setSelectedYearIdState(active.id);
      localStorage.setItem('classdesk_year_id', active.id);
    }
  }, [years, selectedYearId]);

  const setSelectedYearId = (id: string) => {
    setSelectedYearIdState(id);
    localStorage.setItem('classdesk_year_id', id);
  };

  // Never expose a stale academicYearId belonging to a previously viewed tenant/session
  const resolvedYearId = years.some((y) => y.id === selectedYearId)
    ? selectedYearId
    : (years.find((y) => y.isActive)?.id ?? years[0]?.id ?? null);
  const selectedYear = years.find((y) => y.id === resolvedYearId) ?? null;

  return (
    <AcademicYearContext.Provider value={{ years, selectedYearId: resolvedYearId, selectedYear, setSelectedYearId, isLoading }}>
      {children}
    </AcademicYearContext.Provider>
  );
}
export const useAcademicYear = () => useContext(AcademicYearContext);
