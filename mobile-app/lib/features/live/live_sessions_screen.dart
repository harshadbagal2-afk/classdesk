// Parent–teacher meetings or online classes: what's coming up (and live now) and what's past.
// Teachers and admins book, start, end and cancel them; students and parents join.
// Same buttons and rules as the website (admin-web/src/features/live/LiveSessionsPage.tsx).
import 'dart:async';

// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// ignore: deprecated_member_use
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/live_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import 'live_booking_sheets.dart';
import 'live_labels.dart';
import 'live_providers.dart';
import 'live_report_sheet.dart';
import 'live_room_screen.dart';

class LiveSessionsScreen extends ConsumerStatefulWidget {
  const LiveSessionsScreen({super.key, required this.kind, this.canBook = false});

  final LiveKind kind;

  /// Teachers and admins book and run calls; students and parents join them.
  final bool canBook;

  @override
  ConsumerState<LiveSessionsScreen> createState() => _LiveSessionsScreenState();
}

class _LiveSessionsScreenState extends ConsumerState<LiveSessionsScreen> {
  bool _upcoming = true;
  Timer? _poll;
  Timer? _clock;
  int _ticks = 0;
  String? _busyPeriodId;
  String? _endingId;

  LiveListKey get _listKey => (kind: widget.kind, upcoming: _upcoming);
  bool get _teachesClasses => widget.kind == LiveKind.onlineClass && widget.canBook;

  @override
  void initState() {
    super.initState();
    // The Join button turns on by itself when the host starts (only while this screen is showing).
    _poll = Timer.periodic(const Duration(seconds: 15), (_) {
      if (!mounted || !(ModalRoute.of(context)?.isCurrent ?? true)) return;
      _ticks++;
      if (_upcoming) ref.invalidate(liveSessionsProvider(_listKey));
      if (_teachesClasses && _ticks.isEven) ref.invalidate(liveClassOptionsProvider);
    });
    // "Go live" / "Book for 9:20 AM" depend on the time of day.
    _clock = Timer.periodic(const Duration(seconds: 30), (_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    _poll?.cancel();
    _clock?.cancel();
    super.dispose();
  }

  Future<void> _refresh() async {
    ref.invalidate(liveVideoReadyProvider);
    if (_teachesClasses) ref.invalidate(liveClassOptionsProvider);
    await ref.refresh(liveSessionsProvider(_listKey).future).catchError((Object _) => const <LiveSessionDto>[]);
  }

  void _refreshSoon() {
    ref.invalidate(liveSessionsProvider((kind: widget.kind, upcoming: true)));
    ref.invalidate(liveSessionsProvider((kind: widget.kind, upcoming: false)));
    if (_teachesClasses) ref.invalidate(liveClassOptionsProvider);
  }

  Future<void> _openRoom(String sessionId) async {
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => LiveRoomScreen(kind: widget.kind, sessionId: sessionId),
    ));
    if (mounted) _refreshSoon();
  }

  Future<void> _book() async {
    if (widget.kind == LiveKind.parentMeeting) {
      final booked = await showBookMeetingSheet(context);
      if (booked == true && mounted) _refreshSoon();
      return;
    }
    final result = await showBookClassSheet(context);
    if (result == null || !mounted) return;
    _refreshSoon();
    if (result.startNow) await _openRoom(result.session.id);
  }

