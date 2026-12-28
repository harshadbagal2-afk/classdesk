import { useEffect, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { NavLink, useLocation, useNavigate } from 'react-router-dom';
import { useIsFetching } from '@tanstack/react-query';
import {
  ArrowLeft, Award, BarChart3, Bell, BellOff, BookMarked, Building2, CalendarCheck2, CalendarDays, Check, ChevronDown, ClipboardCheck,
  CreditCard, GraduationCap, Handshake, House, Languages, Laptop, Layers, LayoutDashboard, LogOut, Megaphone, Menu, MonitorSmartphone,
  Moon, PanelLeftClose, PanelLeftOpen, PenSquare, Search, Settings, ShieldCheck, Sun, UserCheck, Users, Video, Wallet, X,
} from 'lucide-react';
import { prefetchPage, prefetchPagesWhenIdle } from '../app/pages';
import { useAcademicYear, useAuth, useI18n, useTerms, useTheme } from '../app/providers';
import { ChildSwitcher } from '../features/family/family';
import type { Terms } from '../lib/terms';
import { apiRequest } from '../lib/api';
import { LANGUAGES, localeTag, tr, type SupportedLang } from '../lib/i18n';
import { delayStyle, usePresence, useSlidingIndicator, withViewTransition } from '../lib/motion';
import { BrandLogo, BrandMark } from './Brand';
import { CommandPalette, type PaletteNavItem } from './CommandPalette';
import { Avatar, IconButton, Kbd } from './ui';

interface NavItem {
  to: string;
  label: string;
  icon: ReactNode;
}

interface NavGroup {
  heading?: string;
  items: NavItem[];
}

interface NotificationItem {
  id: string;
  title: string;
  body: string;
  createdAtUtc: string;
}

const ICON = 'h-[16px] w-[16px]';

type Popover = 'none' | 'notifications' | 'profile' | 'language';

function timeAgo(iso: string) {
  const diff = Date.now() - new Date(iso).getTime();
  if (Number.isNaN(diff)) return '';
  const m = Math.round(diff / 60_000);
  if (m < 1) return tr('Just now');
  if (m < 60) return tr('{m}m ago', { m });
  const h = Math.round(m / 60);
  if (h < 24) return tr('{h}h ago', { h });
  const d = Math.round(h / 24);
  if (d < 7) return tr('{d}d ago', { d });
  return new Date(iso).toLocaleDateString(localeTag(), { day: 'numeric', month: 'short' });
}

/** Role shown under the user's name (rendered with `capitalize`). */
function roleName(role: string | undefined, T: Terms) {
  switch (role) {
    case 'SUPER_ADMIN': return tr('Super Admin');
    case 'ADMIN': return tr('Admin');
    case 'ACCOUNTANT': return tr('Accountant');
    case 'TEACHER': return T.Teacher;
    case 'STUDENT': return tr('Student');
    case 'PARENT': return tr('Parent');
    default: return (role ?? '').replace(/_/g, ' ').toLowerCase();
  }
}

const isMac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);

/* -------------------------------------------------------------------------- */
/* Sidebar menu                                                                */
/* -------------------------------------------------------------------------- */

