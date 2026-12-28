import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/models/mobile_models.dart';
import '../../core/models/student_models.dart';
import '../auth/auth_controller.dart';

final parentChildAttendanceProvider = FutureProvider.autoDispose
    .family<StudentAttendanceSummaryDto, String>((ref, studentId) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<StudentAttendanceSummaryDto>(
    '/parent/children/$studentId/attendance',
    parser: (json) => StudentAttendanceSummaryDto.fromJson(json as Map<String, dynamic>),
  );
});

/// The child's weekly timetable, with substitutes and cancelled periods for the coming 7 days.
final parentChildTimetableProvider = FutureProvider.autoDispose
    .family<List<TimetableSlotDto>, String>((ref, studentId) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<TimetableSlotDto>>(
    '/parent/children/$studentId/timetable',
    queryParameters: {'date': TimetableWeek.todayParam()},
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => TimetableSlotDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final parentChildHomeworkProvider = FutureProvider.autoDispose
    .family<List<AssignmentDto>, String>((ref, studentId) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<AssignmentDto>>(
    '/parent/children/$studentId/homework',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => AssignmentDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final parentChildMarksProvider = FutureProvider.autoDispose
    .family<StudentProgressDto, String>((ref, studentId) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<StudentProgressDto>(
    '/parent/children/$studentId/marks',
    parser: (json) => StudentProgressDto.fromJson(json as Map<String, dynamic>),
  );
});

final parentChildFeesProvider = FutureProvider.autoDispose
    .family<StudentFeeLedgerDto, String>((ref, studentId) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<StudentFeeLedgerDto>(
    '/parent/children/$studentId/fees',
    parser: (json) => StudentFeeLedgerDto.fromJson(json as Map<String, dynamic>),
  );
});
