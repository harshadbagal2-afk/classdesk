import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/mobile_models.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../../core/payments/payment_launcher.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'exam_runner_screen.dart';
import 'student_providers.dart';

class StudentResultsScreen extends ConsumerWidget {
  const StudentResultsScreen({super.key});

  Future<void> _downloadReportCard(
    BuildContext context,
    WidgetRef ref,
    ExamResultGroupDto group, {
    required bool share,
  }) async {
    try {
      final bytes = await ref.read(apiClientProvider).downloadBytes(
            '/marks/my-report-card',
            queryParameters: {'examTypeId': group.examTypeId},
          );
      final name = 'ClassDesk-ReportCard-${group.examTypeName.replaceAll(' ', '_')}.pdf';
      if (share) {
        await FileHelper.shareBytes(bytes, name, text: '${ref.read(termsProvider).ReportCard} — ${group.examTypeName}');
      } else {
        await FileHelper.openBytes(bytes, name);
      }
    } on ApiException catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
      }
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(studentResultsProvider);
    final t = ref.watch(termsProvider);

    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Results & {ReportCards}', {'ReportCards': t.ReportCards}))),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(studentResultsProvider),
        ),
        data: (progress) {
          if (progress.examResults.isEmpty) {
            return EmptyStateView(
              icon: Icons.insights_rounded,
              title: context.tr('No results published yet'),
              message: t.isCoaching
                  ? context.tr('Marks from tests and online exams will appear here once published.')
                  : context.tr('Marks from class tests and online exams will appear here once published.'),
            );
          }

          return RefreshIndicator(
            onRefresh: () async => ref.refresh(studentResultsProvider.future),
            child: EntranceScope(
              child: ListView(
              padding: const EdgeInsets.all(16),
              children: staggered([
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(context.tr('Performance Progress'), style: Theme.of(context).textTheme.titleMedium),
                        const SizedBox(height: 12),
                        ...progress.examResults.map((g) => Padding(
                              padding: const EdgeInsets.only(bottom: 10),
                              child: Row(
                                children: [
                                  SizedBox(
                                    width: 96,
                                    child: Text(g.examTypeName,
                                        overflow: TextOverflow.ellipsis,
                                        style: Theme.of(context).textTheme.bodySmall),
                                  ),
                                  Expanded(
                                    child: AnimatedProgressBar(
                                      value: (g.percentage / 100).clamp(0.0, 1.0),
                                      height: 10,
                                      color: g.passed ? ClassDeskColors.emerald : ClassDeskColors.rose,
                                      trackColor: Theme.of(context).progressIndicatorTheme.linearTrackColor ??
                                          ClassDeskColors.ink100,
                                      delay: const Duration(milliseconds: 120),
                                    ),
                                  ),
                                  const SizedBox(width: 10),
                                  SizedBox(
                                    width: 48,
                                    child: CountUpText(
                                      '${g.percentage.toStringAsFixed(0)}%',
                                      delay: const Duration(milliseconds: 120),
                                      textAlign: TextAlign.right,
                                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 12.5),
                                    ),
                                  ),
                                ],
                              ),
                            )),
                      ],
                    ),
                  ),
                ),
                const SizedBox(height: 16),
                ...progress.examResults.map((g) => Padding(
                      padding: const EdgeInsets.only(bottom: 14),
                      child: Card(
                        child: Padding(
                          padding: const EdgeInsets.all(16),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(g.examTypeName, style: Theme.of(context).textTheme.titleLarge),
                                  ),
                                  StatusPill(
                                    label: '${g.overallGrade} · ${g.passed ? context.tr('PASS') : context.tr('FAIL')}',
                                    color: g.passed ? ClassDeskColors.emerald : ClassDeskColors.rose,
                                  ),
                                ],
                              ),
                              const SizedBox(height: 4),
                              Text(
                                context.tr('Total: {obtained} / {max} ({percent}%)', {
                                  'obtained': g.totalObtained.toStringAsFixed(1),
                                  'max': g.totalMax.toStringAsFixed(0),
                                  'percent': g.percentage.toStringAsFixed(1),
                                }),
                                style: Theme.of(context).textTheme.bodySmall,
                              ),
                              const SizedBox(height: 12),
                              const Divider(),
                              ...g.subjects.map((sub) => Padding(
                                    padding: const EdgeInsets.symmetric(vertical: 8),
                                    child: Row(
                                      children: [
                                        Expanded(child: Text(sub.subjectName)),
                                        Text(
                                          sub.isAbsent
                                              ? context.tr('Absent')
                                              : '${sub.marksObtained.toStringAsFixed(1)} / ${sub.maxMarks.toStringAsFixed(0)}',
                                          style: const TextStyle(fontWeight: FontWeight.w600),
                                        ),
                                        const SizedBox(width: 10),
                                        SizedBox(
                                          width: 36,
                                          child: Text(
                                            sub.gradeCode,
                                            textAlign: TextAlign.right,
                                            style: TextStyle(
                                              fontWeight: FontWeight.w700,
                                              color: sub.passed ? ClassDeskColors.emerald : ClassDeskColors.rose,
                                            ),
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
                                      onPressed: () => _downloadReportCard(context, ref, g, share: false),
                                      icon: const Icon(Icons.picture_as_pdf_rounded, size: 18),
                                      label: Text(context.tr('{ReportCard} PDF', {'ReportCard': t.ReportCard})),
                                    ),
                                  ),
                                  const SizedBox(width: 10),
                                  IconButton.outlined(
                                    tooltip: context.tr('Share {ReportCard}', {'ReportCard': t.ReportCard}),
                                    onPressed: () => _downloadReportCard(context, ref, g, share: true),
                                    icon: const Icon(Icons.share_rounded),
                                  ),
                                ],
                              ),
                            ],
                          ),
                        ),
                      ),
                    )),
              ]),
              ),
            ),
          );
        },
      ),
    );
  }
}

