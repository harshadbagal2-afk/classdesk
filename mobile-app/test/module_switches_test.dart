// The platform owner can switch features off for an institute: each role's home screen must then
// drop that feature's tabs, cards and shortcuts — and keep everything else working.
import 'dart:async';
import 'dart:convert';

import 'package:classdesk_mobile/core/models/auth_models.dart';
import 'package:classdesk_mobile/core/models/mobile_models.dart';
import 'package:classdesk_mobile/core/network/api_client.dart';
import 'package:classdesk_mobile/core/storage/token_storage.dart';
import 'package:classdesk_mobile/features/admin_mobile/admin_shell.dart';
import 'package:classdesk_mobile/features/auth/auth_controller.dart';
import 'package:classdesk_mobile/features/home/mobile_home_provider.dart';
import 'package:classdesk_mobile/features/parent/parent_shell.dart';
import 'package:classdesk_mobile/features/student/student_shell.dart';
import 'package:classdesk_mobile/features/teacher/teacher_shell.dart';
// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// ignore: deprecated_member_use
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

const _all = [
  'ATTENDANCE', 'TIMETABLE', 'HOMEWORK', 'LEAVES', 'NOTICES', 'MATERIALS', 'MARKS', 'EXAMS', 'FEES', //
];

List<String> _allBut(List<String> off) => [for (final m in _all) if (!off.contains(m)) m];

/// Settings and tokens: nothing saved on this "phone".
class _NoStorage extends TokenStorage {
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
  Future<String?> readLocale() async => null;
}

/// No server: screens that load their own lists show the usual "unable to load" view.
class _OfflineApi extends ApiClient {
  _OfflineApi() : super(tokenStorage: _NoStorage());

  @override
  Future<T> getData<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    required T Function(dynamic json) parser,
  }) async =>
      throw const ApiException(code: 'TEST_OFFLINE', message: 'Offline in tests');
}

/// Signed in already; [set] stands in for a reloaded profile.
class _SignedIn extends AuthController {
  _SignedIn(this._initial);

  final AuthState _initial;

  @override
  AuthState build() => _initial;

  void set(AuthState next) => state = next;
}

AuthState _signedIn(String role, List<String>? modules) => AuthState(
      status: AuthStatus.authenticated,
      activeRole: role,
      user: UserSummary.fromJson({
        'id': 'u-$role',
        'fullName': 'Test ${role.toLowerCase()}',
        'roles': [role],
        'instituteType': 'School',
        'enabledModules': modules,
      }),
    );

MobileHomeResponse _home(String role) => MobileHomeResponse.fromJson({
      'activeRole': role,
      'availableRoles': [role],
      'serverNowUtc': '2026-12-26T05:00:00Z',
      'academicYearName': '2026-27',
      'unreadNoticesCount': 2,
      if (role == 'STUDENT')
        'student': {
          'studentId': 's1',
          'fullName': 'Aarav Sharma',
          'classRoomName': 'Class 8',
          'sectionName': 'A',
          'rollNumber': '12',
          'attendancePercent': 91.5,
          'pendingHomeworkCount': 2,
          'pendingFeesMinor': 500000,
        },
      if (role == 'TEACHER')
        'teacher': {
          'teacherId': 't1',
          'fullName': 'Priya Patil',
          'assignedSectionCount': 3,
          'unmarkedTodayCount': 1,
          'pendingLeavesCount': 2,
          'pendingHomeworkGradingCount': 4,
          'pendingExamGradingCount': 1,
        },
      if (role == 'PARENT')
        'parent': {
          'children': [
            {'studentId': 's1', 'fullName': 'Aarav Sharma', 'classRoomName': 'Class 8', 'sectionName': 'A', 'rollNumber': '12'},
          ],
          'selectedChildId': 's1',
          'selectedChild': {
            'studentId': 's1',
            'fullName': 'Aarav Sharma',
            'classRoomName': 'Class 8',
            'sectionName': 'A',
            'rollNumber': '12',
            'attendancePercent': 88,
            'pendingHomeworkCount': 1,
            'pendingFeesMinor': 250000,
            'latestResultPercent': 78.5,
          },
        },
      if (role == 'ADMIN')
        'admin': {
          'totalStudents': 160,
          'activeStudents': 158,
          'todayAttendancePercent': 92,
          'feesCollectedMonthMinor': 1500000,
          'pendingApprovals': {'pendingDiscounts': 1, 'pendingLeaves': 2, 'total': 3},
          'lowAttendanceStudentCount': 4,
          'todaySubstitutionsCount': 1,
        },
    });

/// google_fonts finds every font "bundled", so tests never download fonts. The files never finish
/// loading: text keeps the test font, and no late "fonts changed" relayout outlives a test.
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

Future<_SignedIn> _open(WidgetTester tester, Widget shell, String role, List<String>? modules) async {
  tester.view.physicalSize = const Size(1080, 4200);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);

  final auth = _SignedIn(_signedIn(role, modules));
  await tester.pumpWidget(ProviderScope(
    overrides: [
      tokenStorageProvider.overrideWithValue(_NoStorage()),
      apiClientProvider.overrideWithValue(_OfflineApi()),
      authControllerProvider.overrideWith(() => auth),
      mobileHomeProvider.overrideWith((ref) async => _home(role)),
    ],
    child: MaterialApp(home: shell),
  ));
  await _settle(tester);
  return auth;
}

