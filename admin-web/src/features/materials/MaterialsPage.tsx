import { useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  BookMarked,
  Download,
  ExternalLink,
  Eye,
  File as FileIcon,
  FileText,
  Film,
  ImageIcon,
  Link2,
  NotebookPen,
  PlayCircle,
  Plus,
  Search,
  Trash2,
  UploadCloud,
  X,
} from 'lucide-react';
import { useAcademicYear, useAuth, useTerms, useToast } from '../../app/providers';
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorState,
  Field,
  IconButton,
  Input,
  inputClass,
  Modal,
  PageHeader,
  SegmentedControl,
  Select,
  Spinner,
  Switch,
} from '../../components/ui';
import { apiRequest, uploadWithProgress } from '../../lib/api';
import { fmtDate } from '../../lib/format';
import { useFamily } from '../family/family';
import { tr } from '../../lib/i18n';
import type { ClassRoom, MaterialAccess, StudyMaterialItem, StudyMaterialType, Subject, TeacherAssignment } from '../../types/api';

/* -------------------------------------------------------------------------- */
/* Files & kinds                                                               */
/* -------------------------------------------------------------------------- */

const MB = 1024 * 1024;
const MAX_VIDEO_BYTES = 1024 * MB; // keep in sync with backend AttachmentHelper
const MAX_DOC_BYTES = 50 * MB;
const VIDEO_EXT = ['.mp4', '.m4v', '.webm', '.mov'];
const DOC_EXT = ['.pdf', '.doc', '.docx', '.ppt', '.pptx', '.xls', '.xlsx', '.csv', '.txt', '.png', '.jpg', '.jpeg', '.webp', '.zip'];
const ACCEPT = [...VIDEO_EXT, ...DOC_EXT].join(',');

const extOf = (name: string | null | undefined) => {
  const m = /\.[a-z0-9]+$/i.exec(name ?? '');
  return m ? m[0].toLowerCase() : '';
};

export function fmtBytes(n: number | null | undefined): string {
  if (!n || n <= 0) return '';
  if (n >= 1024 * MB) return `${(n / (1024 * MB)).toFixed(1)} GB`;
  if (n >= MB) return `${(n / MB).toFixed(n >= 100 * MB ? 0 : 1)} MB`;
  return `${Math.max(1, Math.round(n / 1024))} KB`;
}

/** How a material opens. */
type Kind = 'video' | 'pdf' | 'image' | 'text' | 'file' | 'youtube' | 'link' | 'note';

function kindOf(m: StudyMaterialItem): Kind {
  if (m.attachmentId) {
    const type = m.attachmentContentType ?? '';
    const ext = extOf(m.attachmentName);
    if (m.type === 'Video' || type.startsWith('video/') || VIDEO_EXT.includes(ext)) return 'video';
    if (type === 'application/pdf' || ext === '.pdf') return 'pdf';
    if (type.startsWith('image/') || ['.png', '.jpg', '.jpeg', '.webp'].includes(ext)) return 'image';
    if (type === 'text/plain' || ext === '.txt') return 'text';
    return 'file';
  }
  if (m.externalUrl) return youtubeId(m.externalUrl) ? 'youtube' : 'link';
  return 'note';
}

