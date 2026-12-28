import '@livekit/components-styles';
import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent, type ReactNode } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  CarouselLayout, FocusLayout, FocusLayoutContainer, GridLayout, isTrackReference, LayoutContextProvider, LiveKitRoom, ParticipantTile,
  RoomAudioRenderer, StartAudio, TrackToggle, useChat, useConnectionState, useParticipants, usePreviewTracks, useRoomContext, useTracks,
} from '@livekit/components-react';
import {
  ConnectionErrorReason, ConnectionState, DisconnectReason, Track, VideoPresets, type LocalVideoTrack, type Participant, type RoomOptions,
} from 'livekit-client';
import {
  ArrowLeft, Clock, Loader2, MessageSquare, Mic, MicOff, PhoneOff, Radio, Send, UserMinus, Users, Video, VideoOff, WifiOff, X,
} from 'lucide-react';
import { useAuth, useTerms, useToast } from '../../app/providers';
import { Button } from '../../components/ui';
import { apiRequest, ApiClientError } from '../../lib/api';
import { tr } from '../../lib/i18n';
import {
  apiBase, fmtClock, fmtWhen, participantInfo, roleLabel, sessionTitle, type LiveJoin, type LiveKind, type LiveSession,
} from './liveTypes';

type Stage = 'prejoin' | 'call' | 'after';
type AfterReason = 'left' | 'ended' | 'you-ended' | 'removed' | 'duplicate' | 'lost';

/** Keeps video light: the picture adapts to each screen and unused qualities aren't sent (less data, lower cost). */
function roomOptions(highQuality: boolean): RoomOptions {
  return {
    adaptiveStream: true,
    dynacast: true,
    videoCaptureDefaults: { resolution: (highQuality ? VideoPresets.h540 : VideoPresets.h360).resolution },
    publishDefaults: { simulcast: true },
  };
}

/** Nothing more can happen in this call: cancelled, finished for good, or its booked time passed. */
function isClosed(s: LiveSession): boolean {
  return s.status === 'Cancelled' || (s.status === 'Ended' && !s.canStart) || s.isMissed;
}

/** Phone browsers can't share the screen, so the button is left out there. */
const CAN_SHARE_SCREEN = typeof navigator !== 'undefined' && typeof navigator.mediaDevices?.getDisplayMedia === 'function';

/** Red, in the call's own button style. */
const END_BUTTON_STYLE = { '--lk-control-bg': '#e11d48', '--lk-control-hover-bg': '#f43f5e', '--lk-control-fg': '#fff' } as CSSProperties;

/** "a1b2…" (32 hex, the call identity) → "a1b2c3d4-…" (what the server expects). */
function userIdOf(identity: string): string {
  return /^[0-9a-f]{32}$/i.test(identity)
    ? `${identity.slice(0, 8)}-${identity.slice(8, 12)}-${identity.slice(12, 16)}-${identity.slice(16, 20)}-${identity.slice(20)}`
    : identity;
}

export function MeetingRoomPage() {
  return <LiveRoomPage kind="ParentMeeting" />;
}

export function OnlineClassRoomPage() {
  return <LiveRoomPage kind="OnlineClass" />;
}