/** The menu, with one highlight that glides to the current page. */
function SidebarNav({ groups, compact, onNavigate }: { groups: NavGroup[]; compact: boolean; onNavigate?: () => void }) {
  const navRef = useRef<HTMLElement>(null);
  const { pathname } = useLocation();
  const { box, animate } = useSlidingIndicator(navRef, 'a[aria-current="page"]', 'a', [
    pathname,
    compact,
    groups.map((g) => g.items.map((i) => i.to + i.label).join(',')).join('|'),
  ]);

  return (
    <nav ref={navRef} className={`relative flex-1 overflow-y-auto overflow-x-hidden pb-3 pt-1 ${compact ? 'px-2' : 'px-3'}`} aria-label={tr('Main')}>
      {box && (
        <span
          aria-hidden="true"
          className="cd-nav-indicator bg-indigo-50 shadow-[inset_0_0_0_1px_rgb(68_83_226/0.08)] dark:bg-indigo-500/[0.13] dark:shadow-[inset_0_0_0_1px_rgb(126_149_245/0.12)]"
          style={{
            width: box.w,
            height: box.h,
            transform: `translate(${box.x}px, ${box.y}px)`,
            transition: animate ? undefined : 'none',
          }}
        >
          {!compact && (
            <span className="absolute left-0 top-1/2 h-4 w-[3px] -translate-y-1/2 rounded-r-full bg-linear-to-b from-indigo-500 to-violet-500 dark:from-indigo-400 dark:to-violet-400" />
          )}
        </span>
      )}

      {groups.map((group, idx) => (
        <div key={group.heading ?? `g${idx}`} className={idx > 0 ? (compact ? 'mt-2 border-t border-line pt-2' : 'mt-4') : ''}>
          {!compact && group.heading && (
            <div className="cd-fade mb-1 px-2.5 text-[10.5px] font-semibold uppercase tracking-[0.08em] text-slate-400 dark:text-slate-500" style={delayStyle(40)}>
              {group.heading}
            </div>
          )}
          <div className="space-y-px">
            {group.items.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.to === '/me'}
                title={compact ? item.label : undefined}
                aria-label={compact ? item.label : undefined}
                onClick={onNavigate}
                // Start loading the page's code a moment before the click, so it opens instantly.
                onPointerEnter={() => prefetchPage(item.to)}
                onFocus={() => prefetchPage(item.to)}
                onTouchStart={() => prefetchPage(item.to)}
                className={({ isActive }) =>
                  `group relative flex items-center rounded-lg text-[13px] transition-[background-color,color] duration-200 ${
                    compact ? 'h-9 justify-center' : 'h-8 gap-2.5 px-2.5'
                  } ${
                    isActive
                      ? `font-semibold text-indigo-700 dark:text-indigo-200 ${box ? '' : 'bg-indigo-50 dark:bg-indigo-500/[0.12]'}`
                      : 'font-medium text-slate-600 hover:bg-slate-100/80 hover:text-slate-900 dark:text-slate-400 dark:hover:bg-white/[0.05] dark:hover:text-slate-100'
                  }`
                }
              >
                {({ isActive }) => (
                  <>
                    <span
                      className={`transition-[color,scale] duration-300 ease-spring group-hover:scale-110 group-active:scale-95 ${
                        isActive
                          ? 'text-indigo-600 dark:text-indigo-300'
                          : 'text-slate-400 group-hover:text-slate-600 dark:text-slate-500 dark:group-hover:text-slate-300'
                      }`}
                    >
                      {item.icon}
                    </span>
                    {!compact && (
                      <span className="cd-fade flex-1 truncate" style={delayStyle(40)}>
                        {item.label}
                      </span>
                    )}
                  </>
                )}
              </NavLink>
            ))}
          </div>
        </div>
      ))}
    </nav>
  );
}

/* -------------------------------------------------------------------------- */
/* Shell                                                                       */
/* -------------------------------------------------------------------------- */