  Future<void> _end(LiveSessionDto s) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(context.tr('End for everyone')),
        content: Text(liveSessionTitle(context, s)),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(false), child: Text(context.tr('No'))),
          FilledButton(
            style: FilledButton.styleFrom(backgroundColor: ClassDeskColors.rose, foregroundColor: Colors.white),
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(context.tr('Yes, end for everyone')),
          ),
        ],
      ),
    );
    if (yes != true || !mounted) return;
    setState(() => _endingId = s.id);
    try {
      final ended = await ref.read(liveApiProvider).end(s.kind, s.id);
      if (!mounted) return;
      showLiveSnack(
        context,
        ended.attendanceFilled ? context.tr('Ended for everyone. Attendance is filled in.') : context.tr('Ended for everyone.'),
      );
      _refreshSoon();
    } on ApiException catch (e) {
      if (mounted) showLiveSnack(context, liveErrorText(context, ref, e), error: true);
    } finally {
      if (mounted) setState(() => _endingId = null);
    }
  }

  Future<void> _cancel(LiveSessionDto s) async {
    final cancelled = await showCancelLiveSheet(context, s);
    if (cancelled == true && mounted) _refreshSoon();
  }

  /// A timetable period: the current one starts now; a later one is booked for its own time.
  Future<void> _usePeriod(LivePeriodDto p, {required bool later, required bool attendanceOn}) async {
    setState(() => _busyPeriodId = p.timetableSlotId);
    try {
      final session = await ref.read(liveApiProvider).bookClass(
            timetableSlotId: p.timetableSlotId,
            startsAt: later ? liveTodayAt(p.startTime) : null,
            autoAttendance: attendanceOn,
          );
      if (!mounted) return;
      _refreshSoon();
      if (later) {
        showLiveSnack(context, context.tr('Online class booked. Students get a message.'));
      } else {
        await _openRoom(session.id);
      }
    } on ApiException catch (e) {
      if (mounted) showLiveSnack(context, liveErrorText(context, ref, e), error: true);
    } finally {
      if (mounted) setState(() => _busyPeriodId = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final t = ref.watch(termsProvider);
    final meeting = widget.kind == LiveKind.parentMeeting;
    final listAsync = ref.watch(liveSessionsProvider(_listKey));
    final videoReady = ref.watch(liveVideoReadyProvider).valueOrNull ?? true;
    final options = _teachesClasses ? ref.watch(liveClassOptionsProvider).valueOrNull : null;
    final periods = options?.todayPeriods ?? const <LivePeriodDto>[];
    final sessions = listAsync.valueOrNull ?? const <LiveSessionDto>[];
    final liveCount = _upcoming ? sessions.where((s) => s.isLive).length : 0;

    final subtitle = meeting
        ? widget.canBook
            ? context.tr('Book a video meeting with the parents of a student. They join from ClassDesk, no other app needed.')
            : context.tr('Video meetings with your child’s {teachers}. No other app needed.', {'teachers': t.teachers})
        : widget.canBook
            ? context.tr('Teach live from ClassDesk. Students who join are marked present automatically.')
            : context.tr('Live classes with your {teachers}. No other app needed.', {'teachers': t.teachers});

    Widget listBody = listAsync.when(
      // A failed background refresh keeps the list that's already showing.
      skipError: true,
      loading: () => SkeletonShimmer(
        child: Column(
          children: [
            for (var i = 0; i < 3; i++) ...[
              const SkeletonBlock(height: 132, radius: 20),
              const SizedBox(height: 10),
            ],
          ],
        ),
      ),
      error: (e, _) => SizedBox(
        height: 380,
        child: ErrorStateView(message: liveErrorText(context, ref, e), onRetry: _refresh),
      ),
      data: (items) {
        if (items.isEmpty) {
          return SizedBox(
            height: 340,
            child: EmptyStateView(
              icon: meeting ? Icons.handshake_outlined : Icons.videocam_outlined,
              title: _upcoming
                  ? meeting
                      ? context.tr('No meetings booked')
                      : context.tr('No online classes coming up')
                  : meeting
                      ? context.tr('No past meetings')
                      : context.tr('No past online classes'),
              message: _upcoming
                  ? widget.canBook
                      ? meeting
                          ? context.tr('Book a meeting and the parents get a message with the time.')
                          : context.tr('Start a class now, or book one for later. Students get a message.')
                      : context.tr('When one is booked for you, it shows up here.')
                  : context.tr('Finished and cancelled ones show up here.'),
            ),
          );
        }
        return Column(
          children: [
            for (final s in items) ...[
              _SessionCard(
                session: s,
                terms: t,
                ending: _endingId == s.id,
                onOpen: () => _openRoom(s.id),
                onEnd: () => _end(s),
                onCancel: () => _cancel(s),
                onReport: () => showLiveReportSheet(context, s),
              ),
              const SizedBox(height: 10),
            ],
          ],
        );
      },
    );

    return Scaffold(
      appBar: AppBar(title: Text(liveKindName(context, widget.kind))),
      floatingActionButton: widget.canBook
          ? FloatingActionButton.extended(
              onPressed: _book,
              icon: const Icon(Icons.add_rounded),
              label: Text(meeting ? context.tr('Book a meeting') : context.tr('New online class')),
            )
          : null,
      body: RefreshIndicator(
        onRefresh: _refresh,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 96),
          children: [
            Text(subtitle, style: theme.textTheme.bodySmall?.copyWith(height: 1.45)),
            const SizedBox(height: 14),
            if (!videoReady) ...[
              const _NotReadyBanner(),
              const SizedBox(height: 14),
            ],
            if (_teachesClasses && _upcoming && periods.isNotEmpty) ...[
              _TodayPeriods(
                periods: periods,
                busyId: _busyPeriodId,
                onUse: (p, later) => _usePeriod(p, later: later, attendanceOn: options?.attendanceOn ?? false),
                onOpen: _openRoom,
              ),
              const SizedBox(height: 16),
            ],
            Row(
              children: [
                Expanded(
                  child: SegmentedButton<bool>(
                    segments: [
                      ButtonSegment(value: true, label: Text(context.tr('Upcoming')), icon: const Icon(Icons.upcoming_outlined)),
                      ButtonSegment(value: false, label: Text(context.tr('Past')), icon: const Icon(Icons.history_rounded)),
                    ],
                    selected: {_upcoming},
                    onSelectionChanged: (sel) {
                      Motion.selectionHaptic();
                      setState(() => _upcoming = sel.first);
                    },
                  ),
                ),
                if (liveCount > 0) ...[
                  const SizedBox(width: 10),
                  StatusPill(
                    label: liveCount == 1 ? context.tr('1 live now') : context.tr('{n} live now', {'n': liveCount}),
                    color: ClassDeskColors.rose,
                    pulse: true,
                  ),
                ],
              ],
            ),
            const SizedBox(height: 14),
            listBody,
          ],
        ),
      ),
    );
  }
}