function LiveRoomPage({ kind }: { kind: LiveKind }) {
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const { access } = useAuth();
  const { push } = useToast();
  const [stage, setStage] = useState<Stage>('prejoin');
  const [after, setAfter] = useState<AfterReason>('left');
  const [pass, setPass] = useState<LiveJoin | null>(null);
  const [joinError, setJoinError] = useState<string | null>(null);
  const backPath = access.portal === 'family' ? (kind === 'ParentMeeting' ? '/me/meetings' : '/me/online-classes') : apiBase(kind);

  const sessionQ = useQuery({
    queryKey: ['live-session', kind, id],
    queryFn: () => apiRequest<LiveSession>(`${apiBase(kind)}/${id}`),
    // Waiting for the host: the Join button turns on by itself.
    refetchInterval: stage === 'call' ? false : 10_000,
  });
  const session = sessionQ.data;
  const isStudent = session?.kind === 'OnlineClass' && !session.canManage;
  const [camOn, setCamOn] = useState<boolean | null>(null);
  const [micOn, setMicOn] = useState<boolean | null>(null);
  // Students start with camera and microphone off; teachers and parents start with both on.
  const cam = camOn ?? !isStudent;
  const mic = micOn ?? !isStudent;

  const join = useMutation({
    mutationFn: () => apiRequest<LiveJoin>(`${apiBase(kind)}/${id}/join`, { method: 'POST' }),
    onSuccess: (p) => {
      setJoinError(null);
      setPass(p);
      setStage('call');
    },
    onError: (e: ApiClientError) => {
      setJoinError(e.message);
      sessionQ.refetch();
    },
  });

  const { refetch } = sessionQ;
  const leftCall = useCallback((reason: AfterReason) => {
    setAfter(reason);
    setStage('after');
    setPass(null);
    refetch();
  }, [refetch]);

  // Kept stable: the call library reconnects when these change.
  const onConnectError = useCallback((e: Error) => {
    // React's development mode starts and stops the first attempt on purpose; only a real failure counts.
    if ((e as { reason?: unknown }).reason === ConnectionErrorReason.Cancelled) return;
    setJoinError(tr('Couldn’t connect to the call. Check your internet and try again.'));
    setPass(null);
    setStage('prejoin');
  }, []);
  const onDeviceFailure = useCallback(() => {
    push('error', tr('ClassDesk couldn’t use your camera or microphone. Allow them in the browser’s address bar, then try again.'));
  }, [push]);
  const options = useMemo(() => roomOptions(pass ? pass.canModerate || pass.kind === 'ParentMeeting' : false), [pass]);

  if (stage === 'call' && pass) {
    return (
      <LiveKitRoom
        serverUrl={pass.serverUrl}
        token={pass.token}
        connect
        audio={mic}
        video={cam}
        options={options}
        data-lk-theme="default"
        className="h-dvh"
        onMediaDeviceFailure={onDeviceFailure}
        onError={onConnectError}
      >
        <CallView pass={pass} session={session} onLeft={leftCall} />
      </LiveKitRoom>
    );
  }

  // The card shows its own Back button on the "it's over" screens; one is enough.
  const cardHasBack = stage === 'after' || (!sessionQ.isLoading && !session) || (!!session && isClosed(session));

  return (
    <div className="flex min-h-dvh items-center justify-center bg-slate-950 px-4 py-10 text-white">
      <div className="w-full max-w-md">
        {!cardHasBack && (
          <button type="button" onClick={() => navigate(backPath)}
            className="mb-4 inline-flex items-center gap-1.5 text-xs font-medium text-slate-400 hover:text-white cursor-pointer">
            <ArrowLeft className="h-3.5 w-3.5" /> {tr('Back')}
          </button>
        )}
        <div className="rounded-2xl border border-white/10 bg-white/[0.04] p-6 shadow-2xl">
          {sessionQ.isLoading ? (
            <div className="flex justify-center py-10"><Loader2 className="h-6 w-6 animate-spin text-slate-400" /></div>
          ) : !session ? (
            <Message title={tr('Couldn’t open this call')} text={(sessionQ.error as Error | null)?.message ?? ''}>
              <Button onClick={() => navigate(backPath)}>{tr('Back')}</Button>
            </Message>
          ) : stage === 'after' ? (
            <AfterCall reason={after} session={session} onRejoin={() => { setStage('prejoin'); join.mutate(); }} onBack={() => navigate(backPath)} />
          ) : (
            <PreJoin
              session={session}
              cam={cam}
              mic={mic}
              onCam={setCamOn}
              onMic={setMicOn}
              joining={join.isPending}
              error={joinError}
              onJoin={() => join.mutate()}
              onBack={() => navigate(backPath)}
            />
          )}
        </div>
      </div>
    </div>
  );
}

/* ---- Before and after the call ------------------------------------------------------------ */

