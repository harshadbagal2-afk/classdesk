// Live video: parent–teacher meetings and online classes (server: /meetings and /online-classes).
// The call itself runs on the video service (LiveKit); ClassDesk decides who may join and hands out
// join passes. Field names match the server's JSON, like admin-web/src/features/live/liveTypes.ts.
import 'dart:convert';

enum LiveKind {
  parentMeeting('ParentMeeting', '/meetings'),
  onlineClass('OnlineClass', '/online-classes');

  const LiveKind(this.code, this.apiBase);

  /// The server's name for it.
  final String code;

  /// Where its requests go.
  final String apiBase;

  static LiveKind fromCode(Object? code) => code == 'ParentMeeting' ? parentMeeting : onlineClass;
}

enum LiveStatus {
  scheduled,
  live,
  ended,
  cancelled;

  static LiveStatus fromCode(Object? code) => switch (code) {
        'Live' => live,
        'Ended' => ended,
        'Cancelled' => cancelled,
        _ => scheduled,
      };
}

/// Server times are UTC and end in "Z"; a time without a zone is read as UTC too.
DateTime parseUtc(String value) {
  final hasZone = RegExp(r'(Z|[+-]\d\d:?\d\d)$', caseSensitive: false).hasMatch(value);
  return DateTime.parse(hasZone ? value : '${value}Z').toUtc();
}

DateTime? _utcOrNull(Object? value) => value is String && value.isNotEmpty ? parseUtc(value) : null;

/// Text the server may leave out or send empty.
String? _text(Object? value) => value is String && value.trim().isNotEmpty ? value : null;

int _int(Object? value) => value is num ? value.toInt() : 0;

class LiveSessionDto {
  const LiveSessionDto({
    required this.id,
    required this.kind,
    required this.status,
    required this.title,
    required this.scheduledStartUtc,
    required this.scheduledEndUtc,
    required this.durationMinutes,
    required this.hostName,
    this.agenda,
    this.startedAtUtc,
    this.endedAtUtc,
    this.teacherName,
    this.studentId,
    this.studentName,
    this.sectionId,
    this.classRoomName,
    this.sectionName,
    this.subjectId,
    this.subjectName,
    this.timetableSlotId,
    this.autoAttendance = false,
    this.attendanceFilled = false,
    this.cancelReason,
    this.isMissed = false,
    this.canStart = false,
    this.canJoin = false,
    this.canManage = false,
    this.joinedCount = 0,
  });

  final String id;
  final LiveKind kind;
  final LiveStatus status;

  /// What the host typed; empty when left blank (the screens then name it by subject or student).
  final String title;
  final String? agenda;
  final DateTime scheduledStartUtc;
  final DateTime scheduledEndUtc;
  final int durationMinutes;
  final DateTime? startedAtUtc;
  final DateTime? endedAtUtc;
  final String hostName;
  final String? teacherName;
  final String? studentId;
  final String? studentName;
  final String? sectionId;
  final String? classRoomName;
  final String? sectionName;
  final String? subjectId;
  final String? subjectName;
  final String? timetableSlotId;
  final bool autoAttendance;
  final bool attendanceFilled;
  final String? cancelReason;

  /// Booked, but the time passed without it starting.
  final bool isMissed;
  final bool canStart;
  final bool canJoin;

  /// The person runs it: its host, its teacher or an admin.
  final bool canManage;
  final int joinedCount;

  bool get isMeeting => kind == LiveKind.parentMeeting;
  bool get isLive => status == LiveStatus.live;

  /// Nothing more can happen in it: cancelled, finished for good, or its booked time passed.
  bool get isClosed => status == LiveStatus.cancelled || (status == LiveStatus.ended && !canStart) || isMissed;

  /// Booked, but not open yet (the host can start it a few minutes early).
  bool get isWaiting => status == LiveStatus.scheduled && !canStart;

