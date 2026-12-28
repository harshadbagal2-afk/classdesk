import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/institute_modules.dart';
import '../../core/models/mobile_models.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../../core/payments/payment_launcher.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import '../student/student_leaves_screen.dart';
import '../student/student_providers.dart';
import 'parent_providers.dart';

class ParentAttendanceTab extends ConsumerWidget {
  const ParentAttendanceTab({super.key, required this.child});

  final ParentChildDto? child;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final c = child;
    final t = ref.watch(termsProvider);
    if (c == null) {
      return EmptyStateView(
        icon: Icons.family_restroom_outlined,
        title: context.tr('No child selected'),
        message: context.tr(
          'Ask your {institute} admin to link your child to your parent account.',
          {'institute': t.institute},
        ),
      );
    }

    final async = ref.watch(parentChildAttendanceProvider(c.studentId));
    final leavesOn = ref.watch(moduleAccessProvider).has(InstituteModule.leaves);
    return async.when(
      loading: () => const ListSkeleton(header: true),
      error: (e, _) => ErrorStateView(
        message: e.toString(),
        onRetry: () => ref.invalidate(parentChildAttendanceProvider(c.studentId)),
      ),
      data: (summary) => RefreshIndicator(
        onRefresh: () async => ref.refresh(parentChildAttendanceProvider(c.studentId).future),
        child: EntranceScope(
          key: ValueKey(c.studentId),
          child: ListView(
          padding: const EdgeInsets.all(16),
          children: staggered([
            GradientHeroCard(
              animateTitle: true,
              badgeLabel:
                  '${c.classRoomName} · ${t.sectionLabel(c.sectionName)} · ${context.tr('Required ≥ {n}%', {'n': summary.thresholdPercent.round()})}',
              title: context.tr('{n}% Attendance', {'n': summary.percentage.toStringAsFixed(1)}),
              subtitle: context.tr('{present} present · {late} late · {absent} absent · {leave} leave', {
                'present': summary.presentCount,
                'late': summary.lateCount,
                'absent': summary.absentCount,
                'leave': summary.leaveCount,
              }),
              trailing: AttendanceRing(
                percent: summary.percentage,
                isLow: summary.isLowAttendance,
                size: 68,
              ),
              bottom: leavesOn
                  ? SizedBox(
                      width: double.infinity,
                      child: FilledButton.icon(
                        style: FilledButton.styleFrom(
                          backgroundColor: Colors.white.withValues(alpha: 0.18),
                          foregroundColor: Colors.white,
                        ),
                        onPressed: () => Navigator.of(context).push(
                          MaterialPageRoute<void>(
                            builder: (_) => StudentLeavesScreen(childStudentId: c.studentId),
                          ),
                        ),
                        icon: const Icon(Icons.event_note_rounded),
                        label: Text(context.tr('Apply / Track Leave for {name}', {'name': c.fullName.split(' ').first})),
                      ),
                    )
                  : null,
            ),
            if (summary.isLowAttendance) ...[
              const SizedBox(height: 12),
              Card(
                color: ClassDeskColors.rose.withValues(alpha: 0.12),
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Text(
                    context.tr(
                      'Attendance alert: below the {institute} requirement. Please apply leave in advance for planned absences.',
                      {'institute': t.institute},
                    ),
                    style: const TextStyle(color: ClassDeskColors.rose, fontSize: 12.5, fontWeight: FontWeight.w600),
                  ),
                ),
              ),
            ],
            const SizedBox(height: 18),
            SectionHeader(title: context.tr('Subject-Wise Attendance')),
            const SizedBox(height: 10),
            if (summary.subjectBreakdown.isEmpty)
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Text(context.tr('No period-wise subject attendance recorded yet.')),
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
                        ],
                      ),
                    ),
                  ),
                );
              }),
            const SizedBox(height: 18),
            SectionHeader(title: context.tr('Recent Attendance Log')),
            const SizedBox(height: 10),
            ...summary.calendar.take(15).map((entry) {
              final color = switch (entry.status.toLowerCase()) {
                'present' => ClassDeskColors.emerald,
                'late' => ClassDeskColors.amber,
                'absent' => ClassDeskColors.rose,
                'leave' => ClassDeskColors.violet,
                _ => ClassDeskColors.lightMuted,
              };
              return Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Card(
                  child: ListTile(
                    title: Text(entry.date, style: const TextStyle(fontWeight: FontWeight.w600)),
                    subtitle: Text(entry.subjectName ?? context.tr(entry.mode)),
                    trailing: StatusPill(label: context.tr(entry.status), color: color),
                  ),
                ),
              );
            }),
          ]),
          ),
        ),
      ),
    );
  }
}