function PreJoin({ session: s, cam, mic, onCam, onMic, joining, error, onJoin, onBack }: {
  session: LiveSession;
  cam: boolean;
  mic: boolean;
  onCam: (on: boolean) => void;
  onMic: (on: boolean) => void;
  joining: boolean;
  error: string | null;
  onJoin: () => void;
  onBack: () => void;
}) {
  const T = useTerms();
  const myName = useAuth().user?.fullName ?? '';
  const meeting = s.kind === 'ParentMeeting';
  const closed = isClosed(s);
  const waiting = s.status === 'Scheduled' && !s.canStart;
  // The host may start a few minutes early, not before.
  const opensAt = new Date(new Date(s.scheduledStartUtc).getTime() - 15 * 60_000);
  const closedTitle = s.status === 'Cancelled'
    ? meeting ? tr('This meeting was cancelled') : tr('This class was cancelled')
    : s.isMissed
      ? meeting ? tr('The time for this meeting has passed') : tr('The time for this class has passed')
      : meeting ? tr('This meeting has ended') : tr('This class has ended');

  return (
    <div>
      <p className="text-xs font-semibold uppercase tracking-wide text-indigo-300">
        {meeting ? tr('Parent–teacher meeting') : tr('Online class')}
      </p>
      <h1 className="mt-1 font-display text-xl font-bold">{sessionTitle(s)}</h1>
      <p className="mt-1 flex items-center gap-1.5 text-[13px] text-slate-300">
        <Clock className="h-3.5 w-3.5" /> {fmtWhen(s.scheduledStartUtc, s.scheduledEndUtc)}
      </p>
      <p className="mt-0.5 text-xs text-slate-400">
        {meeting
          ? [s.studentName && tr('About {student}', { student: s.studentName }), tr('with {name}', { name: s.hostName })].filter(Boolean).join(' · ')
          : [s.classRoomName && `${s.classRoomName} ${s.sectionName ?? ''}`.trim(), s.teacherName ?? s.hostName].filter(Boolean).join(' · ')}
      </p>
      {s.agenda && <p className="mt-3 rounded-xl bg-white/[0.05] px-3 py-2 text-[13px] leading-relaxed text-slate-200">{s.agenda}</p>}

      {closed ? (
        <Message title={closedTitle} text={s.status === 'Cancelled' && s.cancelReason ? tr('Reason: {reason}', { reason: s.cancelReason }) : ''}>
          <Button onClick={onBack}>{tr('Back')}</Button>
        </Message>
      ) : (
        <>
          <div className="mt-5 aspect-video w-full overflow-hidden rounded-xl border border-white/10 bg-black/40">
            {cam ? <CameraPreview /> : <NoCamera name={myName} />}
          </div>
          <div className="mt-2 grid grid-cols-2 gap-2">
            <ToggleTile on={mic} onClick={() => onMic(!mic)} onIcon={<Mic className="h-5 w-5" />} offIcon={<MicOff className="h-5 w-5" />}
              label={mic ? tr('Microphone on') : tr('Microphone off')} />
            <ToggleTile on={cam} onClick={() => onCam(!cam)} onIcon={<Video className="h-5 w-5" />} offIcon={<VideoOff className="h-5 w-5" />}
              label={cam ? tr('Camera on') : tr('Camera off')} />
          </div>
          <p className="mt-2 text-xs text-slate-400">{tr('You can change these any time during the call.')}</p>

          {error && <p className="mt-4 rounded-xl bg-rose-500/15 px-3 py-2 text-[13px] text-rose-200">{error}</p>}

          <Button size="lg" className="mt-5 w-full" loading={joining} disabled={waiting} onClick={onJoin}>
            {s.status === 'Live' ? <Video className="h-4 w-4" /> : <Radio className="h-4 w-4" />}
            {s.status === 'Live'
              ? tr('Join now')
              : waiting
                ? s.canManage ? tr('Starts {time}', { time: fmtClock(s.scheduledStartUtc) }) : tr('Not started yet')
                : meeting ? tr('Start the meeting') : tr('Start the class')}
          </Button>
          {waiting && (
            <p className="mt-3 text-center text-xs text-slate-400">
              {s.canManage
                ? tr('You can start it from {time}, a few minutes early.', { time: fmtClock(opensAt) })
                : meeting
                  ? tr('Please wait. The button turns on when the meeting starts.')
                  : tr('Please wait. The button turns on when the {teacher} starts the class.', { teacher: T.teacher })}
            </p>
          )}
          {s.canStart && s.status !== 'Live' && (
            <p className="mt-3 text-center text-xs text-slate-400">
              {meeting ? tr('Starting lets the parents join. They get a message.') : tr('Starting lets your students join. They get a message.')}
            </p>
          )}
        </>
      )}
    </div>
  );
}

