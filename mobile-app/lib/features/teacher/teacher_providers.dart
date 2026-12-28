import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/models/mobile_models.dart';
import '../../core/models/student_models.dart';
import '../../core/models/teacher_models.dart';
import '../auth/auth_controller.dart';

/// Builds the exact section + subject scope assigned to the signed-in teacher,
/// mirroring the backend's `TeacherScopeHelper`.
final teacherScopeProvider = FutureProvider.autoDispose<TeacherScopeBundle>((ref) async {
  final api = ref.watch(apiClientProvider);
  // Only the teacher id matters here, so reloading the profile doesn't fetch the scope again.
  final teacherId = ref.watch(authControllerProvider.select((s) => s.user?.teacherId));

  final years = await api.getData<List<Map<String, dynamic>>>(
    '/academics/years',
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
  final activeYear = years.firstWhere(
    (y) => y['isActive'] == true,
    orElse: () => years.first,
  );
  final yearId = activeYear['id'] as String;
  final yearName = activeYear['name'] as String? ?? '';

  final classes = await api.getData<List<Map<String, dynamic>>>(
    '/academics/classes',
    queryParameters: {'academicYearId': yearId},
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );

  final subjectsRaw = await api.getData<List<Map<String, dynamic>>>(
    '/academics/subjects',
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );
  final allSubjects = subjectsRaw
      .map((s) => ScopedSubjectRef(
            id: s['id'] as String,
            code: s['code'] as String? ?? '',
            name: s['name'] as String? ?? '',
          ))
      .toList();
  final subjectByCode = {for (final s in allSubjects) s.code.toUpperCase(): s};

  final assignments = await api.getData<List<Map<String, dynamic>>>(
    '/academics/teacher-assignments',
    queryParameters: {
      'academicYearId': yearId,
      if (teacherId != null) 'teacherId': teacherId,
    },
    parser: (json) => (json as List<dynamic>? ?? const []).cast<Map<String, dynamic>>(),
  );

  final assignedBySection = <String, List<ScopedSubjectRef>>{};
  for (final a in assignments) {
    final secId = a['sectionId'] as String?;
    final code = (a['subjectCode'] as String? ?? '').toUpperCase();
    final sub = subjectByCode[code];
    if (secId != null && sub != null) {
      assignedBySection.putIfAbsent(secId, () => []);
      if (assignedBySection[secId]!.every((x) => x.id != sub.id)) {
        assignedBySection[secId]!.add(sub);
      }
    }
  }

  final scoped = <ScopedSectionRef>[];
  for (final cls in classes) {
    final clsId = cls['id'] as String;
    final clsName = cls['name'] as String? ?? '';
    final sections = (cls['sections'] as List<dynamic>? ?? const []).cast<Map<String, dynamic>>();
    for (final sec in sections) {
      final secId = sec['id'] as String;
      final isCt = teacherId != null && sec['classTeacherId'] == teacherId;
      final assignedSubs = assignedBySection[secId] ?? const <ScopedSubjectRef>[];
      if (isCt || assignedSubs.isNotEmpty) {
        scoped.add(ScopedSectionRef(
          sectionId: secId,
          classRoomId: clsId,
          classRoomName: clsName,
          sectionName: sec['name'] as String? ?? '',
          isClassTeacher: isCt,
          subjects: isCt ? allSubjects : assignedSubs,
        ));
      }
    }
  }

  return TeacherScopeBundle(
    academicYearId: yearId,
    academicYearName: yearName,
    sections: scoped,
  );
});

/// The weekly schedule, with substitutes and cancelled periods for the coming 7 days.
final teacherTimetableProvider =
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

final teacherHomeworkProvider = FutureProvider.autoDispose<List<AssignmentDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<AssignmentDto>>(
    '/homework',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => AssignmentDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final teacherExamsProvider = FutureProvider.autoDispose<List<TeacherExamSummaryDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<TeacherExamSummaryDto>>(
    '/exams',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => TeacherExamSummaryDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final teacherLeavesProvider = FutureProvider.autoDispose<List<LeaveRequestDto>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<LeaveRequestDto>>(
    '/leaves',
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => LeaveRequestDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

final teacherExamTypesProvider = FutureProvider.autoDispose
    .family<List<ExamTypeDto>, String>((ref, yearId) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<ExamTypeDto>>(
    '/marks/exam-types',
    queryParameters: {'academicYearId': yearId},
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => ExamTypeDto.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});
