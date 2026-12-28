// Data for the video screens: the meetings / online classes lists, one call's details, who joined,
// the teacher's class choices, and the actions (join, start, end, cancel, mute, remove, book).
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models/live_models.dart';
import '../../core/network/api_client.dart';
import '../auth/auth_controller.dart';

/// Which list: meetings or classes, upcoming (including live now) or past.
typedef LiveListKey = ({LiveKind kind, bool upcoming});

/// One meeting or class.
typedef LiveSessionKey = ({LiveKind kind, String id});

List<T> _list<T>(dynamic json, T Function(Map<String, dynamic>) parse) =>
    (json as List<dynamic>? ?? const []).map((e) => parse(e as Map<String, dynamic>)).toList();

LiveSessionDto _session(dynamic json) => LiveSessionDto.fromJson(json as Map<String, dynamic>);

final liveSessionsProvider = FutureProvider.autoDispose.family<List<LiveSessionDto>, LiveListKey>((ref, key) {
  return ref.watch(apiClientProvider).getData(
        key.kind.apiBase,
        queryParameters: {'scope': key.upcoming ? 'upcoming' : 'past'},
        parser: (json) => _list(json, LiveSessionDto.fromJson),
      );
});

final liveSessionProvider = FutureProvider.autoDispose.family<LiveSessionDto, LiveSessionKey>((ref, key) {
  return ref.watch(apiClientProvider).getData('${key.kind.apiBase}/${key.id}', parser: _session);
});

/// Who was invited and who joined (the host, the class's teacher and admins only).
final liveReportProvider = FutureProvider.autoDispose.family<LiveReportDto, LiveSessionKey>((ref, key) {
  return ref.watch(apiClientProvider).getData(
        '${key.kind.apiBase}/${key.id}/attendees',
        parser: (json) => LiveReportDto.fromJson(json as Map<String, dynamic>),
      );
});

/// Whether ClassDesk support has connected the video service (calls can be booked before that).
final liveVideoReadyProvider = FutureProvider.autoDispose<bool>((ref) {
  return ref.watch(apiClientProvider).getData(
        '/video/status',
        parser: (json) => json is! Map<String, dynamic> || json['configured'] != false,
      );
});

/// The sections and subjects a teacher can hold online classes for, and their periods today.
final liveClassOptionsProvider = FutureProvider.autoDispose<LiveClassOptionsDto>((ref) {
  return ref.watch(apiClientProvider).getData(
        '/online-classes/options',
        parser: (json) => LiveClassOptionsDto.fromJson(json as Map<String, dynamic>),
      );
});

/// Students a teacher can book a parent meeting about (search by name or admission number).
final meetingStudentsProvider = FutureProvider.autoDispose.family<List<MeetingStudentDto>, String>((ref, search) {
  return ref.watch(apiClientProvider).getData(
        '/meetings/students',
        queryParameters: {if (search.isNotEmpty) 'search': search},
        parser: (json) => _list(json, MeetingStudentDto.fromJson),
      );
});

final liveApiProvider = Provider<LiveApi>((ref) => LiveApi(ref.watch(apiClientProvider)));

/// The video actions. Each throws [ApiException] with the server's reason when refused.
class LiveApi {
  const LiveApi(this._api);

  final ApiClient _api;

  /// A pass into the call. For the host, the first join also starts it.
  Future<LiveJoinDto> join(LiveKind kind, String id) => _api.postData(
        '${kind.apiBase}/$id/join',
        parser: (json) => LiveJoinDto.fromJson(json as Map<String, dynamic>),
      );

  /// Ends the call for everyone (and fills in attendance when the class asked for it).
  Future<LiveSessionDto> end(LiveKind kind, String id) => _api.postData('${kind.apiBase}/$id/end', parser: _session);

  Future<LiveSessionDto> cancel(LiveKind kind, String id, {String? reason}) =>
      _api.postData('${kind.apiBase}/$id/cancel', data: {'reason': reason}, parser: _session);

  /// Turns off one person's microphone, or everyone else's when [userId] is null.
  /// Returns how many microphones were turned off.
  Future<int> mute(LiveKind kind, String id, {String? userId}) => _api.postData(
        '${kind.apiBase}/$id/mute',
        data: {'userId': userId},
        parser: (json) => json is Map<String, dynamic> && json['muted'] is num ? (json['muted'] as num).toInt() : 0,
      );

  /// Takes someone out of the call; they can't join it again.
  Future<void> remove(LiveKind kind, String id, String userId) =>
      _api.postData('${kind.apiBase}/$id/participants/$userId/remove', parser: (_) => null);

  Future<LiveSessionDto> bookMeeting({
    required String studentId,
    required DateTime startsAt,
    required int durationMinutes,
    String? title,
    String? agenda,
  }) =>
      _api.postData(
        '/meetings',
        data: {
          'studentId': studentId,
          'startsAtUtc': startsAt.toUtc().toIso8601String(),
          'durationMinutes': durationMinutes,
          'title': title,
          'agenda': agenda,
        },
        parser: _session,
      );

  /// A class for a timetable period ([timetableSlotId]) or for a section and subject. Without
  /// [startsAt] it starts now.
  Future<LiveSessionDto> bookClass({
    String? timetableSlotId,
    String? sectionId,
    String? subjectId,
    DateTime? startsAt,
    int? durationMinutes,
    String? title,
    String? agenda,
    required bool autoAttendance,
  }) =>
      _api.postData(
        '/online-classes',
        data: {
          'timetableSlotId': timetableSlotId,
          'sectionId': sectionId,
          'subjectId': subjectId,
          'startsAtUtc': startsAt?.toUtc().toIso8601String(),
          'durationMinutes': durationMinutes,
          'title': title,
          'agenda': agenda,
          'autoAttendance': autoAttendance,
        },
        parser: _session,
      );
}