class StudentFeesScreen extends ConsumerStatefulWidget {
  const StudentFeesScreen({super.key});

  @override
  ConsumerState<StudentFeesScreen> createState() => _StudentFeesScreenState();
}

class _StudentFeesScreenState extends ConsumerState<StudentFeesScreen> {
  final Set<String> _selectedInvoiceIds = {};
  bool _paying = false;

  Future<void> _startCashfreeCheckout(StudentFeeLedgerDto ledger) async {
    final ids = _selectedInvoiceIds.isNotEmpty
        ? _selectedInvoiceIds.toList()
        : ledger.invoices.where((i) => i.dueMinor > 0).map((i) => i.id).toList();
    if (ids.isEmpty) return;

    setState(() => _paying = true);
    try {
      final api = ref.read(apiClientProvider);
      final user = ref.read(authControllerProvider).user;

      // Always calculate payable amount strictly on the backend!
      final order = await api.postData<PaymentOrderSession>(
        '/fees/payments/razorpay/order',
        data: {'invoiceIds': ids},
        parser: (json) => PaymentOrderSession.fromJson(json as Map<String, dynamic>),
      );

      if (!mounted) return;
      final launcher = ref.read(paymentLauncherProvider);
      final result = await launcher.openCheckout(
        context: context,
        order: order,
        customerName: user?.fullName ?? ledger.studentName,
        customerEmail: user?.email,
        customerPhone: user?.phone,
      );

      if (!mounted) return;
      if (result.cancelled) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Payment cancelled. No amount was deducted.'))),
        );
        return;
      }