function AfterCall({ reason, session: s, onRejoin, onBack }: { reason: AfterReason; session: LiveSession; onRejoin: () => void; onBack: () => void }) {
  const meeting = s.kind === 'ParentMeeting';
  const canRejoin = (s.status === 'Live' || s.canStart) && reason !== 'removed';
  const titles: Record<AfterReason, string> = {
    left: meeting ? tr('You left the meeting') : tr('You left the class'),
    ended: meeting ? tr('The meeting has ended') : tr('The class has ended'),
    'you-ended': meeting ? tr('You ended the meeting for everyone') : tr('You ended the class for everyone'),
    removed: meeting ? tr('The host removed you from this meeting') : tr('The host removed you from this class'),
    duplicate: tr('You joined from another tab or device'),
    lost: tr('The connection was lost'),
  };
  const text = reason === 'you-ended' && s.attendanceFilled
    ? tr('Attendance is filled in: students who joined are marked present.')
    : reason === 'duplicate'
      ? tr('A person can be in the call from one place at a time.')
      : reason === 'lost'
        ? tr('Check your internet, then join again.')
        : '';

  return (
    <Message title={titles[reason]} text={text}>
      {canRejoin && <Button onClick={onRejoin}><Video className="h-4 w-4" /> {tr('Join again')}</Button>}
      <Button variant={canRejoin ? 'secondary' : 'primary'} onClick={onBack}>{tr('Back')}</Button>
    </Message>
  );
}

function Message({ title, text, children }: { title: string; text: string; children?: ReactNode }) {
  return (
    <div className="mt-5 text-center">
      <p className="font-display text-lg font-bold">{title}</p>
      {text && <p className="mt-1.5 text-[13px] leading-relaxed text-slate-300">{text}</p>}
      {children && <div className="mt-5 flex flex-wrap justify-center gap-2">{children}</div>}
    </div>
  );
}

/** The person's own camera before joining, so they can check it works. Mounted only while the camera is on. */
function CameraPreview() {
  const [failed, setFailed] = useState(false);
  // Kept stable: the preview restarts the camera when this changes.
  const onError = useCallback(() => setFailed(true), []);
  const tracks = usePreviewTracks({ video: { resolution: VideoPresets.h360.resolution }, audio: false }, onError);
  const video = tracks?.find((t): t is LocalVideoTrack => t.kind === Track.Kind.Video);
  const ref = useRef<HTMLVideoElement>(null);

  useEffect(() => {
    const el = ref.current;
    if (!el || !video) return;
    video.attach(el);
    return () => { video.detach(el); };
  }, [video]);

  if (failed) {
    return (
      <div className="flex h-full items-center justify-center px-6 text-center text-xs leading-relaxed text-rose-200">
        {tr('ClassDesk couldn’t use your camera or microphone. Allow them in the browser’s address bar, then try again.')}
      </div>
    );
  }
  return (
    <div className="relative h-full w-full">
      {!video && <Loader2 className="absolute left-1/2 top-1/2 h-5 w-5 -translate-x-1/2 -translate-y-1/2 animate-spin text-slate-500" />}
      {/* Mirrored, like looking in a mirror. */}
      <video ref={ref} muted playsInline autoPlay className="h-full w-full -scale-x-100 object-cover" />
    </div>
  );
}

function NoCamera({ name }: { name: string }) {
  return (
    <div className="flex h-full flex-col items-center justify-center gap-2">
      <span className="flex h-14 w-14 items-center justify-center rounded-full bg-indigo-500/20 text-xl font-bold text-indigo-200">
        {(name || '?').slice(0, 1).toUpperCase()}
      </span>
      <span className="text-xs text-slate-400">{tr('Camera off')}</span>
    </div>
  );
}

function ToggleTile({ on, onClick, onIcon, offIcon, label }: { on: boolean; onClick: () => void; onIcon: ReactNode; offIcon: ReactNode; label: string }) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={on}
      className={`flex flex-col items-center gap-2 rounded-xl border px-3 py-4 text-xs font-semibold transition-colors cursor-pointer ${
        on ? 'border-indigo-400/40 bg-indigo-500/15 text-indigo-100' : 'border-white/10 bg-white/[0.03] text-slate-400 hover:text-slate-200'
      }`}
    >
      {on ? onIcon : offIcon}
      {label}
    </button>
  );
}