  factory LiveSessionDto.fromJson(Map<String, dynamic> json) => LiveSessionDto(
        id: json['id'] as String,
        kind: LiveKind.fromCode(json['kind']),
        status: LiveStatus.fromCode(json['status']),
        title: json['title'] as String? ?? '',
        agenda: _text(json['agenda']),
        scheduledStartUtc: parseUtc(json['scheduledStartUtc'] as String),
        scheduledEndUtc: parseUtc(json['scheduledEndUtc'] as String),
        durationMinutes: _int(json['durationMinutes']),
        startedAtUtc: _utcOrNull(json['startedAtUtc']),
        endedAtUtc: _utcOrNull(json['endedAtUtc']),
        hostName: json['hostName'] as String? ?? '',
        teacherName: _text(json['teacherName']),
        studentId: _text(json['studentId']),
        studentName: _text(json['studentName']),
        sectionId: _text(json['sectionId']),
        classRoomName: _text(json['classRoomName']),
        sectionName: _text(json['sectionName']),
        subjectId: _text(json['subjectId']),
        subjectName: _text(json['subjectName']),
        timetableSlotId: _text(json['timetableSlotId']),
        autoAttendance: json['autoAttendance'] == true,
        attendanceFilled: json['attendanceFilled'] == true,
        cancelReason: _text(json['cancelReason']),
        isMissed: json['isMissed'] == true,
        canStart: json['canStart'] == true,
        canJoin: json['canJoin'] == true,
        canManage: json['canManage'] == true,
        joinedCount: _int(json['joinedCount']),
      );
}

/// What the server hands out on "join": where the call is and the pass to get in.
class LiveJoinDto {
  const LiveJoinDto({
    required this.sessionId,
    required this.kind,
    required this.title,
    required this.serverUrl,
    required this.token,
    required this.identity,
    required this.displayName,
    required this.canModerate,
    required this.scheduledEndUtc,
  });

  final String sessionId;
  final LiveKind kind;
  final String title;
  final String serverUrl;
  final String token;
  final String identity;
  final String displayName;
  final bool canModerate;
  final DateTime scheduledEndUtc;

  factory LiveJoinDto.fromJson(Map<String, dynamic> json) => LiveJoinDto(
        sessionId: json['sessionId'] as String,
        kind: LiveKind.fromCode(json['kind']),
        title: json['title'] as String? ?? '',
        serverUrl: json['serverUrl'] as String,
        token: json['token'] as String,
        identity: json['identity'] as String? ?? '',
        displayName: json['displayName'] as String? ?? '',
        canModerate: json['canModerate'] == true,
        scheduledEndUtc: parseUtc(json['scheduledEndUtc'] as String),
      );
}

/// One invited person in "Who joined".
class LiveAttendeeDto {
  const LiveAttendeeDto({
    required this.name,
    required this.roleCode,
    this.userId,
    this.studentId,
    this.rollNumber,
    this.joined = false,
    this.firstJoinedAtUtc,
    this.lastLeftAtUtc,
    this.minutesAttended = 0,
    this.isOnline = false,
    this.removed = false,
    this.attendance,
  });

  final String? userId;
  final String? studentId;
  final String name;

  /// HOST, TEACHER, ADMIN, STUDENT or PARENT.
  final String roleCode;
  final String? rollNumber;
  final bool joined;
  final DateTime? firstJoinedAtUtc;
  final DateTime? lastLeftAtUtc;
  final int minutesAttended;
  final bool isOnline;
  final bool removed;

  /// Present, Absent, Late or Leave — once attendance is filled in.
  final String? attendance;

  bool get isInvited => roleCode == 'STUDENT' || roleCode == 'PARENT';

  factory LiveAttendeeDto.fromJson(Map<String, dynamic> json) => LiveAttendeeDto(
        userId: _text(json['userId']),
        studentId: _text(json['studentId']),
        name: json['name'] as String? ?? '',
        roleCode: json['roleCode'] as String? ?? '',
        rollNumber: _text(json['rollNumber']),
        joined: json['joined'] == true,
        firstJoinedAtUtc: _utcOrNull(json['firstJoinedAtUtc']),
        lastLeftAtUtc: _utcOrNull(json['lastLeftAtUtc']),
        minutesAttended: _int(json['minutesAttended']),
        isOnline: json['isOnline'] == true,
        removed: json['removed'] == true,
        attendance: _text(json['attendance']),
      );
}