export function AppShell({ children }: { children: ReactNode }) {
  const { user, isSuperAdmin, isParent, access, activeTenant, exitTenant, logout, logoutAll } = useAuth();
  // Students and parents have no record search (it looks up students, staff and invoices).
  const searchEnabled = access.portal !== 'family';
  const { dark, toggle } = useTheme();
  const { years, selectedYearId, setSelectedYearId } = useAcademicYear();
  const { lang, setLang } = useI18n();
  // School vs coaching wording, already in the chosen language.
  const T = useTerms();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const mainRef = useRef<HTMLElement>(null);
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [collapsed, setCollapsed] = useState(() => localStorage.getItem('classdesk_sidebar_collapsed') === 'true');
  const [popover, setPopover] = useState<Popover>('none');
  const [searchOpen, setSearchOpen] = useState(false);
  const [notifs, setNotifs] = useState<NotificationItem[] | null>(null);
  const [scrolled, setScrolled] = useState(false);

  // Exit animations: these stay on screen a moment after closing.
  const drawer = usePresence(sidebarOpen, 230);
  const langMenu = usePresence(popover === 'language', 140);
  const notifMenu = usePresence(popover === 'notifications', 140);
  const profileMenu = usePresence(popover === 'profile', 140);

  // Slim moving line under the top bar while data loads (only if it takes a moment).
  const fetching = useIsFetching() > 0;
  const [showProgress, setShowProgress] = useState(false);
  useEffect(() => {
    if (!fetching) {
      setShowProgress(false);
      return;
    }
    const t = window.setTimeout(() => setShowProgress(true), 320);
    return () => window.clearTimeout(t);
  }, [fetching]);

  const togglePopover = (p: Popover) => setPopover((cur) => (cur === p ? 'none' : p));

  const toggleCollapsed = () => {
    setCollapsed((prev) => {
      const next = !prev;
      localStorage.setItem('classdesk_sidebar_collapsed', String(next));
      return next;
    });
  };

  const loadNotifications = async () => {
    try {
      setNotifs(await apiRequest<NotificationItem[]>('/notifications/my?limit=15'));
    } catch {
      setNotifs([]);
    }
  };

  // A new page starts at the top (the scroll area is shared by every page).
  useEffect(() => {
    mainRef.current?.scrollTo({ top: 0 });
  }, [pathname]);

  // The top bar gets a soft shadow once the page is scrolled.
  useEffect(() => {
    const el = mainRef.current;
    if (!el) return;
    let frame = 0;
    const onScroll = () => {
      if (frame) return;
      frame = requestAnimationFrame(() => {
        frame = 0;
        setScrolled(el.scrollTop > 4);
      });
    };
    el.addEventListener('scroll', onScroll, { passive: true });
    onScroll();
    return () => {
      el.removeEventListener('scroll', onScroll);
      cancelAnimationFrame(frame);
    };
  }, []);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (searchEnabled && (e.metaKey || e.ctrlKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        setSearchOpen((v) => !v);
      }
      if (e.key === 'Escape') setPopover('none');
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [searchEnabled]);

  /** Light ↔ dark: the new look spreads out in a circle from the button. */
  const switchTheme = (e: MouseEvent<HTMLButtonElement>) => {
    const r = e.currentTarget.getBoundingClientRect();
    withViewTransition(() => toggle(), { kind: 'reveal', origin: { x: r.left + r.width / 2, y: r.top + r.height / 2 } });
  };

  /** Language change cross-fades instead of flashing. */
  const switchLanguage = (l: SupportedLang, closeMenu: boolean) => {
    if (l === lang) {
      if (closeMenu) setPopover('none');
      return;
    }
    withViewTransition(
      () => {
        setLang(l);
        if (closeMenu) setPopover('none');
      },
      { kind: 'fade' },
    );
  };

  const navGroups: NavGroup[] = [
    { items: [{ to: '/dashboard', label: tr('Dashboard'), icon: <LayoutDashboard className={ICON} /> }] },
    {
      heading: T.Institute,
      items: [
        { to: '/academics', label: tr('Academics'), icon: <Layers className={ICON} /> },
        { to: '/students', label: tr('Students'), icon: <GraduationCap className={ICON} /> },
        { to: '/teachers', label: T.Teachers, icon: <Users className={ICON} /> },
      ],
    },
    {
      heading: tr('Daily operations'),
      items: [
        { to: '/timetable', label: tr('Timetable'), icon: <CalendarDays className={ICON} /> },
        { to: '/attendance', label: tr('Attendance'), icon: <UserCheck className={ICON} /> },
        { to: '/homework', label: tr('Homework'), icon: <PenSquare className={ICON} /> },
        { to: '/leaves', label: tr('Leave Requests'), icon: <CalendarCheck2 className={ICON} /> },
        { to: '/notices', label: tr('Notices'), icon: <Bell className={ICON} /> },
        { to: '/materials', label: tr('Study Material'), icon: <BookMarked className={ICON} /> },
        { to: '/marks', label: tr('Marks & Results'), icon: <ClipboardCheck className={ICON} /> },
        { to: '/exams', label: tr('Online Exams'), icon: <Laptop className={ICON} /> },
      ],
    },
    {
      heading: tr('Video calls'),
      items: [
        { to: '/online-classes', label: tr('Online classes'), icon: <Video className={ICON} /> },
        { to: '/meetings', label: tr('Parent–teacher meetings'), icon: <Handshake className={ICON} /> },
      ],
    },
    {
      heading: tr('Finance & admin'),
      items: [
        { to: '/fees', label: tr('Fees & Payments'), icon: <CreditCard className={ICON} /> },
        { to: '/reports', label: tr('Reports'), icon: <BarChart3 className={ICON} /> },
        { to: '/audit', label: tr('Audit Log'), icon: <ShieldCheck className={ICON} /> },
        { to: '/settings', label: tr('Settings'), icon: <Settings className={ICON} /> },
      ],
    },
  ];

  // Students and parents: their own records only.
  const familyGroups: NavGroup[] = [
    { items: [{ to: '/me', label: tr('Home'), icon: <House className={ICON} /> }] },
    {
      heading: tr('Studies'),
      items: [
        { to: '/me/timetable', label: tr('Timetable'), icon: <CalendarDays className={ICON} /> },
        { to: '/me/online-classes', label: tr('Online classes'), icon: <Video className={ICON} /> },
        { to: '/me/attendance', label: tr('Attendance'), icon: <UserCheck className={ICON} /> },
        { to: '/me/homework', label: tr('Homework'), icon: <PenSquare className={ICON} /> },
        { to: '/materials', label: tr('Study Material'), icon: <BookMarked className={ICON} /> },
        { to: '/me/exams', label: tr('Online Exams'), icon: <Laptop className={ICON} /> },
        { to: '/me/results', label: tr('Results'), icon: <Award className={ICON} /> },
      ],
    },
    {
      heading: T.Institute,
      items: [
        { to: '/me/meetings', label: tr('Parent–teacher meetings'), icon: <Handshake className={ICON} /> },
        { to: '/me/notices', label: tr('Notices'), icon: <Megaphone className={ICON} /> },
        { to: '/me/fees', label: tr('Fees'), icon: <Wallet className={ICON} /> },
        { to: '/me/leaves', label: tr('Leave Requests'), icon: <CalendarCheck2 className={ICON} /> },
      ],
    },
  ];

  // Each role only sees the pages it can use (lib/access.ts).
  const allowedOnly = (groups: NavGroup[]) =>
    groups.map((g) => ({ ...g, items: g.items.filter((i) => access.canOpen(i.to)) })).filter((g) => g.items.length > 0);

  const visibleGroups: NavGroup[] =
    access.portal === 'platform'
      ? [{ heading: tr('Platform'), items: [{ to: '/super-admin', label: tr('Institutes'), icon: <Building2 className={ICON} /> }] }]
      : access.portal === 'family'
        ? allowedOnly(familyGroups)
        : isSuperAdmin && activeTenant
          ? [{ heading: tr('Platform'), items: [{ to: '/super-admin', label: tr('All institutes'), icon: <Building2 className={ICON} /> }] }, ...allowedOnly(navGroups)]
          : allowedOnly(navGroups);

  const paletteItems: PaletteNavItem[] = visibleGroups.flatMap((g) =>
    g.items.map((i) => ({ to: i.to, label: i.label, group: g.heading ?? tr('Overview'), icon: i.icon })),
  );

  // Once the app has settled, quietly fetch the code for this person's own menu pages
  // (skipped on data saver / very slow connections), so moving around feels instant.
  const menuPaths = paletteItems.map((i) => i.to).join(',');
  useEffect(() => (menuPaths ? prefetchPagesWhenIdle(menuPaths.split(',')) : undefined), [menuPaths]);

  const workspaceName =
    activeTenant?.name ?? user?.tenantName ?? (isSuperAdmin ? tr('Platform console') : tr('{Institute} workspace', { Institute: T.Institute }));
  const roleLabel = roleName(user?.roles[0], T);
  const currentLang = LANGUAGES.find((l) => l.value === lang) ?? LANGUAGES[0];

  const renderSidebar = (isCompact: boolean, onNavigate?: () => void) => (
    <div className="flex h-full flex-col">
      <div className={`flex h-14 shrink-0 items-center ${isCompact ? 'justify-center px-2' : 'gap-2 px-4'}`}>
        {isCompact ? (
          <span key="mark" className="cd-pop inline-flex">
            <BrandMark size={30} />
          </span>
        ) : (
          <div key="logo" className="cd-fade min-w-0 flex-1">
            <BrandLogo subtitle={workspaceName} />
          </div>
        )}
        {onNavigate && (
          <IconButton label={tr('Close menu')} onClick={onNavigate} className="ml-auto lg:hidden">
            <X className="h-5 w-5" />
          </IconButton>
        )}
      </div>
      <SidebarNav groups={visibleGroups} compact={isCompact} onNavigate={onNavigate} />
    </div>
  );

  const menuState = (closing: boolean) => (closing ? 'closed' : 'open');
  const backdrop = <div className="fixed inset-0 z-10" onClick={() => setPopover('none')} />;

  return (
    <div className="flex h-full bg-canvas">
      {/* Desktop sidebar */}
      <aside
        className={`hidden shrink-0 overflow-hidden border-r border-line bg-surface transition-[width] duration-300 ease-premium lg:block ${
          collapsed ? 'w-[64px]' : 'w-[240px]'
        }`}
      >
        {renderSidebar(collapsed)}
      </aside>

      {/* Phone / tablet sidebar */}
      {drawer.mounted && (
        <div className={`fixed inset-0 z-40 flex lg:hidden ${drawer.closing ? 'pointer-events-none' : ''}`}>
          <div
            data-state={menuState(drawer.closing)}
            className="cd-overlay fixed inset-0 bg-slate-950/45 backdrop-blur-[4px]"
            onClick={() => setSidebarOpen(false)}
          />
          <aside data-state={menuState(drawer.closing)} className="cd-drawer relative z-10 w-[264px] border-r border-line bg-surface shadow-2xl">
            {renderSidebar(false, () => setSidebarOpen(false))}
          </aside>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col">
        {isSuperAdmin && activeTenant && (
          <div className="relative flex flex-wrap items-center justify-between gap-2 overflow-hidden border-b border-indigo-950/40 bg-linear-to-r from-indigo-950 via-indigo-900 to-violet-900 px-4 py-2 text-xs text-white sm:px-6">
            <div className="flex min-w-0 items-center gap-2.5">
              <span className="flex h-6 w-6 items-center justify-center rounded-md bg-white/10 ring-1 ring-white/15">
                <Building2 className="h-3.5 w-3.5" />
              </span>
              <span className="truncate text-white/80">
                {tr('Viewing as Super Admin')} · <strong className="font-semibold text-white">{activeTenant.name}</strong>{' '}
                <span className="text-white/50">({activeTenant.code})</span>
              </span>
            </div>
            <button
              type="button"
              onClick={() => {
                exitTenant();
                navigate('/super-admin');
              }}
              className="inline-flex items-center gap-1.5 rounded-lg bg-white/10 px-2.5 py-1 text-[11px] font-semibold text-white ring-1 ring-white/15 transition-[background-color,scale] hover:bg-white/20 active:scale-[0.97] cursor-pointer"
            >
              <ArrowLeft className="h-3 w-3" /> {tr('Platform console')}
            </button>
          </div>
        )}

        <header
          className={`sticky top-0 z-30 flex h-14 shrink-0 items-center gap-2 border-b border-line bg-surface/85 px-3 backdrop-blur-xl backdrop-saturate-150 transition-shadow duration-300 sm:px-5 ${
            scrolled
              ? 'shadow-[0_1px_0_rgb(16_24_40/0.03),0_12px_28px_-16px_rgb(16_24_40/0.28)] dark:shadow-[0_14px_32px_-16px_rgb(0_0_0/0.85)]'
              : ''
          }`}
        >
          {showProgress && <div className="cd-top-progress" aria-hidden="true" />}

          <IconButton label={tr('Open menu')} onClick={() => setSidebarOpen(true)} className="lg:hidden">
            <Menu className="h-5 w-5" />
          </IconButton>
          <IconButton label={collapsed ? tr('Expand sidebar') : tr('Collapse sidebar')} onClick={toggleCollapsed} className="hidden lg:inline-flex">
            {collapsed ? <PanelLeftOpen className="h-[18px] w-[18px]" /> : <PanelLeftClose className="h-[18px] w-[18px]" />}
          </IconButton>

          {searchEnabled && (
            <>
              <button
                type="button"
                onClick={() => setSearchOpen(true)}
                className="group hidden h-9 min-w-0 max-w-[420px] flex-1 items-center gap-2.5 rounded-lg border border-line bg-surface-2 px-3 text-left shadow-[inset_0_1px_1px_rgb(16_24_40/0.03)] transition-[border-color,background-color,box-shadow] duration-200 hover:border-line-strong hover:bg-surface hover:shadow-[0_2px_8px_-4px_rgb(16_24_40/0.12)] sm:flex cursor-pointer"
              >
                <Search className="h-4 w-4 shrink-0 text-slate-400 transition-[color,scale] duration-300 ease-spring group-hover:scale-110 group-hover:text-indigo-500" />
                <span className="flex-1 truncate text-[13px] text-slate-400">
                  {access.canOpen('/fees')
                    ? tr('Search students, {teachers}, invoices...', { teachers: T.teachers })
                    : tr('Search students, {teachers}...', { teachers: T.teachers })}
                </span>
                <Kbd className="hidden md:inline-flex">{isMac ? '⌘K' : 'Ctrl K'}</Kbd>
              </button>
              <IconButton label={tr('Search')} onClick={() => setSearchOpen(true)} className="sm:hidden">
                <Search className="h-[18px] w-[18px]" />
              </IconButton>
            </>
          )}

          <div className="ml-auto flex shrink-0 items-center gap-1">
            {/* Parents: whose records are shown */}
            <ChildSwitcher />
            {years.length > 0 && (
              <label className="mr-1 hidden h-9 shrink-0 items-center gap-1.5 rounded-lg border border-line bg-surface pl-2.5 transition-[border-color,box-shadow] duration-200 hover:border-line-strong hover:shadow-[0_2px_8px_-4px_rgb(16_24_40/0.12)] md:flex">
                <CalendarDays className="h-3.5 w-3.5 shrink-0 text-indigo-600 dark:text-indigo-400" />
                <span className="sr-only">{T.AcademicYear}</span>
                <select
                  value={selectedYearId ?? ''}
                  onChange={(e) => setSelectedYearId(e.target.value)}
                  className="cd-select h-full max-w-[160px] cursor-pointer truncate bg-transparent pr-8 text-[12.5px] font-semibold text-slate-800 focus:outline-none dark:text-slate-100"
                >
                  {years.map((y) => (
                    <option key={y.id} value={y.id}>
                      {y.name}
                      {y.isActive ? ` · ${tr('Current')}` : ''}
                    </option>
                  ))}
                </select>
              </label>
            )}

            {/* Language */}
            <div className="relative hidden sm:block">
              <button
                type="button"
                onClick={() => togglePopover('language')}
                aria-haspopup="menu"
                aria-expanded={popover === 'language'}
                aria-label={tr('Language: {language}', { language: currentLang.native })}
                title={tr('Language')}
                className={`flex h-9 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-lg px-2.5 text-[12.5px] font-semibold text-slate-600 transition-[background-color,color,scale] duration-150 hover:bg-slate-100 hover:text-slate-900 active:scale-[0.96] dark:text-slate-300 dark:hover:bg-white/[0.06] dark:hover:text-white cursor-pointer ${
                  popover === 'language' ? 'bg-slate-100 text-slate-900 dark:bg-white/[0.08] dark:text-white' : ''
                }`}
              >
                <Languages className="h-4 w-4 text-slate-400" />
                {currentLang.short}
              </button>
              {langMenu.mounted && (
                <>
                  {popover === 'language' && backdrop}
                  <div
                    role="menu"
                    data-state={menuState(langMenu.closing)}
                    className="cd-popover cd-menu absolute right-0 z-20 mt-2 w-44 origin-top-right p-1.5"
                  >
                    {LANGUAGES.map((l) => (
                      <button
                        key={l.value}
                        role="menuitemradio"
                        aria-checked={l.value === lang}
                        lang={l.value}
                        onClick={() => switchLanguage(l.value, true)}
                        className="flex w-full items-center justify-between rounded-lg px-2.5 py-2 text-[13px] font-medium text-slate-700 transition-colors hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-white/[0.06] cursor-pointer"
                      >
                        {l.native}
                        {l.value === lang && <Check className="cd-pop h-4 w-4 text-indigo-600 dark:text-indigo-400" />}
                      </button>
                    ))}
                  </div>
                </>
              )}
            </div>

            {/* Notifications */}
            <div className="relative">
              <IconButton
                label={tr('Notifications')}
                active={popover === 'notifications'}
                className="group"
                onClick={() => {
                  togglePopover('notifications');
                  if (popover !== 'notifications') loadNotifications();
                }}
              >
                <Bell className="h-[18px] w-[18px] origin-top transition-[rotate] duration-300 ease-spring group-hover:rotate-12" />
              </IconButton>
              {notifMenu.mounted && (
                <>
                  {popover === 'notifications' && backdrop}
                  <div
                    data-state={menuState(notifMenu.closing)}
                    className="cd-popover cd-menu absolute right-0 z-20 mt-2 w-[22rem] max-w-[calc(100vw-2rem)] origin-top-right overflow-hidden"
                  >
                    <div className="flex items-center justify-between border-b border-line px-4 py-3">
                      <span className="font-display text-sm font-bold text-slate-900 dark:text-white">{tr('Notifications')}</span>
                      {notifs && notifs.length > 0 && <span className="text-[11px] font-medium text-slate-400">{tr('Latest {n}', { n: notifs.length })}</span>}
                    </div>
                    <div
                      className="cd-stagger max-h-[22rem] overflow-y-auto p-1.5"
                      style={{ ['--cd-step' as string]: '35ms', ['--cd-rise-y' as string]: '6px' }}
                    >
                      {notifs === null ? (
                        <div className="flex justify-center py-10"><span className="cd-spinner" /></div>
                      ) : notifs.length === 0 ? (
                        <div className="flex flex-col items-center px-6 py-10 text-center">
                          <span className="mb-3 flex h-10 w-10 items-center justify-center rounded-xl bg-slate-100 text-slate-400 dark:bg-white/[0.06]">
                            <BellOff className="h-[18px] w-[18px]" />
                          </span>
                          <p className="text-sm font-semibold text-slate-700 dark:text-slate-200">{tr('You’re all caught up')}</p>
                          <p className="mt-0.5 text-xs text-slate-500">{tr('New alerts and reminders will appear here.')}</p>
                        </div>
                      ) : (
                        notifs.map((n) => (
                          <div key={n.id} className="flex gap-3 rounded-xl px-2.5 py-2.5 transition-colors hover:bg-slate-50 dark:hover:bg-white/[0.04]">
                            <span className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-linear-to-b from-indigo-50 to-indigo-100/70 text-indigo-600 ring-1 ring-inset ring-indigo-500/10 dark:from-indigo-500/20 dark:to-indigo-500/10 dark:text-indigo-300">
                              <Bell className="h-4 w-4" />
                            </span>
                            <div className="min-w-0 flex-1">
                              <div className="flex items-baseline justify-between gap-2">
                                <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{n.title}</p>
                                <span className="shrink-0 text-[10.5px] text-slate-400">{timeAgo(n.createdAtUtc)}</span>
                              </div>
                              <p className="mt-0.5 line-clamp-2 text-xs leading-relaxed text-slate-500 dark:text-slate-400">{n.body}</p>
                            </div>
                          </div>
                        ))
                      )}
                    </div>
                  </div>
                </>
              )}
            </div>

            <IconButton label={dark ? tr('Switch to light mode') : tr('Switch to dark mode')} onClick={switchTheme}>
              {/* Sun and moon turn and swap places. */}
              <span className="relative block h-[18px] w-[18px]">
                <Sun
                  className={`absolute inset-0 h-[18px] w-[18px] transition-[rotate,scale,opacity] duration-500 ease-spring ${
                    dark ? 'rotate-0 scale-100 opacity-100' : '-rotate-90 scale-50 opacity-0'
                  }`}
                />
                <Moon
                  className={`absolute inset-0 h-[18px] w-[18px] transition-[rotate,scale,opacity] duration-500 ease-spring ${
                    dark ? 'rotate-90 scale-50 opacity-0' : 'rotate-0 scale-100 opacity-100'
                  }`}
                />
              </span>
            </IconButton>

            <div className="mx-1.5 hidden h-5 w-px bg-line sm:block" />

            {/* Profile */}
            <div className="relative">
              <button
                type="button"
                onClick={() => togglePopover('profile')}
                aria-haspopup="menu"
                aria-expanded={popover === 'profile'}
                aria-label={tr('Account menu')}
                className={`group flex shrink-0 items-center gap-2 rounded-lg p-1 text-left transition-[background-color,scale] duration-150 cursor-pointer hover:bg-slate-100 active:scale-[0.98] dark:hover:bg-white/[0.06] xl:pr-2 ${
                  popover === 'profile' ? 'bg-slate-100 dark:bg-white/[0.06]' : ''
                }`}
              >
                <Avatar name={user?.fullName ?? 'U'} size="sm" />
                <div className="hidden max-w-[150px] xl:block">
                  <div className="truncate text-[12.5px] font-semibold leading-tight text-slate-900 dark:text-white">{user?.fullName}</div>
                  <div className="truncate text-[11px] capitalize leading-tight text-slate-500 dark:text-slate-400">{roleLabel}</div>
                </div>
                <ChevronDown
                  className={`hidden h-3.5 w-3.5 text-slate-400 transition-[rotate] duration-200 xl:block ${popover === 'profile' ? 'rotate-180' : ''}`}
                />
              </button>

              {profileMenu.mounted && (
                <>
                  {popover === 'profile' && backdrop}
                  <div
                    role="menu"
                    data-state={menuState(profileMenu.closing)}
                    className="cd-popover cd-menu absolute right-0 z-20 mt-2 w-64 origin-top-right overflow-hidden p-1.5"
                  >
                    <div className="flex items-center gap-3 rounded-xl px-2.5 py-2.5">
                      <Avatar name={user?.fullName ?? 'U'} size="md" />
                      <div className="min-w-0">
                        <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{user?.fullName}</p>
                        <p className="truncate text-xs text-slate-500 dark:text-slate-400">{user?.email ?? user?.phone}</p>
                        <p className="mt-0.5 truncate text-[11px] capitalize text-slate-400">{roleLabel} · {workspaceName}</p>
                      </div>
                    </div>
                    {isParent && (
                      <div className="my-1 md:hidden">
                        <ChildSwitcher compact />
                      </div>
                    )}
                    <div className="my-1 rounded-lg bg-surface-2 p-1 sm:hidden">
                      <div className="px-1.5 pb-1 pt-0.5 text-[10.5px] font-semibold uppercase tracking-[0.08em] text-slate-400">{tr('Language')}</div>
                      <div className="flex gap-1">
                        {LANGUAGES.map((l) => (
                          <button
                            key={l.value}
                            lang={l.value}
                            onClick={() => switchLanguage(l.value, false)}
                            className={`flex-1 rounded-md px-2 py-1 text-xs font-semibold transition-colors duration-200 cursor-pointer ${
                              l.value === lang ? 'bg-surface text-slate-900 shadow-xs dark:text-white' : 'text-slate-500'
                            }`}
                          >
                            {l.native}
                          </button>
                        ))}
                      </div>
                    </div>
                    <div className="my-1 h-px bg-line" />
                    <button
                      role="menuitem"
                      onClick={async () => {
                        setPopover('none');
                        await logout();
                        navigate('/login');
                      }}
                      className="group/item flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-[13px] font-medium text-slate-700 transition-colors hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-white/[0.06] cursor-pointer"
                    >
                      <LogOut className="h-4 w-4 text-slate-400 transition-[translate] duration-200 group-hover/item:translate-x-0.5" /> {tr('Sign out')}
                    </button>
                    <button
                      role="menuitem"
                      onClick={async () => {
                        setPopover('none');
                        await logoutAll();
                        navigate('/login');
                      }}
                      className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-[13px] font-medium text-rose-600 transition-colors hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-500/10 cursor-pointer"
                    >
                      <MonitorSmartphone className="h-4 w-4" /> {tr('Sign out all devices')}
                    </button>
                  </div>
                </>
              )}
            </div>
          </div>
        </header>

        <main ref={mainRef} className="cd-canvas-glow flex-1 overflow-y-auto px-4 py-6 sm:px-6 lg:px-8 lg:py-7">
          {/* Re-mounted per page so its sections rise in one after another (.cd-page-enter in index.css). */}
          <div key={pathname} className="@container cd-page-enter mx-auto max-w-[1440px]">
            {children}
          </div>
        </main>
      </div>

      <CommandPalette open={searchOpen} onClose={() => setSearchOpen(false)} navItems={paletteItems} />
    </div>
  );
}
