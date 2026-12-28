// The call screen for a parent–teacher meeting or an online class: check the camera and
// microphone, join, see and hear everyone, chat, and — for the host — run the call (turn off
// microphones, remove someone, end it for everyone). The video runs on LiveKit; ClassDesk hands out
// the pass. Same flow as the website's call page (admin-web/src/features/live/LiveRoomPage.tsx).
// Phones don't share their screen, but they show a screen shared from a computer.
import 'dart:async';

// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// The call library has its own ConnectionState (connecting, connected, reconnecting…).
// ignore: deprecated_member_use
import 'package:flutter/material.dart' hide ConnectionState;
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:livekit_client/livekit_client.dart';
import 'package:wakelock_plus/wakelock_plus.dart';

import '../../app/config.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/live_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'live_labels.dart';
import 'live_providers.dart';

enum _Stage { prejoin, call, after }

enum _AfterReason { left, ended, youEnded, removed, duplicate, lost }

enum _Panel { none, chat, people }

const _callBackground = Color(0xFF0B0D12);
const _tileBackground = Color(0xFF1A1D24);
const _panelBackground = Color(0xFF12151B);
const _softText = Color(0xFFCBD5E1);
const _mutedText = Color(0xFF94A3B8);

/// The call screens are dark, like the website's.
final ThemeData _callTheme = ClassDeskTheme.dark();

Future<void>? _liveKitInit;

/// Sets up the call library once, the first time a camera or a call is needed.
Future<void> _ensureLiveKit() => _liveKitInit ??= () async {
      try {
        await LiveKitClient.initialize();
      } catch (_) {
        _liveKitInit = null;
        rethrow;
      }
    }();

/// Keeps the screen on during a call (skipped where the phone doesn't allow it).
void _keepScreenOn(bool on) => unawaited((on ? WakelockPlus.enable() : WakelockPlus.disable()).catchError((Object _) {}));

/// Teachers and parents send a sharper picture than students (less data for a full class).
VideoParameters _videoQuality({required bool high}) => high ? VideoParametersPresets.h540_169 : VideoParametersPresets.h360_169;

String _deviceProblem(BuildContext context) =>
    context.tr('ClassDesk couldn’t use your camera or microphone. Allow them in your phone’s settings, then try again.');

class LiveRoomScreen extends ConsumerStatefulWidget {
  const LiveRoomScreen({super.key, required this.kind, required this.sessionId});

  final LiveKind kind;
  final String sessionId;

  @override
  ConsumerState<LiveRoomScreen> createState() => _LiveRoomScreenState();
}

class _LiveRoomScreenState extends ConsumerState<LiveRoomScreen> {
  final _callKey = GlobalKey<_CallViewState>();
  _Stage _stage = _Stage.prejoin;
  _AfterReason _after = _AfterReason.left;

  /// Null until the person changes it: students start with both off, everyone else with both on.
  bool? _camChoice;
  bool? _micChoice;
  bool _joining = false;
  String? _joinError;

  /// The person's own camera on the join screen; handed to the call on joining.
  LocalVideoTrack? _preview;
  Future<void>? _previewTask;
  bool _previewFailed = false;
  _Call? _call;
  Timer? _poll;

  LiveSessionKey get _key => (kind: widget.kind, id: widget.sessionId);

  @override
  void initState() {
    super.initState();
    // Waiting for the host: the Join button turns on by itself.
    _poll = Timer.periodic(const Duration(seconds: 10), (_) {
      if (_stage != _Stage.call) ref.invalidate(liveSessionProvider(_key));
    });
    ref.listenManual(liveSessionProvider(_key), (_, next) => _syncPreview(next.valueOrNull), fireImmediately: true);
  }

  @override
  void dispose() {
    _poll?.cancel();
    _call?.closeQuietly();
    _call = null;
    final preview = _preview;
    _preview = null;
    if (preview != null) unawaited(preview.stop());
    _keepScreenOn(false);
    super.dispose();
  }

  bool _isStudent(LiveSessionDto s) => !s.isMeeting && !s.canManage;
  bool _cam(LiveSessionDto s) => _camChoice ?? !_isStudent(s);
  bool _mic(LiveSessionDto s) => _micChoice ?? !_isStudent(s);

  /// Starts or stops the camera preview to match the camera switch on the join screen.
  void _syncPreview(LiveSessionDto? s) {
    if (s == null || !mounted || _stage != _Stage.prejoin) return;
    final want = _cam(s) && !s.isClosed;
    if (want && _preview == null && _previewTask == null && !_previewFailed && !_joining) {
      _previewTask = _startPreview(s).whenComplete(() => _previewTask = null);
    } else if (!want && _preview != null) {
      final track = _preview!;
      setState(() => _preview = null);
      unawaited(track.stop());
    }
  }

  Future<void> _startPreview(LiveSessionDto s) async {
    try {
      await _ensureLiveKit();
      final track = await LocalVideoTrack.createCameraTrack(
        CameraCaptureOptions(params: _videoQuality(high: s.canManage || s.isMeeting)),
      );
      if (!mounted || _stage != _Stage.prejoin || !_cam(s)) {
        await track.stop();
        return;
      }
      setState(() => _preview = track);
    } catch (_) {
      if (mounted) setState(() => _previewFailed = true);
    }
  }

  void _setCam(LiveSessionDto s, bool on) {
    setState(() {
      _camChoice = on;
      if (on) _previewFailed = false;
    });
    _syncPreview(s);
  }

