import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'student_providers.dart';

class StudentAttendanceTab extends ConsumerStatefulWidget {
  const StudentAttendanceTab({super.key});

  @override
  ConsumerState<StudentAttendanceTab> createState() => _StudentAttendanceTabState();
}

class _StudentAttendanceTabState extends ConsumerState<StudentAttendanceTab> {
  late DateTime _month = DateTime(DateTime.now().year, DateTime.now().month);

  void _shiftMonth(int delta) {
    Motion.selectionHaptic();
    setState(() => _month = DateTime(_month.year, _month.month + delta));
  }

  Future<void> _openQrCheckIn() async {
    final checkedIn = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => const _QrCheckInSheet(),
    );
    if (checkedIn == true) {
      ref.invalidate(studentAttendanceProvider((month: _month.month, year: _month.year)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final args = (month: _month.month, year: _month.year);
    final summaryAsync = ref.watch(studentAttendanceProvider(args));
    final t = ref.watch(termsProvider);
    final monthLabel = DateFormat('MMMM yyyy').format(_month);

    return summaryAsync.when(
      loading: () => const ListSkeleton(header: true, itemCount: 4, itemHeight: 96),
      error: (e, _) => ErrorStateView(
        message: e.toString(),
        onRetry: () => ref.invalidate(studentAttendanceProvider(args)),
      ),
      data: (summary) {
        return RefreshIndicator(
          onRefresh: () async => ref.refresh(studentAttendanceProvider(args).future),
          child: EntranceScope(
            child: ListView(
            padding: const EdgeInsets.all(16),
            children: staggered([
              GradientHeroCard(
                animateTitle: true,
                badgeLabel: context.tr('Required ≥ {percent}%', {'percent': summary.thresholdPercent.round()}),
                title: context.tr('{percent}% Attendance', {'percent': summary.percentage.toStringAsFixed(1)}),
                subtitle: context.tr('{present} present · {late} late · {absent} absent · {leave} leave', {
                  'present': summary.presentCount,
                  'late': summary.lateCount,
                  'absent': summary.absentCount,
                  'leave': summary.leaveCount,
                }),
                trailing: AttendanceRing(
                  percent: summary.percentage,
                  isLow: summary.isLowAttendance,
                  size: 70,
                ),
                bottom: SizedBox(
                  width: double.infinity,
                  child: FilledButton.icon(
                    style: FilledButton.styleFrom(
                      backgroundColor: Colors.white.withValues(alpha: 0.18),
                      foregroundColor: Colors.white,
                    ),
                    onPressed: _openQrCheckIn,
                    icon: const Icon(Icons.qr_code_scanner_rounded),
                    label: Text(context.tr('Scan / Enter 60s QR Check-In')),
                  ),
                ),
              ),
              if (summary.isLowAttendance) ...[
                const SizedBox(height: 12),
                Card(
                  color: ClassDeskColors.rose.withValues(alpha: 0.12),
                  child: Padding(
                    padding: const EdgeInsets.all(12),
                    child: Row(
                      children: [
                        const Icon(Icons.warning_amber_rounded, color: ClassDeskColors.rose),
                        const SizedBox(width: 10),
                        Expanded(
                          child: Text(
                            context.tr(
                              'Your attendance is below the {institute} threshold. Avoid unexcused absences and apply leave in advance.',
                              {'institute': t.institute},
                            ),
                            style: const TextStyle(color: ClassDeskColors.rose, fontSize: 12.5, fontWeight: FontWeight.w600),
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
              ],
              const SizedBox(height: 16),
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  IconButton.filledTonal(
                    onPressed: () => _shiftMonth(-1),
                    icon: const Icon(Icons.chevron_left_rounded),
                  ),
                  Text(monthLabel, style: Theme.of(context).textTheme.titleMedium),
                  IconButton.filledTonal(
                    onPressed: () => _shiftMonth(1),
                    icon: const Icon(Icons.chevron_right_rounded),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              _MonthlyCalendarGrid(month: _month, entries: summary.calendar),
              const SizedBox(height: 18),
              SectionHeader(title: context.tr('Subject-Wise Breakdown')),
              const SizedBox(height: 10),
              if (summary.subjectBreakdown.isEmpty)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Text(context.tr('No period-wise subject attendance recorded for this month yet.')),
                  ),
                )
              else
                ...summary.subjectBreakdown.map((sub) {
                  final color = sub.percentage < summary.thresholdPercent
                      ? ClassDeskColors.rose
                      : ClassDeskColors.emerald;
                  return Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Card(
                      child: Padding(
                        padding: const EdgeInsets.all(14),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Row(
                              mainAxisAlignment: MainAxisAlignment.spaceBetween,
                              children: [
                                Text(sub.subjectName, style: Theme.of(context).textTheme.titleMedium),
                                StatusPill(label: '${sub.percentage.toStringAsFixed(1)}%', color: color),
                              ],
                            ),
                            const SizedBox(height: 8),
                            AnimatedProgressBar(
                              value: (sub.percentage / 100).clamp(0.0, 1.0),
                              height: 8,
                              color: color,
                              trackColor: color.withValues(alpha: 0.14),
                              delay: const Duration(milliseconds: 120),
                            ),
                            const SizedBox(height: 6),
                            Text(
                              context.tr('P: {present} · L: {late} · A: {absent} · Leave: {leave} ({total} sessions)', {
                                'present': sub.present,
                                'late': sub.late,
                                'absent': sub.absent,
                                'leave': sub.leave,
                                'total': sub.total,
                              }),
                              style: Theme.of(context).textTheme.bodySmall,
                            ),
                          ],
                        ),
                      ),
                    ),
                  );
                }),
            ]),
            ),
          ),
        );
      },
    );
  }
}

class _MonthlyCalendarGrid extends StatelessWidget {
  const _MonthlyCalendarGrid({required this.month, required this.entries});

  final DateTime month;
  final List<AttendanceCalendarEntry> entries;

  Color _statusColor(String status) => switch (status.toLowerCase()) {
        'present' => ClassDeskColors.emerald,
        'late' => ClassDeskColors.amber,
        'absent' => ClassDeskColors.rose,
        'leave' => ClassDeskColors.violet,
        _ => Colors.transparent,
      };

  @override
  Widget build(BuildContext context) {
    final daysInMonth = DateUtils.getDaysInMonth(month.year, month.month);
    final firstWeekdayOffset = DateTime(month.year, month.month, 1).weekday - 1; // Mon=0
    final byDay = <int, String>{};
    for (final e in entries) {
      final parsed = DateTime.tryParse(e.date);
      if (parsed != null && parsed.year == month.year && parsed.month == month.month) {
        byDay[parsed.day] = e.status;
      }
    }

    // One key for the whole row: single letters like 'T' would be ambiguous (Tue/Thu).
    final headers = context.tr('M T W T F S S').split(' ');
    final totalCells = firstWeekdayOffset + daysInMonth;

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          children: [
            Row(
              children: headers
                  .map((h) => Expanded(
                        child: Text(
                          h,
                          textAlign: TextAlign.center,
                          style: Theme.of(context).textTheme.bodySmall?.copyWith(fontWeight: FontWeight.w700),
                        ),
                      ))
                  .toList(),
            ),
            const SizedBox(height: 8),
            GridView.builder(
              shrinkWrap: true,
              physics: const NeverScrollableScrollPhysics(),
              gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                crossAxisCount: 7,
                mainAxisSpacing: 6,
                crossAxisSpacing: 6,
              ),
              itemCount: totalCells,
              itemBuilder: (_, idx) {
                if (idx < firstWeekdayOffset) return const SizedBox.shrink();
                final day = idx - firstWeekdayOffset + 1;
                final status = byDay[day];
                final color = status != null ? _statusColor(status) : Colors.transparent;
                return Container(
                  alignment: Alignment.center,
                  decoration: BoxDecoration(
                    color: status != null ? color.withValues(alpha: 0.2) : null,
                    borderRadius: BorderRadius.circular(10),
                    border: status != null
                        ? Border.all(color: color.withValues(alpha: 0.6))
                        : null,
                  ),
                  child: Text(
                    '$day',
                    style: TextStyle(
                      fontSize: 12.5,
                      fontWeight: status != null ? FontWeight.w700 : FontWeight.w400,
                      color: status != null ? color : null,
                    ),
                  ),
                );
              },
            ),
            const SizedBox(height: 12),
            Wrap(
              spacing: 12,
              runSpacing: 6,
              children: [
                StatusPill(label: context.tr('Present'), color: ClassDeskColors.emerald),
                StatusPill(label: context.tr('Late'), color: ClassDeskColors.amber),
                StatusPill(label: context.tr('Absent'), color: ClassDeskColors.rose),
                StatusPill(label: context.tr('Leave'), color: ClassDeskColors.violet),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _QrCheckInSheet extends ConsumerStatefulWidget {
  const _QrCheckInSheet();

  @override
  ConsumerState<_QrCheckInSheet> createState() => _QrCheckInSheetState();
}

class _QrCheckInSheetState extends ConsumerState<_QrCheckInSheet> {
  final _payloadCtrl = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _payloadCtrl.dispose();
    super.dispose();
  }

  /// Parses QR payload formatted either as JSON `{"sessionId":"...","qrToken":"..."}`
  /// or pipe-delimited `sessionId|qrToken`.
  Future<void> _submit() async {
    final raw = _payloadCtrl.text.trim();
    if (raw.isEmpty) {
      setState(() => _error = context.tr(
            "Enter the code shown under your {teacher}'s QR.",
            {'teacher': ref.read(termsProvider).teacher},
          ));
      return;
    }

    String? sessionId;
    String? qrToken;
    try {
      if (raw.startsWith('{')) {
        final decoded = jsonDecode(raw) as Map<String, dynamic>;
        sessionId = decoded['sessionId']?.toString();
        qrToken = decoded['qrToken']?.toString();
      } else if (raw.contains('|')) {
        final parts = raw.split('|');
        if (parts.length >= 2) {
          sessionId = parts[0].trim();
          qrToken = parts[1].trim();
        }
      }
    } catch (_) {}

    if (sessionId == null || sessionId.isEmpty || qrToken == null || qrToken.isEmpty) {
      setState(() => _error = context.tr("That code doesn't look right. Check it and try again."));
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            '/attendance/qr/check-in',
            data: {'sessionId': sessionId, 'qrToken': qrToken},
            parser: (json) => json,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr("You're marked present."))),
      );
      Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = ref.watch(termsProvider);
    return SafeArea(
      child: Padding(
        padding: EdgeInsets.fromLTRB(
          20,
          4,
          20,
          MediaQuery.of(context).viewInsets.bottom + 20,
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(context.tr('QR check-in'), style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 6),
            Text(
              context.tr("Type the code shown under your {teacher}'s QR. It changes every 60 seconds.", {'teacher': t.teacher}),
              style: Theme.of(context).textTheme.bodySmall,
            ),
            const SizedBox(height: 14),
            if (_error != null) ...[
              Text(_error!, style: const TextStyle(color: ClassDeskColors.rose, fontSize: 13)),
              const SizedBox(height: 10),
            ],
            TextField(
              controller: _payloadCtrl,
              maxLines: 2,
              decoration: InputDecoration(
                labelText: context.tr('Check-in code'),
                prefixIcon: const Icon(Icons.qr_code_rounded),
              ),
            ),
            const SizedBox(height: 16),
            FilledButton.icon(
              onPressed: _busy ? null : _submit,
              icon: const Icon(Icons.check_circle_outline_rounded),
              label: Text(_busy ? context.tr('Checking…') : context.tr('Mark me present')),
            ),
          ],
        ),
      ),
    );
  }
}