/* ---- In the call -------------------------------------------------------------------------- */

function CallView({ pass, session, onLeft }: { pass: LiveJoin; session: LiveSession | undefined; onLeft: (reason: AfterReason) => void }) {
  const room = useRoomContext();
  const connection = useConnectionState();
  const { push } = useToast();
  const [panel, setPanel] = useState<'none' | 'chat' | 'people'>('none');
  const [confirmEnd, setConfirmEnd] = useState(false);
  const connectedOnce = useRef(false);
  const endingByMe = useRef(false);
  const participants = useParticipants();
  const { chatMessages, send, isSending } = useChat();
  const [seenMessages, setSeenMessages] = useState(0);
  const unread = panel === 'chat' ? 0 : Math.max(0, chatMessages.length - seenMessages);
  const studentInClass = pass.kind === 'OnlineClass' && !pass.canModerate;
  const base = apiBase(pass.kind);

  useEffect(() => {
    if (panel === 'chat') setSeenMessages(chatMessages.length);
  }, [panel, chatMessages.length]);

  // Why the call closed decides what the person sees next.
  useEffect(() => {
    const onConnected = () => { connectedOnce.current = true; };
    const onDisconnected = (reason?: DisconnectReason) => {
      // Ignore the first, half-finished connection (e.g. React's development double start).
      if (!connectedOnce.current) return;
      if (endingByMe.current) return onLeft('you-ended');
      switch (reason) {
        case DisconnectReason.CLIENT_INITIATED: return onLeft('left');
        case DisconnectReason.ROOM_DELETED:
        case DisconnectReason.ROOM_CLOSED: return onLeft('ended');
        case DisconnectReason.PARTICIPANT_REMOVED: return onLeft('removed');
        case DisconnectReason.DUPLICATE_IDENTITY: return onLeft('duplicate');
        default: return onLeft('lost');
      }
    };
    if (room.state === ConnectionState.Connected) connectedOnce.current = true;
    room.on('connected', onConnected);
    room.on('disconnected', onDisconnected);
    return () => {
      room.off('connected', onConnected);
      room.off('disconnected', onDisconnected);
    };
  }, [room, onLeft]);

  const endForAll = useMutation({
    mutationFn: () => apiRequest<LiveSession>(`${base}/${pass.sessionId}/end`, { method: 'POST' }),
    onMutate: () => { endingByMe.current = true; },
    // The video service drops everyone; leave at once anyway so this screen never waits on it.
    onSuccess: () => {
      if (room.state === ConnectionState.Disconnected) onLeft('you-ended');
      else void room.disconnect();
    },
    onError: (e: ApiClientError) => {
      endingByMe.current = false;
      push('error', e);
    },
  });

  const tracks = useTracks(
    [
      { source: Track.Source.Camera, withPlaceholder: true },
      { source: Track.Source.ScreenShare, withPlaceholder: false },
    ],
    { onlySubscribed: false },
  );
  const screen = tracks.find((t) => isTrackReference(t) && t.source === Track.Source.ScreenShare);
  const cameras = useMemo(() => tracks.filter((t) => t.source === Track.Source.Camera), [tracks]);

  return (
    <LayoutContextProvider>
      <div className="flex h-dvh flex-col bg-[#0b0d12] text-white">
        <header className="flex items-center gap-3 border-b border-white/10 px-4 py-2.5">
          <span className="cd-live-dot h-2 w-2 text-rose-500" aria-hidden="true" />
          <div className="min-w-0 flex-1">
            <p className="truncate text-sm font-semibold">{session ? sessionTitle(session) : pass.title}</p>
            <p className="text-[11px] text-slate-400">
              <Elapsed since={session?.startedAtUtc ?? null} /> · {tr('Ends {time}', { time: fmtClock(pass.scheduledEndUtc) })}
            </p>
          </div>
          <span className="inline-flex items-center gap-1.5 rounded-full bg-white/[0.06] px-2.5 py-1 text-xs text-slate-300">
            <Users className="h-3.5 w-3.5" /> {participants.length}
          </span>
        </header>

        {(connection === ConnectionState.Reconnecting || connection === ConnectionState.SignalReconnecting) && (
          <div className="flex items-center justify-center gap-2 bg-amber-500/15 px-4 py-1.5 text-xs font-medium text-amber-200">
            <WifiOff className="h-3.5 w-3.5" /> {tr('Reconnecting… your internet is weak.')}
          </div>
        )}
        {connection === ConnectionState.Connecting && (
          <div className="flex items-center justify-center gap-2 bg-white/[0.05] px-4 py-1.5 text-xs text-slate-300">
            <Loader2 className="h-3.5 w-3.5 animate-spin" /> {tr('Connecting…')}
          </div>
        )}

        <div className="relative flex min-h-0 flex-1">
          <main className="min-w-0 flex-1 p-2 sm:p-3">
            {screen ? (
              <FocusLayoutContainer className="h-full">
                <CarouselLayout tracks={cameras}><ParticipantTile /></CarouselLayout>
                <FocusLayout trackRef={screen} />
              </FocusLayoutContainer>
            ) : (
              <GridLayout tracks={cameras} className="h-full"><ParticipantTile /></GridLayout>
            )}
          </main>
          {panel === 'chat' && (
            <SidePanel title={tr('Chat')} onClose={() => setPanel('none')}>
              <ChatPanel messages={chatMessages} sending={isSending} onSend={(text) => send(text)} />
            </SidePanel>
          )}
          {panel === 'people' && (
            <SidePanel title={tr('People ({n})', { n: participants.length })} onClose={() => setPanel('none')}>
              <PeoplePanel participants={participants} pass={pass} />
            </SidePanel>
          )}
        </div>

        {/* On phones the buttons show icons only (names stay as tooltips and for screen readers). */}
        <footer className="flex flex-wrap items-center justify-center gap-2 border-t border-white/10 px-3 py-2.5">
          <TrackToggle source={Track.Source.Microphone} className="lk-button" title={tr('Microphone')} aria-label={tr('Microphone')}>
            <span className="max-sm:hidden">{tr('Microphone')}</span>
          </TrackToggle>
          <TrackToggle source={Track.Source.Camera} className="lk-button" title={tr('Camera')} aria-label={tr('Camera')}>
            <span className="max-sm:hidden">{tr('Camera')}</span>
          </TrackToggle>
          {!studentInClass && CAN_SHARE_SCREEN && (
            <TrackToggle source={Track.Source.ScreenShare} captureOptions={{ audio: true, selfBrowserSurface: 'include' }} className="lk-button"
              title={tr('Share screen')} aria-label={tr('Share screen')}>
              <span className="max-sm:hidden">{tr('Share screen')}</span>
            </TrackToggle>
          )}
          <button type="button" className="lk-button" aria-pressed={panel === 'chat'} title={tr('Chat')} aria-label={tr('Chat')}
            onClick={() => setPanel(panel === 'chat' ? 'none' : 'chat')}>
            <MessageSquare className="h-4 w-4" /> <span className="max-sm:hidden">{tr('Chat')}</span>
            {unread > 0 && <span className="rounded-full bg-rose-500 px-1.5 text-[10px] font-bold tabular-nums">{unread}</span>}
          </button>
          <button type="button" className="lk-button" aria-pressed={panel === 'people'} title={tr('People')} aria-label={tr('People')}
            onClick={() => setPanel(panel === 'people' ? 'none' : 'people')}>
            <Users className="h-4 w-4" /> <span className="max-sm:hidden">{tr('People')}</span>
          </button>
          <button type="button" className="lk-button lk-disconnect-button" title={tr('Leave::call')} aria-label={tr('Leave::call')} onClick={() => room.disconnect()}>
            <PhoneOff className="h-4 w-4" /> <span className="max-sm:hidden">{tr('Leave::call')}</span>
          </button>
          {pass.canModerate && (
            confirmEnd ? (
              <span className="inline-flex items-center gap-1.5">
                <button type="button" className="lk-button" style={END_BUTTON_STYLE} disabled={endForAll.isPending} onClick={() => endForAll.mutate()}>
                  {endForAll.isPending ? <Loader2 className="h-4 w-4 animate-spin" /> : <PhoneOff className="h-4 w-4" />} {tr('Yes, end for everyone')}
                </button>
                <button type="button" className="lk-button" onClick={() => setConfirmEnd(false)}>{tr('No')}</button>
              </span>
            ) : (
              <button type="button" className="lk-button" style={END_BUTTON_STYLE} onClick={() => setConfirmEnd(true)}>
                <PhoneOff className="h-4 w-4" /> {tr('End for everyone')}
              </button>
            )
          )}
        </footer>

        <RoomAudioRenderer />
        <StartAudio label={tr('Click to turn on the sound')} />
      </div>
    </LayoutContextProvider>
  );
}

