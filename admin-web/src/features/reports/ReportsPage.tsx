import { useEffect, useState, type ReactNode } from 'react';
import { Check, Database, Download, FileSpreadsheet, FileText, GraduationCap, Receipt, Users } from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import { Button, Card, PageHeader, statTones, type StatTone } from '../../components/ui';
import { downloadFile } from '../../lib/api';
import { tr } from '../../lib/i18n';
import type { ModuleCode } from '../../lib/modules';

interface ReportAction {
  key: string;
  label: string;
  icon: ReactNode;
  path: string;
  filename: string;
}

interface ReportDef {
  title: string;
  desc: string;
  icon: ReactNode;
  tone: StatTone;
  includes: string[];
  actions: ReportAction[];
  /** Shown only while this feature is switched on for the institute. */
  module?: ModuleCode;
  /** Shown only to Admins (hidden from Accountants, who don't have access to staff/backup exports). */
  adminOnly?: boolean;
}

export function ReportsPage() {
  const { access, isAdmin } = useAuth();
  const { selectedYear, selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const [busyKey, setBusyKey] = useState<string | null>(null);
  // The button whose download just finished swaps its icon for a green tick for a moment.
  const [doneKey, setDoneKey] = useState<string | null>(null);
  const T = useTerms();

  useEffect(() => {
    if (!doneKey) return;
    const t = window.setTimeout(() => setDoneKey(null), 1800);
    return () => window.clearTimeout(t);
  }, [doneKey]);

  const run = async (key: string, path: string, filename: string) => {
    setBusyKey(key);
    try {
      await downloadFile(path, filename);
      setDoneKey(key);
      push('success', tr('Downloaded {file}', { file: filename }));
    } catch (e) {
      push('error', e, tr('Download failed.'));
    } finally {
      setBusyKey(null);
    }
  };

  const yq = selectedYearId ? `?academicYearId=${selectedYearId}` : '';

  const allReports: ReportDef[] = [
    {
      title: tr('Fee collection'),
      desc: tr('Money billed, collected and still due for the {academicYear}.', { academicYear: T.academicYear }),
      icon: <Receipt className="h-5 w-5" />,
      tone: 'violet',
      module: 'FEES',
      includes: [tr('Monthly totals'), tr('Payment modes'), tr('Discounts & refunds'), tr('Dues by {cls}', { cls: T.cls })],
      actions: [
        { key: 'fee-xlsx', label: tr('Excel'), icon: <FileSpreadsheet className="h-4 w-4" />, path: `/fees/reports/export/excel${yq}`, filename: 'classdesk-fee-report.xlsx' },
        { key: 'fee-pdf', label: 'PDF', icon: <FileText className="h-4 w-4" />, path: `/fees/reports/export/pdf${yq}`, filename: 'classdesk-fee-report.pdf' },
      ],
    },
    {
      title: tr('Student directory'),
      desc: tr('Every enrolled student with {cls}, roll number and parent contacts.', { cls: T.cls }),
      icon: <GraduationCap className="h-5 w-5" />,
      tone: 'brand',
      includes: [tr('{Cls} & roll no.', { Cls: T.Cls }), tr('Parent contacts'), tr('Active status')],
      actions: [
        { key: 'stu-xlsx', label: tr('Excel'), icon: <FileSpreadsheet className="h-4 w-4" />, path: `/students/export${yq}`, filename: 'classdesk-students.xlsx' },
      ],
    },
    {
      title: tr('{Teacher} directory', { Teacher: T.Teacher }),
      desc: tr('All staff with employee codes, qualifications and subjects.'),
      icon: <Users className="h-5 w-5" />,
      tone: 'emerald',
      adminOnly: true,
      includes: [tr('Employee codes'), tr('Qualifications'), tr('Joining dates'), tr('Subject load')],
      actions: [
        { key: 'tch-xlsx', label: tr('Excel'), icon: <FileSpreadsheet className="h-4 w-4" />, path: '/teachers/export', filename: 'classdesk-teachers.xlsx' },
      ],
    },
    {
      title: tr('Data backup'),
      desc: tr("A complete copy of your {institute}'s setup and records.", { institute: T.institute }),
      icon: <Database className="h-5 w-5" />,
      tone: 'amber',
      adminOnly: true,
      includes: [tr('{Institute} settings', { Institute: T.Institute }), T.AcademicYears, tr('Record counts')],
      actions: [
        { key: 'bkp-json', label: tr('Download'), icon: <Download className="h-4 w-4" />, path: '/settings/backup-export', filename: 'classdesk-backup-snapshot.json' },
      ],
    },
  ];
  const reports = allReports.filter((rep) => (!rep.adminOnly || isAdmin) && (!rep.module || access.hasModule(rep.module)));

  return (
    <div>
      <PageHeader
        title={tr('Reports')}
        subtitle={selectedYear?.name
          ? tr('Download ready-made Excel and PDF reports for {year}.', { year: selectedYear.name })
          : tr('Download ready-made Excel and PDF reports.')}
      />
      <div className="cd-stagger grid grid-cols-1 gap-4 @2xl:grid-cols-2" style={{ ['--cd-step' as string]: '60ms' }}>
        {reports.map((rep) => (
          <Card key={rep.title} className="cd-spotlight group flex flex-col p-5 hover:border-line-strong">
            <div className="flex items-start gap-3.5">
              <span className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl transition-transform duration-200 ease-spring group-hover:-rotate-3 group-hover:scale-105 ${statTones[rep.tone].icon}`}>{rep.icon}</span>
              <div className="min-w-0">
                <h2 className="font-display text-[15px] font-bold text-slate-900 dark:text-white">{rep.title}</h2>
                <p className="mt-0.5 text-[13px] leading-relaxed text-slate-500 dark:text-slate-400">{rep.desc}</p>
              </div>
            </div>
            <ul className="mt-4 flex flex-wrap gap-1.5">
              {rep.includes.map((inc) => (
                <li key={inc} className="rounded-md bg-surface-2 px-2 py-1 text-[11.5px] font-medium text-slate-600 ring-1 ring-inset ring-line dark:text-slate-300">
                  {inc}
                </li>
              ))}
            </ul>
            <div className="flex-1" />
            <div className="mt-5 flex flex-wrap gap-2 border-t border-line pt-4">
              {rep.actions.map((a) => (
                <Button key={a.key} size="sm" variant="secondary" loading={busyKey === a.key} onClick={() => run(a.key, a.path, a.filename)}>
                  {doneKey === a.key ? <Check className="cd-pop h-4 w-4 text-emerald-600 dark:text-emerald-400" /> : a.icon} {a.label}
                </Button>
              ))}
            </div>
          </Card>
        ))}
      </div>
    </div>
  );
}