      if (!result.success || result.gatewayPaymentId == null) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(result.errorMessage ?? context.tr('Payment did not complete.'))),
        );
        return;
      }

      await api.postData<dynamic>(
        '/fees/payments/razorpay/verify',
        data: {
          'gatewayOrderId': order.gatewayOrderId,
          'gatewayPaymentId': result.gatewayPaymentId,
          'signature': result.signature ?? '',
        },
        parser: (json) => json,
      );

      if (!mounted) return;
      _selectedInvoiceIds.clear();
      ref.invalidate(studentFeesProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Payment recorded and receipt generated!'))),
      );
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
      final fileName = 'Receipt-${p.receiptNumber ?? p.id}.pdf';
      if (share) {
        await FileHelper.shareBytes(bytes, fileName, text: 'Fee Receipt ${p.receiptNumber ?? ''}');
      } else {
        await FileHelper.openBytes(bytes, fileName);
      }
    } on ApiException catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(studentFeesProvider);
    final dateFmt = DateFormat('d MMM yyyy');

    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Fees & Receipts'))),
      body: async.when(
        loading: () => const ListSkeleton(header: true),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(studentFeesProvider),
        ),
        data: (ledger) {
          final unpaid = ledger.invoices.where((i) => i.dueMinor > 0).toList();
          return RefreshIndicator(
            onRefresh: () async => ref.refresh(studentFeesProvider.future),
            child: EntranceScope(
              child: ListView(
              padding: const EdgeInsets.all(16),
              children: staggered([
                GradientHeroCard(
                  animateTitle: true,
                  badgeLabel: context.tr('Secure checkout · INR'),
                  title: MoneyFormat.formatPaise(ledger.totalPendingMinor),
                  subtitle: ledger.totalOverdueMinor > 0
                      ? context.tr('{overdue} overdue · Total {total}', {
                          'overdue': MoneyFormat.formatPaise(ledger.totalOverdueMinor),
                          'total': MoneyFormat.formatPaise(ledger.totalExpectedMinor),
                        })
                      : context.tr('Pending balance · Paid {paid}', {'paid': MoneyFormat.formatPaise(ledger.totalPaidMinor)}),
                  bottom: unpaid.isEmpty
                      ? null
                      : FilledButton.icon(
                          style: FilledButton.styleFrom(
                            backgroundColor: Colors.white,
                            foregroundColor: ClassDeskColors.indigo,
                          ),
                          onPressed: _paying ? null : () => _startCashfreeCheckout(ledger),
                          icon: const Icon(Icons.lock_rounded, size: 18),
                          label: Text(
                            _paying
                                ? context.tr('Preparing Checkout...')
                                : _selectedInvoiceIds.isEmpty
                                    ? context.tr('Pay Pending Fees')
                                    : context.tr('Pay {n} Selected Invoice(s)', {'n': _selectedInvoiceIds.length}),
                          ),
                        ),
                ),
                if (ledger.advanceCreditMinor > 0) ...[
                  const SizedBox(height: 10),
                  Card(
                    color: ClassDeskColors.emerald.withValues(alpha: 0.1),
                    child: Padding(
                      padding: const EdgeInsets.all(12),
                      child: Text(
                        context.tr('Advance credit available: {amount}', {
                          'amount': MoneyFormat.formatPaise(ledger.advanceCreditMinor),
                        }),
                        style: const TextStyle(color: ClassDeskColors.emerald, fontWeight: FontWeight.w600),
                      ),
                    ),
                  ),
                ],
                const SizedBox(height: 18),
                SectionHeader(title: context.tr('Invoices')),
                const SizedBox(height: 10),
                if (ledger.invoices.isEmpty)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Text(context.tr('No fee invoices generated yet.')),
                    ),
                  )
                else
                  ...ledger.invoices.map((inv) {
                    final color = switch (inv.status.toLowerCase()) {
                      'paid' => ClassDeskColors.emerald,
                      'overdue' => ClassDeskColors.rose,
                      'partial' => ClassDeskColors.amber,
                      _ => ClassDeskColors.indigoLight,
                    };
                    final payable = inv.dueMinor > 0;
                    final checked = _selectedInvoiceIds.contains(inv.id);
                    return Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: Card(
                        child: CheckboxListTile(
                          controlAffinity: ListTileControlAffinity.leading,
                          value: checked,
                          onChanged: payable
                              ? (v) => setState(() {
                                    if (v == true) {
                                      _selectedInvoiceIds.add(inv.id);
                                    } else {
                                      _selectedInvoiceIds.remove(inv.id);
                                    }
                                  })
                              : null,
                          title: Text(inv.invoiceNumber, style: Theme.of(context).textTheme.titleMedium),
                          subtitle: Text(context.tr('Due {date} · Total {total}', {
                            'date': inv.dueDate,
                            'total': MoneyFormat.formatPaise(inv.totalMinor),
                          })),
                          secondary: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            crossAxisAlignment: CrossAxisAlignment.end,
                            children: [
                              Text(
                                MoneyFormat.formatPaise(payable ? inv.dueMinor : inv.paidMinor),
                                style: const TextStyle(fontWeight: FontWeight.w700),
                              ),
                              const SizedBox(height: 3),
                              StatusPill(label: context.tr(inv.status), color: color),
                            ],
                          ),
                        ),
                      ),
                    );
                  }),
                const SizedBox(height: 18),
                SectionHeader(title: context.tr('Payment History & Receipts')),
                const SizedBox(height: 10),
                if (ledger.payments.isEmpty)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Text(context.tr('No payments recorded yet.')),
                    ),
                  )
                else
                  ...ledger.payments.map((p) => Padding(
                        padding: const EdgeInsets.only(bottom: 10),
                        child: Card(
                          child: ListTile(
                            title: Text(MoneyFormat.formatPaise(p.amountMinor),
                                style: Theme.of(context).textTheme.titleMedium),
                            subtitle: Text(
                              '${p.receiptNumber ?? context.tr(p.mode)} · ${p.paidAtUtc != null ? dateFmt.format(p.paidAtUtc!.toLocal()) : context.tr(p.status)}',
                            ),
                            trailing: p.status.toLowerCase() == 'succeeded'
                                ? Row(
                                    mainAxisSize: MainAxisSize.min,
                                    children: [
                                      IconButton(
                                        tooltip: context.tr('Download Receipt PDF'),
                                        onPressed: () => _downloadReceipt(p, share: false),
                                        icon: const Icon(Icons.picture_as_pdf_rounded),
                                      ),
                                      IconButton(
                                        tooltip: context.tr('Share Receipt'),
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
          );
        },
      ),
    );
  }
}

class StudentExamsTab extends ConsumerWidget {
  const StudentExamsTab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(studentExamsProvider);
    final t = ref.watch(termsProvider);
    final fmt = DateFormat('d MMM, h:mm a');
    final now = DateTime.now().toUtc();

    return async.when(
      loading: () => const ListSkeleton(),
      error: (e, _) => ErrorStateView(
        message: e.toString(),
        onRetry: () => ref.invalidate(studentExamsProvider),
      ),
      data: (exams) {
        if (exams.isEmpty) {
          return EmptyStateView(
            icon: Icons.quiz_outlined,
            title: context.tr('No online exams scheduled'),
            message: context.tr('Published exams for your {cls} will unlock automatically at start time.', {'cls': t.cls}),
          );
        }

        return RefreshIndicator(
          onRefresh: () async => ref.refresh(studentExamsProvider.future),
          child: ListView.separated(
            padding: const EdgeInsets.all(16),
            itemCount: exams.length,
            separatorBuilder: (_, __) => const SizedBox(height: 12),
            itemBuilder: staggeredItems((ctx, i) {
              final ex = exams[i];
              final isRunning = ex.isRunning(now);
              final isUpcoming = now.isBefore(ex.startsAtUtc);
              final isDone = ex.myAttemptStatus != null &&
                  ex.myAttemptStatus != 'InProgress';

              final pillLabel = isDone
                  ? ctx.tr(ex.myAttemptStatus!)
                  : isRunning
                      ? ctx.tr('LIVE NOW')
                      : isUpcoming
                          ? ctx.tr('Upcoming')
                          : ctx.tr('Ended');
              final pillColor = isDone
                  ? ClassDeskColors.emerald
                  : isRunning
                      ? ClassDeskColors.indigoLight
                      : ClassDeskColors.amber;

              return Card(
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          StatusPill(label: ex.subjectName, color: ClassDeskColors.violet),
                          const Spacer(),
                          StatusPill(label: pillLabel, color: pillColor),
                        ],
                      ),
                      const SizedBox(height: 10),
                      Text(ex.title, style: Theme.of(ctx).textTheme.titleMedium),
                      const SizedBox(height: 4),
                      Text(
                        ctx.tr('{start} · {minutes} min · {questions} Qs · {marks} marks', {
                          'start': fmt.format(ex.startsAtUtc.toLocal()),
                          'minutes': ex.durationMinutes,
                          'questions': ex.questionCount,
                          'marks': ex.totalMarks.round(),
                        }),
                        style: Theme.of(ctx).textTheme.bodySmall,
                      ),
                      if (ex.myFinalScore != null) ...[
                        const SizedBox(height: 8),
                        Text(
                          ctx.tr('Final Score: {score} / {total}', {
                            'score': ex.myFinalScore!.toStringAsFixed(1),
                            'total': ex.totalMarks.round(),
                          }),
                          style: const TextStyle(color: ClassDeskColors.emerald, fontWeight: FontWeight.w700),
                        ),
                      ],
                      const SizedBox(height: 12),
                      FilledButton.icon(
                        onPressed: (isRunning && !isDone)
                            ? () async {
                                final isResume = ex.myAttemptStatus == 'InProgress';
                                final go = isResume
                                    ? true
                                    : await showDialog<bool>(
                                        context: ctx,
                                        builder: (c) => AlertDialog(
                                          title: Text(c.tr('Start {title}?', {'title': ex.title})),
                                          content: Text(
                                            '${c.tr('Duration: {n} minutes', {'n': ex.durationMinutes})}\n'
                                            '${c.tr('Total marks: {n}', {'n': ex.totalMarks.round()})}\n'
                                            '${c.tr('Questions: {n}', {'n': ex.questionCount})}\n\n'
                                            '• ${c.tr('The timer runs on the server and cannot be paused.')}\n'
                                            '• ${c.tr('Leaving the app or taking screenshots logs an anti-cheat alert.')}\n'
                                            '• ${c.tr('Answers auto-save locally if your internet drops.')}\n'
                                            '• ${c.tr('Only 1 attempt is allowed unless your {teacher} grants a re-attempt.', {'teacher': t.teacher})}',
                                          ),
                                          actions: [
                                            TextButton(
                                              onPressed: () => Navigator.of(c).pop(false),
                                              child: Text(c.tr('Cancel')),
                                            ),
                                            FilledButton(
                                              onPressed: () => Navigator.of(c).pop(true),
                                              child: Text(c.tr('Start Now')),
                                            ),
                                          ],
                                        ),
                                      );
                                if (go == true && ctx.mounted) {
                                  await Navigator.of(ctx).push(
                                    MaterialPageRoute<bool>(
                                      fullscreenDialog: true,
                                      builder: (_) => ExamRunnerScreen(
                                        examId: ex.id,
                                        examTitle: ex.title,
                                      ),
                                    ),
                                  );
                                  ref.invalidate(studentExamsProvider);
                                }
                              }
                            : null,
                        icon: Icon(isRunning && !isDone ? Icons.play_arrow_rounded : Icons.lock_clock_rounded),
                        label: Text(
                          isDone
                              ? ctx.tr('Attempt Completed')
                              : isRunning
                                  ? (ex.myAttemptStatus == 'InProgress' ? ctx.tr('Resume Exam') : ctx.tr('Start Exam'))
                                  : isUpcoming
                                      ? ctx.tr('Unlocks at Start Time')
                                      : ctx.tr('Exam Window Closed'),
                        ),
                      ),
                    ],
                  ),
                ),
              );
            }),
          ),
        );
      },
    );
  }
}