  Future<void> _join(LiveSessionDto s) async {
    if (_joining) return;
    setState(() {
      _joining = true;
      _joinError = null;
    });

    final LiveJoinDto pass;
    try {
      pass = await ref.read(liveApiProvider).join(widget.kind, widget.sessionId);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _joining = false;
        _joinError = liveErrorText(context, ref, e);
      });
      ref.invalidate(liveSessionProvider(_key));
      _syncPreview(s);
      return;
    }
    if (!mounted) return;

    final cam = _cam(s);
    final mic = _mic(s);
    final call = _Call(
      pass: pass,
      video: _videoQuality(high: pass.canModerate || pass.kind == LiveKind.parentMeeting),
      onClosed: _onCallClosed,
    );
    try {
      await _ensureLiveKit();
      try {
        // Phones play the call through the loudspeaker, not the earpiece.
        await AudioManager.instance.setSpeakerOutputPreferred(true);
      } catch (_) {
        // Not available on this device; its default output is used.
      }
      await call.connect(liveServerUrlForDevice(pass.serverUrl, AppConfig.apiBaseUrl));
    } catch (_) {
      call.closeQuietly();
      if (!mounted) return;
      setState(() {
        _joining = false;
        _joinError = context.tr('Couldn’t connect to the call. Check your internet and try again.');
      });
      _syncPreview(s);
      return;
    }
    if (!mounted) {
      call.closeQuietly();
      return;
    }

    // The preview camera (if it's still starting, wait for it) goes into the call as it is.
    await _previewTask;
    final preview = _preview;
    _preview = null;
    setState(() {
      _call = call;
      _stage = _Stage.call;
      _joining = false;
    });
    _keepScreenOn(true);

    if (!cam && preview != null) unawaited(preview.stop());
    final ok = await call.publish(mic: mic, cam: cam, preview: cam ? preview : null);
    // Only a call that's still on can complain about the camera.
    if (!ok && mounted && identical(_call, call)) showLiveSnack(context, _deviceProblem(context), error: true);
  }

  void _onCallClosed(_AfterReason reason) {
    final call = _call;
    _keepScreenOn(false);
    if (!mounted) return;
    // A sheet or question open over the call goes with it.
    Navigator.of(context).popUntil((route) => route is! PopupRoute);
    setState(() {
      _after = reason;
      _stage = _Stage.after;
      _call = null;
    });
    if (call != null) scheduleMicrotask(call.dispose);
    ref.invalidate(liveSessionProvider(_key));
  }

  void _rejoin(LiveSessionDto s) {
    setState(() => _stage = _Stage.prejoin);
    unawaited(_join(s));
  }

  void _back() => Navigator.of(context).maybePop();

  @override
  Widget build(BuildContext context) {
    // Widgets below take the dark theme from their own place in the tree; nothing here reads
    // Theme.of(context) directly.
    return Theme(
      data: _callTheme,
      child: AnnotatedRegion<SystemUiOverlayStyle>(
        value: SystemUiOverlayStyle.light,
        child: PopScope(
          canPop: _stage != _Stage.call,
          onPopInvokedWithResult: (didPop, _) {
            if (!didPop && _stage == _Stage.call) _callKey.currentState?.handleBack();
          },
          child: _buildStage(context),
        ),
      ),
    );
  }

  Widget _buildStage(BuildContext context) {
    final async = ref.watch(liveSessionProvider(_key));
    final call = _call;
    if (_stage == _Stage.call && call != null) {
      return _CallView(key: _callKey, call: call, session: async.valueOrNull);
    }

    final session = async.valueOrNull;
    // The "it's over" screens have their own Back button; one is enough.
    final ownBack = _stage == _Stage.after || (session == null && async.hasError) || (session?.isClosed ?? false);
    return Scaffold(
      backgroundColor: _callBackground,
      appBar: ownBack
          ? null
          : AppBar(
              backgroundColor: Colors.transparent,
              surfaceTintColor: Colors.transparent,
              elevation: 0,
              scrolledUnderElevation: 0,
            ),
      body: SafeArea(
        child: async.when(
          // A failed refresh keeps the details already showing.
          skipError: true,
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) => Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(24),
              child: _MessageBlock(
                title: context.tr('Couldn’t open this call'),
                text: liveErrorText(context, ref, e),
                actions: [FilledButton(onPressed: _back, child: Text(context.tr('Back')))],
              ),
            ),
          ),
          data: (s) => _stage == _Stage.after ? _buildAfter(context, s) : _buildPreJoin(context, s),
        ),
      ),
    );
  }

  Widget _buildPreJoin(BuildContext context, LiveSessionDto s) {
    final t = ref.watch(termsProvider);
    final myName = ref.watch(authControllerProvider.select((a) => a.user?.fullName)) ?? '';
    final meeting = s.isMeeting;
    final waiting = s.isWaiting;
    final cam = _cam(s);
    final mic = _mic(s);
    final closedTitle = s.status == LiveStatus.cancelled
        ? meeting
            ? context.tr('This meeting was cancelled')
            : context.tr('This class was cancelled')
        : s.isMissed
            ? meeting
                ? context.tr('The time for this meeting has passed')
                : context.tr('The time for this class has passed')
            : meeting
                ? context.tr('This meeting has ended')
                : context.tr('This class has ended');

    final String buttonLabel;
    if (s.isLive) {
      buttonLabel = context.tr('Join now');
    } else if (waiting) {
      buttonLabel = s.canManage ? context.tr('Starts {time}', {'time': liveClock(s.scheduledStartUtc)}) : context.tr('Not started yet');
    } else {
      buttonLabel = meeting ? context.tr('Start the meeting') : context.tr('Start the class');
    }

    return ListView(
      padding: EdgeInsets.fromLTRB(20, s.isClosed ? 20 : 4, 20, 32),
      children: [
        _SessionHeader(session: s),
        if (s.isClosed)
          _MessageBlock(
            title: closedTitle,
            text: s.status == LiveStatus.cancelled && s.cancelReason != null ? context.tr('Reason: {reason}', {'reason': s.cancelReason}) : null,
            actions: [FilledButton(onPressed: _back, child: Text(context.tr('Back')))],
          )
        else ...[
          const SizedBox(height: 20),
          _PreviewBox(track: cam ? _preview : null, cameraOn: cam, failed: _previewFailed, name: myName),
          const SizedBox(height: 10),
          Row(
            children: [
              Expanded(
                child: _ToggleTile(
                  on: mic,
                  onIcon: Icons.mic_rounded,
                  offIcon: Icons.mic_off_rounded,
                  label: mic ? context.tr('Microphone on') : context.tr('Microphone off'),
                  onTap: () => setState(() => _micChoice = !mic),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: _ToggleTile(
                  on: cam,
                  onIcon: Icons.videocam_rounded,
                  offIcon: Icons.videocam_off_rounded,
                  label: cam ? context.tr('Camera on') : context.tr('Camera off'),
                  onTap: () => _setCam(s, !cam),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(context.tr('You can change these any time during the call.'), style: const TextStyle(color: _mutedText, fontSize: 12)),
          if (_joinError != null) ...[
            const SizedBox(height: 14),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
              decoration: BoxDecoration(color: ClassDeskColors.rose.withValues(alpha: 0.15), borderRadius: BorderRadius.circular(12)),
              child: Text(_joinError!, style: const TextStyle(color: Color(0xFFFECDD3), fontSize: 13, height: 1.4)),
            ),
          ],
          const SizedBox(height: 20),
          SizedBox(
            height: 52,
            child: FilledButton.icon(
              onPressed: waiting || _joining ? null : () => _join(s),
              icon: _joining
                  ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
                  : Icon(s.isLive ? Icons.videocam_rounded : Icons.podcasts_rounded),
              label: Text(buttonLabel),
            ),
          ),
          if (waiting) ...[
            const SizedBox(height: 12),
            Text(
              s.canManage
                  ? context.tr('You can start it from {time}, a few minutes early.', {
                      'time': liveClock(s.scheduledStartUtc.subtract(liveEarlyStart)),
                    })
                  : meeting
                      ? context.tr('Please wait. The button turns on when the meeting starts.')
                      : context.tr('Please wait. The button turns on when the {teacher} starts the class.', {'teacher': t.teacher}),
              textAlign: TextAlign.center,
              style: const TextStyle(color: _mutedText, fontSize: 12.5, height: 1.4),
            ),
          ],
          if (s.canStart && !s.isLive) ...[
            const SizedBox(height: 12),
            Text(
              meeting ? context.tr('Starting lets the parents join. They get a message.') : context.tr('Starting lets your students join. They get a message.'),
              textAlign: TextAlign.center,
              style: const TextStyle(color: _mutedText, fontSize: 12.5, height: 1.4),
            ),
          ],
        ],
      ],
    );
  }

  Widget _buildAfter(BuildContext context, LiveSessionDto s) {
    final meeting = s.isMeeting;
    final canRejoin = (s.isLive || s.canStart) && _after != _AfterReason.removed;
    final title = switch (_after) {
      _AfterReason.left => meeting ? context.tr('You left the meeting') : context.tr('You left the class'),
      _AfterReason.ended => meeting ? context.tr('The meeting has ended') : context.tr('The class has ended'),
      _AfterReason.youEnded => meeting ? context.tr('You ended the meeting for everyone') : context.tr('You ended the class for everyone'),
      _AfterReason.removed => meeting ? context.tr('The host removed you from this meeting') : context.tr('The host removed you from this class'),
      _AfterReason.duplicate => context.tr('You joined from another tab or device'),
      _AfterReason.lost => context.tr('The connection was lost'),
    };
    final text = switch (_after) {
      _AfterReason.youEnded when s.attendanceFilled => context.tr('Attendance is filled in: students who joined are marked present.'),
      _AfterReason.duplicate => context.tr('A person can be in the call from one place at a time.'),
      _AfterReason.lost => context.tr('Check your internet, then join again.'),
      _ => null,
    };
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            _SessionHeader(session: s, centered: true),
            _MessageBlock(
              title: title,
              text: text,
              actions: [
                if (canRejoin)
                  FilledButton.icon(
                    onPressed: _joining ? null : () => _rejoin(s),
                    icon: const Icon(Icons.videocam_rounded, size: 18),
                    label: Text(context.tr('Join again')),
                  ),
                if (canRejoin)
                  OutlinedButton(onPressed: _back, child: Text(context.tr('Back')))
                else
                  FilledButton(onPressed: _back, child: Text(context.tr('Back'))),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

/* ---- Before and after the call ------------------------------------------------------------ */

class _SessionHeader extends StatelessWidget {
  const _SessionHeader({required this.session, this.centered = false});

  final LiveSessionDto session;
  final bool centered;

  @override
  Widget build(BuildContext context) {
    final s = session;
    final who = liveWho(context, s);
    final align = centered ? CrossAxisAlignment.center : CrossAxisAlignment.start;
    final textAlign = centered ? TextAlign.center : TextAlign.start;
    return Column(
      crossAxisAlignment: align,
      children: [
        Text(
          s.isMeeting ? context.tr('Parent–teacher meeting') : context.tr('Online class'),
          textAlign: textAlign,
          style: const TextStyle(color: ClassDeskColors.brand300, fontSize: 12.5, fontWeight: FontWeight.w700, letterSpacing: 0.2),
        ),
        const SizedBox(height: 4),
        Text(liveSessionTitle(context, s), textAlign: textAlign, style: ClassDeskType.display(size: 22, color: Colors.white)),
        const SizedBox(height: 6),
        Text(
          liveWhen(context, s.scheduledStartUtc, s.scheduledEndUtc),
          textAlign: textAlign,
          style: const TextStyle(color: _softText, fontSize: 13.5, fontWeight: FontWeight.w500),
        ),
        if (who.isNotEmpty) ...[
          const SizedBox(height: 2),
          Text(who, textAlign: textAlign, style: const TextStyle(color: _mutedText, fontSize: 12.5)),
        ],
        if (s.agenda != null && !centered) ...[
          const SizedBox(height: 12),
          Container(
            width: double.infinity,
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
            decoration: BoxDecoration(color: Colors.white.withValues(alpha: 0.05), borderRadius: BorderRadius.circular(12)),
            child: Text(s.agenda!, style: const TextStyle(color: Color(0xFFE2E8F0), fontSize: 13.5, height: 1.45)),
          ),
        ],
      ],
    );
  }
}

class _MessageBlock extends StatelessWidget {
  const _MessageBlock({required this.title, this.text, required this.actions});

  final String title;
  final String? text;
  final List<Widget> actions;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(top: 28),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(title, textAlign: TextAlign.center, style: ClassDeskType.display(size: 18, color: Colors.white)),
          if (text != null && text!.isNotEmpty) ...[
            const SizedBox(height: 8),
            Text(text!, textAlign: TextAlign.center, style: const TextStyle(color: _softText, fontSize: 13.5, height: 1.45)),
          ],
          const SizedBox(height: 20),
          Wrap(alignment: WrapAlignment.center, spacing: 10, runSpacing: 10, children: actions),
        ],
      ),
    );
  }
}

/// The person's own camera before joining, so they can check it works.
class _PreviewBox extends StatelessWidget {
  const _PreviewBox({required this.track, required this.cameraOn, required this.failed, required this.name});

  final LocalVideoTrack? track;
  final bool cameraOn;
  final bool failed;
  final String name;

  @override
  Widget build(BuildContext context) {
    final Widget content;
    if (!cameraOn) {
      content = Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          _Initial(name: name, size: 64),
          const SizedBox(height: 10),
          Text(context.tr('Camera off'), style: const TextStyle(color: _mutedText, fontSize: 12.5)),
        ],
      );
    } else if (failed) {
      content = Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Text(
            _deviceProblem(context),
            textAlign: TextAlign.center,
            style: const TextStyle(color: Color(0xFFFECDD3), fontSize: 13, height: 1.45),
          ),
        ),
      );
    } else if (track == null) {
      content = const Center(child: CircularProgressIndicator());
    } else {
      // Mirrored, like looking in a mirror.
      content = VideoTrackRenderer(track!, fit: VideoViewFit.cover, mirrorMode: VideoViewMirrorMode.mirror);
    }
    return Center(
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 340),
        child: AspectRatio(
          aspectRatio: 1,
          child: Container(
            decoration: BoxDecoration(
              color: Colors.black.withValues(alpha: 0.4),
              borderRadius: BorderRadius.circular(18),
              border: Border.all(color: Colors.white.withValues(alpha: 0.1)),
            ),
            clipBehavior: Clip.antiAlias,
            child: content,
          ),
        ),
      ),
    );
  }
}