function Elapsed({ since }: { since: string | null }) {
  const [now, setNow] = useState(() => Date.now());
  const [joinedAt] = useState(() => Date.now());
  useEffect(() => {
    const t = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(t);
  }, []);
  const start = since ? new Date(since).getTime() : joinedAt;
  const total = Math.max(0, Math.floor((now - start) / 1000));
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  const two = (n: number) => String(n).padStart(2, '0');
  return <span className="tabular-nums">{h > 0 ? `${h}:${two(m)}:${two(s)}` : `${two(m)}:${two(s)}`}</span>;
}

/** Beside the videos on bigger screens; on phones it covers the videos (never the buttons below them). */
function SidePanel({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  return (
    <aside className="flex w-full max-w-[20rem] shrink-0 flex-col border-l border-white/10 bg-white/[0.02] max-sm:absolute max-sm:inset-0 max-sm:z-20 max-sm:max-w-none max-sm:border-l-0 max-sm:bg-[#0b0d12]">
      <div className="flex items-center justify-between border-b border-white/10 px-4 py-2.5">
        <p className="text-sm font-semibold">{title}</p>
        <button type="button" onClick={onClose} aria-label={tr('Close')} className="rounded-lg p-1 text-slate-400 hover:bg-white/[0.06] hover:text-white cursor-pointer">
          <X className="h-4 w-4" />
        </button>
      </div>
      {children}
    </aside>
  );
}

function ChatPanel({ messages, sending, onSend }: {
  messages: { id: string; timestamp: number; message: string; from?: Participant }[];
  sending: boolean;
  onSend: (text: string) => void;
}) {
  const [text, setText] = useState('');
  const listRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    listRef.current?.scrollTo({ top: listRef.current.scrollHeight });
  }, [messages.length]);

  const submit = (e: FormEvent) => {
    e.preventDefault();
    const value = text.trim();
    if (!value) return;
    onSend(value);
    setText('');
  };

  return (
    <>
      <div ref={listRef} className="min-h-0 flex-1 space-y-3 overflow-y-auto px-4 py-3">
        {messages.length === 0 ? (
          <p className="pt-6 text-center text-xs text-slate-500">{tr('No messages yet. Messages are seen by everyone in the call.')}</p>
        ) : (
          messages.map((m) => (
            <div key={m.id}>
              <p className="text-[11px] text-slate-400">
                <span className="font-semibold text-slate-200">{m.from?.isLocal ? tr('You') : m.from?.name || tr('Someone')}</span> · {fmtClock(new Date(m.timestamp))}
              </p>
              <p className="mt-0.5 whitespace-pre-wrap break-words text-[13px] leading-relaxed text-slate-100">{m.message}</p>
            </div>
          ))
        )}
      </div>
      <form onSubmit={submit} className="flex items-center gap-2 border-t border-white/10 p-3">
        <input
          value={text}
          onChange={(e) => setText(e.target.value)}
          maxLength={500}
          placeholder={tr('Type a message')}
          className="min-w-0 flex-1 rounded-lg border border-white/10 bg-white/[0.05] px-3 py-2 text-[13px] text-white placeholder:text-slate-500 focus:border-indigo-400 focus:outline-none"
        />
        <button type="submit" disabled={sending || !text.trim()} aria-label={tr('Send')}
          className="rounded-lg bg-indigo-500 p-2 text-white hover:bg-indigo-400 disabled:opacity-40 cursor-pointer">
          <Send className="h-4 w-4" />
        </button>
      </form>
    </>
  );
}

