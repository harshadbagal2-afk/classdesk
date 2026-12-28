// "Who joined": everyone invited to a meeting or class, when they joined, and their attendance.
// For the host, the class's teacher and admins.
import 'dart:async';

// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// ignore: deprecated_member_use
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/live_models.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import 'live_labels.dart';
import 'live_providers.dart';

Future<void> showLiveReportSheet(BuildContext context, LiveSessionDto session) => showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      useSafeArea: true,
      builder: (_) => _ReportSheet(session: session),
    );

class _ReportSheet extends ConsumerStatefulWidget {
  const _ReportSheet({required this.session});

  final LiveSessionDto session;

  @override
  ConsumerState<_ReportSheet> createState() => _ReportSheetState();
}

class _ReportSheetState extends ConsumerState<_ReportSheet> {
  Timer? _poll;

  LiveSessionKey get _key => (kind: widget.session.kind, id: widget.session.id);

  @override
  void initState() {
    super.initState();
    // While the call runs, people come and go.
    if (widget.session.isLive) {
      _poll = Timer.periodic(const Duration(seconds: 10), (_) => ref.invalidate(liveReportProvider(_key)));
    }
  }

  @override
  void dispose() {
    _poll?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final t = ref.watch(termsProvider);
    final async = ref.watch(liveReportProvider(_key));

    return DraggableScrollableSheet(
      expand: false,
      initialChildSize: 0.75,
      minChildSize: 0.4,
      maxChildSize: 0.95,
      builder: (context, controller) => async.when(
        // A failed refresh keeps the list that's already showing.
        skipError: true,
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => ErrorStateView(
          message: liveErrorText(context, ref, e),
          onRetry: () => ref.invalidate(liveReportProvider(_key)),
        ),
        data: (report) {
          final invited = report.attendees.where((a) => a.isInvited).toList();
          final joined = invited.where((a) => a.joined).length;
          return ListView(
            controller: controller,
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 24),
            children: [
              Text(context.tr('Who joined'), style: theme.textTheme.titleLarge),
              const SizedBox(height: 2),
              Text(liveSessionTitle(context, report.session), style: theme.textTheme.bodySmall),
              const SizedBox(height: 12),
              Text(
                [
                  context.tr('{joined} of {total} joined', {'joined': joined, 'total': invited.length}),
                  if (report.session.attendanceFilled) context.tr('Attendance filled in'),
                ].join(' · '),
                style: theme.textTheme.bodyMedium?.copyWith(fontWeight: FontWeight.w600),
              ),
              if (!report.timesAreExact) ...[
                const SizedBox(height: 4),
                Text(
                  context.tr('Joining times show when people pressed Join; minutes aren’t available.'),
                  style: theme.textTheme.bodySmall,
                ),
              ],
              const SizedBox(height: 8),
              for (final a in report.attendees) ...[
                Divider(height: 1, color: theme.dividerColor),
                _AttendeeRow(attendee: a, exact: report.timesAreExact, terms: t),
              ],
            ],
          );
        },
      ),
    );
  }
}

class _AttendeeRow extends StatelessWidget {
  const _AttendeeRow({required this.attendee, required this.exact, required this.terms});

  final LiveAttendeeDto attendee;
  final bool exact;
  final Terms terms;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final a = attendee;
    final details = [
      liveRoleLabel(context, a.roleCode, terms),
      if (a.joined && a.firstJoinedAtUtc != null) context.tr('joined {time}', {'time': liveClock(a.firstJoinedAtUtc!)}),
      if (a.joined && exact) liveMinutes(context, a.minutesAttended),
      if (a.removed) context.tr('removed by the host'),
    ].where((x) => x.isNotEmpty).join(' · ');

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 10),
      child: Row(
        children: [
          AvatarInitials(name: a.name, size: 36),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text.rich(
                  TextSpan(children: [
                    if (a.rollNumber != null)
                      TextSpan(
                        text: '${a.rollNumber}  ',
                        style: TextStyle(color: theme.textTheme.bodySmall?.color, fontFeatures: const [FontFeature.tabularFigures()]),
                      ),
                    TextSpan(text: a.name, style: const TextStyle(fontWeight: FontWeight.w600)),
                  ]),
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
                if (details.isNotEmpty) Text(details, style: theme.textTheme.bodySmall),
              ],
            ),
          ),
          const SizedBox(width: 8),
          Column(
            crossAxisAlignment: CrossAxisAlignment.end,
            children: [
              if (a.isOnline) StatusPill(label: context.tr('In the call'), color: ClassDeskColors.emerald, pulse: true),
              if (a.isOnline && (a.attendance != null || !a.joined)) const SizedBox(height: 4),
              if (a.attendance != null)
                StatusPill(label: liveAttendanceLabel(context, a.attendance!), color: liveAttendanceColor(a.attendance!))
              else if (!a.joined)
                StatusPill(label: context.tr('Didn’t join'), color: ClassDeskColors.ink500),
            ],
          ),
        ],
      ),
    );
  }
}