class _ToggleTile extends StatelessWidget {
  const _ToggleTile({required this.on, required this.onIcon, required this.offIcon, required this.label, required this.onTap});

  final bool on;
  final IconData onIcon;
  final IconData offIcon;
  final String label;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final color = on ? const Color(0xFFE0E7FF) : _mutedText;
    return Semantics(
      toggled: on,
      child: Material(
        color: on ? ClassDeskColors.brand500.withValues(alpha: 0.18) : Colors.white.withValues(alpha: 0.03),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(14),
          side: BorderSide(color: on ? ClassDeskColors.brand400.withValues(alpha: 0.45) : Colors.white.withValues(alpha: 0.1)),
        ),
        child: InkWell(
          borderRadius: BorderRadius.circular(14),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 14, horizontal: 8),
            child: Column(
              children: [
                Icon(on ? onIcon : offIcon, color: color),
                const SizedBox(height: 6),
                Text(label, textAlign: TextAlign.center, style: TextStyle(color: color, fontSize: 12.5, fontWeight: FontWeight.w600)),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _Initial extends StatelessWidget {
  const _Initial({required this.name, required this.size});

  final String name;
  final double size;

  @override
  Widget build(BuildContext context) {
    final letter = name.trim().isEmpty ? '?' : name.trim().characters.first.toUpperCase();
    return Container(
      width: size,
      height: size,
      alignment: Alignment.center,
      decoration: BoxDecoration(color: ClassDeskColors.brand500.withValues(alpha: 0.25), shape: BoxShape.circle),
      child: Text(letter, style: TextStyle(color: const Color(0xFFE0E7FF), fontSize: size * 0.4, fontWeight: FontWeight.w700)),
    );
  }
}

/* ---- The connection ------------------------------------------------------------------------ */

class _ChatLine {
  const _ChatLine({required this.id, required this.at, required this.name, required this.text, required this.mine});

  final String id;
  final DateTime at;

  /// The sender's name when known (they may have left since).
  final String? name;
  final String text;
  final bool mine;
}

/// One connection to the call: who's in it, their cameras and microphones, and the chat.
class _Call extends ChangeNotifier {
  _Call({required this.pass, required this.video, required this.onClosed})
      : room = Room(
          roomOptions: RoomOptions(
            // The picture adapts to each screen and unused qualities aren't sent (less data, lower cost).
            adaptiveStream: true,
            dynacast: true,
            defaultCameraCaptureOptions: CameraCaptureOptions(params: video),
          ),
        );

  final LiveJoinDto pass;
  final VideoParameters video;

  /// Called once when the call closes, with the reason.
  final void Function(_AfterReason reason) onClosed;
  final Room room;
  final List<_ChatLine> chat = [];
  EventsListener<RoomEvent>? _events;
  bool _connected = false;
  bool _closed = false;
  bool _disposed = false;
  CameraPosition _cameraPosition = CameraPosition.front;

  /// "End for everyone" was pressed here, so the call closing is expected.
  bool endingByMe = false;

  /// Everyone in the call, this person first.
  List<Participant> get participants => [
        if (room.localParticipant != null) room.localParticipant!,
        ...room.remoteParticipants.values,
      ];

  ConnectionState get connection => room.connectionState;

  Future<void> connect(String url) async {
    _events = room.createListener()
      ..on<RoomDisconnectedEvent>(_onDisconnected)
      ..on<DataReceivedEvent>(_onData);
    room.addListener(_changed);
    room.registerTextStreamHandler(liveChatTopic, _onChatStream);
    await room.connect(url, pass.token);
    _connected = true;
  }

  /// Turns on the microphone and camera chosen before joining. [preview] is the camera already
  /// running on the join screen: it goes into the call as it is, without opening the camera again.
  /// Returns false when the phone wouldn't give the camera or the microphone.
  Future<bool> publish({required bool mic, required bool cam, LocalVideoTrack? preview}) async {
    final me = room.localParticipant;
    var ok = true;
    if (cam) {
      try {
        if (me == null) throw StateError('Not connected');
        if (preview != null) {
          await me.publishVideoTrack(preview);
        } else {
          await me.setCameraEnabled(true, cameraCaptureOptions: CameraCaptureOptions(params: video));
        }
      } catch (_) {
        ok = false;
        if (preview != null) unawaited(preview.stop());
      }
    }
    if (mic) {
      try {
        await me?.setMicrophoneEnabled(true);
      } catch (_) {
        ok = false;
      }
    }
    _changed();
    return ok;
  }

  bool get microphoneOn => room.localParticipant?.isMicrophoneEnabled() ?? false;
  bool get cameraOn => room.localParticipant?.isCameraEnabled() ?? false;

  /// Returns false when the phone wouldn't give the microphone.
  Future<bool> setMicrophone(bool on) async {
    try {
      await room.localParticipant?.setMicrophoneEnabled(on);
      return true;
    } catch (_) {
      return false;
    } finally {
      _changed();
    }
  }

  /// Returns false when the phone wouldn't give the camera.
  Future<bool> setCamera(bool on) async {
    try {
      await room.localParticipant?.setCameraEnabled(
        on,
        cameraCaptureOptions: CameraCaptureOptions(cameraPosition: _cameraPosition, params: video),
      );
      return true;
    } catch (_) {
      return false;
    } finally {
      _changed();
    }
  }

  /// Front camera ↔ back camera.
  Future<void> switchCamera() async {
    final track = room.localParticipant?.getTrackPublicationBySource(TrackSource.camera)?.track;
    if (track is! LocalVideoTrack) return;
    final next = _cameraPosition.switched();
    try {
      await track.setCameraPosition(next);
      _cameraPosition = next;
    } catch (_) {
      // Only one camera on this phone.
    } finally {
      _changed();
    }
  }

  Future<void> sendChat(String text) async {
    final me = room.localParticipant;
    if (me == null) return;
    final info = await me.sendText(text, options: SendTextOptions(topic: liveChatTopic));
    _addChat(_ChatLine(id: info.id, at: DateTime.fromMillisecondsSinceEpoch(info.timestamp), name: null, text: text, mine: true));
  }

  /// Leaves the call (it goes on for the others).
  Future<void> leave() async {
    if (_closed) return;
    try {
      await room.disconnect();
    } catch (_) {
      // Already gone.
    }
    // The disconnect normally reports itself; close either way.
    _close(endingByMe ? _AfterReason.youEnded : _AfterReason.left);
  }

  /// Leaves without telling the screen (the screen is going away).
  void closeQuietly() {
    _closed = true;
    unawaited(() async {
      try {
        if (room.connectionState != ConnectionState.disconnected) await room.disconnect();
      } catch (_) {
        // Already gone.
      }
      dispose();
    }());
  }

  void _onDisconnected(RoomDisconnectedEvent e) {
    // A first connection that never finished: connect() reports that failure itself.
    if (!_connected) return;
    _close(endingByMe
        ? _AfterReason.youEnded
        : switch (e.reason) {
            DisconnectReason.clientInitiated => _AfterReason.left,
            DisconnectReason.roomDeleted || DisconnectReason.roomClosed => _AfterReason.ended,
            DisconnectReason.participantRemoved => _AfterReason.removed,
            DisconnectReason.duplicateIdentity => _AfterReason.duplicate,
            _ => _AfterReason.lost,
          });
  }

  void _close(_AfterReason reason) {
    if (_closed) return;
    _closed = true;
    onClosed(reason);
  }

  Future<void> _onChatStream(TextStreamReader reader, String identity) async {
    try {
      final text = await reader.readAll();
      final info = reader.info;
      _addChat(_ChatLine(
        id: info?.id ?? 'text-${DateTime.now().microsecondsSinceEpoch}',
        at: info != null ? DateTime.fromMillisecondsSinceEpoch(info.timestamp) : DateTime.now(),
        name: _nameOf(identity),
        text: text,
        mine: false,
      ));
    } catch (_) {
      // A message that didn't arrive whole is skipped.
    }
  }

  /// Chat from older call screens.
  void _onData(DataReceivedEvent e) {
    if (e.topic != liveLegacyChatTopic) return;
    final m = decodeLegacyChat(e.data);
    if (m == null) return;
    _addChat(_ChatLine(
      id: m.id.isEmpty ? 'data-${DateTime.now().microsecondsSinceEpoch}' : m.id,
      at: DateTime.fromMillisecondsSinceEpoch(m.timestamp),
      name: _nameOf(e.participant?.identity ?? e.participantIdentity),
      text: m.message,
      mine: false,
    ));
  }

  String? _nameOf(String identity) {
    final name = room.remoteParticipants[identity]?.name;
    return name == null || name.isEmpty ? null : name;
  }

  void _addChat(_ChatLine line) {
    if (chat.any((c) => c.id == line.id)) return;
    chat.add(line);
    _changed();
  }

  void _changed() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    if (_disposed) return;
    _disposed = true;
    room.removeListener(_changed);
    room.unregisterTextStreamHandler(liveChatTopic);
    unawaited(_events?.dispose());
    unawaited(room.dispose());
    super.dispose();
  }
}

/* ---- In the call -------------------------------------------------------------------------- */

class _CallView extends ConsumerStatefulWidget {
  const _CallView({super.key, required this.call, required this.session});

  final _Call call;
  final LiveSessionDto? session;

  @override
  ConsumerState<_CallView> createState() => _CallViewState();
}

class _CallViewState extends ConsumerState<_CallView> {
  final DateTime _joinedAt = DateTime.now();
  _Panel _panel = _Panel.none;
  int _seenChat = 0;
  bool _ending = false;

  _Call get call => widget.call;

  @override
  void initState() {
    super.initState();
    call.addListener(_onCall);
  }

  @override
  void didUpdateWidget(_CallView old) {
    super.didUpdateWidget(old);
    if (old.call != widget.call) {
      old.call.removeListener(_onCall);
      widget.call.addListener(_onCall);
    }
  }

  @override
  void dispose() {
    call.removeListener(_onCall);
    super.dispose();
  }

  void _onCall() {
    if (!mounted) return;
    setState(() {
      if (_panel == _Panel.chat) _seenChat = call.chat.length;
    });
  }

  void _openPanel(_Panel panel) => setState(() {
        _panel = _panel == panel ? _Panel.none : panel;
        if (_panel == _Panel.chat) _seenChat = call.chat.length;
      });

  /// The phone's back gesture: closes an open panel first, then asks before leaving.
  void handleBack() {
    if (_panel != _Panel.none) {
      setState(() => _panel = _Panel.none);
      return;
    }
    unawaited(_leave(askFirst: true));
  }

  Future<void> _leave({required bool askFirst}) async {
    if (call.pass.canModerate) return _hostLeave();
    if (!askFirst) return call.leave();
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(context.tr('Leave the call?')),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(false), child: Text(context.tr('Stay'))),
          FilledButton(
            style: FilledButton.styleFrom(backgroundColor: ClassDeskColors.rose, foregroundColor: Colors.white),
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(context.tr('Leave::call')),
          ),
        ],
      ),
    );
    if (yes == true) await call.leave();
  }

  /// The host either leaves (the call goes on) or ends it for everyone.
  Future<void> _hostLeave() async {
    final choice = await showModalBottomSheet<_HostChoice>(
      context: context,
      backgroundColor: _panelBackground,
      showDragHandle: true,
      builder: (context) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 0, 20, 16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              FilledButton.icon(
                style: FilledButton.styleFrom(
                  backgroundColor: ClassDeskColors.rose,
                  foregroundColor: Colors.white,
                  minimumSize: const Size.fromHeight(50),
                ),
                onPressed: () => Navigator.of(context).pop(_HostChoice.end),
                icon: const Icon(Icons.call_end_rounded),
                label: Text(context.tr('End for everyone')),
              ),
              const SizedBox(height: 10),
              OutlinedButton.icon(
                style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(50)),
                onPressed: () => Navigator.of(context).pop(_HostChoice.leave),
                icon: const Icon(Icons.logout_rounded),
                label: Text(context.tr('Leave::call')),
              ),
              const SizedBox(height: 4),
              TextButton(onPressed: () => Navigator.of(context).pop(), child: Text(context.tr('Stay'))),
            ],
          ),
        ),
      ),
    );
    if (choice == _HostChoice.end) await _endForEveryone();
    if (choice == _HostChoice.leave) await call.leave();
  }

  Future<void> _endForEveryone() async {
    if (_ending) return;
    setState(() => _ending = true);
    call.endingByMe = true;
    try {
      await ref.read(liveApiProvider).end(call.pass.kind, call.pass.sessionId);
      // The video service drops everyone; leave at once anyway so this screen never waits on it.
      await call.leave();
    } on ApiException catch (e) {
      call.endingByMe = false;
      if (!mounted) return;
      setState(() => _ending = false);
      showLiveSnack(context, liveErrorText(context, ref, e), error: true);
    }
  }

  Future<void> _toggleMicrophone() async {
    final ok = await call.setMicrophone(!call.microphoneOn);
    if (!ok && mounted) showLiveSnack(context, _deviceProblem(context), error: true);
  }

  Future<void> _toggleCamera() async {
    final ok = await call.setCamera(!call.cameraOn);
    if (!ok && mounted) showLiveSnack(context, _deviceProblem(context), error: true);
  }

  @override
  Widget build(BuildContext context) {
    final t = ref.watch(termsProvider);
    final participants = call.participants;
    final session = widget.session;
    final title = session != null
        ? liveSessionTitle(context, session)
        : call.pass.title.isNotEmpty
            ? call.pass.title
            : liveKindName(context, call.pass.kind);
    final unread = _panel == _Panel.chat ? 0 : (call.chat.length - _seenChat).clamp(0, 99);
    final keyboardOpen = MediaQuery.viewInsetsOf(context).bottom > 0;
    final connection = call.connection;
    final micOn = call.microphoneOn;
    final camOn = call.cameraOn;

    return Scaffold(
      backgroundColor: _callBackground,
      body: SafeArea(
        child: Column(
          children: [
            _CallHeader(
              title: title,
              since: session?.startedAtUtc?.toLocal() ?? _joinedAt,
              endsAtUtc: call.pass.scheduledEndUtc,
              people: participants.length,
            ),
            if (connection == ConnectionState.reconnecting)
              _Banner(
                color: ClassDeskColors.amber,
                icon: Icons.wifi_off_rounded,
                text: context.tr('Reconnecting… your internet is weak.'),
              )
            else if (connection == ConnectionState.connecting)
              _Banner(color: _mutedText, icon: Icons.sync_rounded, text: context.tr('Connecting…')),
            Expanded(
              child: Stack(
                children: [
                  Positioned.fill(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(8, 4, 8, 4),
                      child: _VideoStage(participants: participants),
                    ),
                  ),
                  if (_panel == _Panel.chat)
                    Positioned.fill(
                      child: _SidePanel(
                        title: context.tr('Chat'),
                        onClose: () => setState(() => _panel = _Panel.none),
                        child: _ChatPanel(call: call),
                      ),
                    ),
                  if (_panel == _Panel.people)
                    Positioned.fill(
                      child: _SidePanel(
                        title: context.tr('People ({n})', {'n': participants.length}),
                        onClose: () => setState(() => _panel = _Panel.none),
                        child: _PeoplePanel(call: call, participants: participants, terms: t),
                      ),
                    ),
                ],
              ),
            ),
            // The keyboard is up for the chat: the message box sits right above it.
            if (!keyboardOpen)
              Padding(
                padding: const EdgeInsets.fromLTRB(8, 6, 8, 10),
                child: FittedBox(
                  fit: BoxFit.scaleDown,
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      _RoundButton(
                        icon: micOn ? Icons.mic_rounded : Icons.mic_off_rounded,
                        label: context.tr('Microphone'),
                        off: !micOn,
                        onTap: _toggleMicrophone,
                      ),
                      _RoundButton(
                        icon: camOn ? Icons.videocam_rounded : Icons.videocam_off_rounded,
                        label: context.tr('Camera'),
                        off: !camOn,
                        onTap: _toggleCamera,
                      ),
                      if (camOn)
                        _RoundButton(
                          icon: Icons.cameraswitch_rounded,
                          label: context.tr('Switch camera'),
                          onTap: call.switchCamera,
                        ),
                      _RoundButton(
                        icon: Icons.chat_bubble_outline_rounded,
                        label: context.tr('Chat'),
                        selected: _panel == _Panel.chat,
                        badge: unread,
                        onTap: () => _openPanel(_Panel.chat),
                      ),
                      _RoundButton(
                        icon: Icons.people_outline_rounded,
                        label: context.tr('People'),
                        selected: _panel == _Panel.people,
                        onTap: () => _openPanel(_Panel.people),
                      ),
                      _RoundButton(
                        icon: Icons.call_end_rounded,
                        // The host then chooses between leaving and ending it for everyone.
                        label: context.tr('Leave::call'),
                        danger: true,
                        busy: _ending,
                        onTap: () => _leave(askFirst: false),
                      ),
                    ],
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

enum _HostChoice { leave, end }

class _CallHeader extends StatelessWidget {
  const _CallHeader({required this.title, required this.since, required this.endsAtUtc, required this.people});

  final String title;
  final DateTime since;
  final DateTime endsAtUtc;
  final int people;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 10, 12, 8),
      child: Row(
        children: [
          const PulseDot(color: ClassDeskColors.rose, size: 8),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  title,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(color: Colors.white, fontSize: 14.5, fontWeight: FontWeight.w600),
                ),
                const SizedBox(height: 1),
                _Elapsed(since: since, endsAtUtc: endsAtUtc),
              ],
            ),
          ),
          const SizedBox(width: 8),
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
            decoration: BoxDecoration(color: Colors.white.withValues(alpha: 0.07), borderRadius: BorderRadius.circular(999)),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                const Icon(Icons.people_outline_rounded, size: 15, color: _softText),
                const SizedBox(width: 5),
                Text('$people', style: const TextStyle(color: _softText, fontSize: 12.5, fontWeight: FontWeight.w600)),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/// "12:34 · Ends 5:30 PM", counting every second.
class _Elapsed extends StatefulWidget {
  const _Elapsed({required this.since, required this.endsAtUtc});

  final DateTime since;
  final DateTime endsAtUtc;

  @override
  State<_Elapsed> createState() => _ElapsedState();
}

class _ElapsedState extends State<_Elapsed> {
  late final Timer _timer;

  @override
  void initState() {
    super.initState();
    _timer = Timer.periodic(const Duration(seconds: 1), (_) => setState(() {}));
  }

  @override
  void dispose() {
    _timer.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final total = DateTime.now().difference(widget.since).inSeconds.clamp(0, 359999);
    final h = total ~/ 3600;
    final m = (total % 3600) ~/ 60;
    final s = total % 60;
    String two(int n) => n.toString().padLeft(2, '0');
    final elapsed = h > 0 ? '$h:${two(m)}:${two(s)}' : '${two(m)}:${two(s)}';
    return Text(
      '$elapsed · ${context.tr('Ends {time}', {'time': liveClock(widget.endsAtUtc)})}',
      style: const TextStyle(color: _mutedText, fontSize: 11.5, fontFeatures: [FontFeature.tabularFigures()]),
    );
  }
}

class _Banner extends StatelessWidget {
  const _Banner({required this.color, required this.icon, required this.text});

  final Color color;
  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      color: color.withValues(alpha: 0.15),
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Icon(icon, size: 15, color: color),
          const SizedBox(width: 8),
          Flexible(child: Text(text, style: TextStyle(color: color, fontSize: 12, fontWeight: FontWeight.w600))),
        ],
      ),
    );
  }
}

