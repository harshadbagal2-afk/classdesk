import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/models/mobile_models.dart';
import '../../core/models/student_models.dart';
import '../../core/payments/payment_launcher.dart';
import '../auth/auth_controller.dart';

final paymentLauncherProvider = Provider<PaymentLauncher>((ref) => const CashfreeSandboxLauncher());

final studentTodayTimetableProvider =
    FutureProvider.autoDispose<List<TimetableSlotDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<TimetableSlotDto>>(
    '/timetable/today',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => TimetableSlotDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

/// The weekly timetable, with substitutes and cancelled periods for the coming 7 days.
final studentWeeklyTimetableProvider =
    FutureProvider.autoDispose<List<TimetableSlotDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<TimetableSlotDto>>(
    '/timetable/my',
    queryParameters: {'date': TimetableWeek.todayParam()},
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => TimetableSlotDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final studentAttendanceProvider = FutureProvider.autoDispose
    .family<StudentAttendanceSummaryDto, ({int month, int year})>((ref, args) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<StudentAttendanceSummaryDto>(
    '/attendance/my-summary',
    queryParameters: {'month': args.month, 'year': args.year},
    parser: (json) => StudentAttendanceSummaryDto.fromJson(json as Map<String, dynamic>),
  );
});

final studentHomeworkProvider = FutureProvider.autoDispose<List<AssignmentDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<AssignmentDto>>(
    '/homework',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => AssignmentDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final studentExamsProvider = FutureProvider.autoDispose<List<ExamSummaryDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<ExamSummaryDto>>(
    '/exams/my',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => ExamSummaryDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final studentResultsProvider = FutureProvider.autoDispose<StudentProgressDto>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<StudentProgressDto>(
    '/marks/my-results',
    parser: (json) => StudentProgressDto.fromJson(json as Map<String, dynamic>),
  );
});

final studentFeesProvider = FutureProvider.autoDispose<StudentFeeLedgerDto>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<StudentFeeLedgerDto>(
    '/fees/my-fees',
    parser: (json) => StudentFeeLedgerDto.fromJson(json as Map<String, dynamic>),
  );
});

final myNoticesProvider = FutureProvider.autoDispose<List<NoticeDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<NoticeDto>>(
    '/notices/my',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => NoticeDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final calendarEventsProvider = FutureProvider.autoDispose<List<CalendarEventDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<CalendarEventDto>>(
    '/calendar',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => CalendarEventDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final studentMaterialsProvider = FutureProvider.autoDispose<List<StudyMaterialDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<StudyMaterialDto>>(
    '/materials',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => StudyMaterialDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final studentLeavesProvider = FutureProvider.autoDispose<List<LeaveRequestDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<LeaveRequestDto>>(
    '/leaves',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => LeaveRequestDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});
