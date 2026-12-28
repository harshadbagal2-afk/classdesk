// Video calls (parent–teacher meetings and online classes): the helpers, the server's messages in the
// institute's own words and in Hindi / Marathi, the list of calls, and the join screen. The call itself
// (camera, LiveKit) needs a real phone; these tests stop before anything native starts.
import 'dart:async';
import 'dart:convert';

import 'package:classdesk_mobile/app/i18n.dart';
import 'package:classdesk_mobile/app/terms.dart';
import 'package:classdesk_mobile/core/models/auth_models.dart';
import 'package:classdesk_mobile/core/models/live_models.dart';
import 'package:classdesk_mobile/core/network/api_client.dart';
import 'package:classdesk_mobile/core/storage/token_storage.dart';
import 'package:classdesk_mobile/features/auth/auth_controller.dart';
import 'package:classdesk_mobile/features/live/live_labels.dart';
import 'package:classdesk_mobile/features/live/live_room_screen.dart';
import 'package:classdesk_mobile/features/live/live_sessions_screen.dart';
import 'package:classdesk_mobile/l10n/registry.dart';
// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// ignore: deprecated_member_use
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

/* ---- Test setup ------------------------------------------------------------------------------ */

/// Nothing saved on this "phone" except, optionally, the app language.
class _Storage extends TokenStorage {
  _Storage([this.locale]);

  final String? locale;

  @override
  Future<String?> readAccessToken() async => null;
  @override
  Future<String?> readRefreshToken() async => null;
  @override
  Future<String?> readActiveRole() async => null;
  @override
  Future<String?> readSelectedChildId() async => null;
  @override
  Future<String?> readThemeMode() async => null;
  @override
  Future<String?> readLocale() async => locale;
}

/// A pretend ClassDesk server.
class _FakeApi extends ApiClient {
  _FakeApi(this.routes, this.posts) : super(tokenStorage: _Storage());

  /// GET "path" or "path?scope=…" → the server's answer. Tests change it to make the server answer
  /// differently next time.
  final Map<String, Object?> routes;

  /// POST path → the server's answer, or an [ApiException] when it refuses.
  final Map<String, Object?> posts;

  /// The POSTs made, in order.
  final posted = <String>[];

  static const _offline = ApiException(code: 'TEST_OFFLINE', message: 'Offline in tests');

  @override
  Future<T> getData<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    required T Function(dynamic json) parser,
  }) async {
    final scope = queryParameters?['scope'];
    final key = scope == null ? path : '$path?scope=$scope';
    if (!routes.containsKey(key)) throw _offline;
    return parser(routes[key]);
  }

  @override
  Future<T> postData<T>(String path, {Object? data, required T Function(dynamic json) parser}) async {
    posted.add(path);
    if (!posts.containsKey(path)) throw _offline;
    final reply = posts[path];
    if (reply is ApiException) throw reply;
    return parser(reply);
  }
}

class _SignedIn extends AuthController {
  _SignedIn(this._state);

  final AuthState _state;

  @override
  AuthState build() => _state;
}

/// A meeting or class as the server sends it (a Mathematics class for 9 A, or a meeting about Aarav).
Map<String, dynamic> _session(
  String id, {
  String kind = 'OnlineClass',
  String status = 'Scheduled',
  required DateTime start,
  int minutes = 40,
  String title = '',
  bool canStart = false,
  bool canJoin = false,
  bool canManage = false,
  bool attendanceFilled = false,
  int joinedCount = 0,
}) =>
    {
      'id': id,
      'kind': kind,
      'status': status,
      'title': title,
      'scheduledStartUtc': start.toUtc().toIso8601String(),
      'scheduledEndUtc': start.add(Duration(minutes: minutes)).toUtc().toIso8601String(),
      'durationMinutes': minutes,
      'hostName': 'Priya Sharma',
      if (kind == 'OnlineClass') ...{
        'teacherName': 'Priya Sharma',
        'sectionId': 'sec-9a',
        'classRoomName': '9',
        'sectionName': 'A',
        'subjectId': 'sub-maths',
        'subjectName': 'Mathematics',
        'autoAttendance': true,
      } else ...{
        'studentId': 'stu-1',
        'studentName': 'Aarav Desai',
      },
      'attendanceFilled': attendanceFilled,
      'isMissed': false,
      'canStart': canStart,
      'canJoin': canJoin,
      'canManage': canManage,
      'joinedCount': joinedCount,
    };

