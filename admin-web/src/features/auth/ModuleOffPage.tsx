import { useNavigate } from 'react-router-dom';
import { House, PowerOff } from 'lucide-react';
import { useAuth, useTerms } from '../../app/providers';
import { Button } from '../../components/ui';
import { tr } from '../../lib/i18n';
import { moduleName, type ModuleCode } from '../../lib/modules';
import { delayStyle } from '../../lib/motion';

/**
 * For a page whose feature the platform owner switched off for this institute — reached through an old
 * bookmark or link, since the menus no longer show it. Says plainly what happened and who can change it.
 */
export function ModuleOffPage({ module }: { module: ModuleCode }) {
  const { access, isSuperAdmin, isSchoolAdmin } = useAuth();
  const navigate = useNavigate();
  const T = useTerms();

  const whoCanChange = isSuperAdmin
    ? tr('You can turn it on from All institutes.')
    : isSchoolAdmin
      ? tr('To turn it on, contact the ClassDesk team.')
      : access.portal === 'family'
        ? tr('Ask your {institute} if you need it.', { institute: T.institute })
        : tr('Ask your {institute} admin if you need it.', { institute: T.institute });

  return (
    <div className="flex min-h-[60vh] items-center justify-center p-6">
      <div className="cd-rise w-full max-w-md rounded-2xl border border-line bg-surface p-8 text-center shadow-sm">
        <span
          className="cd-pop mx-auto mb-4 flex h-12 w-12 items-center justify-center rounded-2xl bg-slate-100 text-slate-500 dark:bg-white/[0.06] dark:text-slate-300"
          style={delayStyle(220)}
        >
          <PowerOff className="h-6 w-6" />
        </span>
        <h1 className="font-display text-lg font-bold text-slate-900 dark:text-white">
          {tr('{feature} is turned off', { feature: moduleName(module) })}
        </h1>
        <p className="mt-2 text-sm leading-relaxed text-slate-500 dark:text-slate-400">
          {tr('This feature is turned off for your {institute}.', { institute: T.institute })} {whoCanChange}
        </p>
        <Button className="mt-6" variant="secondary" onClick={() => navigate(access.homePath, { replace: true })}>
          <House className="h-4 w-4" /> {tr('Go to home')}
        </Button>
      </div>
    </div>
  );
}