function PeoplePanel({ participants, pass }: { participants: Participant[]; pass: LiveJoin }) {
  const T = useTerms();
  const { push } = useToast();
  const [confirmRemove, setConfirmRemove] = useState<string | null>(null);
  const base = apiBase(pass.kind);

  useEffect(() => {
    if (!confirmRemove) return;
    const t = window.setTimeout(() => setConfirmRemove(null), 4000);
    return () => window.clearTimeout(t);
  }, [confirmRemove]);

  const mute = useMutation({
    mutationFn: (identity: string | null) => apiRequest<{ muted: number }>(`${base}/${pass.sessionId}/mute`, {
      method: 'POST',
      body: JSON.stringify({ userId: identity ? userIdOf(identity) : null }),
    }),
    onSuccess: (r, identity) => {
      if (!identity) push('success', r.muted === 0 ? tr('Everyone’s microphone was already off.') : tr('Microphones turned off.'));
    },
    onError: (e: ApiClientError) => push('error', e),
  });
  const remove = useMutation({
    mutationFn: (identity: string) => apiRequest(`${base}/${pass.sessionId}/participants/${userIdOf(identity)}/remove`, { method: 'POST' }),
    onSuccess: () => push('success', tr('Removed from the call. They can’t join it again.')),
    onError: (e: ApiClientError) => push('error', e),
  });

  // The people running the call first, then everyone else by name.
  const sorted = [...participants].sort((a, b) => {
    const ma = participantInfo(a.metadata).moderator ? 0 : 1;
    const mb = participantInfo(b.metadata).moderator ? 0 : 1;
    return ma - mb || (a.name ?? '').localeCompare(b.name ?? '');
  });

  return (
    <div className="min-h-0 flex-1 overflow-y-auto">
      {pass.canModerate && participants.length > 1 && (
        <div className="border-b border-white/10 px-4 py-2.5">
          <button type="button" className="lk-button w-full" disabled={mute.isPending && mute.variables === null} onClick={() => mute.mutate(null)}>
            {mute.isPending && mute.variables === null ? <Loader2 className="h-4 w-4 animate-spin" /> : <MicOff className="h-4 w-4" />}
            {tr('Mute everyone else')}
          </button>
        </div>
      )}
      <ul className="divide-y divide-white/[0.06]">
        {sorted.map((p) => {
          const info = participantInfo(p.metadata);
          const role = roleLabel(info.role, T.Teacher);
          const canAct = pass.canModerate && !p.isLocal && !info.moderator;
          return (
            <li key={p.identity} className="flex items-center gap-2.5 px-4 py-2.5">
              <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-indigo-500/20 text-xs font-bold text-indigo-200">
                {(p.name || '?').slice(0, 1).toUpperCase()}
              </span>
              <div className="min-w-0 flex-1">
                <p className="truncate text-[13px] font-semibold">{p.name || tr('Someone')}{p.isLocal && <span className="font-normal text-slate-400"> ({tr('you')})</span>}</p>
                {role && <p className="text-[11px] text-slate-400">{role}</p>}
              </div>
              {p.isMicrophoneEnabled ? <Mic className="h-4 w-4 text-slate-300" /> : <MicOff className="h-4 w-4 text-slate-500" />}
              {canAct && p.isMicrophoneEnabled && (
                <button type="button" onClick={() => mute.mutate(p.identity)} title={tr('Turn off microphone')} aria-label={tr('Turn off microphone')}
                  className="rounded-lg p-1.5 text-slate-300 hover:bg-white/[0.08] hover:text-white cursor-pointer">
                  <MicOff className="h-3.5 w-3.5" />
                </button>
              )}
              {canAct && (
                confirmRemove === p.identity ? (
                  <button type="button" onClick={() => { setConfirmRemove(null); remove.mutate(p.identity); }}
                    className="rounded-lg bg-rose-500/20 px-2 py-1 text-[11px] font-semibold text-rose-200 hover:bg-rose-500/30 cursor-pointer">
                    {tr('Remove?')}
                  </button>
                ) : (
                  <button type="button" onClick={() => setConfirmRemove(p.identity)} title={tr('Remove from the call')} aria-label={tr('Remove from the call')}
                    className="rounded-lg p-1.5 text-slate-300 hover:bg-white/[0.08] hover:text-rose-300 cursor-pointer">
                    <UserMinus className="h-3.5 w-3.5" />
                  </button>
                )
              )}
            </li>
          );
        })}
      </ul>
    </div>
  );
}
