// Words and times shown on the video screens, matching the website (admin-web/src/features/live/liveTypes.ts).
// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// ignore: deprecated_member_use
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/live_models.dart';
import '../../core/network/api_client.dart';

/// The host may start this many minutes before the booked time (the server's rule).
const liveEarlyStart = Duration(minutes: 15);

/// The screen and menu name.
String liveKindName(BuildContext context, LiveKind kind) =>
    kind == LiveKind.parentMeeting ? context.tr('Parent–teacher meetings') : context.tr('Online classes');

/// What the host typed, or e.g. "Mathematics online class" / "Meeting about Aarav Desai".
String liveSessionTitle(BuildContext context, LiveSessionDto s) {
  if (s.title.trim().isNotEmpty) return s.title;
  if (!s.isMeeting) {
    return s.subjectName != null
        ? context.tr('{subject} online class', {'subject': s.subjectName})
        : context.tr('Online class');
  }
  return s.studentName != null
      ? context.tr('Meeting about {student}', {'student': s.studentName})
      : context.tr('Parent–teacher meeting');
}

/// "9 A · Priya Sharma" for a class; "About Aarav Desai · with Priya Sharma" for a meeting.
String liveWho(BuildContext context, LiveSessionDto s) {
  if (!s.isMeeting) {
    final section = s.classRoomName == null ? null : '${s.classRoomName} ${s.sectionName ?? ''}'.trim();
    return [section, s.teacherName ?? s.hostName].whereType<String>().where((x) => x.isNotEmpty).join(' · ');
  }
  return [
    if (s.studentName != null) context.tr('About {student}', {'student': s.studentName}),
    context.tr('with {name}', {'name': s.hostName}),
  ].join(' · ');
}

class LiveBadge {
  const LiveBadge(this.label, this.color, {this.live = false});

  final String label;
  final Color color;
  final bool live;
}

LiveBadge liveStatusBadge(BuildContext context, LiveSessionDto s) => switch (s.status) {
      LiveStatus.live => LiveBadge(context.tr('Live now'), ClassDeskColors.rose, live: true),
      LiveStatus.cancelled => LiveBadge(context.tr('Cancelled'), ClassDeskColors.ink500),
      LiveStatus.ended => LiveBadge(context.tr('Ended::call'), ClassDeskColors.ink500),
      LiveStatus.scheduled when s.isMissed => LiveBadge(context.tr('Not held'), ClassDeskColors.amber),
      LiveStatus.scheduled => LiveBadge(context.tr('Booked'), ClassDeskColors.indigoLight),
    };

/// "TEACHER" → "Teacher" (or "Faculty") for the people in a call.
String liveRoleLabel(BuildContext context, String? role, Terms t) => switch (role) {
      'HOST' => context.tr('Host'),
      'TEACHER' => t.Teacher,
      'ADMIN' => context.tr('Admin'),
      'STUDENT' => context.tr('Student'),
      'PARENT' => context.tr('Parent'),
      _ => '',
    };

String liveAttendanceLabel(BuildContext context, String mark) => switch (mark) {
      'Present' => context.tr('Present'),
      'Absent' => context.tr('Absent'),
      'Late' => context.tr('Late'),
      'Leave' => context.tr('Leave'),
      _ => mark,
    };

Color liveAttendanceColor(String mark) => switch (mark) {
      'Present' => ClassDeskColors.emerald,
      'Late' => ClassDeskColors.amber,
      'Absent' => ClassDeskColors.rose,
      _ => ClassDeskColors.indigoLight,
    };

/// "5:30 PM" on this phone's clock.
String liveClock(DateTime utc) => DateFormat('h:mm a').format(utc.toLocal());

/// Today at a timetable time ("09:20:00"), on this phone's clock.
DateTime liveTodayAt(String hhmmss, [DateTime? now]) {
  final parts = hhmmss.split(':');
  final day = now ?? DateTime.now();
  return DateTime(day.year, day.month, day.day, int.tryParse(parts.first) ?? 0, parts.length > 1 ? int.tryParse(parts[1]) ?? 0 : 0);
}

/// "09:20:00" (timetable time) → "9:20 AM".
String liveTimeOfDay(String hhmmss) => DateFormat('h:mm a').format(liveTodayAt(hhmmss));

/// "Today · 5:30 PM – 6:00 PM", "Tomorrow · …", "Sat, 3 Jan · …".
String liveWhen(BuildContext context, DateTime startUtc, DateTime endUtc) {
  final start = startUtc.toLocal();
  final now = DateTime.now();
  final days = DateTime(start.year, start.month, start.day).difference(DateTime(now.year, now.month, now.day)).inDays;
  final day = switch (days) {
    0 => context.tr('Today'),
    1 => context.tr('Tomorrow'),
    _ => DateFormat('EEE, d MMM').format(start),
  };
  return '$day · ${liveClock(startUtc)} – ${liveClock(endUtc)}';
}

/// "45 min"
String liveMinutes(BuildContext context, int n) => context.tr('{n} min', {'n': n});

/// A server or connection error in the app's language (video messages name teachers and
/// sections the way this institute does).
String liveErrorText(BuildContext context, WidgetRef ref, Object error) {
  final t = ref.read(termsProvider);
  final message = error is ApiException ? error.message : '$error';
  return trServerIn(Localizations.localeOf(context).languageCode, message, institute: t.institute, terms: t);
}

void showLiveSnack(BuildContext context, String message, {bool error = false}) {
  final messenger = ScaffoldMessenger.maybeOf(context);
  if (messenger == null) return;
  messenger
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(
      content: Text(message),
      backgroundColor: error ? ClassDeskColors.rose : null,
    ));
}