class ParentAcademicsTab extends ConsumerStatefulWidget {
  const ParentAcademicsTab({super.key, required this.child});

  final ParentChildDto? child;

  /// The features this tab shows — timetable, homework, results — in its order.
  static const modules = [InstituteModule.timetable, InstituteModule.homework, InstituteModule.marks];

  @override
  ConsumerState<ParentAcademicsTab> createState() => _ParentAcademicsTabState();
}

class _ParentAcademicsTabState extends ConsumerState<ParentAcademicsTab> {
  int _mode = 0; // 0 Timetable, 1 Homework, 2 Results (the positions in ParentAcademicsTab.modules)
  String _selectedDay = 'Monday';

  static const _weekDays = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

  @override
  void initState() {
    super.initState();
    final idx = DateTime.now().weekday - 1;
    if (idx >= 0 && idx < _weekDays.length) _selectedDay = _weekDays[idx];
  }

  Future<void> _downloadReportCard(String studentId, ExamResultGroupDto g, {required bool share}) async {
    try {
      final bytes = await ref.read(apiClientProvider).downloadBytes(
            '/parent/children/$studentId/report-card',
            queryParameters: {'examTypeId': g.examTypeId},
          );
      final name = 'ReportCard-${g.examTypeName.replaceAll(' ', '_')}.pdf';
      if (share) {
        await FileHelper.shareBytes(bytes, name, text: '${ref.read(termsProvider).ReportCard} — ${g.examTypeName}');
      } else {
        await FileHelper.openBytes(bytes, name);
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.child;
    final t = ref.watch(termsProvider);
    if (c == null) {
      return EmptyStateView(
        icon: Icons.school_outlined,
        title: context.tr('No child selected'),
        message: context.tr('Select a linked child above to view timetable, homework, and results.'),
      );
    }

    // Only the parts switched on for the institute (the parent shell hides this tab when none is).
    final access = ref.watch(moduleAccessProvider);
    final modes = [
      for (var i = 0; i < ParentAcademicsTab.modules.length; i++)
        if (access.has(ParentAcademicsTab.modules[i])) i,
    ];
    final mode = modes.contains(_mode) ? _mode : (modes.isEmpty ? 0 : modes.first);
    final labels = [context.tr('Timetable'), context.tr('Homework'), context.tr('Results')];

    return Column(
      children: [
        if (modes.length > 1)
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: SegmentedButton<int>(
              segments: [
                for (final m in modes) ButtonSegment(value: m, label: Text(labels[m])),
              ],
              selected: {mode},
              onSelectionChanged: (s) {
                Motion.selectionHaptic();
                setState(() => _mode = s.first);
              },
            ),
          )
        else
          const SizedBox(height: 8),
        if (mode == 0)
          SizedBox(
            height: 44,
            child: ListView.separated(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              scrollDirection: Axis.horizontal,
              itemCount: _weekDays.length,
              separatorBuilder: (_, __) => const SizedBox(width: 8),
              itemBuilder: (_, idx) {
                final d = _weekDays[idx];
                return ChoiceChip(
                  label: Text(context.tr(d.substring(0, 3))),
                  selected: _selectedDay == d,
                  onSelected: (_) {
                    if (_selectedDay != d) Motion.selectionHaptic();
                    setState(() => _selectedDay = d);
                  },
                );
              },
            ),
          ),
        Expanded(
          child: switch (mode) {
            0 => ref.watch(parentChildTimetableProvider(c.studentId)).when(
                loading: () => const ListSkeleton(),
                error: (e, _) => ErrorStateView(
                  message: e.toString(),
                  onRetry: () => ref.invalidate(parentChildTimetableProvider(c.studentId)),
                ),
                data: (slots) {
                  final daySlots = slots
                      .where((s) => s.dayOfWeek.toLowerCase() == _selectedDay.toLowerCase())
                      .toList()
                    ..sort((a, b) => a.periodNumber.compareTo(b.periodNumber));
                  final now = DateTime.now().weekday - 1;
                  final isToday = now >= 0 && now < _weekDays.length && _weekDays[now] == _selectedDay;
                  return ListView(
                    key: ValueKey(_selectedDay),
                    padding: const EdgeInsets.all(16),
                    children: [
                      // Names the date, since substitutes / cancelled periods shown are for it.
                      SectionHeader(
                        title: context.tr(_selectedDay),
                        subtitle: timetableDaySubtitle(context, _selectedDay, daySlots.length),
                      ),
                      const SizedBox(height: 10),
                      TimetableStripCard(
                        slots: daySlots,
                        highlightNow: isToday,
                        emptyText: context.tr('No classes scheduled on {day}.', {'day': context.tr(_selectedDay)}),
                      ),
                    ],
                  );
                },
              ),
            1 => ref.watch(parentChildHomeworkProvider(c.studentId)).when(
                loading: () => const ListSkeleton(),
                error: (e, _) => ErrorStateView(
                  message: e.toString(),
                  onRetry: () => ref.invalidate(parentChildHomeworkProvider(c.studentId)),
                ),
                data: (items) {
                  if (items.isEmpty) {
                    return EmptyStateView(
                      icon: Icons.assignment_outlined,
                      title: context.tr('No homework assigned yet'),
                      message: context.tr('Your child’s assignments and submission statuses appear here.'),
                    );
                  }
                  final fmt = DateFormat('d MMM, h:mm a');
                  return ListView.separated(
                    padding: const EdgeInsets.all(16),
                    itemCount: items.length,
                    separatorBuilder: (_, __) => const SizedBox(height: 10),
                    itemBuilder: staggeredItems((ctx, i) {
                      final hw = items[i];
                      final st = (hw.myStatus ?? 'PENDING').toUpperCase();
                      final color = switch (st) {
                        'GRADED' => ClassDeskColors.emerald,
                        'SUBMITTED' => ClassDeskColors.indigoLight,
                        'LATE' => ClassDeskColors.amber,
                        _ => ClassDeskColors.rose,
                      };
                      return Card(
                        child: ListTile(
                          title: Text(hw.title, style: Theme.of(ctx).textTheme.titleMedium),
                          subtitle: Text(
                            '${hw.subjectName} · ${context.tr('Due {date}', {'date': fmt.format(hw.dueAtUtc.toLocal())})}'
                            '${hw.myMarks != null ? '\n${context.tr('Score: {score}', {'score': hw.myMarks})}' : ''}',
                          ),
                          isThreeLine: hw.myMarks != null,
                          trailing: StatusPill(label: context.tr(st), color: color),
                        ),
                      );
                    }),
                  );
                },
              ),
            _ => ref.watch(parentChildMarksProvider(c.studentId)).when(
                loading: () => const ListSkeleton(),
                error: (e, _) => ErrorStateView(
                  message: e.toString(),
                  onRetry: () => ref.invalidate(parentChildMarksProvider(c.studentId)),
                ),
                data: (progress) {
                  if (progress.examResults.isEmpty) {
                    return EmptyStateView(
                      icon: Icons.insights_rounded,
                      title: context.tr('No published results yet'),
                      message: context.tr(
                        'Results and downloadable {reportCard} PDFs appear once {teachers} enter marks.',
                        {'reportCard': t.reportCard, 'teachers': t.teachers},
                      ),
                    );
                  }
                  return ListView.separated(
                    padding: const EdgeInsets.all(16),
                    itemCount: progress.examResults.length,
                    separatorBuilder: (_, __) => const SizedBox(height: 12),
                    itemBuilder: staggeredItems((ctx, i) {
                      final g = progress.examResults[i];
                      return Card(
                        child: Padding(
                          padding: const EdgeInsets.all(16),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Expanded(child: Text(g.examTypeName, style: Theme.of(ctx).textTheme.titleLarge)),
                                  StatusPill(
                                    label: '${g.percentage.toStringAsFixed(1)}% · ${g.overallGrade}',
                                    color: g.passed ? ClassDeskColors.emerald : ClassDeskColors.rose,
                                  ),
                                ],
                              ),
                              const SizedBox(height: 10),
                              ...g.subjects.map((sub) => Padding(
                                    padding: const EdgeInsets.symmetric(vertical: 5),
                                    child: Row(
                                      children: [
                                        Expanded(child: Text(sub.subjectName)),
                                        Text('${sub.marksObtained.toStringAsFixed(1)}/${sub.maxMarks.toStringAsFixed(0)}'),
                                        const SizedBox(width: 8),
                                        Text(
                                          sub.gradeCode,
                                          style: TextStyle(
                                            fontWeight: FontWeight.w700,
                                            color: sub.passed ? ClassDeskColors.emerald : ClassDeskColors.rose,
                                          ),
                                        ),
                                      ],
                                    ),
                                  )),
                              const SizedBox(height: 10),
                              Row(
                                children: [
                                  Expanded(
                                    child: FilledButton.icon(
                                      onPressed: () => _downloadReportCard(c.studentId, g, share: false),
                                      icon: const Icon(Icons.picture_as_pdf_rounded, size: 18),
                                      label: Text(context.tr('{ReportCard} PDF', {'ReportCard': t.ReportCard})),
                                    ),
                                  ),
                                  const SizedBox(width: 10),
                                  IconButton.outlined(
                                    onPressed: () => _downloadReportCard(c.studentId, g, share: true),
                                    icon: const Icon(Icons.share_rounded),
                                  ),
                                ],
                              ),
                            ],
                          ),
                        ),
                      );
                    }),
                  );
                },
              ),
          },
        ),
      ],
    );
  }
}