class _RoundButton extends StatelessWidget {
  const _RoundButton({
    required this.icon,
    required this.label,
    required this.onTap,
    this.off = false,
    this.selected = false,
    this.danger = false,
    this.busy = false,
    this.badge = 0,
  });

  final IconData icon;

  /// Shown when the button is held, and read out by screen readers.
  final String label;
  final VoidCallback onTap;

  /// A microphone or camera that's turned off.
  final bool off;

  /// Its panel is open.
  final bool selected;
  final bool danger;
  final bool busy;
  final int badge;

  @override
  Widget build(BuildContext context) {
    final Color background;
    final Color foreground;
    if (danger) {
      background = ClassDeskColors.rose;
      foreground = Colors.white;
    } else if (off) {
      background = ClassDeskColors.rose.withValues(alpha: 0.2);
      foreground = const Color(0xFFFDA4AF);
    } else if (selected) {
      background = ClassDeskColors.brand500;
      foreground = Colors.white;
    } else {
      background = Colors.white.withValues(alpha: 0.1);
      foreground = Colors.white;
    }
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 5),
      child: Badge(
        isLabelVisible: badge > 0,
        label: Text('$badge'),
        child: IconButton(
          tooltip: label,
          onPressed: busy ? null : onTap,
          style: IconButton.styleFrom(
            backgroundColor: background,
            foregroundColor: foreground,
            disabledBackgroundColor: background.withValues(alpha: 0.6),
            fixedSize: const Size(52, 52),
          ),
          icon: busy
              ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white))
              : Icon(icon, size: 24),
        ),
      ),
    );
  }
}

