import { useEffect, useState, type AnimationEvent, type CSSProperties, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  ArrowRight, Bell, CheckCircle2, Eye, EyeOff, KeyRound, Languages, Lock, Mail, Moon, ScrollText, ShieldCheck,
  Sun, TrendingUp,
} from 'lucide-react';
import { useAuth, useI18n, useTheme, useToast } from '../../app/providers';
import { BrandLogo, BrandMark } from '../../components/Brand';
import { Button, Field, IconButton, Input, Modal } from '../../components/ui';
import { accessFor } from '../../lib/access';
import { apiRequest, apiUrl, ApiClientError } from '../../lib/api';
import { isSupportedLang, LANGUAGES, localeTag, tr } from '../../lib/i18n';
import { AnimatedNumber, Aurora, delayStyle } from '../../lib/motion';

/** Demo sign-ins. Built at render time so the labels follow the chosen language. `hint` shows on hover. */
function demoAccounts() {
  return [
    { label: tr('Super admin'), hint: tr('All institutes'), email: 'superadmin@classdesk.school', dot: 'bg-fuchsia-500' },
    { label: tr('School admin'), hint: 'ClassDesk School', email: 'admin@classdesk.school', dot: 'bg-indigo-500' },
    { label: tr('Coaching admin'), hint: 'Bright Minds', email: 'admin@brightminds.school', dot: 'bg-amber-500' },
    { label: tr('Accountant'), hint: tr('Fees & reports'), email: 'accountant@classdesk.school', dot: 'bg-emerald-500' },
    { label: tr('Teacher'), hint: tr('Classes & exams'), email: 'teacher1@classdesk.school', dot: 'bg-violet-500' },
    { label: tr('Student'), hint: tr('Homework, results & fees'), email: 'student1@classdesk.school', dot: 'bg-sky-500' },
    { label: tr('Parent'), hint: tr('Two children, one sign-in'), email: 'parent1@classdesk.school', dot: 'bg-rose-500' },
  ];
}

/** Entrance timing: `rise(140)` rises in after 140 ms; `rise(380, 4)` uses a shorter 4 px rise (negative = drops in). */
function rise(ms: number, y?: number): CSSProperties {
  return delayStyle(ms, y === undefined ? undefined : ({ ['--cd-rise-y' as string]: `${y}px` } as CSSProperties));
}

/** Ink-panel glows (Royal Iris, violet and a touch of sky) that drift slowly behind the brand story. */
const INK_AURORA: [string, string, string] = ['rgb(90 112 245 / 0.55)', 'rgb(125 104 240 / 0.45)', 'rgb(56 189 248 / 0.24)'];

/** Plays the one-shot shake on a form after a failed attempt; cleared when the shake ends. */
function useShake() {
  const [shaking, setShaking] = useState(false);
  return {
    shake: () => setShaking(true),
    className: shaking ? 'cd-shake' : '',
    // Children's entrance animations bubble up here too — only the form's own shake clears the flag.
    onAnimationEnd: (e: AnimationEvent<HTMLElement>) => {
      if (e.target === e.currentTarget) setShaking(false);
    },
  };
}

