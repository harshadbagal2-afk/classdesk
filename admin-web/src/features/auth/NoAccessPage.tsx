import { useNavigate } from 'react-router-dom';
import { LogOut, ShieldQuestion } from 'lucide-react';
import { useAuth, useTerms } from '../../app/providers';
import { Button } from '../../components/ui';
import { tr } from '../../lib/i18n';
import { delayStyle } from '../../lib/motion';

/** For a signed-in account that has no role this website can serve (e.g. its role was removed). */
export function NoAccessPage() {
  const { user, logout } = useAuth();
  const navigate = useNavigate();
  const T = useTerms();
  return (
    <div className="flex min-h-full items-center justify-center bg-canvas p-6">
      {/* The card rises in, then the icon pops — a calm, deliberate arrival for an unexpected screen. */}
      <div className="cd-rise w-full max-w-md rounded-2xl border border-line bg-surface p-8 text-center shadow-sm">
        <span
          className="cd-pop mx-auto mb-4 flex h-12 w-12 items-center justify-center rounded-2xl bg-amber-50 text-amber-600 dark:bg-amber-500/10 dark:text-amber-300"
          style={delayStyle(220)}
        >
          <ShieldQuestion className="h-6 w-6" />
        </span>
        <h1 className="font-display text-lg font-bold text-slate-900 dark:text-white">{tr('Your account has no access yet')}</h1>
        <p className="mt-2 text-sm leading-relaxed text-slate-500 dark:text-slate-400">
          {tr('Hi {name}, ask your {institute} office to give your account a role, then sign in again.', {
            name: user?.fullName ?? '',
            institute: T.institute,
          })}
        </p>
        <Button
          className="mt-6"
          variant="secondary"
          onClick={async () => {
            await logout();
            navigate('/login', { replace: true });
          }}
        >
          <LogOut className="h-4 w-4" /> {tr('Sign out')}
        </Button>
      </div>
    </div>
  );
}