/// Entrances and fades finish (some loaders shimmer forever, so no pumpAndSettle).
Future<void> _settle(WidgetTester tester) async {
  for (var i = 0; i < 8; i++) {
    await tester.pump(const Duration(milliseconds: 250));
  }
}

Future<void> _close(WidgetTester tester) async {
  await tester.pumpWidget(const SizedBox());
  await tester.pump(const Duration(seconds: 1));
}

Finder _tab(String label) => find.descendant(of: find.byType(NavigationBar), matching: find.text(label));

List<String> _tabs(WidgetTester tester) => tester
    .widget<NavigationBar>(find.byType(NavigationBar))
    .destinations
    .map((d) => (d as NavigationDestination).label)
    .toList();

String _title(WidgetTester tester) {
  final texts = find.descendant(of: find.byType(AppBar), matching: find.byType(Text));
  return tester.widget<Text>(texts.first).data ?? '';
}

Future<void> _openTab(WidgetTester tester, String label) async {
  await tester.tap(_tab(label).first);
  await _settle(tester);
}

void main() {
  setUpAll(_bundleFonts);

  testWidgets('Student: switched-off features have no tab, card or shortcut', (tester) async {
    await _open(tester, const StudentShell(), 'STUDENT', _allBut(['TIMETABLE', 'FEES', 'NOTICES']));

    expect(_tabs(tester), ['Home', 'Attendance', 'Exams', 'More']);
    expect(find.text('Pending Homework'), findsOneWidget);
    expect(find.text('Pending Fees'), findsNothing);
    expect(find.text("Today's Classes"), findsNothing);
    expect(find.text('Upcoming / Live Exams'), findsOneWidget);
    expect(find.text('QR Attendance'), findsOneWidget);
    // Notices are off: no unread badge on the bell.
    expect(find.descendant(of: find.byType(AppBar), matching: find.byType(Badge)), findsNothing);

    await _openTab(tester, 'More');
    expect(_title(tester), 'More');
    expect(find.text('Homework & Submissions'), findsOneWidget);
    expect(find.text('Fees & Payments'), findsNothing);
    expect(find.text('Notices & Academic Calendar'), findsNothing);
    expect(find.text('Academic Calendar'), findsOneWidget);
    await _close(tester);
  });

  testWidgets('Student: everything on when the server sends no list (older servers)', (tester) async {
    await _open(tester, const StudentShell(), 'STUDENT', null);

    expect(_tabs(tester), ['Home', 'Timetable', 'Attendance', 'Exams', 'More']);
    expect(find.text('Pending Fees'), findsOneWidget);
    expect(find.text("Today's Classes"), findsOneWidget);
    expect(find.descendant(of: find.byType(AppBar), matching: find.byType(Badge)), findsOneWidget);
    await _close(tester);
  });

  testWidgets('Student: the open tab stays open when another feature is switched off', (tester) async {
    final auth = await _open(tester, const StudentShell(), 'STUDENT', _all);
    await _openTab(tester, 'Exams');
    expect(_title(tester), 'Exams');

    // Timetable switched off (the tab before Exams goes away): still on Exams.
    auth.set(_signedIn('STUDENT', _allBut(['TIMETABLE'])));
    await _settle(tester);
    expect(_tabs(tester), ['Home', 'Attendance', 'Exams', 'More']);
    expect(_title(tester), 'Exams');

    // Exams switched off as well: back to Home.
    auth.set(_signedIn('STUDENT', _allBut(['TIMETABLE', 'EXAMS'])));
    await _settle(tester);
    expect(_tabs(tester), ['Home', 'Attendance', 'More']);
    expect(_title(tester), 'Student Hub');
    await _close(tester);
  });

  testWidgets('Teacher: only attendance and marks switched on', (tester) async {
    await _open(tester, const TeacherShell(), 'TEACHER', ['ATTENDANCE', 'MARKS']);

    expect(_tabs(tester), ['Home', 'Attendance', 'More']);
    expect(find.text('Unmarked Today'), findsOneWidget);
    expect(find.text('Pending Leaves'), findsNothing);
    expect(find.text('HW to Grade'), findsNothing);
    expect(find.text('Exams to Check'), findsNothing);
    expect(find.text('Marks Entry'), findsOneWidget);
    expect(find.text('Class Notice'), findsNothing);
    expect(find.text("Today's Teaching Schedule"), findsNothing);

    await _openTab(tester, 'More');
    expect(find.text('Marks Entry Keypad'), findsOneWidget);
    expect(find.text('My Schedule & Substitutions'), findsNothing);
    expect(find.text('Leave Requests'), findsNothing);
    await _close(tester);
  });

  testWidgets('Parent: homework and fees on; attendance, results, timetable and notices off', (tester) async {
    await _open(tester, const ParentShell(), 'PARENT', ['HOMEWORK', 'FEES']);

    expect(_tabs(tester), ['Home', 'Academics', 'Fees', 'More']);
    expect(find.text('Pending Homework'), findsOneWidget);
    expect(find.text('Latest Result'), findsNothing);
    expect(find.text('Fee Balance · Tap to pay'), findsOneWidget);
    expect(find.text("Child's Classes Today"), findsNothing);

    // Only homework is left in Academics, so there's nothing to choose between.
    await _openTab(tester, 'Academics');
    expect(find.byType(SegmentedButton<int>), findsNothing);

    await _openTab(tester, 'More');
    expect(find.text('Academic Calendar'), findsOneWidget);
    expect(find.text('School & Child Notices'), findsNothing);
    expect(find.text('Study Material'), findsNothing);
    expect(find.text('Apply / Track Leave'), findsNothing);
    await _close(tester);
  });

  testWidgets('Admin: attendance and leave on; fees, exams, timetable and notices off', (tester) async {
    await _open(tester, const AdminShell(), 'ADMIN', ['ATTENDANCE', 'LEAVES']);

    expect(_tabs(tester), ['Home', 'Approvals', 'Directory', 'Alerts', 'More']);
    expect(find.text('Collected (Month)'), findsNothing);
    expect(find.text('Overdue Fees'), findsNothing);
    expect(find.text('Low Attendance (<75%)'), findsOneWidget);
    expect(find.text('Substitutions Today'), findsNothing);
    expect(find.text('Pending Leave Requests'), findsOneWidget);
    expect(find.text('Concession / Discount Requests'), findsNothing);
    expect(find.text('Online Exams Pending Approval'), findsNothing);
    expect(find.text('Broadcast Notice'), findsNothing);
    expect(find.text('Audit Log'), findsOneWidget);

    // Only low attendance is left in Alerts.
    await _openTab(tester, 'Alerts');
    expect(find.byType(SegmentedButton<int>), findsNothing);

    // Search doesn't offer invoices.
    await _openTab(tester, 'Directory');
    expect(find.text('Search students or teachers'), findsOneWidget);

    await _openTab(tester, 'More');
    expect(find.text('Fee Collection Snapshot'), findsNothing);
    expect(find.text('Audit Log Viewer'), findsOneWidget);
    await _close(tester);
  });

  testWidgets('Admin: no approval or alert features left', (tester) async {
    await _open(tester, const AdminShell(), 'ADMIN', ['HOMEWORK', 'NOTICES', 'MATERIALS', 'MARKS']);

    expect(_tabs(tester), ['Home', 'Directory', 'More']);
    expect(find.text('Pending Approvals'), findsNothing);
    expect(find.text('Broadcast Notice'), findsOneWidget);
    await _close(tester);
  });

  // Video calls are off until the platform owner switches them on (they cost money per minute).
  testWidgets('Video calls: a teacher gets both when they are switched on', (tester) async {
    await _open(tester, const TeacherShell(), 'TEACHER', [..._all, 'ONLINE_CLASSES', 'PARENT_MEETINGS']);
    await _openTab(tester, 'More');
    expect(find.text('Online classes'), findsOneWidget);
    expect(find.text('Teach live from ClassDesk'), findsOneWidget);
    expect(find.text('Parent–teacher meetings'), findsOneWidget);
    await _close(tester);
  });

  testWidgets('Video calls: students get online classes only', (tester) async {
    await _open(tester, const StudentShell(), 'STUDENT', [..._all, 'ONLINE_CLASSES', 'PARENT_MEETINGS']);
    await _openTab(tester, 'More');
    expect(find.text('Online classes'), findsOneWidget);
    expect(find.text('Live classes with your teachers'), findsOneWidget);
    expect(find.text('Parent–teacher meetings'), findsNothing);
    await _close(tester);
  });

  testWidgets('Video calls: parents get meetings only', (tester) async {
    await _open(tester, const ParentShell(), 'PARENT', [..._all, 'ONLINE_CLASSES', 'PARENT_MEETINGS']);
    await _openTab(tester, 'More');
    expect(find.text('Parent–teacher meetings'), findsOneWidget);
    expect(find.text('Video meetings with your child’s teachers'), findsOneWidget);
    expect(find.text('Online classes'), findsNothing);
    await _close(tester);
  });

  testWidgets('Video calls: hidden while switched off', (tester) async {
    await _open(tester, const TeacherShell(), 'TEACHER', _all);
    await _openTab(tester, 'More');
    expect(find.text('Online classes'), findsNothing);
    expect(find.text('Parent–teacher meetings'), findsNothing);
    await _close(tester);
  });

  testWidgets('Video calls: hidden when the server sends no list (older servers)', (tester) async {
    await _open(tester, const AdminShell(), 'ADMIN', null);
    await _openTab(tester, 'More');
    expect(find.text('Audit Log Viewer'), findsOneWidget);
    expect(find.text('Online classes'), findsNothing);
    expect(find.text('Parent–teacher meetings'), findsNothing);
    await _close(tester);
  });
}