/** YouTube video id from watch / youtu.be / shorts / embed links. */
function youtubeId(url: string): string | null {
  try {
    const u = new URL(url);
    const host = u.hostname.replace(/^www\.|^m\./, '');
    let id: string | null = null;
    if (host === 'youtu.be') id = u.pathname.slice(1);
    else if (host === 'youtube.com' || host === 'youtube-nocookie.com') {
      id = u.searchParams.get('v') ?? (/^\/(?:shorts|embed|live)\/([^/?#]+)/.exec(u.pathname)?.[1] ?? null);
    }
    return id && /^[\w-]{6,20}$/.test(id) ? id : null;
  } catch {
    return null;
  }
}

function typeMeta(type: StudyMaterialType): { label: string; icon: ReactNode; tile: string } {
  switch (type) {
    case 'Video':
      return { label: tr('Video'), icon: <Film className="h-5 w-5" />, tile: 'bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300' };
    case 'Pdf':
      return { label: 'PDF', icon: <FileText className="h-5 w-5" />, tile: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300' };
    case 'Document':
      return { label: tr('Document'), icon: <FileIcon className="h-5 w-5" />, tile: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300' };
    case 'VideoLink':
      return { label: tr('Link'), icon: <PlayCircle className="h-5 w-5" />, tile: 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300' };
    default:
      return { label: tr('Notes'), icon: <NotebookPen className="h-5 w-5" />, tile: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300' };
  }
}

type Filter = 'all' | 'video' | 'pdf' | 'notes' | 'link';

function matchesFilter(m: StudyMaterialItem, f: Filter): boolean {
  switch (f) {
    case 'video':
      return m.type === 'Video';
    case 'pdf':
      return m.type === 'Pdf';
    case 'notes':
      return m.type === 'Note' || m.type === 'Document';
    case 'link':
      return m.type === 'VideoLink';
    default:
      return true;
  }
}

/** Start a download from a signed link (the server sends it as an attachment, so the page stays). */
function startDownload(path: string) {
  const a = document.createElement('a');
  a.href = `/api/v1${path}`;
  a.rel = 'noopener';
  document.body.appendChild(a);
  a.click();
  a.remove();
}

/* -------------------------------------------------------------------------- */
/* Page                                                                        */
/* -------------------------------------------------------------------------- */

export function MaterialsPage() {
  const T = useTerms();
  const { isAdmin, isTeacher } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const canPost = isAdmin || isTeacher;
  // Parents see the child picked in the top bar (the server sends material for all their children).
  const { isParent, activeChild } = useFamily();

  const materialsQ = useQuery({
    queryKey: ['materials', selectedYearId],
    queryFn: () => apiRequest<StudyMaterialItem[]>(`/materials${selectedYearId ? `?academicYearId=${selectedYearId}` : ''}`),
  });

  const [filter, setFilter] = useState<Filter>('all');
  const [subjectFilter, setSubjectFilter] = useState('');
  const [sectionFilter, setSectionFilter] = useState('');
  const [search, setSearch] = useState('');
  const [uploadOpen, setUploadOpen] = useState(false);
  const [viewing, setViewing] = useState<StudyMaterialItem | null>(null);
  const [removing, setRemoving] = useState<StudyMaterialItem | null>(null);

  const all = useMemo(() => {
    const items = materialsQ.data ?? [];
    if (!isParent || !activeChild) return items;
    return items.filter((m) => m.classRoomName === activeChild.classRoomName && m.sectionName === activeChild.sectionName);
  }, [materialsQ.data, isParent, activeChild]);
  const subjects = useMemo(() => uniqueBy(all.map((m) => ({ id: m.subjectId, name: m.subjectName }))), [all]);
  const sections = useMemo(
    () => uniqueBy(all.map((m) => ({ id: m.sectionId, name: `${m.classRoomName} ${T.sectionLabel(m.sectionName)}` }))),
    [all, T],
  );
  const q = search.trim().toLowerCase();
  const shown = all.filter(
    (m) =>
      matchesFilter(m, filter) &&
      (!subjectFilter || m.subjectId === subjectFilter) &&
      (!sectionFilter || m.sectionId === sectionFilter) &&
      (!q || m.title.toLowerCase().includes(q) || (m.description ?? '').toLowerCase().includes(q) || m.teacherName.toLowerCase().includes(q)),
  );
  const filtered = filter !== 'all' || !!subjectFilter || !!sectionFilter || !!q;
  const count = (f: Filter) => all.filter((m) => matchesFilter(m, f)).length;

  const del = useMutation({
    mutationFn: (id: string) => apiRequest(`/materials/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['materials'] });
      push('success', tr('Study material removed.'));
      setRemoving(null);
    },
    onError: (err) => push('error', err, tr('Could not remove it. Please try again.')),
  });

  const openItem = (m: StudyMaterialItem) => {
    const kind = kindOf(m);
    if (kind === 'link' && m.externalUrl) {
      window.open(m.externalUrl, '_blank', 'noopener,noreferrer');
      return;
    }
    setViewing(m);
  };

  const addButton = canPost && (
    <Button size="sm" onClick={() => setUploadOpen(true)}>
      <Plus className="h-4 w-4" /> {tr('Add material')}
    </Button>
  );

  return (
    <div>
      <PageHeader
        title={tr('Study Material')}
        subtitle={tr('Recorded lectures, PDFs, notes and links for each {cls} and subject.', { cls: T.cls })}
        actions={addButton}
      />

      {materialsQ.isLoading ? (
        <Spinner />
      ) : materialsQ.isError ? (
        <ErrorState
          message={materialsQ.error instanceof Error ? materialsQ.error.message : tr('Request failed. Please try again.')}
          onRetry={() => materialsQ.refetch()}
        />
      ) : all.length === 0 ? (
        <EmptyState
          icon={<BookMarked className="h-5 w-5" />}
          title={tr('No study material yet')}
          description={tr('Upload recorded lectures, PDFs and notes, or share video links. Students watch and read them in the ClassDesk app.')}
          action={addButton}
        />
      ) : (
        <>
          <div className="mb-5 flex flex-col gap-3 @3xl:flex-row @3xl:items-center @3xl:justify-between">
            <SegmentedControl<Filter>
              ariaLabel={tr('Type')}
              value={filter}
              onChange={setFilter}
              options={[
                { value: 'all', label: `${tr('All')} · ${all.length}` },
                { value: 'video', label: `${tr('Videos')} · ${count('video')}` },
                { value: 'pdf', label: `${tr('PDFs')} · ${count('pdf')}` },
                { value: 'notes', label: `${tr('Notes & files')} · ${count('notes')}` },
                { value: 'link', label: `${tr('Links')} · ${count('link')}` },
              ]}
            />
            <div className="flex flex-wrap items-center gap-2">
              {sections.length > 1 && (
                <Select value={sectionFilter} onChange={(e) => setSectionFilter(e.target.value)} aria-label={T.Section} className="w-auto min-w-[9.5rem]">
                  <option value="">{tr('All {sections}', { sections: T.sections })}</option>
                  {sections.map((s) => (
                    <option key={s.id} value={s.id}>
                      {s.name}
                    </option>
                  ))}
                </Select>
              )}
              {subjects.length > 1 && (
                <Select value={subjectFilter} onChange={(e) => setSubjectFilter(e.target.value)} aria-label={tr('Subject')} className="w-auto min-w-[9.5rem]">
                  <option value="">{tr('All subjects')}</option>
                  {subjects.map((s) => (
                    <option key={s.id} value={s.id}>
                      {s.name}
                    </option>
                  ))}
                </Select>
              )}
              <div className="relative">
                <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
                <Input
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  placeholder={tr('Search material')}
                  aria-label={tr('Search material')}
                  className="w-48 pl-8"
                />
              </div>
            </div>
          </div>

          {shown.length === 0 ? (
            <div className="rounded-2xl border border-dashed border-line px-6 py-12 text-center">
              <p className="text-sm font-semibold text-slate-700 dark:text-slate-200">{tr('Nothing matches these filters.')}</p>
              {filtered && (
                <Button
                  size="sm"
                  variant="secondary"
                  className="mt-4"
                  onClick={() => {
                    setFilter('all');
                    setSubjectFilter('');
                    setSectionFilter('');
                    setSearch('');
                  }}
                >
                  {tr('Clear filters')}
                </Button>
              )}
            </div>
          ) : (
            <div className="cd-stagger grid grid-cols-1 gap-4 @2xl:grid-cols-2 @4xl:grid-cols-3">
              {shown.map((m) => (
                <MaterialCard key={m.id} m={m} canManage={canPost} onOpen={() => openItem(m)} onRemove={() => setRemoving(m)} />
              ))}
            </div>
          )}
        </>
      )}

      {canPost && <UploadMaterialModal open={uploadOpen} onClose={() => setUploadOpen(false)} />}
      {viewing && <MaterialViewer material={viewing} onClose={() => setViewing(null)} />}

      <Modal open={!!removing} onClose={() => setRemoving(null)} title={tr('Remove this study material?')} maxWidth="max-w-md">
        <p className="text-sm leading-relaxed text-slate-600 dark:text-slate-300">
          {tr('Students will no longer see “{title}”.', { title: removing?.title ?? '' })}
        </p>
        <div className="mt-6 flex justify-end gap-2">
          <Button variant="secondary" onClick={() => setRemoving(null)}>
            {tr('Cancel')}
          </Button>
          <Button variant="danger" loading={del.isPending} onClick={() => removing && del.mutate(removing.id)}>
            <Trash2 className="h-4 w-4" /> {tr('Remove')}
          </Button>
        </div>
      </Modal>
    </div>
  );
}

function uniqueBy<T extends { id: string; name: string }>(items: T[]): T[] {
  const seen = new Map<string, T>();
  for (const it of items) if (!seen.has(it.id)) seen.set(it.id, it);
  return [...seen.values()].sort((a, b) => a.name.localeCompare(b.name));
}

/* -------------------------------------------------------------------------- */
/* Card                                                                        */
/* -------------------------------------------------------------------------- */

function MaterialCard({ m, canManage, onOpen, onRemove }: { m: StudyMaterialItem; canManage: boolean; onOpen: () => void; onRemove: () => void }) {
  const T = useTerms();
  const meta = typeMeta(m.type);
  const kind = kindOf(m);
  const size = fmtBytes(m.attachmentSizeBytes);

  const action: { label: string; icon: ReactNode } =
    kind === 'video' || kind === 'youtube'
      ? { label: tr('Watch'), icon: <PlayCircle className="h-3.5 w-3.5" /> }
      : kind === 'note'
        ? { label: tr('Read'), icon: <NotebookPen className="h-3.5 w-3.5" /> }
        : kind === 'link'
          ? { label: tr('Open link'), icon: <ExternalLink className="h-3.5 w-3.5" /> }
          : kind === 'file'
            ? { label: tr('Download'), icon: <Download className="h-3.5 w-3.5" /> }
            : { label: tr('View'), icon: <Eye className="h-3.5 w-3.5" /> };

  return (
    <Card className="cd-spotlight group flex flex-col p-5 hover:border-line-strong">
      <div className="flex items-start justify-between gap-3">
        <button
          type="button"
          onClick={onOpen}
          aria-label={action.label}
          className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl transition-transform duration-200 ease-spring group-hover:-rotate-3 group-hover:scale-105 active:scale-95 cursor-pointer ${meta.tile}`}
        >
          {meta.icon}
        </button>
        <div className="flex items-center gap-1.5">
          {canManage && m.attachmentId && !m.allowDownload && <Badge tone="warning">{tr('View only')}</Badge>}
          {canManage && (
            <IconButton
              label={tr('Remove material')}
              onClick={onRemove}
              className="-mr-1.5 -mt-1.5 opacity-60 hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 dark:hover:bg-rose-500/10"
            >
              <Trash2 className="h-4 w-4" />
            </IconButton>
          )}
        </div>
      </div>
      <button type="button" onClick={onOpen} className="mt-3 text-left cursor-pointer">
        <h3 className="line-clamp-2 text-[14px] font-bold leading-snug text-slate-900 hover:text-indigo-600 dark:text-white dark:hover:text-indigo-300">
          {m.title}
        </h3>
      </button>
      {m.description && <p className="mt-1 line-clamp-2 text-[12.5px] leading-relaxed text-slate-500 dark:text-slate-400">{m.description}</p>}
      <div className="mt-2 flex flex-wrap items-center gap-1.5">
        <Badge tone="brand">{m.subjectName}</Badge>
        <Badge>
          {m.classRoomName} {T.sectionLabel(m.sectionName)}
        </Badge>
      </div>
      <div className="flex-1" />
      <div className="mt-4 flex items-center justify-between gap-2 border-t border-line pt-3.5">
        <span className="min-w-0 truncate text-xs text-slate-500 dark:text-slate-400" title={m.attachmentName ?? undefined}>
          {[meta.label, size, m.teacherName, fmtDate(m.createdAtUtc)].filter(Boolean).join(' · ')}
        </span>
        <Button size="sm" variant="secondary" className="shrink-0" onClick={onOpen}>
          {action.icon} {action.label}
        </Button>
      </div>
    </Card>
  );
}

/* -------------------------------------------------------------------------- */
/* Viewer                                                                      */
/* -------------------------------------------------------------------------- */

const SPEEDS = ['0.75', '1', '1.25', '1.5', '2'] as const;
type Speed = (typeof SPEEDS)[number];

function MaterialViewer({ material: m, onClose }: { material: StudyMaterialItem; onClose: () => void }) {
  const kind = kindOf(m);
  const hasFile = !!m.attachmentId;
  const accessQ = useQuery({
    queryKey: ['material-access', m.id],
    queryFn: () => apiRequest<MaterialAccess>(`/materials/${m.id}/access`),
    enabled: hasFile,
    staleTime: 30 * 60 * 1000, // links work for 6 hours
    retry: 1,
  });
  const access = accessQ.data;
  const src = access ? `/api/v1${access.streamPath}` : '';

  // Plain files can't be shown in the browser: start the download straight away.
  const autoDownloaded = useRef(false);
  useEffect(() => {
    if (kind === 'file' && access?.downloadPath && !autoDownloaded.current) {
      autoDownloaded.current = true;
      startDownload(access.downloadPath);
    }
  }, [kind, access]);

  const meta = typeMeta(m.type);
  const subtitle = [m.subjectName, `${m.classRoomName} ${m.sectionName}`, m.teacherName, fmtDate(m.createdAtUtc)].join(' · ');

  let body: ReactNode;
  if (hasFile && accessQ.isLoading) body = <Spinner />;
  else if (hasFile && accessQ.isError)
    body = (
      <ErrorState
        message={accessQ.error instanceof Error ? accessQ.error.message : tr('Request failed. Please try again.')}
        onRetry={() => accessQ.refetch()}
      />
    );
  else if (kind === 'video') body = <VideoPlayer src={src} canDownload={!!access?.downloadPath} onExpired={() => accessQ.refetch()} />;
  else if (kind === 'pdf' || kind === 'text')
    body = <iframe src={src} title={m.title} className="h-[72vh] w-full rounded-xl border border-line bg-white" />;
  else if (kind === 'image')
    body = (
      <div className="flex justify-center rounded-xl bg-slate-50 p-2 dark:bg-white/[0.03]">
        <img src={src} alt={m.title} className="max-h-[70vh] rounded-lg object-contain" />
      </div>
    );
  else if (kind === 'youtube' && m.externalUrl)
    body = (
      <div className="aspect-video w-full overflow-hidden rounded-xl bg-black">
        <iframe
          src={`https://www.youtube-nocookie.com/embed/${youtubeId(m.externalUrl)}?rel=0`}
          title={m.title}
          className="h-full w-full"
          allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share"
          referrerPolicy="strict-origin-when-cross-origin"
          allowFullScreen
        />
      </div>
    );
  else if (kind === 'note')
    body = (
      <div className="whitespace-pre-wrap rounded-xl border border-line bg-surface-2 p-5 text-[14px] leading-relaxed text-slate-800 dark:text-slate-100">
        {m.description || tr('This note is empty.')}
      </div>
    );
  else
    body = (
      <div className="flex flex-col items-center rounded-xl border border-dashed border-line px-6 py-10 text-center">
        <span className={`flex h-12 w-12 items-center justify-center rounded-2xl ${meta.tile}`}>{meta.icon}</span>
        <p className="mt-4 max-w-full truncate text-sm font-semibold text-slate-900 dark:text-white">{access?.fileName ?? m.attachmentName}</p>
        <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">{fmtBytes(access?.sizeBytes ?? m.attachmentSizeBytes)}</p>
        <p className="mt-3 max-w-sm text-[13px] leading-relaxed text-slate-500 dark:text-slate-400">
          {access?.downloadPath
            ? tr('Your download has started. This file opens in its own app (Word, PowerPoint, Excel…).')
            : tr('Students can only view this file in the app.')}
        </p>
      </div>
    );

  return (
    <Modal open onClose={onClose} title={m.title} subtitle={subtitle} maxWidth="max-w-4xl">
      <div className="space-y-4">
        {body}
        {m.description && kind !== 'note' && <p className="whitespace-pre-wrap text-[13.5px] leading-relaxed text-slate-600 dark:text-slate-300">{m.description}</p>}
        <div className="flex flex-wrap items-center justify-between gap-2">
          <span className="text-xs text-slate-500 dark:text-slate-400">
            {[meta.label, access?.fileName ?? m.attachmentName, fmtBytes(access?.sizeBytes ?? m.attachmentSizeBytes)].filter(Boolean).join(' · ')}
          </span>
          <div className="flex flex-wrap gap-2">
            {(kind === 'youtube' || kind === 'link') && m.externalUrl && (
              <a
                href={m.externalUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex h-8 items-center gap-1.5 rounded-[10px] border border-line px-3 text-xs font-semibold text-slate-700 transition hover:border-indigo-300 hover:text-indigo-600 dark:text-slate-200 dark:hover:text-indigo-300"
              >
                <ExternalLink className="h-3.5 w-3.5" /> {tr('Open in new tab')}
              </a>
            )}
            {(kind === 'pdf' || kind === 'image' || kind === 'text') && src && (
              <a
                href={src}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex h-8 items-center gap-1.5 rounded-[10px] border border-line px-3 text-xs font-semibold text-slate-700 transition hover:border-indigo-300 hover:text-indigo-600 dark:text-slate-200 dark:hover:text-indigo-300"
              >
                <ExternalLink className="h-3.5 w-3.5" /> {tr('Open in new tab')}
              </a>
            )}
            {access?.downloadPath && (
              <Button size="sm" variant="secondary" onClick={() => startDownload(access.downloadPath!)}>
                <Download className="h-3.5 w-3.5" /> {tr('Download')}
              </Button>
            )}
          </div>
        </div>
      </div>
    </Modal>
  );
}

function VideoPlayer({ src, canDownload, onExpired }: { src: string; canDownload: boolean; onExpired: () => void }) {
  const ref = useRef<HTMLVideoElement>(null);
  const [speed, setSpeed] = useState<Speed>('1');
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (ref.current) ref.current.playbackRate = Number(speed);
  }, [speed, src]);

  return (
    <div className="space-y-3">
      <div className="overflow-hidden rounded-xl bg-black">
        {failed ? (
          <div className="flex aspect-video flex-col items-center justify-center gap-3 px-6 text-center text-slate-200">
            <Film className="h-8 w-8 opacity-70" />
            <p className="max-w-md text-sm leading-relaxed">
              {tr('This video could not be played in the browser. The link may have expired, or the video format is not supported here.')}
            </p>
            <Button
              size="sm"
              variant="secondary"
              onClick={() => {
                setFailed(false);
                onExpired();
              }}
            >
              {tr('Try again')}
            </Button>
          </div>
        ) : (
          <video
            ref={ref}
            key={src}
            src={src}
            controls
            autoPlay
            playsInline
            preload="metadata"
            controlsList={canDownload ? undefined : 'nodownload'}
            onLoadedMetadata={(e) => (e.currentTarget.playbackRate = Number(speed))}
            onError={() => setFailed(true)}
            className="aspect-video max-h-[70vh] w-full bg-black"
          />
        )}
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-xs font-medium text-slate-500 dark:text-slate-400">{tr('Playback speed')}</span>
        <SegmentedControl<Speed> size="xs" ariaLabel={tr('Playback speed')} value={speed} onChange={setSpeed} options={SPEEDS.map((s) => ({ value: s, label: `${s}×` }))} />
      </div>
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* Upload                                                                      */
/* -------------------------------------------------------------------------- */

type Mode = 'file' | 'link' | 'note';

function UploadMaterialModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const T = useTerms();
  const { user, isAdmin } = useAuth();
  const { selectedYearId } = useAcademicYear();
  const { push } = useToast();
  const qc = useQueryClient();
  const scoped = !isAdmin && !!user?.teacherId;

  const classesQ = useQuery({
    queryKey: ['classes', selectedYearId],
    queryFn: () => apiRequest<ClassRoom[]>('/academics/classes'),
    enabled: open,
  });
  const subjectsQ = useQuery({ queryKey: ['subjects'], queryFn: () => apiRequest<Subject[]>('/academics/subjects'), enabled: open });
  const assignmentsQ = useQuery({
    queryKey: ['teacher-assignments', selectedYearId, user?.teacherId],
    queryFn: () =>
      apiRequest<TeacherAssignment[]>(`/academics/teacher-assignments?academicYearId=${selectedYearId ?? ''}&teacherId=${user?.teacherId ?? ''}`),
    enabled: open && scoped && !!selectedYearId,
  });

  // Teachers only see the sections and subjects they teach; admins see everything.
  const sectionOptions = useMemo(() => {
    if (scoped) {
      return uniqueBy(
        (assignmentsQ.data ?? []).map((a) => ({ id: a.sectionId, name: `${a.classRoomName} ${T.sectionLabel(a.sectionName)}` })),
      );
    }
    return (classesQ.data ?? []).flatMap((c) => c.sections.map((s) => ({ id: s.id, name: `${c.name} ${T.sectionLabel(s.name)}` })));
  }, [scoped, assignmentsQ.data, classesQ.data, T]);

  const [mode, setMode] = useState<Mode>('file');
  const [sectionId, setSectionId] = useState('');
  const [subjectId, setSubjectId] = useState('');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [externalUrl, setExternalUrl] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [fileError, setFileError] = useState('');
  const [allowDownload, setAllowDownload] = useState(true);
  const [allowTouched, setAllowTouched] = useState(false);
  const [progress, setProgress] = useState<{ sent: number; total: number } | null>(null);
  const [busy, setBusy] = useState(false);
  const [dragOver, setDragOver] = useState(false);
  const abortRef = useRef<AbortController | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  const effectiveSection = sectionOptions.some((s) => s.id === sectionId) ? sectionId : (sectionOptions[0]?.id ?? '');
  const subjectOptions = useMemo(() => {
    const all = subjectsQ.data ?? [];
    if (!scoped) return all;
    const codes = new Set(
      (assignmentsQ.data ?? []).filter((a) => a.sectionId === effectiveSection).map((a) => a.subjectCode.toUpperCase()),
    );
    return all.filter((s) => codes.has(s.code.toUpperCase()));
  }, [scoped, subjectsQ.data, assignmentsQ.data, effectiveSection]);
  const effectiveSubject = subjectOptions.some((s) => s.id === subjectId) ? subjectId : (subjectOptions[0]?.id ?? '');

  const isVideo = !!file && VIDEO_EXT.includes(extOf(file.name));

  const reset = () => {
    setMode('file');
    setTitle('');
    setDescription('');
    setExternalUrl('');
    setFile(null);
    setFileError('');
    setAllowDownload(true);
    setAllowTouched(false);
    setProgress(null);
  };

  const close = () => {
    abortRef.current?.abort();
    onClose();
  };

  const pickFile = (f: File | null) => {
    setFileError('');
    if (!f) {
      setFile(null);
      return;
    }
    const ext = extOf(f.name);
    const video = VIDEO_EXT.includes(ext);
    if (!video && !DOC_EXT.includes(ext)) {
      setFile(null);
      setFileError(tr('This file type can’t be uploaded. Use a video (MP4, MOV, WebM), PDF, Word, PowerPoint, Excel, image, text or ZIP file.'));
      return;
    }
    if (video && f.size > MAX_VIDEO_BYTES) {
      setFile(null);
      setFileError(tr('Videos can be up to 1 GB. Please compress the video or upload it to YouTube and share the link.'));
      return;
    }
    if (!video && f.size > MAX_DOC_BYTES) {
      setFile(null);
      setFileError(tr('Files can be up to 50 MB.'));
      return;
    }
    setFile(f);
    if (!allowTouched) setAllowDownload(!video);
    if (!title.trim()) setTitle(f.name.replace(/\.[^.]+$/, '').replace(/[_-]+/g, ' ').trim().slice(0, 200));
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!selectedYearId || !effectiveSection || !effectiveSubject) {
      push('error', tr('Choose a {section} and subject first.', { section: T.section }));
      return;
    }
    if (mode === 'file' && !file) {
      setFileError(tr('Choose a file to upload.'));
      return;
    }
    if (mode === 'link' && !/^https?:\/\/\S+$/i.test(externalUrl.trim())) {
      push('error', tr('Enter a valid link starting with http:// or https://.'));
      return;
    }
    if (mode === 'note' && !description.trim()) {
      push('error', tr('Write the note text or attach a file.'));
      return;
    }

    const fd = new FormData();
    fd.append('academicYearId', selectedYearId);
    fd.append('sectionId', effectiveSection);
    fd.append('subjectId', effectiveSubject);
    fd.append('title', title.trim());
    if (description.trim()) fd.append('description', description.trim());
    fd.append('type', mode === 'link' ? 'VideoLink' : mode === 'note' ? 'Note' : 'Document'); // the server detects Video/PDF from the file
    if (mode === 'link') fd.append('externalUrl', externalUrl.trim());
    if (mode === 'file' && file) {
      fd.append('allowDownload', String(allowDownload));
      fd.append('file', file);
    }

    const controller = new AbortController();
    abortRef.current = controller;
    setBusy(true);
    setProgress(mode === 'file' && file ? { sent: 0, total: file.size } : null);
    try {
      await uploadWithProgress('/materials', fd, {
        signal: controller.signal,
        onProgress: (sent, total) => setProgress({ sent, total }),
      });
      push('success', tr('Study material published.'));
      qc.invalidateQueries({ queryKey: ['materials'] });
      reset();
      onClose();
    } catch (err) {
      if (err instanceof DOMException && err.name === 'AbortError') push('info', tr('Upload cancelled.'));
      else push('error', err, tr('Upload failed. Please try again.'));
    } finally {
      abortRef.current = null;
      setBusy(false);
      setProgress(null);
    }
  };

  const pct = progress && progress.total > 0 ? Math.min(100, Math.round((progress.sent / progress.total) * 100)) : 0;
  const loadingScope = classesQ.isLoading || subjectsQ.isLoading || (scoped && assignmentsQ.isLoading);

  return (
    <Modal
      open={open}
      onClose={close}
      title={tr('Add study material')}
      subtitle={tr('Students in the {section} can watch or read it in their app.', { section: T.section })}
      maxWidth="max-w-xl"
    >
      <form onSubmit={submit} className="space-y-4">
        <SegmentedControl<Mode>
          ariaLabel={tr('What are you adding?')}
          value={mode}
          onChange={(v) => !busy && setMode(v)}
          className="w-full [&>button]:flex-1"
          options={[
            { value: 'file', label: <span className="inline-flex items-center gap-1.5"><UploadCloud className="h-3.5 w-3.5" /> {tr('Upload file')}</span> },
            { value: 'link', label: <span className="inline-flex items-center gap-1.5"><Link2 className="h-3.5 w-3.5" /> {tr('Video link')}</span> },
            { value: 'note', label: <span className="inline-flex items-center gap-1.5"><NotebookPen className="h-3.5 w-3.5" /> {tr('Text note')}</span> },
          ]}
        />

        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label={T.Section}>
            <Select value={effectiveSection} onChange={(e) => setSectionId(e.target.value)} required disabled={busy || loadingScope}>
              {sectionOptions.length === 0 && <option value="">{loadingScope ? tr('Loading…') : tr('No {sections} assigned', { sections: T.sections })}</option>}
              {sectionOptions.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name}
                </option>
              ))}
            </Select>
          </Field>
          <Field label={tr('Subject')}>
            <Select value={effectiveSubject} onChange={(e) => setSubjectId(e.target.value)} required disabled={busy || loadingScope}>
              {subjectOptions.length === 0 && <option value="">{loadingScope ? tr('Loading…') : tr('No subjects')}</option>}
              {subjectOptions.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name}
                </option>
              ))}
            </Select>
          </Field>
        </div>

        {mode === 'file' && (
          <Field label={tr('File')} error={fileError || undefined} hint={tr('Videos (MP4, MOV, WebM) up to 1 GB · PDF, Word, PowerPoint, Excel, images and ZIP up to 50 MB')}>
            <div
              onDragOver={(e) => {
                e.preventDefault();
                setDragOver(true);
              }}
              onDragLeave={() => setDragOver(false)}
              onDrop={(e) => {
                e.preventDefault();
                setDragOver(false);
                if (!busy) pickFile(e.dataTransfer.files?.[0] ?? null);
              }}
              className={`flex items-center gap-3 rounded-xl border border-dashed px-4 py-3.5 transition ${
                dragOver ? 'border-indigo-400 bg-indigo-50/60 dark:bg-indigo-500/10' : 'border-line bg-surface-2'
              }`}
            >
              <span className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${file ? typeMeta(isVideo ? 'Video' : extOf(file.name) === '.pdf' ? 'Pdf' : 'Document').tile : 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300'}`}>
                {file ? (isVideo ? <Film className="h-5 w-5" /> : /\.(png|jpe?g|webp)$/i.test(file.name) ? <ImageIcon className="h-5 w-5" /> : <FileText className="h-5 w-5" />) : <UploadCloud className="h-5 w-5" />}
              </span>
              <div className="min-w-0 flex-1">
                {file ? (
                  <>
                    <p className="truncate text-[13px] font-semibold text-slate-900 dark:text-white">{file.name}</p>
                    <p className="text-xs text-slate-500 dark:text-slate-400">{fmtBytes(file.size)}</p>
                  </>
                ) : (
                  <>
                    <p className="text-[13px] font-semibold text-slate-800 dark:text-slate-100">{tr('Drop a file here')}</p>
                    <p className="text-xs text-slate-500 dark:text-slate-400">{tr('or choose one from your computer')}</p>
                  </>
                )}
              </div>
              {file && !busy ? (
                <IconButton label={tr('Remove file')} onClick={() => pickFile(null)}>
                  <X className="h-4 w-4" />
                </IconButton>
              ) : (
                <Button type="button" size="sm" variant="secondary" disabled={busy} onClick={() => fileInput.current?.click()}>
                  {tr('Choose file')}
                </Button>
              )}
              <input
                ref={fileInput}
                type="file"
                accept={ACCEPT}
                className="hidden"
                onChange={(e) => {
                  pickFile(e.target.files?.[0] ?? null);
                  e.target.value = '';
                }}
              />
            </div>
          </Field>
        )}

        {mode === 'link' && (
          <Field label={tr('Video link')} hint={tr('YouTube links play right here; other links open in a new tab.')}>
            <Input type="url" value={externalUrl} onChange={(e) => setExternalUrl(e.target.value)} required placeholder="https://www.youtube.com/watch?v=…" disabled={busy} />
          </Field>
        )}

        <Field label={tr('Title')}>
          <Input value={title} onChange={(e) => setTitle(e.target.value)} required maxLength={200} disabled={busy} placeholder={tr('e.g. Chapter 3 — Quadratic equations')} />
        </Field>

        <Field label={mode === 'note' ? tr('Note') : tr('Description (optional)')}>
          <textarea
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            rows={mode === 'note' ? 6 : 3}
            required={mode === 'note'}
            disabled={busy}
            className={inputClass}
            placeholder={mode === 'note' ? tr('Write the note for students…') : tr('What should students focus on?')}
          />
        </Field>

        {mode === 'file' && (
          <div className="rounded-xl border border-line p-3.5">
            <Switch
              checked={allowDownload}
              onChange={(v) => {
                setAllowDownload(v);
                setAllowTouched(true);
              }}
              disabled={busy}
              label={tr('Students can download')}
              description={
                allowDownload
                  ? tr('Students and parents can save the file on their phone and open it offline.')
                  : tr('Students and parents can watch or read it in the app, but there is no download button.')
              }
            />
          </div>
        )}

        {progress && (
          <div className="rounded-xl border border-indigo-200 bg-indigo-50/60 p-3.5 dark:border-indigo-500/25 dark:bg-indigo-500/10" aria-live="polite">
            <div className="flex items-center justify-between gap-3 text-xs font-semibold text-indigo-900 dark:text-indigo-200">
              <span>{pct < 100 ? tr('Uploading… {pct}%', { pct }) : tr('Processing…')}</span>
              <span className="tabular-nums">
                {tr('{sent} of {total}', { sent: fmtBytes(progress.sent) || '0 KB', total: fmtBytes(progress.total) })}
              </span>
            </div>
            <div className="mt-2 h-2 overflow-hidden rounded-full bg-indigo-100 dark:bg-white/10">
              <div className="h-full rounded-full bg-indigo-600 transition-[width] duration-300 dark:bg-indigo-400" style={{ width: `${pct}%` }} />
            </div>
            <p className="mt-2 text-[11.5px] text-indigo-900/70 dark:text-indigo-200/70">{tr('Keep this window open until the upload finishes.')}</p>
          </div>
        )}

        <div className="flex justify-end gap-2">
          {busy ? (
            <Button type="button" variant="secondary" onClick={() => abortRef.current?.abort()}>
              {tr('Cancel upload')}
            </Button>
          ) : (
            <Button type="button" variant="secondary" onClick={close}>
              {tr('Cancel')}
            </Button>
          )}
          <Button type="submit" loading={busy} disabled={loadingScope || sectionOptions.length === 0}>
            {tr('Publish')}
          </Button>
        </div>
      </form>
    </Modal>
  );
}