class ParentFeesTab extends ConsumerStatefulWidget {
  const ParentFeesTab({super.key, required this.child});

  final ParentChildDto? child;

  @override
  ConsumerState<ParentFeesTab> createState() => _ParentFeesTabState();
}

class _ParentFeesTabState extends ConsumerState<ParentFeesTab> {
  bool _paying = false;

  Future<void> _payChildFees(StudentFeeLedgerDto ledger) async {
    final ids = ledger.invoices.where((i) => i.dueMinor > 0).map((i) => i.id).toList();
    if (ids.isEmpty) return;

    setState(() => _paying = true);
    try {
      final api = ref.read(apiClientProvider);
      final user = ref.read(authControllerProvider).user;
      final order = await api.postData<PaymentOrderSession>(
        '/fees/payments/razorpay/order',
        data: {'invoiceIds': ids},
        parser: (json) => PaymentOrderSession.fromJson(json as Map<String, dynamic>),
      );
      if (!mounted) return;
      final result = await ref.read(paymentLauncherProvider).openCheckout(
            context: context,
            order: order,
            customerName: user?.fullName ?? 'Parent',
            customerEmail: user?.email,
            customerPhone: user?.phone,
          );
      if (!mounted || result.cancelled || !result.success || result.gatewayPaymentId == null) return;

      await api.postData<dynamic>(
        '/fees/payments/razorpay/verify',
        data: {
          'gatewayOrderId': order.gatewayOrderId,
          'gatewayPaymentId': result.gatewayPaymentId,
          'signature': result.signature ?? '',
        },
        parser: (json) => json,
      );
      ref.invalidate(parentChildFeesProvider(ledger.studentId));
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Fee payment verified & receipt issued!'))),
        );
      }
    } on ApiException catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e.code == 'INVALID_SIGNATURE'
                  ? context.tr('Live Cashfree verification requires backend Cashfree keys (sandbox signature mismatch).')
                  : e.message,
            ),
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _paying = false);
    }
  }

  Future<void> _downloadReceipt(PaymentDto p, {required bool share}) async {
    try {
      final bytes = await ref.read(apiClientProvider).downloadBytes('/fees/receipts/${p.id}/pdf');
      final name = 'Receipt-${p.receiptNumber ?? p.id}.pdf';
      if (share) {
        await FileHelper.shareBytes(bytes, name, text: 'Fee Receipt ${p.receiptNumber ?? ''}');
      } else {
        await FileHelper.openBytes(bytes, name);
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.child;
    if (c == null) {
      return EmptyStateView(
        icon: Icons.payments_outlined,
        title: context.tr('No child selected'),
        message: context.tr('Select a child above to view fee dues and receipts.'),
      );
    }

    final async = ref.watch(parentChildFeesProvider(c.studentId));
    final fmt = DateFormat('d MMM yyyy');

    return async.when(
      loading: () => const ListSkeleton(header: true),
      error: (e, _) => ErrorStateView(
        message: e.toString(),
        onRetry: () => ref.invalidate(parentChildFeesProvider(c.studentId)),
      ),
      data: (ledger) => RefreshIndicator(
        onRefresh: () async => ref.refresh(parentChildFeesProvider(c.studentId).future),
        child: EntranceScope(
          key: ValueKey(c.studentId),
          child: ListView(
          padding: const EdgeInsets.all(16),
          children: staggered([
            GradientHeroCard(
              animateTitle: true,
              badgeLabel: '${c.fullName} · ${context.tr('Secure checkout')}',
              title: MoneyFormat.formatPaise(ledger.totalPendingMinor),
              subtitle: context.tr('Paid {paid} of {total}', {
                'paid': MoneyFormat.formatPaise(ledger.totalPaidMinor),
                'total': MoneyFormat.formatPaise(ledger.totalExpectedMinor),
              }),
              bottom: ledger.totalPendingMinor > 0
                  ? FilledButton.icon(
                      style: FilledButton.styleFrom(
                        backgroundColor: Colors.white,
                        foregroundColor: ClassDeskColors.indigo,
                      ),
                      onPressed: _paying ? null : () => _payChildFees(ledger),
                      icon: const Icon(Icons.lock_rounded, size: 18),
                      label: Text(_paying ? context.tr('Preparing Checkout...') : context.tr('Pay Pending Dues')),
                    )
                  : null,
            ),
            const SizedBox(height: 18),
            SectionHeader(title: context.tr('Invoices')),
            const SizedBox(height: 10),
            ...ledger.invoices.map((inv) => Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: Card(
                    child: ListTile(
                      title: Text(inv.invoiceNumber, style: Theme.of(context).textTheme.titleMedium),
                      subtitle: Text(context.tr('Due {date}', {'date': inv.dueDate})),
                      trailing: Column(
                        mainAxisAlignment: MainAxisAlignment.center,
                        crossAxisAlignment: CrossAxisAlignment.end,
                        children: [
                          Text(MoneyFormat.formatPaise(inv.dueMinor > 0 ? inv.dueMinor : inv.paidMinor),
                              style: const TextStyle(fontWeight: FontWeight.w700)),
                          StatusPill(
                            label: context.tr(inv.status),
                            color: inv.status == 'Paid'
                                ? ClassDeskColors.emerald
                                : inv.status == 'Overdue'
                                    ? ClassDeskColors.rose
                                    : ClassDeskColors.amber,
                          ),
                        ],
                      ),
                    ),
                  ),
                )),
            const SizedBox(height: 18),
            SectionHeader(title: context.tr('Receipts')),
            const SizedBox(height: 10),
            ...ledger.payments.map((p) => Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: Card(
                    child: ListTile(
                      title: Text(MoneyFormat.formatPaise(p.amountMinor),
                          style: Theme.of(context).textTheme.titleMedium),
                      subtitle: Text(
                          '${p.receiptNumber ?? context.tr(p.mode)} · ${p.paidAtUtc != null ? fmt.format(p.paidAtUtc!.toLocal()) : context.tr(p.status)}'),
                      trailing: p.status == 'Succeeded'
                          ? Row(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                IconButton(
                                  onPressed: () => _downloadReceipt(p, share: false),
                                  icon: const Icon(Icons.picture_as_pdf_rounded),
                                ),
                                IconButton(
                                  onPressed: () => _downloadReceipt(p, share: true),
                                  icon: const Icon(Icons.share_rounded),
                                ),
                              ],
                            )
                          : StatusPill(label: context.tr(p.status), color: ClassDeskColors.amber),
                    ),
                  ),
                )),
          ]),
          ),
        ),
      ),
    );
  }
}
