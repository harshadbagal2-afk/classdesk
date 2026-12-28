import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/teacher_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'teacher_providers.dart';

class TeacherAttendanceTab extends ConsumerStatefulWidget {
  const TeacherAttendanceTab({super.key});

  @override
  ConsumerState<TeacherAttendanceTab> createState() => _TeacherAttendanceTabState();
}

class _TeacherAttendanceTabState extends ConsumerState<TeacherAttendanceTab> {
  ScopedSectionRef? _selectedSection;
  String? _selectedSubjectId;
  String _mode = 'Daily';
  DateTime _date = DateTime.now();

  AttendanceSessionDetailDto? _session;
  final Map<String, String> _statuses = {};
  bool _loadingSession = false;
  bool _saving = false;
  String? _error;

  Future<void> _loadSession(TeacherScopeBundle scope) async {
    final sec = _selectedSection;
    if (sec == null) return;
    if (_mode == 'PeriodWise' && _selectedSubjectId == null) {
      if (sec.subjects.isNotEmpty) {
        _selectedSubjectId = sec.subjects.first.id;
      } else {
        return;
      }
    }

    setState(() {
      _loadingSession = true;
      _error = null;
    });
    try {
      final dateStr = DateFormat('yyyy-MM-dd').format(_date);
      final res = await ref.read(apiClientProvider).getData<AttendanceSessionDetailDto>(
            '/attendance/session',
            queryParameters: {
              'sectionId': sec.sectionId,
              'date': dateStr,
              'mode': _mode,
              if (_mode == 'PeriodWise' && _selectedSubjectId != null)
                'subjectId': _selectedSubjectId,
              'academicYearId': scope.academicYearId,
            },
            parser: (json) => AttendanceSessionDetailDto.fromJson(json as Map<String, dynamic>),
          );
      if (!mounted) return;
      setState(() {
        _session = res;
        _statuses
          ..clear()
          ..addEntries(res.students.map((st) => MapEntry(st.studentId, st.status)));
        _loadingSession = false;
      });
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _error = e.message;
          _loadingSession = false;
        });
      }
    }
  }

  void _markAllPresent() {
    setState(() {
      for (final st in _session?.students ?? const <AttendanceStudentRowDto>[]) {
        if (!st.markedViaLeave) {
          _statuses[st.studentId] = 'Present';
        }
      }
    });
  }

  Future<void> _save(TeacherScopeBundle scope) async {
    final sec = _selectedSection;
    final session = _session;
    if (sec == null || session == null) return;

    setState(() => _saving = true);
    try {
      final dateStr = DateFormat('yyyy-MM-dd').format(_date);
      final saved = await ref.read(apiClientProvider).postData<AttendanceSessionDetailDto>(
            '/attendance/sessions',
            data: {
              'academicYearId': scope.academicYearId,
              'sectionId': sec.sectionId,
              'mode': _mode,
              'attendanceDate': dateStr,
              'subjectId': _mode == 'PeriodWise' ? _selectedSubjectId : null,
              'timetableSlotId': null,
              'records': session.students
                  .map((s) => {
                        'studentId': s.studentId,
                        'status': _statuses[s.studentId] ?? 'Present',
                      })
                  .toList(),
            },
            parser: (json) => AttendanceSessionDetailDto.fromJson(json as Map<String, dynamic>),
          );
      if (!mounted) return;
      setState(() => _session = saved);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Attendance saved!'))),
      );
    } on ApiException catch (e) {
      if (mounted) {
        // The server's message is shown as received (e.g. the 409 for a cancelled period).
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
        // The period was cancelled after this roster was opened: reload it so the
        // cancelled notice appears and saving is switched off.
        if (e.code == 'PERIOD_CANCELLED') _loadSession(scope);
      }
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<void> _showLiveQr() async {
    final sessionId = _session?.sessionId;
    if (sessionId == null) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Save attendance once first to generate a live 60s QR code.'))),
      );
      return;
    }

    try {
      final qr = await ref.read(apiClientProvider).postData<QrCodeResponse>(
            '/attendance/sessions/$sessionId/qr',
            parser: (json) => QrCodeResponse.fromJson(json as Map<String, dynamic>),
          );
      if (!mounted) return;
      await showModalBottomSheet<void>(
        context: context,
        showDragHandle: true,
        isScrollControlled: true,
        builder: (_) => _LiveQrSheet(sessionId: sessionId, initialQr: qr),
      );
    } on ApiException catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final scopeAsync = ref.watch(teacherScopeProvider);
    final t = ref.watch(termsProvider);

    return scopeAsync.when(
      loading: () => const ListSkeleton(),
      error: (e, _) => ErrorStateView(
        message: e.toString(),
        onRetry: () => ref.invalidate(teacherScopeProvider),
      ),
      data: (scope) {
        if (scope.sections.isEmpty) {
          return EmptyStateView(
            icon: Icons.fact_check_outlined,
            title: context.tr('No assigned {sections}', {'sections': t.sections}),
            message: context.tr(
              'Ask your {institute} admin to assign {classes}/subjects to your {teacher} profile.',
              {'institute': t.institute, 'classes': t.classes, 'teacher': t.teacher},
            ),
          );
        }

        if (_selectedSection == null) {
          _selectedSection = scope.sections.first;
          _selectedSubjectId = _selectedSection!.subjects.isNotEmpty
              ? _selectedSection!.subjects.first.id
              : null;
          Future.microtask(() => _loadSession(scope));
        }

        final sec = _selectedSection!;
        final dateLabel = DateFormat('d MMM yyyy').format(_date);
        // Admin cancelled this period for the date: attendance can't be saved.
        final periodCancelled = _session?.isCancelled ?? false;

        return Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
              child: Column(
                children: [
                  DropdownButtonFormField<String>(
                    value: sec.sectionId,
                    decoration: InputDecoration(
                      labelText: context.tr('Assigned {Section}', {'Section': t.Section}),
                      contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                    ),
                    items: scope.sections
                        .map((s) => DropdownMenuItem(value: s.sectionId, child: Text(s.label(t))))
                        .toList(),
                    onChanged: (id) {
                      final next = scope.sections.firstWhere((s) => s.sectionId == id);
                      setState(() {
                        _selectedSection = next;
                        _selectedSubjectId = next.subjects.isNotEmpty ? next.subjects.first.id : null;
                      });
                      _loadSession(scope);
                    },
                  ),
                  const SizedBox(height: 10),
                  Row(
                    children: [
                      Expanded(
                        child: SegmentedButton<String>(
                          segments: [
                            ButtonSegment(value: 'Daily', label: Text(context.tr('Daily'))),
                            ButtonSegment(value: 'PeriodWise', label: Text(context.tr('Period'))),
                          ],
                          selected: {_mode},
                          onSelectionChanged: (sel) {
                            Motion.selectionHaptic();
                            setState(() => _mode = sel.first);
                            _loadSession(scope);
                          },
                        ),
                      ),
                      const SizedBox(width: 8),
                      OutlinedButton.icon(
                        style: OutlinedButton.styleFrom(minimumSize: const Size(0, 44)),
                        onPressed: () async {
                          final picked = await showDatePicker(
                            context: context,
                            initialDate: _date,
                            firstDate: DateTime.now().subtract(const Duration(days: 60)),
                            lastDate: DateTime.now(),
                          );
                          if (picked != null) {
                            setState(() => _date = picked);
                            _loadSession(scope);
                          }
                        },
                        icon: const Icon(Icons.calendar_today_rounded, size: 16),
                        label: Text(dateLabel),
                      ),
                    ],
                  ),
                  if (_mode == 'PeriodWise' && sec.subjects.isNotEmpty) ...[
                    const SizedBox(height: 10),
                    DropdownButtonFormField<String>(
                      value: _selectedSubjectId,
                      decoration: InputDecoration(
                        labelText: context.tr('Subject'),
                        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                      ),
                      items: sec.subjects
                          .map((sub) => DropdownMenuItem(value: sub.id, child: Text(sub.name)))
                          .toList(),
                      onChanged: (val) {
                        setState(() => _selectedSubjectId = val);
                        _loadSession(scope);
                      },
                    ),
                  ],
                  const SizedBox(height: 8),
                  Row(
                    children: [
                      TextButton.icon(
                        onPressed: _session == null || _session!.isLockedForTeacher || periodCancelled ? null : _markAllPresent,
                        icon: const Icon(Icons.done_all_rounded, size: 18),
                        label: Text(context.tr('Mark All Present')),
                      ),
                      const Spacer(),
                      TextButton.icon(
                        onPressed: _showLiveQr,
                        icon: const Icon(Icons.qr_code_2_rounded, size: 18),
                        label: Text(context.tr('60s QR')),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            if (periodCancelled)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: _CancelledPeriodBanner(reason: _session!.cancelReason),
              )
            else if (_session?.isLockedForTeacher == true)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: Card(
                  color: ClassDeskColors.amber.withValues(alpha: 0.14),
                  child: Padding(
                    padding: const EdgeInsets.all(10),
                    child: Text(
                      context.tr(
                        '{Teacher} edit window has closed for this session. Ask an Admin to modify it.',
                        {'Teacher': t.Teacher},
                      ),
                      style: const TextStyle(fontSize: 12.5, fontWeight: FontWeight.w600),
                    ),
                  ),
                ),
              ),
            Expanded(
              child: _loadingSession
                  ? const ListSkeleton()
                  : _error != null
                      ? ErrorStateView(message: _error!, onRetry: () => _loadSession(scope))
                      : _session == null
                          ? const SizedBox.shrink()
                          : ListView.separated(
                              padding: const EdgeInsets.fromLTRB(16, 6, 16, 86),
                              itemCount: _session!.students.length,
                              separatorBuilder: (_, __) => const SizedBox(height: 8),
                              itemBuilder: staggeredItems((_, idx) {
                                final st = _session!.students[idx];
                                final status = _statuses[st.studentId] ?? 'Present';
                                final locked = _session!.isLockedForTeacher || periodCancelled;
                                return Card(
                                  child: Padding(
                                    padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                                    child: Row(
                                      children: [
                                        Expanded(
                                          child: Column(
                                            crossAxisAlignment: CrossAxisAlignment.start,
                                            children: [
                                              Text(
                                                '${st.rollNumber}. ${st.fullName}',
                                                style: Theme.of(context).textTheme.titleMedium,
                                              ),
                                              if (st.markedViaLeave)
                                                Text(
                                                  context.tr('Approved leave'),
                                                  style: const TextStyle(color: ClassDeskColors.violet, fontSize: 11.5),
                                                ),
                                            ],
                                          ),
                                        ),
                                        Wrap(
                                          spacing: 4,
                                          children: [
                                            // $1 is the API value; $2 is the short on-screen code.
                                            for (final opt in [
                                              ('Present', context.tr('P'), ClassDeskColors.emerald),
                                              ('Late', context.tr('L'), ClassDeskColors.amber),
                                              ('Absent', context.tr('A'), ClassDeskColors.rose),
                                              ('Leave', context.tr('LV'), ClassDeskColors.violet),
                                            ])
                                              PressableScale(
                                                enabled: !locked,
                                                scale: 0.88,
                                                child: InkWell(
                                                  borderRadius: BorderRadius.circular(8),
                                                  onTap: locked
                                                      ? null
                                                      : () {
                                                          if (status != opt.$1) Motion.selectionHaptic();
                                                          setState(() => _statuses[st.studentId] = opt.$1);
                                                        },
                                                  // Selected status fills in softly (colour + glow).
                                                  child: AnimatedContainer(
                                                    duration: Motion.ui,
                                                    curve: Motion.enter,
                                                    width: 34,
                                                    height: 32,
                                                    alignment: Alignment.center,
                                                    decoration: BoxDecoration(
                                                      color: status == opt.$1
                                                          ? opt.$3
                                                          : opt.$3.withValues(alpha: 0.12),
                                                      borderRadius: BorderRadius.circular(8),
                                                      boxShadow: status == opt.$1
                                                          ? ClassDeskShadows.glow(opt.$3, strength: 0.7)
                                                          : const [],
                                                    ),
                                                    child: AnimatedDefaultTextStyle(
                                                      duration: Motion.ui,
                                                      style: TextStyle(
                                                        fontSize: 12,
                                                        fontWeight: FontWeight.w700,
                                                        color: status == opt.$1 ? Colors.white : opt.$3,
                                                      ),
                                                      child: Text(opt.$2),
                                                    ),
                                                  ),
                                                ),
                                              ),
                                          ],
                                        ),
                                      ],
                                    ),
                                  ),
                                );
                              }),
                            ),
            ),
            if (_session != null && !_session!.isLockedForTeacher)
              Container(
                padding: const EdgeInsets.fromLTRB(16, 10, 16, 12),
                decoration: BoxDecoration(
                  color: Theme.of(context).colorScheme.surface,
                  border: Border(top: BorderSide(color: Theme.of(context).dividerColor)),
                ),
                child: PressableScale(
                  enabled: !_saving && !periodCancelled,
                  scale: 0.98,
                  child: FilledButton.icon(
                    onPressed: _saving || periodCancelled
                        ? null
                        : () {
                            Motion.primaryHaptic();
                            _save(scope);
                          },
                    icon: const Icon(Icons.save_rounded),
                    label: SoftSwitcher(
                      alignment: Alignment.center,
                      child: Text(
                        _saving ? context.tr('Saving...') : context.tr('Save Attendance'),
                        key: ValueKey(_saving),
                      ),
                    ),
                  ),
                ),
              ),
          ],
        );
      },
    );
  }
}