class LiveReportDto {
  const LiveReportDto({required this.session, required this.timesAreExact, required this.attendees});

  final LiveSessionDto session;

  /// The video service reported joins and leaves, so times and minutes are exact.
  final bool timesAreExact;
  final List<LiveAttendeeDto> attendees;

  factory LiveReportDto.fromJson(Map<String, dynamic> json) => LiveReportDto(
        session: LiveSessionDto.fromJson(json['session'] as Map<String, dynamic>),
        timesAreExact: json['timesAreExact'] == true,
        attendees: (json['attendees'] as List<dynamic>? ?? const [])
            .map((e) => LiveAttendeeDto.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

/// A student a teacher can book a parent meeting about.
class MeetingStudentDto {
  const MeetingStudentDto({
    required this.studentId,
    required this.fullName,
    required this.admissionNumber,
    required this.classRoomName,
    required this.sectionName,
    required this.rollNumber,
    required this.parentCount,
  });

  final String studentId;
  final String fullName;
  final String admissionNumber;
  final String classRoomName;
  final String sectionName;
  final String rollNumber;
  final int parentCount;

  factory MeetingStudentDto.fromJson(Map<String, dynamic> json) => MeetingStudentDto(
        studentId: json['studentId'] as String,
        fullName: json['fullName'] as String? ?? '',
        admissionNumber: json['admissionNumber'] as String? ?? '',
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        rollNumber: json['rollNumber'] as String? ?? '',
        parentCount: _int(json['parentCount']),
      );
}

/// A section + subject the teacher can hold an online class for.
class LiveClassTargetDto {
  const LiveClassTargetDto({
    required this.sectionId,
    required this.classRoomName,
    required this.sectionName,
    required this.subjectId,
    required this.subjectName,
    required this.studentCount,
  });

  final String sectionId;
  final String classRoomName;
  final String sectionName;
  final String subjectId;
  final String subjectName;
  final int studentCount;

  String get key => '$sectionId|$subjectId';

  factory LiveClassTargetDto.fromJson(Map<String, dynamic> json) => LiveClassTargetDto(
        sectionId: json['sectionId'] as String,
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        subjectId: json['subjectId'] as String,
        subjectName: json['subjectName'] as String? ?? '',
        studentCount: _int(json['studentCount']),
      );
}

/// One of the teacher's timetable periods today.
class LivePeriodDto {
  const LivePeriodDto({
    required this.timetableSlotId,
    required this.sectionId,
    required this.classRoomName,
    required this.sectionName,
    required this.subjectId,
    required this.subjectName,
    required this.periodNumber,
    required this.startTime,
    required this.endTime,
    this.isCancelled = false,
    this.liveSessionId,
    this.liveSessionStatus,
  });

  final String timetableSlotId;
  final String sectionId;
  final String classRoomName;
  final String sectionName;
  final String subjectId;
  final String subjectName;
  final int periodNumber;

  /// "09:20:00" on the institute's clock.
  final String startTime;
  final String endTime;
  final bool isCancelled;

  /// The online class already made for this period today, if any.
  final String? liveSessionId;
  final LiveStatus? liveSessionStatus;

  factory LivePeriodDto.fromJson(Map<String, dynamic> json) => LivePeriodDto(
        timetableSlotId: json['timetableSlotId'] as String,
        sectionId: json['sectionId'] as String,
        classRoomName: json['classRoomName'] as String? ?? '',
        sectionName: json['sectionName'] as String? ?? '',
        subjectId: json['subjectId'] as String,
        subjectName: json['subjectName'] as String? ?? '',
        periodNumber: _int(json['periodNumber']),
        startTime: json['startTime'] as String? ?? '00:00:00',
        endTime: json['endTime'] as String? ?? '00:00:00',
        isCancelled: json['isCancelled'] == true,
        liveSessionId: _text(json['liveSessionId']),
        liveSessionStatus: json['liveSessionStatus'] == null ? null : LiveStatus.fromCode(json['liveSessionStatus']),
      );
}

class LiveClassOptionsDto {
  const LiveClassOptionsDto({required this.targets, required this.todayPeriods, required this.attendanceOn});

  final List<LiveClassTargetDto> targets;
  final List<LivePeriodDto> todayPeriods;

  /// The attendance feature is on, so a class can fill it in when it ends.
  final bool attendanceOn;

  factory LiveClassOptionsDto.fromJson(Map<String, dynamic> json) => LiveClassOptionsDto(
        targets: (json['targets'] as List<dynamic>? ?? const [])
            .map((e) => LiveClassTargetDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        todayPeriods: (json['todayPeriods'] as List<dynamic>? ?? const [])
            .map((e) => LivePeriodDto.fromJson(e as Map<String, dynamic>))
            .toList(),
        attendanceOn: json['attendanceOn'] == true,
      );
}

/// The role the server put in a person's call details.
class LiveParticipantInfo {
  const LiveParticipantInfo({this.role, this.moderator = false});

  /// HOST, TEACHER, ADMIN, STUDENT or PARENT.
  final String? role;

  /// Runs the call (host, the class's teacher or an admin).
  final bool moderator;

  static LiveParticipantInfo parse(String? metadata) {
    if (metadata == null || metadata.isEmpty) return const LiveParticipantInfo();
    try {
      final json = jsonDecode(metadata);
      if (json is Map<String, dynamic>) {
        final role = json['role'];
        return LiveParticipantInfo(role: role is String ? role : null, moderator: json['moderator'] == true);
      }
    } on FormatException {
      // Not ours; treat as a plain participant.
    }
    return const LiveParticipantInfo();
  }
}

/// "a1b2…" (32 hex, a person's call identity) → "a1b2c3d4-…" (the user id the server expects).
String liveUserIdOf(String identity) {
  if (!RegExp(r'^[0-9a-fA-F]{32}$').hasMatch(identity)) return identity;
  return '${identity.substring(0, 8)}-${identity.substring(8, 12)}-${identity.substring(12, 16)}-'
      '${identity.substring(16, 20)}-${identity.substring(20)}';
}

/// The video server's address as this phone can reach it. During development the server often
/// says "localhost", which on a phone or emulator means the phone itself — so the API's own host
/// is used instead (10.0.2.2 on the Android emulator, the computer's network address on a phone).
String liveServerUrlForDevice(String serverUrl, String apiBaseUrl) {
  final video = Uri.tryParse(serverUrl);
  final api = Uri.tryParse(apiBaseUrl);
  const local = {'localhost', '127.0.0.1', '::1'};
  if (video == null || api == null || api.host.isEmpty) return serverUrl;
  if (!local.contains(video.host) || local.contains(api.host)) return serverUrl;
  return video.replace(host: api.host).toString();
}

/// Chat topic shared with the website (LiveKit's chat components use it).
const liveChatTopic = 'lk.chat';

/// Older chat format still sent alongside: `{"id", "timestamp", "message", "ignoreLegacy"}`.
const liveLegacyChatTopic = 'lk-chat-topic';

/// A chat message in the older format, or null when it isn't one — or when the sender also sent it
/// the newer way (`ignoreLegacy`), so it isn't shown twice. Other people's apps send this, so
/// anything unexpected is skipped rather than trusted.
({String id, int timestamp, String message})? decodeLegacyChat(List<int> data) {
  final Object? json;
  try {
    json = jsonDecode(utf8.decode(data));
  } on FormatException {
    return null;
  }
  if (json is! Map<String, dynamic> || json['ignoreLegacy'] == true) return null;
  final message = json['message'];
  if (message is! String || message.isEmpty) return null;
  final id = json['id'];
  final timestamp = json['timestamp'];
  return (
    id: id is String ? id : '',
    timestamp: timestamp is num ? timestamp.toInt() : DateTime.now().millisecondsSinceEpoch,
    message: message,
  );
}