/// Everyone's video. A screen shared from a computer fills the space, with the cameras in a strip.
class _VideoStage extends StatelessWidget {
  const _VideoStage({required this.participants});

  final List<Participant> participants;

  /// The people running the call first, then this person, then everyone else by name.
  List<Participant> _ordered() {
    int rank(Participant p) {
      if (LiveParticipantInfo.parse(p.metadata).moderator) return 0;
      if (p is LocalParticipant) return 1;
      return 2;
    }

    return [...participants]
      ..sort((a, b) {
        final r = rank(a).compareTo(rank(b));
        return r != 0 ? r : a.name.toLowerCase().compareTo(b.name.toLowerCase());
      });
  }

  @override
  Widget build(BuildContext context) {
    final tiles = _ordered();
    if (tiles.isEmpty) return const SizedBox.shrink();

    for (final p in participants) {
      final pub = p.getTrackPublicationBySource(TrackSource.screenShareVideo);
      final track = pub?.track;
      if (pub != null && !pub.muted && track is VideoTrack) {
        return Column(
          children: [
            Expanded(
              child: ClipRRect(
                borderRadius: BorderRadius.circular(14),
                child: ColoredBox(
                  color: Colors.black,
                  child: VideoTrackRenderer(track, key: ValueKey('screen-${pub.sid}'), fit: VideoViewFit.contain),
                ),
              ),
            ),
            const SizedBox(height: 8),
            SizedBox(
              height: 96,
              child: ListView.separated(
                scrollDirection: Axis.horizontal,
                itemCount: tiles.length,
                separatorBuilder: (_, __) => const SizedBox(width: 8),
                itemBuilder: (_, i) => SizedBox(width: 128, child: _Tile(participant: tiles[i], compact: true)),
              ),
            ),
          ],
        );
      }
    }

    return LayoutBuilder(
      builder: (context, c) {
        const gap = 8.0;
        final landscape = c.maxWidth > c.maxHeight;
        if (tiles.length == 1) return _Tile(participant: tiles.first);
        if (tiles.length == 2) {
          final pair = [
            Expanded(child: _Tile(participant: tiles[0])),
            const SizedBox(width: gap, height: gap),
            Expanded(child: _Tile(participant: tiles[1])),
          ];
          return landscape ? Row(children: pair) : Column(children: pair);
        }
        // Up to four fill the space; more scroll, a few rows at a time.
        final columns = landscape && tiles.length > 4 ? 3 : 2;
        final rows = tiles.length <= 4 ? 2 : (landscape ? 2 : 3);
        final width = (c.maxWidth - gap * (columns - 1)) / columns;
        final height = (c.maxHeight - gap * (rows - 1)) / rows;
        return GridView.builder(
          padding: EdgeInsets.zero,
          itemCount: tiles.length,
          gridDelegate: SliverGridDelegateWithFixedCrossAxisCount(
            crossAxisCount: columns,
            mainAxisSpacing: gap,
            crossAxisSpacing: gap,
            childAspectRatio: height > 0 ? width / height : 1,
          ),
          itemBuilder: (_, i) => _Tile(participant: tiles[i]),
        );
      },
    );
  }
}

