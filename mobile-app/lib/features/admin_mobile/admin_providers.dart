import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../core/models/student_models.dart';
import '../../core/models/teacher_models.dart';
import '../auth/auth_controller.dart';

final adminPendingDiscountsProvider =
    FutureProvider.autoDispose<List<Map<String, dynamic>>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<Map<String, dynamic>>>(
    '/fees/discounts',
    queryParameters: {'status': 'Pending'},
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
});

final adminPendingRefundsProvider =
    FutureProvider.autoDispose<List<Map<String, dynamic>>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<Map<String, dynamic>>>(
    '/fees/refunds',
    queryParameters: {'status': 'PendingApproval'},
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
});

final adminPendingExamsProvider =
    FutureProvider.autoDispose<List<TeacherExamSummaryDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  final all = await api.getData<List<TeacherExamSummaryDto>>(
    '/exams',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => TeacherExamSummaryDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
  return all.where((e) => e.status == 'PendingApproval').toList();
});

final adminPendingLeavesProvider =
    FutureProvider.autoDispose<List<LeaveRequestDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<LeaveRequestDto>>(
    '/leaves',
    queryParameters: {'status': 'Pending'},
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => LeaveRequestDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final adminLowAttendanceProvider =
    FutureProvider.autoDispose<List<Map<String, dynamic>>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<Map<String, dynamic>>>(
    '/attendance/low-attendance',
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
});

final adminDefaultersProvider =
    FutureProvider.autoDispose<List<Map<String, dynamic>>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<Map<String, dynamic>>>(
    '/fees/defaulters',
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
});

/// Today's period changes: substitute teachers (status 'Assigned') and cancelled periods
/// (status 'Cancelled'). Both are managed on the website; the app only shows them.
final adminTodayPeriodChangesProvider =
    FutureProvider.autoDispose<List<Map<String, dynamic>>>((ref) async {
  final api = ref.watch(apiClientProvider);
  final today = DateFormat('yyyy-MM-dd').format(DateTime.now());
  return api.getData<List<Map<String, dynamic>>>(
    '/timetable/changes',
    queryParameters: {'date': today},
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
});

final adminFeeReportProvider = FutureProvider.autoDispose<Map<String, dynamic>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<Map<String, dynamic>>(
    '/fees/reports',
    parser: (json) => (json as Map<String, dynamic>?) ?? const {},
  );
});

final adminAuditLogsProvider = FutureProvider.autoDispose
    .family<List<Map<String, dynamic>>, String>((ref, search) async {
  final api = ref.watch(apiClientProvider);
  final paged = await api.getData<Map<String, dynamic>>(
    '/system/audit-logs',
    queryParameters: {
      'page': 1,
      'pageSize': 35,
      if (search.trim().isNotEmpty) 'search': search.trim(),
    },
    parser: (json) => (json as Map<String, dynamic>?) ?? const {},
  );
  return (paged['items'] as List<dynamic>? ?? const []).cast<Map<String, dynamic>>();
});