/** Compact language switch for signed-out visitors: buttons from `sm`, a select on narrow phones. */
function LanguagePicker() {
  const { lang, setLang } = useI18n();
  return (
    <>
      <div
        role="radiogroup"
        aria-label={tr('Language')}
        className="hidden items-center gap-0.5 rounded-[10px] border border-line bg-surface-2/80 p-0.5 backdrop-blur-sm sm:inline-flex"
      >
        {LANGUAGES.map((l) => {
          const selected = l.value === lang;
          return (
            <button
              key={l.value}
              type="button"
              role="radio"
              aria-checked={selected}
              lang={l.value}
              onClick={() => setLang(l.value)}
              className={`whitespace-nowrap rounded-lg px-2.5 py-1 text-xs font-semibold transition-[background-color,color,box-shadow] duration-150 cursor-pointer ${
                selected
                  ? 'bg-surface text-slate-900 shadow-xs dark:bg-white/[0.1] dark:text-white'
                  : 'text-slate-500 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-100'
              }`}
            >
              {l.native}
            </button>
          );
        })}
      </div>
      <label className="flex h-9 shrink-0 items-center gap-1.5 rounded-lg border border-line bg-surface pl-2.5 sm:hidden">
        <Languages className="h-3.5 w-3.5 shrink-0 text-slate-400" />
        <span className="sr-only">{tr('Language')}</span>
        <select
          value={lang}
          onChange={(e) => {
            if (isSupportedLang(e.target.value)) setLang(e.target.value);
          }}
          className="cd-select h-full cursor-pointer bg-transparent pr-8 text-[12.5px] font-semibold text-slate-800 focus:outline-none dark:text-slate-100"
        >
          {LANGUAGES.map((l) => (
            <option key={l.value} value={l.value} lang={l.value}>
              {l.native}
            </option>
          ))}
        </select>
      </label>
    </>
  );
}

/* Decorative product preview shown on the brand panel. Figures are illustrative.
   Sized to the screen height: full size from 800 px, a little smaller on laptops, hidden below 640 px. */
function ProductPreview() {
  const bars = [62, 74, 68, 82, 77, 90, 86];
  // Mon–Sun initials in the chosen language (1 Jan 2024 was a Monday).
  const days = Array.from({ length: 7 }, (_, i) => new Date(2024, 0, 1 + i).toLocaleDateString(localeTag(), { weekday: 'narrow' }));
  return (
    <div
      className="relative mt-[clamp(20px,4.5vh,48px)] hidden h-[250px] max-w-[480px] [zoom:0.84] roomy:block tall:[zoom:1]"
      aria-hidden="true"
    >
      <div className="cd-glass cd-rise absolute left-0 top-0 w-[300px] rounded-2xl p-5" style={rise(280, 16)}>
        <div className="flex items-center justify-between">
          <span className="text-xs font-medium text-white/60">{tr('Attendance this week')}</span>
          <span
            className="cd-pop inline-flex items-center gap-1 rounded-full bg-emerald-400/15 px-2 py-0.5 text-[10.5px] font-semibold text-emerald-300"
            style={delayStyle(950)}
          >
            <TrendingUp className="h-3 w-3" /> +2.4%
          </span>
        </div>
        <div className="mt-2 font-display text-[30px] font-extrabold leading-none tracking-tight text-white">
          <AnimatedNumber value={94.6} decimals={1} suffix="%" duration={1200} />
        </div>
        <div className="mt-5 flex h-16 items-end gap-2">
          {bars.map((h, i) => (
            <div
              key={i}
              className="cd-bar-grow-y flex-1 rounded-t-[5px] bg-linear-to-t from-indigo-500/50 to-indigo-300/90"
              style={delayStyle(460 + i * 55, { height: `${h}%` })}
            />
          ))}
        </div>
        <div className="mt-2 flex justify-between text-[10px] font-medium text-white/35">
          {days.map((d, i) => <span key={i} className="flex-1 text-center">{d}</span>)}
        </div>
      </div>

      {/* The float lives on the wrapper so it never fights the card's entrance. */}
      <div className="animate-float-slow absolute right-0 top-10 w-[200px]">
        <div className="cd-glass cd-rise rounded-2xl p-4" style={rise(420, 16)}>
          <div className="flex items-center gap-2 text-xs font-medium text-white/60">
            <span className="flex h-6 w-6 items-center justify-center rounded-md bg-violet-400/20 text-violet-200">₹</span>
            {tr('Fees collected')}
          </div>
          <div className="mt-2 font-display text-2xl font-extrabold tracking-tight text-white">
            <AnimatedNumber value={2.4} decimals={2} prefix="₹" suffix="L" duration={1200} />
          </div>
          <div className="mt-3 h-1.5 overflow-hidden rounded-full bg-white/10">
            <div className="cd-bar-grow h-full w-[78%] rounded-full bg-linear-to-r from-violet-400 to-indigo-300" style={delayStyle(700)} />
          </div>
          <div className="mt-1.5 text-[10.5px] text-white/45">{tr('78% of term target')}</div>
        </div>
      </div>

      <div className="cd-glass cd-rise absolute bottom-0 left-16 flex w-[290px] items-center gap-3 rounded-xl px-3.5 py-3" style={rise(560, 16)}>
        <span className="cd-pop flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-emerald-400/15 text-emerald-300" style={delayStyle(860)}>
          <Bell className="h-4 w-4" />
        </span>
        <div className="min-w-0">
          <div className="truncate text-[12.5px] font-semibold text-white">{tr('Results published')}</div>
          <div className="truncate text-[11px] text-white/50">{tr('Grade 10 · Section A · 32 students')}</div>
        </div>
      </div>
    </div>
  );
}