class _Tile extends StatelessWidget {
  const _Tile({required this.participant, this.compact = false});

  final Participant participant;
  final bool compact;

  @override
  Widget build(BuildContext context) {
    final p = participant;
    final pub = p.getTrackPublicationBySource(TrackSource.camera);
    final track = pub?.track;
    final video = pub != null && !pub.muted && track is VideoTrack ? track : null;
    final name = p.name.isNotEmpty ? p.name : context.tr('Someone');
    final label = p is LocalParticipant ? '$name (${context.tr('you')})' : name;

    return AnimatedContainer(
      duration: const Duration(milliseconds: 160),
      clipBehavior: Clip.antiAlias,
      decoration: BoxDecoration(
        color: _tileBackground,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: p.isSpeaking ? ClassDeskColors.emerald : Colors.transparent, width: 2),
      ),
      child: Stack(
        fit: StackFit.expand,
        children: [
          if (video != null)
            VideoTrackRenderer(video, key: ValueKey('camera-${pub!.sid}'), fit: VideoViewFit.cover)
          else
            Center(child: _Initial(name: name, size: compact ? 36 : 64)),
          Positioned(
            left: 6,
            right: 6,
            bottom: 6,
            child: Align(
              alignment: Alignment.bottomLeft,
              child: Container(
                padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3),
                decoration: BoxDecoration(color: Colors.black.withValues(alpha: 0.55), borderRadius: BorderRadius.circular(8)),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    if (!p.isMicrophoneEnabled()) ...[
                      const Icon(Icons.mic_off_rounded, size: 13, color: Color(0xFFFDA4AF)),
                      const SizedBox(width: 4),
                    ],
                    Flexible(
                      child: Text(
                        label,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(color: Colors.white, fontSize: compact ? 10.5 : 12, fontWeight: FontWeight.w600),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Chat or people, over the videos (never over the buttons below them).
class _SidePanel extends StatelessWidget {
  const _SidePanel({required this.title, required this.onClose, required this.child});

  final String title;
  final VoidCallback onClose;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: _panelBackground,
      child: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 4, 4, 4),
            child: Row(
              children: [
                Expanded(child: Text(title, style: const TextStyle(color: Colors.white, fontSize: 15, fontWeight: FontWeight.w600))),
                IconButton(
                  tooltip: context.tr('Close'),
                  onPressed: onClose,
                  icon: const Icon(Icons.close_rounded, color: _softText),
                ),
              ],
            ),
          ),
          Divider(height: 1, color: Colors.white.withValues(alpha: 0.1)),
          Expanded(child: child),
        ],
      ),
    );
  }
}

class _ChatPanel extends StatefulWidget {
  const _ChatPanel({required this.call});

  final _Call call;

  @override
  State<_ChatPanel> createState() => _ChatPanelState();
}

class _ChatPanelState extends State<_ChatPanel> {
  final _text = TextEditingController();
  final _scroll = ScrollController();
  int _shown = 0;
  bool _sending = false;

  @override
  void dispose() {
    _text.dispose();
    _scroll.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final value = _text.text.trim();
    if (value.isEmpty || _sending) return;
    setState(() => _sending = true);
    _text.clear();
    try {
      await widget.call.sendChat(value);
    } catch (_) {
      // Not sent: the text goes back in the box to try again.
      if (mounted && _text.text.isEmpty) _text.text = value;
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final chat = widget.call.chat;
    if (chat.length != _shown) {
      _shown = chat.length;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (_scroll.hasClients) _scroll.jumpTo(_scroll.position.maxScrollExtent);
      });
    }
    return Column(
      children: [
        Expanded(
          child: chat.isEmpty
              ? Center(
                  child: Padding(
                    padding: const EdgeInsets.all(24),
                    child: Text(
                      context.tr('No messages yet. Messages are seen by everyone in the call.'),
                      textAlign: TextAlign.center,
                      style: const TextStyle(color: _mutedText, fontSize: 12.5, height: 1.45),
                    ),
                  ),
                )
              : ListView.separated(
                  controller: _scroll,
                  padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
                  itemCount: chat.length,
                  separatorBuilder: (_, __) => const SizedBox(height: 12),
                  itemBuilder: (context, i) {
                    final line = chat[i];
                    return Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text.rich(
                          TextSpan(children: [
                            TextSpan(
                              text: line.mine ? context.tr('You') : (line.name ?? context.tr('Someone')),
                              style: const TextStyle(color: Color(0xFFE2E8F0), fontWeight: FontWeight.w600),
                            ),
                            TextSpan(text: ' · ${liveClock(line.at)}'),
                          ]),
                          style: const TextStyle(color: _mutedText, fontSize: 11.5),
                        ),
                        const SizedBox(height: 2),
                        Text(line.text, style: const TextStyle(color: Color(0xFFF1F5F9), fontSize: 14, height: 1.4)),
                      ],
                    );
                  },
                ),
        ),
        Divider(height: 1, color: Colors.white.withValues(alpha: 0.1)),
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 8, 8, 8),
          child: Row(
            children: [
              Expanded(
                child: TextField(
                  controller: _text,
                  maxLength: 500,
                  minLines: 1,
                  maxLines: 4,
                  textCapitalization: TextCapitalization.sentences,
                  textInputAction: TextInputAction.send,
                  onChanged: (_) => setState(() {}),
                  onSubmitted: (_) => _send(),
                  decoration: InputDecoration(hintText: context.tr('Type a message'), counterText: '', isDense: true),
                ),
              ),
              const SizedBox(width: 6),
              IconButton.filled(
                tooltip: context.tr('Send'),
                onPressed: _sending || _text.text.trim().isEmpty ? null : _send,
                icon: const Icon(Icons.send_rounded, size: 20),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _PeoplePanel extends ConsumerStatefulWidget {
  const _PeoplePanel({required this.call, required this.participants, required this.terms});

  final _Call call;
  final List<Participant> participants;
  final Terms terms;

  @override
  ConsumerState<_PeoplePanel> createState() => _PeoplePanelState();
}

class _PeoplePanelState extends ConsumerState<_PeoplePanel> {
  String? _confirmRemove;
  Timer? _confirmTimer;
  bool _mutingAll = false;

  LiveJoinDto get _pass => widget.call.pass;

  @override
  void dispose() {
    _confirmTimer?.cancel();
    super.dispose();
  }

  void _askRemove(String identity) {
    _confirmTimer?.cancel();
    setState(() => _confirmRemove = identity);
    // The "Remove?" button goes back to normal if it isn't pressed.
    _confirmTimer = Timer(const Duration(seconds: 4), () {
      if (mounted) setState(() => _confirmRemove = null);
    });
  }

  Future<void> _muteEveryoneElse() async {
    setState(() => _mutingAll = true);
    try {
      final muted = await ref.read(liveApiProvider).mute(_pass.kind, _pass.sessionId);
      if (!mounted) return;
      showLiveSnack(context, muted == 0 ? context.tr('Everyone’s microphone was already off.') : context.tr('Microphones turned off.'));
    } on ApiException catch (e) {
      if (mounted) showLiveSnack(context, liveErrorText(context, ref, e), error: true);
    } finally {
      if (mounted) setState(() => _mutingAll = false);
    }
  }

  Future<void> _mute(Participant p) async {
    try {
      await ref.read(liveApiProvider).mute(_pass.kind, _pass.sessionId, userId: liveUserIdOf(p.identity));
    } on ApiException catch (e) {
      if (mounted) showLiveSnack(context, liveErrorText(context, ref, e), error: true);
    }
  }

  Future<void> _remove(Participant p) async {
    _confirmTimer?.cancel();
    setState(() => _confirmRemove = null);
    try {
      await ref.read(liveApiProvider).remove(_pass.kind, _pass.sessionId, liveUserIdOf(p.identity));
      if (mounted) showLiveSnack(context, context.tr('Removed from the call. They can’t join it again.'));
    } on ApiException catch (e) {
      if (mounted) showLiveSnack(context, liveErrorText(context, ref, e), error: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    final people = [...widget.participants]
      ..sort((a, b) {
        final ma = LiveParticipantInfo.parse(a.metadata).moderator ? 0 : 1;
        final mb = LiveParticipantInfo.parse(b.metadata).moderator ? 0 : 1;
        return ma != mb ? ma - mb : a.name.toLowerCase().compareTo(b.name.toLowerCase());
      });

    return ListView(
      padding: const EdgeInsets.only(bottom: 12),
      children: [
        if (_pass.canModerate && people.length > 1)
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
            child: OutlinedButton.icon(
              onPressed: _mutingAll ? null : _muteEveryoneElse,
              icon: _mutingAll
                  ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.mic_off_rounded, size: 18),
              label: Text(context.tr('Mute everyone else')),
            ),
          ),
        for (final p in people) _personRow(context, p),
      ],
    );
  }

  Widget _personRow(BuildContext context, Participant p) {
    final info = LiveParticipantInfo.parse(p.metadata);
    final role = liveRoleLabel(context, info.role, widget.terms);
    final local = p is LocalParticipant;
    final canAct = _pass.canModerate && !local && !info.moderator;
    final micOn = p.isMicrophoneEnabled();
    final name = p.name.isNotEmpty ? p.name : context.tr('Someone');

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 6, 8, 6),
      child: Row(
        children: [
          _Initial(name: name, size: 34),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text.rich(
                  TextSpan(children: [
                    TextSpan(text: name),
                    if (local) TextSpan(text: ' (${context.tr('you')})', style: const TextStyle(color: _mutedText, fontWeight: FontWeight.w400)),
                  ]),
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(color: Colors.white, fontSize: 13.5, fontWeight: FontWeight.w600),
                ),
                if (role.isNotEmpty) Text(role, style: const TextStyle(color: _mutedText, fontSize: 11.5)),
              ],
            ),
          ),
          Icon(micOn ? Icons.mic_rounded : Icons.mic_off_rounded, size: 18, color: micOn ? _softText : const Color(0xFF64748B)),
          if (canAct && micOn)
            IconButton(
              tooltip: context.tr('Turn off microphone'),
              onPressed: () => _mute(p),
              icon: const Icon(Icons.mic_off_outlined, size: 20, color: _softText),
            ),
          if (canAct)
            _confirmRemove == p.identity
                ? TextButton(
                    style: TextButton.styleFrom(
                      foregroundColor: const Color(0xFFFECDD3),
                      backgroundColor: ClassDeskColors.rose.withValues(alpha: 0.2),
                      visualDensity: VisualDensity.compact,
                    ),
                    onPressed: () => _remove(p),
                    child: Text(context.tr('Remove?')),
                  )
                : IconButton(
                    tooltip: context.tr('Remove from the call'),
                    onPressed: () => _askRemove(p.identity),
                    icon: const Icon(Icons.person_remove_outlined, size: 20, color: _softText),
                  ),
        ],
      ),
    );
  }
}