class _NotReadyBanner extends StatelessWidget {
  const _NotReadyBanner();

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: ClassDeskColors.amber.withValues(alpha: 0.1),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: ClassDeskColors.amber.withValues(alpha: 0.3)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(Icons.warning_amber_rounded, color: ClassDeskColors.amber, size: 20),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(context.tr('Video calls aren’t ready yet'), style: theme.textTheme.titleSmall),
                const SizedBox(height: 2),
                Text(
                  context.tr('ClassDesk support still needs to connect the video service. You can book now, but nobody can join until then.'),
                  style: theme.textTheme.bodySmall,
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/* ---- One meeting / class ------------------------------------------------------------------- */

class _SessionCard extends StatelessWidget {
  const _SessionCard({
    required this.session,
    required this.terms,
    required this.ending,
    required this.onOpen,
    required this.onEnd,
    required this.onCancel,
    required this.onReport,
  });

  final LiveSessionDto session;
  final Terms terms;
  final bool ending;
  final VoidCallback onOpen;
  final VoidCallback onEnd;
  final VoidCallback onCancel;
  final VoidCallback onReport;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final s = session;
    final live = s.isLive;
    final badge = liveStatusBadge(context, s);
    final who = liveWho(context, s);
    final muted = theme.textTheme.bodySmall;
    final accent = live ? ClassDeskColors.rose : theme.colorScheme.primary;

    final actions = <Widget>[
      if (s.canManage && (live || s.status == LiveStatus.ended))
        TextButton.icon(
          onPressed: onReport,
          icon: const Icon(Icons.checklist_rounded, size: 18),
          label: Text(context.tr('Who joined')),
        ),
      if (s.canManage && s.status == LiveStatus.scheduled && !s.isMissed)
        OutlinedButton.icon(
          onPressed: onCancel,
          icon: const Icon(Icons.cancel_outlined, size: 18),
          label: Text(context.tr('Cancel::booking')),
        ),
      if (s.canManage && live)
        OutlinedButton.icon(
          onPressed: ending ? null : onEnd,
          style: OutlinedButton.styleFrom(foregroundColor: ClassDeskColors.rose),
          icon: ending
              ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
              : const Icon(Icons.call_end_rounded, size: 18),
          label: Text(context.tr('End for everyone')),
        ),
      if (s.canStart && !live)
        FilledButton.icon(
          onPressed: onOpen,
          icon: const Icon(Icons.podcasts_rounded, size: 18),
          label: Text(s.status == LiveStatus.ended ? context.tr('Start again') : context.tr('Start')),
        ),
      if (live)
        FilledButton.icon(
          onPressed: onOpen,
          icon: const Icon(Icons.videocam_rounded, size: 18),
          label: Text(context.tr('Join')),
        ),
      if (s.status == LiveStatus.scheduled && !s.canStart && !s.isMissed)
        OutlinedButton.icon(
          onPressed: null,
          icon: const Icon(Icons.schedule_rounded, size: 18),
          label: Text(context.tr('Starts {time}', {'time': liveClock(s.scheduledStartUtc)})),
        ),
    ];

    return SurfaceCard(
      padding: const EdgeInsets.all(14),
      borderColor: live ? ClassDeskColors.rose.withValues(alpha: 0.35) : null,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 40,
                height: 40,
                decoration: BoxDecoration(color: accent.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(12)),
                child: Icon(s.isMeeting ? Icons.handshake_outlined : Icons.videocam_outlined, color: accent, size: 20),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(liveSessionTitle(context, s), style: theme.textTheme.titleMedium),
                    const SizedBox(height: 6),
                    Wrap(
                      spacing: 6,
                      runSpacing: 6,
                      children: [
                        StatusPill(label: badge.label, color: badge.color, pulse: badge.live, dot: !badge.live),
                        if (s.attendanceFilled) StatusPill(label: context.tr('Attendance filled in'), color: ClassDeskColors.emerald),
                      ],
                    ),
                    const SizedBox(height: 8),
                    Row(
                      children: [
                        Icon(Icons.schedule_rounded, size: 14, color: muted?.color),
                        const SizedBox(width: 4),
                        Expanded(
                          child: Text(
                            '${liveWhen(context, s.scheduledStartUtc, s.scheduledEndUtc)} · ${liveMinutes(context, s.durationMinutes)}',
                            style: theme.textTheme.bodySmall?.copyWith(
                              fontWeight: FontWeight.w600,
                              fontFeatures: const [FontFeature.tabularFigures()],
                            ),
                          ),
                        ),
                      ],
                    ),
                    if (who.isNotEmpty) ...[
                      const SizedBox(height: 4),
                      Text(who, style: muted),
                    ],
                    if (s.agenda != null) ...[
                      const SizedBox(height: 6),
                      Text(s.agenda!, maxLines: 2, overflow: TextOverflow.ellipsis, style: theme.textTheme.bodyMedium),
                    ],
                    if (s.status == LiveStatus.cancelled && s.cancelReason != null) ...[
                      const SizedBox(height: 4),
                      Text(context.tr('Reason: {reason}', {'reason': s.cancelReason}), style: muted),
                    ],
                    if ((live || s.status == LiveStatus.ended) && s.canManage) ...[
                      const SizedBox(height: 4),
                      Text(
                        s.isMeeting
                            ? s.joinedCount == 0
                                ? context.tr('No parent joined')
                                : context.tr('Parent joined')
                            : s.joinedCount == 1
                                ? context.tr('1 student joined')
                                : context.tr('{n} students joined', {'n': s.joinedCount}),
                        style: muted,
                      ),
                    ],
                    if (s.status == LiveStatus.scheduled && !s.canManage && !s.isMissed) ...[
                      const SizedBox(height: 4),
                      Text(
                        s.isMeeting
                            ? context.tr('The Join button turns on when the meeting starts.')
                            : context.tr('The Join button turns on when the {teacher} starts the class.', {'teacher': terms.teacher}),
                        style: muted,
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
          if (actions.isNotEmpty) ...[
            const SizedBox(height: 12),
            Wrap(alignment: WrapAlignment.end, spacing: 8, runSpacing: 8, children: actions),
          ],
        ],
      ),
    );
  }
}

/* ---- Teacher: today's timetable periods ---------------------------------------------------- */

class _TodayPeriods extends StatelessWidget {
  const _TodayPeriods({required this.periods, required this.busyId, required this.onUse, required this.onOpen});

