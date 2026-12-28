import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Info, Save, SlidersHorizontal, Video } from 'lucide-react';
import { useToast } from '../../app/providers';
import { Badge, Button, Modal, Spinner, Switch } from '../../components/ui';
import { apiRequest } from '../../lib/api';
import { tr } from '../../lib/i18n';
import { COMING_SOON_MODULES, MODULE_CODES, moduleDescription, moduleName, PAID_MODULES, type ModuleCode } from '../../lib/modules';
import { termsFor } from '../../lib/terms';
import type { InstituteModuleSwitch, TenantSummary } from '../../types/api';

const EVERYDAY = MODULE_CODES.filter((c) => !PAID_MODULES.includes(c));

/** On an institute's card: what's switched off, and the way in to change it. */
export function FeaturesRow({ tenant, onChange }: { tenant: TenantSummary; onChange: () => void }) {
  const enabled = tenant.enabledModules;
  if (!enabled) return null;
  const off = EVERYDAY.filter((c) => !enabled.includes(c));
  const videoOn = PAID_MODULES.filter((c) => enabled.includes(c));
  return (
    <div className="mt-4 flex items-center gap-3 rounded-xl border border-line bg-surface-2 px-3 py-2.5">
      <SlidersHorizontal className="h-4 w-4 shrink-0 text-slate-400" aria-hidden="true" />
      <div className="min-w-0 flex-1 text-xs">
        <p className={`truncate ${off.length > 0 ? 'font-medium text-amber-700 dark:text-amber-400' : 'text-slate-600 dark:text-slate-300'}`}>
          {off.length === 0
            ? tr('All everyday features are on')
            : tr('Turned off: {list}', { list: off.map(moduleName).join(', ') })}
        </p>
        <p className="mt-0.5 truncate text-slate-500">
          {videoOn.length === 0 ? tr('Live video is off') : tr('Live video: {list}', { list: videoOn.map(moduleName).join(', ') })}
        </p>
      </div>
      <Button size="xs" variant="secondary" onClick={onChange}>
        {tr('Features')}
      </Button>
    </div>
  );
}

/** The platform owner turns features on or off for one institute. */
export function InstituteFeaturesModal({ tenant, onClose }: { tenant: TenantSummary | null; onClose: () => void }) {
  const { push } = useToast();
  const qc = useQueryClient();
  const T = termsFor(tenant?.instituteType);

  const switchesQ = useQuery({
    queryKey: ['sa-tenant-modules', tenant?.id],
    queryFn: () => apiRequest<InstituteModuleSwitch[]>(`/super-admin/tenants/${tenant!.id}/modules`),
    enabled: Boolean(tenant),
  });

  // What the switches show (saved state plus unsaved changes).
  const [draft, setDraft] = useState<Partial<Record<ModuleCode, boolean>>>({});
  const saved = useMemo(() => {
    const map: Partial<Record<ModuleCode, boolean>> = {};
    for (const s of switchesQ.data ?? []) map[s.code] = s.isEnabled;
    return map;
  }, [switchesQ.data]);
  // Every opening starts from what's saved (a cancelled change doesn't linger).
  const tenantId = tenant?.id;
  useEffect(() => setDraft(saved), [saved, tenantId]);

  const changes = MODULE_CODES.filter((c) => draft[c] !== undefined && draft[c] !== saved[c]);
  const turningOff = changes.some((c) => draft[c] === false);

  const save = useMutation({
    mutationFn: () =>
      apiRequest<InstituteModuleSwitch[]>(`/super-admin/tenants/${tenant!.id}/modules`, {
        method: 'PUT',
        body: JSON.stringify({ modules: Object.fromEntries(changes.map((c) => [c, draft[c]])) }),
      }),
    onSuccess: (updated) => {
      qc.setQueryData(['sa-tenant-modules', tenant!.id], updated);
      qc.invalidateQueries({ queryKey: ['sa-tenants'] });
      push('success', tr('Features updated for {name}.', { name: tenant!.name }));
      onClose();
    },
    onError: (err) => push('error', err, tr('Could not save the features.')),
  });

  const row = (code: ModuleCode) => {
    const soon = COMING_SOON_MODULES.includes(code);
    return (
      <li key={code} className="py-3.5">
        <Switch
          checked={draft[code] === true}
          disabled={soon || save.isPending}
          onChange={(on) => setDraft((d) => ({ ...d, [code]: on }))}
          label={
            <span className="inline-flex flex-wrap items-center gap-1.5">
              {moduleName(code)}
              {soon && <Badge tone="neutral">{tr('Coming soon')}</Badge>}
              {!soon && draft[code] !== saved[code] && <Badge tone="warning">{draft[code] ? tr('Will turn on') : tr('Will turn off')}</Badge>}
            </span>
          }
          description={moduleDescription(code, T)}
        />
      </li>
    );
  };

  return (
    <Modal
      open={Boolean(tenant)}
      onClose={onClose}
      title={tenant ? tr('Features for {name}', { name: tenant.name }) : tr('Features')}
      subtitle={tr('Choose what this {institute} can use. A feature you turn off disappears from its website and app straight away.', {
        institute: T.institute,
      })}
      maxWidth="max-w-xl"
    >
      {switchesQ.isLoading ? (
        <Spinner />
      ) : (
        <div className="space-y-5">
          <section aria-labelledby="cd-features-everyday">
            <h3 id="cd-features-everyday" className="text-xs font-semibold text-slate-500 dark:text-slate-400">{tr('Everyday features')}</h3>
            <ul className="divide-y divide-line">{EVERYDAY.map(row)}</ul>
          </section>

          <section aria-labelledby="cd-features-video" className="rounded-xl border border-line bg-surface-2 px-4 pt-3">
            <h3 id="cd-features-video" className="flex items-center gap-1.5 text-xs font-semibold text-slate-500 dark:text-slate-400">
              <Video className="h-3.5 w-3.5" aria-hidden="true" /> {tr('Live video')}
            </h3>
            <p className="mt-1 text-xs leading-relaxed text-slate-500 dark:text-slate-400">
              {tr('Video calls use paid video minutes. Turn these on only if this {institute}’s plan includes them.', { institute: T.institute })}
            </p>
            <ul className="divide-y divide-line">{PAID_MODULES.map(row)}</ul>
          </section>

          {turningOff && (
            <p role="status" className="cd-rise flex items-start gap-2 rounded-xl border border-amber-200/80 bg-amber-50/70 p-3 text-xs leading-relaxed text-amber-900 dark:border-amber-500/20 dark:bg-amber-500/[0.07] dark:text-amber-200">
              <Info className="mt-px h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              {tr('Nothing is deleted. People at this {institute} just stop seeing the features you turned off — turn one back on and everything is still there.', {
                institute: T.institute,
              })}
            </p>
          )}

          <div className="flex items-center justify-end gap-2 border-t border-line pt-4">
            {changes.length > 0 && (
              <span className="mr-auto text-xs text-slate-500">
                {changes.length === 1 ? tr('{n} unsaved change', { n: 1 }) : tr('{n} unsaved changes', { n: changes.length })}
              </span>
            )}
            <Button variant="secondary" onClick={onClose}>{tr('Cancel')}</Button>
            <Button loading={save.isPending} disabled={changes.length === 0} onClick={() => save.mutate()}>
              {!save.isPending && <Save className="h-4 w-4" />} {tr('Save changes')}
            </Button>
          </div>
        </div>
      )}
    </Modal>
  );
}