/** Eye / eye-off that turn into each other instead of blinking. */
function PasswordToggleIcon({ shown }: { shown: boolean }) {
  const base = 'absolute inset-0 h-4 w-4 transition-[opacity,scale,rotate] duration-200 ease-premium';
  return (
    <span className="relative block h-4 w-4" aria-hidden="true">
      <Eye className={`${base} ${shown ? 'scale-50 -rotate-45 opacity-0' : 'scale-100 rotate-0 opacity-100'}`} />
      <EyeOff className={`${base} ${shown ? 'scale-100 rotate-0 opacity-100' : 'scale-50 rotate-45 opacity-0'}`} />
    </span>
  );
}

export function LoginPage() {
  const { login } = useAuth();
  const { dark, toggle } = useTheme();
  const { push } = useToast();
  const navigate = useNavigate();
  const formShake = useShake();

  const [identifier, setIdentifier] = useState('admin@classdesk.school');
  const [password, setPassword] = useState('Password@123');
  const [showPwd, setShowPwd] = useState(false);
  const [loading, setLoading] = useState(false);
  const [slowWake, setSlowWake] = useState(false);
  const [error, setError] = useState('');

  // Pre-warm the cloud backend (Render free tier cold starts) as soon as the sign-in screen opens.
  useEffect(() => {
    const controller = new AbortController();
    fetch(apiUrl('/system/health'), { method: 'GET', signal: controller.signal }).catch(() => {});
    return () => controller.abort();
  }, []);

  // If sign-in takes >3.5s (usually a cloud cold start after idle), explain clearly instead of looking stuck.
  useEffect(() => {
    if (!loading) {
      setSlowWake(false);
      return;
    }
    const timer = window.setTimeout(() => setSlowWake(true), 3500);
    return () => window.clearTimeout(timer);
  }, [loading]);

  // Forgot/reset modal state
  const [forgotOpen, setForgotOpen] = useState(false);
  const [forgotId, setForgotId] = useState('');
  const [resetToken, setResetToken] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [resetStep, setResetStep] = useState<'request' | 'confirm'>('request');
  const [forgotBusy, setForgotBusy] = useState(false);
  // The step glides in only when it changes inside an open dialog (the dialog's own entrance covers the first one).
  const [stepMoved, setStepMoved] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError('');
    setLoading(true);
    try {
      const user = await login(identifier.trim(), password);
      if (user.mustChangePassword) navigate('/change-password', { replace: true });
      // Everyone lands on their own home: institutes console, staff dashboard, or the student/parent home.
      else navigate(accessFor(user.roles, false).homePath, { replace: true });
      push('success', tr('Welcome back, {name}.', { name: user.fullName }));
    } catch (err) {
      setError(err instanceof ApiClientError ? err.message : tr('Unable to sign in. Please check your connection and try again.'));
      formShake.shake();
    } finally {
      setLoading(false);
    }
  };

  const handleForgot = async (e: FormEvent) => {
    e.preventDefault();
    setForgotBusy(true);
    try {
      const res = await apiRequest<{ message: string; devResetToken?: string }>('/auth/forgot-password', {
        method: 'POST',
        body: JSON.stringify({ identifier: forgotId }),
        retry: false,
      });
      if (res.devResetToken) setResetToken(res.devResetToken);
      setStepMoved(true);
      setResetStep('confirm');
      push('info', res.message);
    } catch (err) {
      push('error', err, tr('Failed to request reset.'));
    } finally {
      setForgotBusy(false);
    }
  };

  const handleReset = async (e: FormEvent) => {
    e.preventDefault();
    setForgotBusy(true);
    try {
      await apiRequest('/auth/reset-password', {
        method: 'POST',
        body: JSON.stringify({ token: resetToken, newPassword }),
        retry: false,
      });
      push('success', tr('Password reset! Sign in with your new password.'));
      setForgotOpen(false);
      setResetStep('request');
      setNewPassword('');
    } catch (err) {
      push('error', err, tr('Failed to reset password.'));
    } finally {
      setForgotBusy(false);
    }
  };

  return (
    <div className="relative flex min-h-full bg-canvas">
      {/* Brand panel: exactly one screen tall (it stays put if a very short screen has to scroll the form).
          Vertical spacing and type shrink with the screen height so nothing is cut off on laptops. */}
      <aside className="cd-auth-mesh relative hidden w-1/2 max-w-[860px] flex-col xl:w-[54%] overflow-hidden px-12 py-[clamp(28px,5.5vh,56px)] text-white lg:sticky lg:top-0 lg:flex lg:h-dvh xl:px-16">
        <Aurora colors={INK_AURORA} opacity={0.75} />
        <div className="cd-grid-pattern pointer-events-none absolute inset-0" />
        <div className="cd-noise pointer-events-none absolute inset-0" />
        <div className="pointer-events-none absolute -bottom-40 -left-24 h-96 w-96 rounded-full bg-indigo-500/20 blur-3xl" />

        <div className="cd-fade relative z-10">
          <BrandLogo tone="inverse" subtitle={tr('For schools & coaching classes')} size={36} />
        </div>

        <div className="relative z-10 my-auto max-w-xl py-[clamp(16px,4vh,48px)]">
          <h1
            className="cd-rise font-display text-[length:clamp(36px,6vh,44px)] font-extrabold leading-[1.05] tracking-[-0.035em] xl:text-[length:clamp(40px,6.6vh,52px)]"
            style={rise(80, 14)}
          >
            {tr('Run your institute,')}
            <span
              className="cd-rise cd-text-gradient block w-fit pr-2 font-serif text-[length:clamp(42px,7vh,52px)] font-normal italic leading-[1.1] tracking-[-0.01em] xl:text-[length:clamp(46px,7.7vh,60px)]"
              style={rise(190, 14)}
            >
              {tr('beautifully.')}
            </span>
          </h1>
          <p className="cd-rise mt-[clamp(12px,2.2vh,20px)] max-w-md text-[15px] leading-relaxed text-white/65" style={rise(260)}>
            {tr('Attendance, timetables, online exams, results and fee collection — one calm, connected workspace for schools and coaching classes, their teachers, students and parents.')}
          </p>
          <ProductPreview />
        </div>

        <div className="cd-fade relative z-10 flex flex-wrap items-center gap-x-6 gap-y-2 text-[12.5px] text-white/55" style={delayStyle(760)}>
          <span className="inline-flex items-center gap-2"><ShieldCheck className="h-4 w-4 text-indigo-300" /> {tr('Role-based access')}</span>
          <span className="inline-flex items-center gap-2"><Lock className="h-4 w-4 text-indigo-300" /> {tr('Encrypted sessions')}</span>
          <span className="inline-flex items-center gap-2"><ScrollText className="h-4 w-4 text-indigo-300" /> {tr('Complete audit trail')}</span>
        </div>
      </aside>

      {/* Sign-in panel. Spacing follows the screen height so laptops see the whole form without scrolling.
          min-w-0 lets narrow phones shorten the logo's tagline instead of pushing the page sideways. */}
      <main className="relative flex min-w-0 flex-1 flex-col px-6 py-[clamp(12px,3vh,32px)] sm:px-10 lg:px-8 xl:px-10">
        {/* Phones and tablets have no ink panel — a faint glow keeps the screen alive. */}
        <Aurora
          className="lg:hidden"
          colors={['rgb(90 112 245 / 0.16)', 'rgb(125 104 240 / 0.12)', 'rgb(56 189 248 / 0.1)']}
          opacity={1}
        />
        {/* Behind the card (tablets and up): a fine dot grid, plus a soft brand glow on desktop. */}
        <div aria-hidden="true" className="pointer-events-none absolute inset-0 hidden overflow-hidden sm:block">
          <div className="cd-dot-pattern absolute inset-0" />
          <div className="absolute left-1/2 top-1/2 hidden h-[600px] w-[600px] -translate-x-1/2 -translate-y-1/2 rounded-full bg-[radial-gradient(closest-side,rgb(90_112_245/0.13),transparent)] lg:block" />
        </div>

        <div className="relative flex items-center justify-between gap-3">
          {/* Phones: this is the only logo on screen, so it gets the one-time draw-in. */}
          <div className="min-w-0 lg:hidden"><BrandLogo animate subtitle={tr('For schools & coaching classes')} /></div>
          <div className="ml-auto flex shrink-0 items-center gap-1.5">
            <LanguagePicker />
            <IconButton label={dark ? tr('Switch to light mode') : tr('Switch to dark mode')} onClick={toggle}>
              {dark ? <Sun className="h-[18px] w-[18px]" /> : <Moon className="h-[18px] w-[18px]" />}
            </IconButton>
          </div>
        </div>

        <div className="relative flex flex-1 items-center justify-center py-[clamp(10px,2.4vh,32px)]">
          {/* The card (see .cd-auth-card): padding follows the screen so the chips keep to two rows and short laptops still fit. */}
          <div
            className="cd-auth-card cd-rise relative w-full max-w-[400px] sm:max-w-[464px] sm:px-[clamp(28px,2.6vw,34px)] sm:py-[clamp(20px,3.6vh,36px)]"
            style={rise(0, 12)}
          >
            <div className="cd-rise mb-[clamp(16px,3vh,28px)]" style={rise(40)}>
              {/* Desktop with height to spare: the mark beside the form draws itself in once (the ink-panel logo stays still). */}
              <BrandMark animate size={40} className="mb-6 hidden lg:tall:block" />
              <h2 className="font-display text-[30px] font-extrabold leading-tight tracking-[-0.035em] text-slate-900 dark:text-white">
                {tr('Welcome back')}
              </h2>
              <p className="mt-2 text-[14.5px] text-slate-500 dark:text-slate-400">{tr('Sign in to your ClassDesk workspace.')}</p>
            </div>

            <form onSubmit={handleSubmit} onAnimationEnd={formShake.onAnimationEnd} className={`space-y-4 ${formShake.className}`}>
              <div className="cd-rise" style={rise(110)}>
                <Field label={tr('Email or phone')}>
                  <div className="group relative">
                    <Mail className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400 transition-colors duration-150 group-focus-within:text-indigo-500" />
                    <Input
                      value={identifier}
                      onChange={(e) => setIdentifier(e.target.value)}
                      placeholder={tr('you@example.com or +91 98…')}
                      autoComplete="username"
                      className="py-3 pl-10"
                      required
                    />
                  </div>
                </Field>
              </div>

              <div className="cd-rise space-y-1.5" style={rise(170)}>
                <div className="flex items-center justify-between">
                  <label htmlFor="cd-password" className="text-[12.5px] font-medium text-slate-700 dark:text-slate-300">{tr('Password')}</label>
                  <button
                    type="button"
                    onClick={() => {
                      setForgotId(identifier);
                      setResetStep('request');
                      setStepMoved(false);
                      setForgotOpen(true);
                    }}
                    className="text-[12.5px] font-semibold text-indigo-600 transition-colors hover:text-indigo-700 dark:text-indigo-400 dark:hover:text-indigo-300 cursor-pointer"
                  >
                    {tr('Forgot password?')}
                  </button>
                </div>
                <div className="group relative">
                  <Lock className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400 transition-colors duration-150 group-focus-within:text-indigo-500" />
                  <Input
                    id="cd-password"
                    type={showPwd ? 'text' : 'password'}
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder={tr('Enter your password')}
                    autoComplete="current-password"
                    className="py-3 pl-10 pr-11"
                    required
                  />
                  <button
                    type="button"
                    onClick={() => setShowPwd((v) => !v)}
                    aria-label={showPwd ? tr('Hide password') : tr('Show password')}
                    aria-pressed={showPwd}
                    className="absolute right-2 top-1/2 -translate-y-1/2 rounded-lg p-1.5 text-slate-400 transition-colors duration-150 hover:bg-slate-100 hover:text-slate-600 active:scale-90 dark:hover:bg-white/[0.06] dark:hover:text-slate-200 cursor-pointer"
                  >
                    <PasswordToggleIcon shown={showPwd} />
                  </button>
                </div>
              </div>

              {error && (
                <div
                  role="alert"
                  className="cd-rise flex items-start gap-2.5 rounded-xl border border-rose-200/80 bg-rose-50/80 px-3.5 py-3 text-[13px] text-rose-800 dark:border-rose-500/20 dark:bg-rose-500/[0.08] dark:text-rose-200"
                  style={rise(0, -6)}
                >
                  <Lock className="mt-0.5 h-4 w-4 shrink-0" />
                  <span className="whitespace-pre-line">{error}</span>
                </div>
              )}

              <div className="cd-rise" style={rise(230)}>
                <Button type="submit" size="lg" loading={loading} className="group w-full">
                  {loading ? (
                    slowWake ? tr('Waking up cloud server…') : tr('Signing in…')
                  ) : (
                    <>
                      {tr('Sign in')} <ArrowRight className="h-4 w-4 transition-transform duration-200 ease-premium group-hover:translate-x-0.5" />
                    </>
                  )}
                </Button>
                {loading && slowWake && (
                  <p className="mt-2 text-center text-[12px] text-slate-500 dark:text-slate-400">
                    {tr('First sign-in after idle can take ~25 seconds while the cloud server wakes up.')}
                  </p>
                )}
              </div>
            </form>

            {/* Demo workspaces: one click fills in the form. Compact chips keep the page within one screen. */}
            <div className="cd-rise mt-[clamp(16px,3.2vh,32px)]" style={rise(300)}>
              <div className="mb-3 flex items-center gap-3">
                <div className="h-px flex-1 bg-linear-to-r from-transparent to-line" />
                <span className="text-[11px] font-semibold uppercase tracking-[0.09em] text-slate-400">{tr('Demo workspaces')}</span>
                <div className="h-px flex-1 bg-linear-to-l from-transparent to-line" />
              </div>
              <div className="flex flex-wrap justify-center gap-1.5">
                {demoAccounts().map((a, i) => {
                  const selected = identifier.toLowerCase() === a.email;
                  return (
                    <button
                      key={a.email}
                      type="button"
                      aria-pressed={selected}
                      title={`${a.hint} · ${a.email}`}
                      onClick={() => {
                        setIdentifier(a.email);
                        setPassword('Password@123');
                      }}
                      className={`cd-rise group inline-flex items-center gap-1.5 whitespace-nowrap rounded-full border py-1.5 pl-2 pr-3 text-[12px] font-semibold transition-[background-color,border-color,color,box-shadow] duration-200 ease-premium cursor-pointer ${
                        selected
                          ? 'border-indigo-300 bg-indigo-50 text-indigo-700 shadow-[0_0_0_3px_rgb(90_112_245/0.12)] dark:border-indigo-400/40 dark:bg-indigo-500/[0.12] dark:text-indigo-200'
                          : 'border-line bg-surface text-slate-600 shadow-xs hover:border-line-strong hover:text-slate-900 dark:text-slate-300 dark:hover:text-white'
                      }`}
                      style={rise(360 + i * 35, 4)}
                    >
                      {/* Fixed-size slot: the colour dot turns into a tick when picked, so the chip never changes width. */}
                      <span aria-hidden="true" className="relative flex h-3.5 w-3.5 shrink-0 items-center justify-center">
                        <span
                          className={`h-2 w-2 rounded-full ${a.dot} transition-[scale,opacity] duration-200 ease-spring ${
                            selected ? 'scale-0 opacity-0' : 'group-hover:scale-125'
                          }`}
                        />
                        <CheckCircle2
                          className={`absolute inset-0 h-3.5 w-3.5 text-indigo-600 transition-[scale,opacity] duration-200 ease-spring dark:text-indigo-300 ${
                            selected ? 'scale-100 opacity-100' : 'scale-50 opacity-0'
                          }`}
                        />
                      </span>
                      {a.label}
                    </button>
                  );
                })}
              </div>
              <p className="mt-3 text-center text-[11.5px] text-slate-400">
                {tr('Password for all demo accounts:')}{' '}
                <code className="rounded-md bg-slate-100 px-1.5 py-0.5 font-mono text-[11px] font-semibold text-slate-700 dark:bg-white/[0.06] dark:text-slate-300">
                  Password@123
                </code>
              </p>
            </div>
          </div>
        </div>

        {/* Dropped on very short screens, where every line counts. */}
        <p className="relative hidden text-center text-[11.5px] text-slate-400 roomy:block">© {new Date().getFullYear()} ClassDesk</p>
      </main>

      <Modal
        open={forgotOpen}
        onClose={() => setForgotOpen(false)}
        title={tr('Reset password')}
        subtitle={resetStep === 'request' ? tr('Enter your email or phone to receive a reset token.') : tr('Enter the token and choose a strong new password.')}
      >
        <div key={resetStep} className={stepMoved ? 'cd-rise' : undefined} style={stepMoved ? rise(0, 8) : undefined}>
          {resetStep === 'request' ? (
            <form onSubmit={handleForgot} className="space-y-5">
              <Field label={tr('Email or phone')}>
                <Input value={forgotId} onChange={(e) => setForgotId(e.target.value)} required />
              </Field>
              <div className="flex justify-end gap-2">
                <Button type="button" variant="secondary" onClick={() => setForgotOpen(false)}>{tr('Cancel')}</Button>
                <Button type="submit" loading={forgotBusy}>{tr('Send reset token')}</Button>
              </div>
            </form>
          ) : (
            <form onSubmit={handleReset} className="space-y-5">
              <Field label={tr('Reset token')} hint={tr('In development mode, the token is pre-filled for convenience.')}>
                <Input value={resetToken} onChange={(e) => setResetToken(e.target.value)} required />
              </Field>
              <Field label={tr('New password')} hint={tr('At least 8 characters, with uppercase, lowercase and a number.')}>
                <Input type="password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)} autoComplete="new-password" required />
              </Field>
              <div className="flex justify-end gap-2">
                <Button
                  type="button"
                  variant="secondary"
                  onClick={() => {
                    setStepMoved(true);
                    setResetStep('request');
                  }}
                >
                  {tr('Back')}
                </Button>
                <Button type="submit" loading={forgotBusy}>{tr('Update password')}</Button>
              </div>
            </form>
          )}
        </div>
      </Modal>
    </div>
  );
}