/// Shown above the roster when the admin cancelled this period for the chosen date.
class _CancelledPeriodBanner extends StatelessWidget {
  const _CancelledPeriodBanner({this.reason});

  final String? reason;

  @override
  Widget build(BuildContext context) {
    final r = reason?.trim() ?? '';
    return Card(
      color: ClassDeskColors.rose.withValues(alpha: 0.1),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Icon(Icons.event_busy_rounded, color: ClassDeskColors.rose, size: 20),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    context.tr('This period is cancelled for this date.'),
                    style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w700),
                  ),
                  if (r.isNotEmpty) ...[
                    const SizedBox(height: 3),
                    Text(
                      context.tr('Reason: {reason}', {'reason': r}),
                      maxLines: 3,
                      overflow: TextOverflow.ellipsis,
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _LiveQrSheet extends ConsumerStatefulWidget {
  const _LiveQrSheet({required this.sessionId, required this.initialQr});

  final String sessionId;
  final QrCodeResponse initialQr;

  @override
  ConsumerState<_LiveQrSheet> createState() => _LiveQrSheetState();
}

class _LiveQrSheetState extends ConsumerState<_LiveQrSheet> {
  late QrCodeResponse _qr = widget.initialQr;
  late int _secondsLeft = _qr.validSeconds;
  Timer? _timer;
  bool _refreshing = false;

  @override
  void initState() {
    super.initState();
    _startTimer();
  }

  void _startTimer() {
    _timer?.cancel();
    _timer = Timer.periodic(const Duration(seconds: 1), (_) {
      final left = _qr.expiresAtUtc.difference(DateTime.now().toUtc()).inSeconds;
      if (mounted) setState(() => _secondsLeft = left < 0 ? 0 : left);
      if (left <= 0) _timer?.cancel();
    });
  }

  Future<void> _regenerate() async {
    setState(() => _refreshing = true);
    try {
      final next = await ref.read(apiClientProvider).postData<QrCodeResponse>(
            '/attendance/sessions/${widget.sessionId}/qr',
            parser: (json) => QrCodeResponse.fromJson(json as Map<String, dynamic>),
          );
      if (!mounted) return;
      setState(() {
        _qr = next;
        _secondsLeft = next.validSeconds;
      });
      _startTimer();
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _refreshing = false);
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final expired = _secondsLeft == 0;
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(20, 4, 20, 22),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Text(context.tr('Live 60s Attendance QR'), style: Theme.of(context).textTheme.titleLarge),
                const Spacer(),
                StatusPill(
                  label: expired ? context.tr('Expired') : context.tr('{n}s left', {'n': _secondsLeft}),
                  color: expired ? ClassDeskColors.rose : ClassDeskColors.emerald,
                ),
              ],
            ),
            const SizedBox(height: 12),
            Card(
              color: ClassDeskColors.indigo.withValues(alpha: 0.08),
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  children: [
                    const Icon(Icons.qr_code_2_rounded, size: 78, color: ClassDeskColors.indigoLight),
                    const SizedBox(height: 8),
                    SelectableText(
                      _qr.payloadString,
                      textAlign: TextAlign.center,
                      style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600),
                    ),
                    const SizedBox(height: 8),
                    Text(
                      context.tr('Students scan this code from the ClassDesk app to mark themselves present before it expires.'),
                      textAlign: TextAlign.center,
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: 14),
            Row(
              children: [
                Expanded(
                  child: OutlinedButton.icon(
                    onPressed: () {
                      Clipboard.setData(ClipboardData(text: _qr.payloadString));
                      ScaffoldMessenger.of(context).showSnackBar(
                        SnackBar(content: Text(context.tr('QR payload copied!'))),
                      );
                    },
                    icon: const Icon(Icons.copy_rounded, size: 18),
                    label: Text(context.tr('Copy Token')),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: FilledButton.icon(
                    onPressed: _refreshing ? null : _regenerate,
                    icon: const Icon(Icons.refresh_rounded, size: 18),
                    label: Text(_refreshing ? context.tr('Refreshing...') : context.tr('New 60s QR')),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