/// google_fonts finds every font "bundled", so tests never download fonts (same as the other tests).
void _bundleFonts() {
  const families = ['Manrope', 'Inter', 'InstrumentSerif', 'NotoSansDevanagari'];
  const weights = ['Thin', 'ExtraLight', 'Light', 'Regular', 'Medium', 'SemiBold', 'Bold', 'ExtraBold', 'Black'];
  final files = [
    for (final f in families)
      for (final w in weights) ...['fonts/$f-$w.ttf', 'fonts/$f-${w == 'Regular' ? '' : w}Italic.ttf'],
  ];
  TestWidgetsFlutterBinding.ensureInitialized().defaultBinaryMessenger.setMockMessageHandler('flutter/assets', (message) async {
    final key = utf8.decode(message!.buffer.asUint8List(message.offsetInBytes, message.lengthInBytes));
    if (key == 'AssetManifest.bin') {
      return const StandardMessageCodec().encodeMessage(<String, Object>{
        for (final f in files) f: <Object>[<String, Object>{'asset': f}],
      });
    }
    return key.startsWith('fonts/') ? Completer<ByteData?>().future : null;
  });
}

Future<_FakeApi> _show(
  WidgetTester tester,
  Widget screen, {
  String role = 'TEACHER',
  String instituteType = 'School',
  String? language,
  required Map<String, Object?> routes,
  Map<String, Object?> posts = const {},
}) async {
  tester.view.physicalSize = const Size(1080, 2600);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);

  final api = _FakeApi(routes, posts);
  await tester.pumpWidget(ProviderScope(
    overrides: [
      tokenStorageProvider.overrideWithValue(_Storage(language)),
      apiClientProvider.overrideWithValue(api),
      authControllerProvider.overrideWith(() => _SignedIn(AuthState(
            status: AuthStatus.authenticated,
            activeRole: role,
            user: UserSummary.fromJson({
              'id': 'u-$role',
              'fullName': 'Test ${role.toLowerCase()}',
              'roles': [role],
              'instituteType': instituteType,
              'enabledModules': ['ATTENDANCE', 'TIMETABLE', 'PARENT_MEETINGS', 'ONLINE_CLASSES'],
            }),
          ))),
    ],
    child: MaterialApp(
      locale: language == null ? null : Locale(language),
      supportedLocales: const [Locale('en'), Locale('hi'), Locale('mr')],
      // The same language setup as the app (lib/main.dart).
      localizationsDelegates: const [
        // ignore: deprecated_member_use
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        // ignore: deprecated_member_use
        GlobalCupertinoLocalizations.delegate,
      ],
      home: screen,
    ),
  ));
  await _settle(tester);
  return api;
}

/// Loading and entrances finish (live badges pulse forever, so no pumpAndSettle).
Future<void> _settle(WidgetTester tester) async {
  for (var i = 0; i < 8; i++) {
    await tester.pump(const Duration(milliseconds: 250));
  }
}

Future<void> _close(WidgetTester tester) async {
  await tester.pumpWidget(const SizedBox());
  await tester.pump(const Duration(seconds: 1));
}

/// The button showing [label] (any kind of filled button, with or without an icon).
FilledButton _filledButton(WidgetTester tester, String label) => tester.widget<FilledButton>(
      find.ancestor(of: find.text(label), matching: find.byWidgetPredicate((w) => w is FilledButton)).first,
    );

/// A translation with its blanks filled in.
String _fill(String template, Map<String, String> vars) =>
    vars.entries.fold(template, (text, e) => text.replaceAll('{${e.key}}', e.value));