export function ChangePasswordPage() {
  const { logout } = useAuth();
  const { push } = useToast();
  const navigate = useNavigate();
  const formShake = useShake();
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError('');
    setBusy(true);
    try {
      await apiRequest('/auth/change-password', {
        method: 'POST',
        body: JSON.stringify({ currentPassword, newPassword }),
      });
      push('success', tr('Password changed! Please sign in again with your new password.'));
      await logout();
      navigate('/login', { replace: true });
    } catch (err) {
      setError(err instanceof ApiClientError ? err.message : tr('Unable to change password.'));
      formShake.shake();
    } finally {
      setBusy(false);
    }
  };

  const checks = [
    { ok: newPassword.length >= 8, label: tr('8+ characters') },
    { ok: /[A-Z]/.test(newPassword) && /[a-z]/.test(newPassword), label: tr('Upper & lowercase') },
    { ok: /\d/.test(newPassword), label: tr('A number') },
  ];

  return (
    <div className="cd-auth-mesh relative flex min-h-full items-center justify-center overflow-hidden p-4">
      <Aurora colors={INK_AURORA} opacity={0.7} />
      <div className="cd-grid-pattern pointer-events-none absolute inset-0" />
      <div className="cd-noise pointer-events-none absolute inset-0" />
      <div className="animate-scale-in relative w-full max-w-md rounded-3xl border border-line bg-surface p-8 shadow-2xl dark:shadow-[0_0_0_1px_rgb(255_255_255/0.06),0_32px_80px_-16px_rgb(0_0_0/0.8)]">
        <div className="mb-7 flex items-start gap-4">
          <span
            className="cd-pop flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-amber-50 text-amber-600 ring-1 ring-inset ring-amber-500/20 dark:bg-amber-500/15 dark:text-amber-300"
            style={delayStyle(120)}
          >
            <KeyRound className="h-5 w-5" />
          </span>
          <div>
            <h1 className="font-display text-xl font-extrabold tracking-[-0.02em] text-slate-900 dark:text-white">{tr('Secure your account')}</h1>
            <p className="mt-1 text-[13px] leading-relaxed text-slate-500 dark:text-slate-400">
              {tr('Replace your temporary password before continuing to your workspace.')}
            </p>
          </div>
        </div>
        <form onSubmit={submit} onAnimationEnd={formShake.onAnimationEnd} className={`space-y-5 ${formShake.className}`}>
          <Field label={tr('Current temporary password')}>
            <Input type="password" value={currentPassword} onChange={(e) => setCurrentPassword(e.target.value)} autoComplete="current-password" required />
          </Field>
          <Field label={tr('New password')}>
            <Input type="password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)} autoComplete="new-password" required />
          </Field>
          <div className="flex flex-wrap gap-2">
            {checks.map((c) => (
              <span
                key={c.label}
                className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 text-[11px] font-semibold transition-colors duration-200 ${
                  c.ok
                    ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-500/12 dark:text-emerald-300'
                    : 'bg-slate-100 text-slate-500 dark:bg-white/[0.05] dark:text-slate-400'
                }`}
              >
                {/* Re-keyed so the tick pops each time a rule is met */}
                <CheckCircle2 key={String(c.ok)} className={`h-3 w-3 ${c.ok ? 'cd-pop' : 'opacity-40'}`} /> {c.label}
              </span>
            ))}
          </div>
          {error && (
            <p role="alert" className="cd-rise whitespace-pre-line text-[13px] font-medium text-rose-600 dark:text-rose-400" style={rise(0, -4)}>
              {error}
            </p>
          )}
          <div className="flex items-center justify-between pt-2">
            <Button type="button" variant="ghost" onClick={async () => { await logout(); navigate('/login'); }}>{tr('Sign out')}</Button>
            <Button type="submit" loading={busy} className="group">
              {tr('Save & continue')} <ArrowRight className="h-4 w-4 transition-transform duration-200 ease-premium group-hover:translate-x-0.5" />
            </Button>
          </div>
        </form>
      </div>
    </div>
  );
}