  final List<LivePeriodDto> periods;
  final String? busyId;

  /// Start now (`later` false) or book for the period's time.
  final void Function(LivePeriodDto period, bool later) onUse;
  final ValueChanged<String> onOpen;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final now = DateTime.now();
    return SurfaceCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 14, 16, 10),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(context.tr('Your periods today'), style: theme.textTheme.titleSmall),
                const SizedBox(height: 2),
                Text(context.tr('Teach a period online: go live when it starts, or book a later one now.'), style: theme.textTheme.bodySmall),
              ],
            ),
          ),
          for (final p in periods) ...[
            Divider(height: 1, color: theme.dividerColor),
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 10, 12, 10),
              child: Row(
                children: [
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(p.subjectName, style: theme.textTheme.titleSmall),
                        const SizedBox(height: 2),
                        Text(
                          '${p.classRoomName} ${p.sectionName} · ${context.tr('Period {n}', {'n': p.periodNumber})} · '
                          '${liveTimeOfDay(p.startTime)} – ${liveTimeOfDay(p.endTime)}',
                          style: theme.textTheme.bodySmall,
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(width: 8),
                  _periodAction(context, p, now),
                ],
              ),
            ),
          ],
        ],
      ),
    );
  }

  Widget _periodAction(BuildContext context, LivePeriodDto p, DateTime now) {
    final opens = liveTodayAt(p.startTime, now).subtract(liveEarlyStart);
    final over = !now.isBefore(liveTodayAt(p.endTime, now));
    final canStartNow = !now.isBefore(opens) && !over;
    final small = ButtonStyle(visualDensity: VisualDensity.compact, padding: WidgetStateProperty.all(const EdgeInsets.symmetric(horizontal: 12)));

    if (p.isCancelled) return StatusPill(label: context.tr('Cancelled'), color: ClassDeskColors.ink500);
    final id = p.liveSessionId;
    if (id != null && p.liveSessionStatus == LiveStatus.live) {
      return FilledButton.icon(
        style: small,
        onPressed: () => onOpen(id),
        icon: const Icon(Icons.videocam_rounded, size: 16),
        label: Text(context.tr('Join')),
      );
    }
    if (id != null && p.liveSessionStatus == LiveStatus.scheduled) {
      return canStartNow
          ? FilledButton.icon(
              style: small,
              onPressed: () => onOpen(id),
              icon: const Icon(Icons.podcasts_rounded, size: 16),
              label: Text(context.tr('Start')),
            )
          : StatusPill(label: context.tr('Booked'), color: ClassDeskColors.indigoLight, dot: true);
    }
    if (id != null && p.liveSessionStatus == LiveStatus.ended) {
      return StatusPill(label: context.tr('Taught online'), color: ClassDeskColors.emerald, dot: true);
    }
    if (over) return Text(context.tr('Period over'), style: Theme.of(context).textTheme.bodySmall);
    final busy = busyId == p.timetableSlotId;
    return FilledButton.tonalIcon(
      style: small,
      onPressed: busyId != null ? null : () => onUse(p, !canStartNow),
      icon: busy
          ? const SizedBox(width: 14, height: 14, child: CircularProgressIndicator(strokeWidth: 2))
          : Icon(canStartNow ? Icons.podcasts_rounded : Icons.event_available_rounded, size: 16),
      label: Text(canStartNow ? context.tr('Go live') : context.tr('Book for {time}', {'time': liveTimeOfDay(p.startTime)})),
    );
  }
}