void main() {
  setUpAll(_bundleFonts);

  /* ---- Helpers ------------------------------------------------------------------------------- */

  group('Video helpers', () {
    test('server times are read as UTC', () {
      expect(parseUtc('2026-12-26T05:00:00Z'), DateTime.utc(2026, 12, 26, 5));
      expect(parseUtc('2026-12-26T05:00:00'), DateTime.utc(2026, 12, 26, 5));
      expect(parseUtc('2026-12-26T10:30:00+05:30'), DateTime.utc(2026, 12, 26, 5));
      // .NET sends up to seven decimal places.
      expect(parseUtc('2026-12-26T05:00:00.1234567Z'), DateTime.utc(2026, 12, 26, 5, 0, 0, 123, 456));
    });

    test('a call identity becomes the user id the server expects', () {
      expect(liveUserIdOf('0123456789abcdef0123456789ABCDEF'), '01234567-89ab-cdef-0123-456789ABCDEF');
      expect(liveUserIdOf('someone-else'), 'someone-else');
    });

    test('a "localhost" video address points at the computer running ClassDesk', () {
      // Android emulator, and a phone on the same Wi-Fi.
      expect(liveServerUrlForDevice('ws://localhost:7880', 'http://10.0.2.2:5000/api/v1'), 'ws://10.0.2.2:7880');
      expect(liveServerUrlForDevice('ws://127.0.0.1:7880', 'http://192.168.1.20:5000/api/v1'), 'ws://192.168.1.20:7880');
      // Same computer (desktop, iOS simulator): nothing to change.
      expect(liveServerUrlForDevice('ws://localhost:7880', 'http://localhost:5000/api/v1'), 'ws://localhost:7880');
      // A real video service is left alone.
      expect(
        liveServerUrlForDevice('wss://classdesk.livekit.cloud', 'https://api.example.in/api/v1'),
        'wss://classdesk.livekit.cloud',
      );
    });

    test('older-format chat is read unless it was also sent the newer way', () {
      List<int> bytes(Object json) => utf8.encode(jsonEncode(json));

      final message = decodeLegacyChat(bytes({'id': 'm1', 'timestamp': 1767000000000, 'message': 'नमस्ते'}));
      expect(message?.id, 'm1');
      expect(message?.timestamp, 1767000000000);
      expect(message?.message, 'नमस्ते');

      expect(decodeLegacyChat(bytes({'id': 'm2', 'timestamp': 1, 'message': 'Hi', 'ignoreLegacy': true})), isNull);
      expect(decodeLegacyChat(bytes({'id': 'm3', 'message': ''})), isNull);
      expect(decodeLegacyChat(bytes(['not', 'a', 'message'])), isNull);
      expect(decodeLegacyChat(utf8.encode('not json')), isNull);
      expect(decodeLegacyChat([0xff, 0xfe, 0x00]), isNull);
      // Odd values from someone else's app are skipped, not trusted.
      final odd = decodeLegacyChat(bytes({'id': 42, 'timestamp': 'soon', 'message': 'Hello'}));
      expect(odd?.id, '');
      expect(odd?.message, 'Hello');
    });

    test('call details say who runs the call', () {
      final host = LiveParticipantInfo.parse('{"role":"HOST","moderator":true}');
      expect(host.role, 'HOST');
      expect(host.moderator, isTrue);
      expect(LiveParticipantInfo.parse('{"role":"STUDENT"}').moderator, isFalse);
      expect(LiveParticipantInfo.parse(null).role, isNull);
      expect(LiveParticipantInfo.parse('not json').role, isNull);
      expect(LiveParticipantInfo.parse('{"role":5}').role, isNull);
    });

    test('closed and waiting calls', () {
      final now = DateTime.now().toUtc();
      final booked = LiveSessionDto.fromJson(_session('a', start: now.add(const Duration(hours: 1))));
      expect(booked.isWaiting, isTrue);
      expect(booked.isClosed, isFalse);

      // The host can start an ended call again while its time lasts; for everyone else it's over.
      final endedHost = LiveSessionDto.fromJson(_session('b', status: 'Ended', start: now, canStart: true, canManage: true));
      expect(endedHost.isClosed, isFalse);
      final ended = LiveSessionDto.fromJson(_session('c', status: 'Ended', start: now));
      expect(ended.isClosed, isTrue);

      final missed = LiveSessionDto.fromJson({..._session('d', start: now.subtract(const Duration(days: 1))), 'isMissed': true});
      expect(missed.isClosed, isTrue);

      final cancelled = LiveSessionDto.fromJson({..._session('e', status: 'Cancelled', start: now), 'cancelReason': '  '});
      expect(cancelled.isClosed, isTrue);
      expect(cancelled.cancelReason, isNull);
    });
  });

  /* ---- The server's messages ----------------------------------------------------------------- */

  group("The server's video messages", () {
    test('a coaching institute gets its own words', () {
      const t = Terms.coaching;
      String say(String message) => trServerIn('en', message, institute: t.institute, terms: t);

      expect(say('Only teachers and admins can hold online classes.'), 'Only faculty and admins can hold online classes.');
      expect(say('You can only book meetings about students in your classes.'), 'You can only book meetings about students in your batches.');
      expect(
        say("The class hasn't started yet. The Join button turns on when the teacher starts it."),
        'The class hasn’t started yet. The Join button turns on when the faculty starts it.',
      );
      expect(say('Choose the class and subject.'), 'Choose the batch and subject.');
      expect(say('Set up the current academic year first.'), 'Set up the current session first.');
    });

    test('a school keeps its words; a meeting simply "starts"', () {
      String say(String message) => trServerIn('en', message, institute: 'school');

      expect(say('Only teachers and admins can book parent meetings.'), 'Only teachers and admins can book parent meetings.');
      expect(
        say("The meeting hasn't started yet. The Join button turns on when the teacher starts it."),
        'The meeting hasn’t started yet. The Join button turns on when it starts.',
      );
      expect(say("It's too early to start. You can start 15 minutes before the start time."),
          'It’s too early to start. You can start up to 15 minutes before the start time.');
      expect(say('This meeting was cancelled.'), 'This meeting was cancelled.');
    });

    test('numbers and words are put into the Hindi and Marathi text', () {
      final hiCoaching = Terms.of('Coaching', 'hi');
      expect(
        trServerIn('hi', 'Only teachers and admins can hold online classes.', institute: hiCoaching.institute, terms: hiCoaching),
        _fill(hiStrings['Only {teachers} and admins can hold online classes.']!, {'teachers': hiCoaching.teachers}),
      );
      final mrSchool = Terms.of('School', 'mr');
      expect(
        trServerIn('mr', 'Choose the class and subject.', institute: mrSchool.institute, terms: mrSchool),
        _fill(mrStrings['Choose the {section} and subject.']!, {'section': mrSchool.section}),
      );
      expect(
        trServerIn('hi', 'A class can last from 10 to 180 minutes.', institute: 'स्कूल'),
        _fill(hiStrings['A class can last from {min} to {max} minutes.']!, {'min': '10', 'max': '180'}),
      );
      expect(
        trServerIn('mr', 'Choose a date within the next 120 days.', institute: 'शाळा'),
        _fill(mrStrings['Choose a date within the next {n} days.']!, {'n': '120'}),
      );
    });

    test('fixed messages are translated as the server sends them (straight apostrophes)', () {
      const messages = [
        'This meeting was cancelled.',
        'This class has ended.',
        "This class hasn't started. Cancel it instead.",
        "Couldn't reach the video service. Please try again in a minute.",
        "The host can't be removed.",
        'Video calls are not set up yet. Please ask ClassDesk support to set them up.',
        'You are not part of this class.',
      ];
      for (final message in messages) {
        for (final lang in ['hi', 'mr']) {
          final shown = trServerIn(lang, message, institute: 'school');
          expect(shown, isNot(message), reason: '$lang: "$message"');
          // No English words left over (the name ClassDesk stays as it is).
          expect(shown.replaceAll('ClassDesk', ''), isNot(contains(RegExp('[A-Za-z]{4,}'))), reason: '$lang: "$shown"');
        }
      }
    });

    test('the "feature is off" message names the video features', () {
      expect(
        trServerIn('en', 'The Online classes feature is turned off for this institute.', institute: 'school'),
        'The Online classes feature is turned off for this school.',
      );
      expect(
        trServerIn('en', 'The Parent-teacher meetings feature is turned off for this institute.', institute: 'institute'),
        'The Parent–teacher meetings feature is turned off for this institute.',
      );
    });
  });

  /* ---- The list of calls ----------------------------------------------------------------------- */

  group('Online classes and meetings list', () {
    testWidgets('a teacher: a live class (Join, End, Who joined) and a booked one (Cancel)', (tester) async {
      final now = DateTime.now().toUtc();
      final started = now.subtract(const Duration(minutes: 5));
      final later = now.add(const Duration(hours: 3));
      final api = await _show(
        tester,
        const LiveSessionsScreen(kind: LiveKind.onlineClass, canBook: true),
        routes: {
          '/video/status': {'configured': true},
          '/online-classes/options': {'targets': <Object>[], 'todayPeriods': <Object>[], 'attendanceOn': true},
          '/online-classes?scope=upcoming': [
            _session('c1', status: 'Live', start: started, canStart: true, canJoin: true, canManage: true, joinedCount: 12),
            _session('c2', title: 'Algebra revision', start: later, canManage: true),
          ],
          '/online-classes?scope=past': [
            _session('c0', status: 'Ended', start: now.subtract(const Duration(days: 1)), canManage: true, joinedCount: 1, attendanceFilled: true),
          ],
        },
        posts: {
          '/online-classes/c1/end': _session('c1', status: 'Ended', start: started, canManage: true, attendanceFilled: true),
        },
      );

      expect(find.text('Online classes'), findsOneWidget);
      expect(find.text('New online class'), findsOneWidget);
      expect(find.text('1 live now'), findsOneWidget);

      // Live now; no title typed, so it's named by the subject.
      expect(find.text('Mathematics online class'), findsOneWidget);
      expect(find.text('Live now'), findsOneWidget);
      expect(find.text('12 students joined'), findsOneWidget);
      expect(find.text('Join'), findsOneWidget);
      expect(find.text('End for everyone'), findsOneWidget);
      expect(find.text('Who joined'), findsOneWidget);

      // Booked for later.
      expect(find.text('Algebra revision'), findsOneWidget);
      expect(find.text('Booked'), findsOneWidget);
      expect(find.text('Cancel'), findsOneWidget);
      expect(find.text('Starts ${liveClock(later)}'), findsOneWidget);

      // Ending asks first; "No" changes nothing.
      await tester.tap(find.text('End for everyone'));
      await _settle(tester);
      expect(find.text('Yes, end for everyone'), findsOneWidget);
      await tester.tap(find.text('No'));
      await _settle(tester);
      expect(api.posted, isEmpty);

      await tester.tap(find.text('End for everyone'));
      await _settle(tester);
      await tester.tap(find.text('Yes, end for everyone'));
      await _settle(tester);
      expect(api.posted, ['/online-classes/c1/end']);
      expect(find.text('Ended for everyone. Attendance is filled in.'), findsOneWidget);

      // Past: what happened.
      await tester.tap(find.text('Past'));
      await _settle(tester);
      expect(find.text('Ended'), findsOneWidget);
      expect(find.text('Attendance filled in'), findsOneWidget);
      expect(find.text('1 student joined'), findsOneWidget);
      expect(find.text('Who joined'), findsOneWidget);
      expect(find.text('Join'), findsNothing);
      await _close(tester);
    });

    testWidgets('a coaching student: Join while live; a booked class waits for the faculty', (tester) async {
      final now = DateTime.now().toUtc();
      await _show(
        tester,
        const LiveSessionsScreen(kind: LiveKind.onlineClass),
        role: 'STUDENT',
        instituteType: 'Coaching',
        routes: {
          '/video/status': {'configured': true},
          '/online-classes?scope=upcoming': [
            _session('c1', status: 'Live', start: now.subtract(const Duration(minutes: 5)), canJoin: true),
            _session('c2', start: now.add(const Duration(hours: 3))),
          ],
        },
      );

      expect(find.text('Live classes with your faculty. No other app needed.'), findsOneWidget);
      expect(find.text('Join'), findsOneWidget);
      expect(find.text('The Join button turns on when the faculty starts the class.'), findsOneWidget);
      expect(find.text('End for everyone'), findsNothing);
      expect(find.text('Cancel'), findsNothing);
      expect(find.text('Who joined'), findsNothing);
      expect(find.text('New online class'), findsNothing);
      await _close(tester);
    });

    testWidgets('meetings: a warning while video calls aren’t set up, and an empty list', (tester) async {
      await _show(
        tester,
        const LiveSessionsScreen(kind: LiveKind.parentMeeting, canBook: true),
        routes: {
          '/video/status': {'configured': false},
          '/meetings?scope=upcoming': <Object>[],
        },
      );

      expect(find.text('Parent–teacher meetings'), findsOneWidget);
      expect(find.text('Video calls aren’t ready yet'), findsOneWidget);
      expect(find.text('No meetings booked'), findsOneWidget);
      expect(find.text('Book a meeting and the parents get a message with the time.'), findsOneWidget);
      expect(find.text('Book a meeting'), findsOneWidget);
      await _close(tester);
    });

    testWidgets('a parent sees the meeting in Hindi', (tester) async {
      final now = DateTime.now().toUtc();
      await _show(
        tester,
        const LiveSessionsScreen(kind: LiveKind.parentMeeting),
        role: 'PARENT',
        language: 'hi',
        routes: {
          '/video/status': {'configured': true},
          '/meetings?scope=upcoming': [
            _session('m1', kind: 'ParentMeeting', status: 'Live', start: now.subtract(const Duration(minutes: 2)), canJoin: true),
          ],
        },
      );

      expect(find.text(hiStrings['Parent–teacher meetings']!), findsOneWidget);
      expect(find.text(_fill(hiStrings['Meeting about {student}']!, {'student': 'Aarav Desai'})), findsOneWidget);
      expect(find.text(hiStrings['Live now']!), findsOneWidget);
      expect(find.text(hiStrings['Join']!), findsOneWidget);
      expect(
        find.text(_fill(hiStrings['Video meetings with your child’s {teachers}. No other app needed.']!, {'teachers': Terms.of('School', 'hi').teachers})),
        findsOneWidget,
      );
      expect(find.text('Join'), findsNothing);
      await _close(tester);
    });
  });

  /* ---- The join screen ----------------------------------------------------------------------- */

  group('Join screen', () {
    testWidgets('a student starts with camera and microphone off; Join turns on when the class starts', (tester) async {
      final start = DateTime.now().toUtc().add(const Duration(minutes: 5));
      final routes = <String, Object?>{'/online-classes/c1': _session('c1', start: start)};
      await _show(tester, const LiveRoomScreen(kind: LiveKind.onlineClass, sessionId: 'c1'), role: 'STUDENT', routes: routes);

      expect(find.text('Mathematics online class'), findsOneWidget);
      expect(find.text('Microphone off'), findsOneWidget);
      expect(find.text('Camera off'), findsNWidgets(2)); // the preview and its switch
      expect(find.text('Please wait. The button turns on when the teacher starts the class.'), findsOneWidget);
      expect(_filledButton(tester, 'Not started yet').onPressed, isNull);

      // The microphone switch works without joining.
      await tester.tap(find.text('Microphone off'));
      await tester.pump();
      expect(find.text('Microphone on'), findsOneWidget);

      // The teacher starts the class; the screen checks again every 10 seconds.
      routes['/online-classes/c1'] = _session('c1', status: 'Live', start: start, canJoin: true);
      await tester.pump(const Duration(seconds: 10));
      await _settle(tester);
      expect(_filledButton(tester, 'Join now').onPressed, isNotNull);
      expect(find.text('Please wait. The button turns on when the teacher starts the class.'), findsNothing);
      await _close(tester);
    });

    testWidgets('joining a class that has just ended says so', (tester) async {
      final start = DateTime.now().toUtc().subtract(const Duration(minutes: 20));
      final routes = <String, Object?>{'/online-classes/c1': _session('c1', status: 'Live', start: start, canJoin: true)};
      final api = await _show(
        tester,
        const LiveRoomScreen(kind: LiveKind.onlineClass, sessionId: 'c1'),
        role: 'STUDENT',
        routes: routes,
        posts: {'/online-classes/c1/join': const ApiException(code: 'LIVE_ENDED', message: 'This class has ended.')},
      );

      routes['/online-classes/c1'] = _session('c1', status: 'Ended', start: start);
      await tester.tap(find.text('Join now'));
      await _settle(tester);
      expect(api.posted, ['/online-classes/c1/join']);
      expect(find.text('This class has ended'), findsOneWidget);
      expect(find.text('Back'), findsOneWidget);
      expect(find.text('Join now'), findsNothing);
      await _close(tester);
    });
  });
}
