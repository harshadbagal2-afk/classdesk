import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/institute_modules.dart';
import '../../core/models/mobile_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import '../home/mobile_home_provider.dart';
import 'admin_providers.dart';

class AdminApprovalsTab extends ConsumerWidget {
  const AdminApprovalsTab({super.key});

  /// The features whose requests wait here: discounts and refunds, online exams, leave requests.
  static const modules = [InstituteModule.fees, InstituteModule.exams, InstituteModule.leaves];

  Future<void> _reviewAction(
    BuildContext context,
    WidgetRef ref, {
    required String path,
    Map<String, dynamic>? data,
    required String successMessage,
  }) async {
    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            path,
            data: data,
            parser: (json) => json,
          );
      ref.invalidate(adminPendingDiscountsProvider);
      ref.invalidate(adminPendingRefundsProvider);
      ref.invalidate(adminPendingExamsProvider);
      ref.invalidate(adminPendingLeavesProvider);
      ref.invalidate(mobileHomeProvider);
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(successMessage)));
      }
    } on ApiException catch (e) {
      if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    // Only the queues of features switched on for the institute (others aren't even fetched).
    final access = ref.watch(moduleAccessProvider);
    final feesOn = access.has(InstituteModule.fees);
    final examsOn = access.has(InstituteModule.exams);
    final leavesOn = access.has(InstituteModule.leaves);

    final sections = <List<Widget>>[
      if (feesOn) [
          SectionHeader(
            title: context.tr('Maker-Checker Discounts'),
            subtitle: context.tr('Concessions ≥ ₹5,000 or ≥ 10% require Admin approval'),
          ),
          const SizedBox(height: 8),
          ref.watch(adminPendingDiscountsProvider).when(
            loading: () => const SkeletonShimmer(child: SkeletonBlock(height: 96, radius: 20)),
            error: (e, _) => Text(e.toString()),
            data: (items) => items.isEmpty
                ? _EmptyMini(context.tr('No pending discounts.'))
                : Column(
                    children: items.map((d) {
                      final isFixed = (d['valueType']?.toString() ?? '') == 'Fixed';
                      final val = isFixed
                          ? MoneyFormat.formatPaise((d['fixedAmountMinor'] as num?)?.toInt() ?? 0)
                          : '${d['percentValue']}%';
                      return Padding(
                        padding: const EdgeInsets.only(bottom: 10),
                        child: _ApprovalCard(
                          title: '${d['studentName']} · $val',
                          subtitle: context.tr('{kind} — {reason} (by {name})', {
                            'kind': context.tr(d['kind']?.toString() ?? ''),
                            'reason': d['reason'],
                            'name': d['requestedByName'],
                          }),
                          onReject: () => _reviewAction(
                            context,
                            ref,
                            path: '/fees/discounts/${d['id']}/review',
                            data: {'approve': false, 'note': 'Rejected via mobile console'},
                            successMessage: context.tr('Discount rejected.'),
                          ),
                          onApprove: () => _reviewAction(
                            context,
                            ref,
                            path: '/fees/discounts/${d['id']}/review',
                            data: {'approve': true, 'note': 'Approved via mobile console'},
                            successMessage: context.tr('Discount approved!'),
                          ),
                        ),
                      );
                    }).toList(),
                  ),
          ),
      ],
      if (feesOn) [
          SectionHeader(title: context.tr('Refund Requests')),
          const SizedBox(height: 8),
          ref.watch(adminPendingRefundsProvider).when(
            loading: () => const SkeletonShimmer(child: SkeletonBlock(height: 96, radius: 20)),
            error: (e, _) => Text(e.toString()),
            data: (items) => items.isEmpty
                ? _EmptyMini(context.tr('No pending refund requests.'))
                : Column(
                    children: items.map((r) {
                      final amt = MoneyFormat.formatPaise((r['amountMinor'] as num?)?.toInt() ?? 0);
                      return Padding(
                        padding: const EdgeInsets.only(bottom: 10),
                        child: _ApprovalCard(
                          title: '${r['studentName']} · $amt',
                          subtitle: context.tr('{reason} (by {name})', {
                            'reason': r['reason'],
                            'name': r['initiatedByName'],
                          }),
                          onReject: () => _reviewAction(
                            context,
                            ref,
                            path: '/fees/refunds/${r['id']}/review',
                            data: {'approve': false, 'note': 'Rejected via mobile console'},
                            successMessage: context.tr('Refund rejected.'),
                          ),
                          onApprove: () => _reviewAction(
                            context,
                            ref,
                            path: '/fees/refunds/${r['id']}/review',
                            data: {'approve': true, 'note': 'Approved via mobile console'},
                            successMessage: context.tr('Refund approved & reversed!'),
                          ),
                        ),
                      );
                    }).toList(),
                  ),
          ),
      ],
      if (examsOn) [
          SectionHeader(title: context.tr('Exams Pending Approval')),
          const SizedBox(height: 8),
          ref.watch(adminPendingExamsProvider).when(
            loading: () => const SkeletonShimmer(child: SkeletonBlock(height: 96, radius: 20)),
            error: (e, _) => Text(e.toString()),
            data: (items) => items.isEmpty
                ? _EmptyMini(context.tr('No exams waiting for approval.'))
                : Column(
                    children: items.map((ex) => Padding(
                          padding: const EdgeInsets.only(bottom: 10),
                          child: Card(
                            child: ListTile(
                              title: Text(ex.title, style: Theme.of(context).textTheme.titleMedium),
                              subtitle: Text(
                                  '${ex.classRoomName} ${ex.sectionName} · ${ex.subjectName} · ${context.tr('{n} marks', {'n': ex.totalMarks.round()})}'),
                              trailing: FilledButton(
                                style: FilledButton.styleFrom(
                                  minimumSize: const Size(92, 38),
                                  backgroundColor: ClassDeskColors.emerald,
                                ),
                                onPressed: () => _reviewAction(
                                  context,
                                  ref,
                                  path: '/exams/${ex.id}/approve',
                                  successMessage: context.tr('Exam approved and published!'),
                                ),
                                child: Text(context.tr('Publish')),
                              ),
                            ),
                          ),
                        )).toList(),
                  ),
          ),
      ],
      if (leavesOn) [
          SectionHeader(title: context.tr('Pending Leave Requests')),
          const SizedBox(height: 8),
          ref.watch(adminPendingLeavesProvider).when(
            loading: () => const SkeletonShimmer(child: SkeletonBlock(height: 96, radius: 20)),
            error: (e, _) => Text(e.toString()),
            data: (items) => items.isEmpty
                ? _EmptyMini(context.tr('No pending leave requests.'))
                : Column(
                    children: items.map((l) => Padding(
                          padding: const EdgeInsets.only(bottom: 10),
                          child: _ApprovalCard(
                            title: '${l.studentName} (${l.classRoomName} ${l.sectionName})',
                            subtitle: '${l.fromDate} → ${l.toDate}: ${l.reason}',
                            onReject: () => _reviewAction(
                              context,
                              ref,
                              path: '/leaves/${l.id}/review',
                              data: {'approve': false, 'reviewNote': 'Rejected via mobile'},
                              successMessage: context.tr('Leave rejected.'),
                            ),
                            onApprove: () => _reviewAction(
                              context,
                              ref,
                              path: '/leaves/${l.id}/review',
                              data: {'approve': true, 'reviewNote': 'Approved via mobile'},
                              successMessage: context.tr('Leave approved & attendance marked!'),
                            ),
                          ),
                        )).toList(),
                  ),
          ),
      ],
    ];

    return RefreshIndicator(
      onRefresh: () async {
        ref.invalidate(adminPendingDiscountsProvider);
        ref.invalidate(adminPendingRefundsProvider);
        ref.invalidate(adminPendingExamsProvider);
        ref.invalidate(adminPendingLeavesProvider);
        ref.invalidate(mobileHomeProvider);
      },
      child: EntranceScope(
        child: ListView(
        padding: const EdgeInsets.all(16),
        children: staggered([
          for (var i = 0; i < sections.length; i++) ...[
            if (i > 0) const SizedBox(height: 18),
            ...sections[i],
          ],
        ]),
        ),
      ),
    );
  }
}

class _ApprovalCard extends StatelessWidget {
  const _ApprovalCard({
    required this.title,
    required this.subtitle,
    required this.onReject,
    required this.onApprove,
  });

  final String title;
  final String subtitle;
  final VoidCallback onReject;
  final VoidCallback onApprove;

  @override
  Widget build(BuildContext context) {
    return SurfaceCard(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 4),
            Text(subtitle, style: Theme.of(context).textTheme.bodySmall),
            const SizedBox(height: 12),
            Row(
              children: [
                Expanded(
                  child: PressableScale(
                    scale: 0.97,
                    child: OutlinedButton(
                      onPressed: () {
                        Motion.selectionHaptic();
                        onReject();
                      },
                      child: Text(context.tr('Reject')),
                    ),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: PressableScale(
                    scale: 0.97,
                    child: FilledButton(
                      style: FilledButton.styleFrom(backgroundColor: ClassDeskColors.emerald),
                      onPressed: () {
                        Motion.primaryHaptic();
                        onApprove();
                      },
                      child: Text(context.tr('Approve')),
                    ),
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

class _EmptyMini extends StatelessWidget {
  const _EmptyMini(this.text);

  final String text;

  @override
  Widget build(BuildContext context) {
    return SurfaceCard(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Text(text, style: Theme.of(context).textTheme.bodySmall),
      ),
    );
  }
}

class AdminDirectoryTab extends ConsumerStatefulWidget {
  const AdminDirectoryTab({super.key});

  @override
  ConsumerState<AdminDirectoryTab> createState() => _AdminDirectoryTabState();
}

class _AdminDirectoryTabState extends ConsumerState<AdminDirectoryTab> {
  final _ctrl = TextEditingController();
  Timer? _debounce;
  bool _loading = false;
  Map<String, dynamic>? _results;
  String? _error;

  @override
  void dispose() {
    _debounce?.cancel();
    _ctrl.dispose();
    super.dispose();
  }

  void _onChanged(String q) {
    _debounce?.cancel();
    if (q.trim().length < 2) {
      setState(() {
        _results = null;
        _error = null;
      });
      return;
    }
    _debounce = Timer(const Duration(milliseconds: 300), () => _search(q.trim()));
  }

  Future<void> _search(String q) async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final res = await ref.read(apiClientProvider).getData<Map<String, dynamic>>(
            '/dashboard/search',
            queryParameters: {'q': q},
            parser: (json) => (json as Map<String, dynamic>?) ?? const {},
          );
      if (mounted) {
        setState(() {
          _results = res;
          _loading = false;
        });
      }
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _error = e.message;
          _loading = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final students = (_results?['students'] as List<dynamic>? ?? const []).cast<Map<String, dynamic>>();
    final teachers = (_results?['teachers'] as List<dynamic>? ?? const []).cast<Map<String, dynamic>>();
    final invoices = (_results?['invoices'] as List<dynamic>? ?? const []).cast<Map<String, dynamic>>();
    final terms = ref.watch(termsProvider);
    // With fees switched off the server finds no invoices, so don't offer them.
    final findsInvoices = ref.watch(moduleAccessProvider).has(InstituteModule.fees);

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.all(16),
          child: TextField(
            controller: _ctrl,
            onChanged: _onChanged,
            decoration: InputDecoration(
              labelText: findsInvoices
                  ? context.tr('Search students, {teachers}, or invoices', {'teachers': terms.teachers})
                  : context.tr('Search students or {teachers}', {'teachers': terms.teachers}),
              hintText: findsInvoices ? context.tr('e.g. Aarav, Priya, INV-2026') : context.tr('e.g. Aarav, Priya'),
              prefixIcon: const Icon(Icons.search_rounded),
              suffixIcon: _ctrl.text.isNotEmpty
                  ? IconButton(
                      onPressed: () {
                        _ctrl.clear();
                        _onChanged('');
                      },
                      icon: const Icon(Icons.clear_rounded),
                    )
                  : null,
            ),
          ),
        ),
        if (_loading) const LinearProgressIndicator(),
        Expanded(
          // Result sets cross-fade instead of snapping.
          child: AnimatedSwitcher(
            duration: Motion.ui,
            switchInCurve: Motion.enter,
            switchOutCurve: Motion.leave,
            child: KeyedSubtree(
              key: ValueKey(_error != null ? 'error' : _results == null ? 'empty' : identityHashCode(_results)),
              child: _error != null
              ? ErrorStateView(message: _error!, onRetry: () => _search(_ctrl.text))
              : _results == null
                  ? EmptyStateView(
                      icon: Icons.manage_search_rounded,
                      title: context.tr('Global Campus Search'),
                      message: findsInvoices
                          ? context.tr(
                              'Type at least 2 characters to search across Students, {Teachers}, and Invoices.',
                              {'Teachers': terms.Teachers},
                            )
                          : context.tr(
                              'Type at least 2 characters to search across Students and {Teachers}.',
                              {'Teachers': terms.Teachers},
                            ),
                    )
                  : ListView(
                      padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                      children: [
                        if (students.isNotEmpty) ...[
                          SectionHeader(title: context.tr('Students')),
                          const SizedBox(height: 6),
                          ...students.map((s) => Padding(
                                padding: const EdgeInsets.only(bottom: 8),
                                child: Card(
                                  child: ListTile(
                                    leading: AvatarInitials(name: s['title'] as String? ?? 'S', size: 38),
                                    title: Text(s['title'] as String? ?? ''),
                                    subtitle: Text(s['subtitle'] as String? ?? ''),
                                  ),
                                ),
                              )),
                          const SizedBox(height: 12),
                        ],
                        if (teachers.isNotEmpty) ...[
                          SectionHeader(title: terms.Teachers),
                          const SizedBox(height: 6),
                          ...teachers.map((t) => Padding(
                                padding: const EdgeInsets.only(bottom: 8),
                                child: Card(
                                  child: ListTile(
                                    leading: const Icon(Icons.co_present_rounded, color: ClassDeskColors.violet),
                                    title: Text(t['title'] as String? ?? ''),
                                    subtitle: Text(t['subtitle'] as String? ?? ''),
                                  ),
                                ),
                              )),
                          const SizedBox(height: 12),
                        ],
                        if (invoices.isNotEmpty) ...[
                          SectionHeader(title: context.tr('Invoices')),
                          const SizedBox(height: 6),
                          ...invoices.map((inv) => Padding(
                                padding: const EdgeInsets.only(bottom: 8),
                                child: Card(
                                  child: ListTile(
                                    leading: const Icon(Icons.receipt_long_rounded, color: ClassDeskColors.emerald),
                                    title: Text(inv['title'] as String? ?? ''),
                                    subtitle: Text(inv['subtitle'] as String? ?? ''),
                                  ),
                                ),
                              )),
                        ],
                        if (students.isEmpty && teachers.isEmpty && invoices.isEmpty)
                          _EmptyMini(context.tr('No matching records found.')),
                      ],
                    ),
            ),
          ),
        ),
      ],
    );
  }
}

class AdminAlertsTab extends ConsumerStatefulWidget {
  const AdminAlertsTab({super.key});

  /// The features this tab covers — low attendance, fee defaulters, period changes — in its order.
  static const modules = [InstituteModule.attendance, InstituteModule.fees, InstituteModule.timetable];

  @override
  ConsumerState<AdminAlertsTab> createState() => _AdminAlertsTabState();
}

class _AdminAlertsTabState extends ConsumerState<AdminAlertsTab> {
  int _tab = 0; // 0 Low Attendance, 1 Defaulters, 2 Period changes (substitutions + cancelled periods)
  bool _sending = false;

  Future<void> _sendReminders() async {
    setState(() => _sending = true);
    try {
      final res = await ref.read(apiClientProvider).postData<Map<String, dynamic>>(
            '/fees/defaulters/send-reminders',
            parser: (json) => (json as Map<String, dynamic>?) ?? const {},
          );
      final count = res['sentCount'] ?? 0;
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Queued {count} payment reminder(s)!', {'count': count}))),
        );
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    // Only the lists of features switched on for the institute (the admin shell hides this tab when none is).
    final access = ref.watch(moduleAccessProvider);
    final tabs = [
      for (var i = 0; i < AdminAlertsTab.modules.length; i++)
        if (access.has(AdminAlertsTab.modules[i])) i,
    ];
    final tab = tabs.contains(_tab) ? _tab : (tabs.isEmpty ? 0 : tabs.first);
    final labels = [
      Text(context.tr('Attendance')),
      Text(context.tr('Defaulters')),
      // Longest label: on narrow phones it may wrap, so keep both lines centred.
      Text(context.tr('Period changes'), textAlign: TextAlign.center),
    ];

    return Column(
      children: [
        if (tabs.length > 1)
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: SegmentedButton<int>(
              // Three labels in a narrow row: the fill shows the selection, so skip the check icon
              // (it pushed "Attendance" onto two lines).
              showSelectedIcon: false,
              segments: [
                for (final i in tabs) ButtonSegment(value: i, label: labels[i]),
              ],
              selected: {tab},
              onSelectionChanged: (s) {
                Motion.selectionHaptic();
                setState(() => _tab = s.first);
              },
            ),
          )
        else
          const SizedBox(height: 8),
        Expanded(
          child: switch (tab) {
            0 => ref.watch(adminLowAttendanceProvider).when(
                loading: () => const ListSkeleton(),
                error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(adminLowAttendanceProvider)),
                data: (items) => items.isEmpty
                    ? EmptyStateView(
                        icon: Icons.verified_rounded,
                        title: context.tr('Attendance looks healthy'),
                        message: context.tr('No students are currently below the threshold.'),
                      )
                    : ListView.separated(
                        padding: const EdgeInsets.all(16),
                        itemCount: items.length,
                        separatorBuilder: (_, __) => const SizedBox(height: 10),
                        itemBuilder: staggeredItems((ctx, i) {
                          final st = items[i];
                          return Card(
                            child: ListTile(
                              title: Text('${st['fullName']} · ${st['classRoomName']} ${st['sectionName']}',
                                  style: Theme.of(ctx).textTheme.titleMedium),
                              subtitle: Text(context.tr('Absent {absent} of {total} sessions', {
                                'absent': st['absentCount'],
                                'total': st['totalCount'],
                              })),
                              trailing: StatusPill(label: '${st['percentage']}%', color: ClassDeskColors.rose),
                            ),
                          );
                        }),
                      ),
              ),
            1 => ref.watch(adminDefaultersProvider).when(
                loading: () => const ListSkeleton(),
                error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(adminDefaultersProvider)),
                data: (items) => ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    if (items.isNotEmpty) ...[
                      FilledButton.icon(
                        style: FilledButton.styleFrom(backgroundColor: ClassDeskColors.amber),
                        onPressed: _sending ? null : _sendReminders,
                        icon: const Icon(Icons.notifications_active_rounded),
                        label: Text(_sending
                            ? context.tr('Sending...')
                            : context.tr('Send Reminder to All ({n})', {'n': items.length})),
                      ),
                      const SizedBox(height: 12),
                    ],
                    if (items.isEmpty)
                      _EmptyMini(context.tr('No overdue fee defaulters right now.'))
                    else
                      ...items.map((d) => Padding(
                            padding: const EdgeInsets.only(bottom: 10),
                            child: Card(
                              child: ListTile(
                                title: Text('${d['studentName']} · ${d['classRoomName']} ${d['sectionName']}',
                                    style: Theme.of(context).textTheme.titleMedium),
                                subtitle: Text(context.tr('{count} invoice(s) · {days} days overdue', {
                                  'count': d['overdueInvoiceCount'],
                                  'days': d['maxDaysOverdue'],
                                })),
                                trailing: StatusPill(
                                  label: MoneyFormat.formatPaise((d['overdueAmountMinor'] as num?)?.toInt() ?? 0),
                                  color: ClassDeskColors.rose,
                                ),
                              ),
                            ),
                          )),
                  ],
                ),
              ),
            _ => ref.watch(adminTodayPeriodChangesProvider).when(
                loading: () => const ListSkeleton(),
                error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(adminTodayPeriodChangesProvider)),
                data: (items) => items.isEmpty
                    ? EmptyStateView(
                        icon: Icons.swap_horiz_rounded,
                        title: context.tr('No period changes today'),
                        message: context.tr('Substitutions and cancelled periods are managed on the website.'),
                      )
                    : ListView.separated(
                        padding: const EdgeInsets.all(16),
                        itemCount: items.length,
                        separatorBuilder: (_, __) => const SizedBox(height: 10),
                        itemBuilder: staggeredItems((ctx, i) => _PeriodChangeCard(change: items[i])),
                      ),
              ),
          },
        ),
      ],
    );
  }
}

/// One of today's period changes from `/timetable/changes`: a substitute teacher
/// (status 'Assigned') or a cancelled period (status 'Cancelled'). Read-only.
class _PeriodChangeCard extends StatelessWidget {
  const _PeriodChangeCard({required this.change});

  final Map<String, dynamic> change;

  /// "09:00:00" → "09:00".
  static String _hhmm(Object? time) {
    final s = time?.toString() ?? '';
    return s.length >= 5 ? s.substring(0, 5) : s;
  }

  @override
  Widget build(BuildContext context) {
    final c = change;
    final cancelled = (c['status']?.toString() ?? '').toLowerCase() == 'cancelled';
    final period = 'P${c['periodNumber']}';

    final Widget subtitle;
    if (cancelled) {
      final start = _hhmm(c['startTime']);
      final end = _hhmm(c['endTime']);
      final teacher = c['originalTeacherName']?.toString() ?? '';
      final reason = c['reason']?.toString().trim() ?? '';
      subtitle = Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text([
            period,
            if (start.isNotEmpty && end.isNotEmpty) '$start – $end',
            if (teacher.isNotEmpty) teacher,
          ].join(' · ')),
          if (reason.isNotEmpty)
            Padding(
              padding: const EdgeInsets.only(top: 2),
              child: Text(
                context.tr('Reason: {reason}', {'reason': reason}),
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
              ),
            ),
        ],
      );
    } else {
      subtitle = Text(
        '$period · ${c['originalTeacherName']} → ${c['substituteTeacherName'] ?? context.tr('Pending')}',
      );
    }

    return Card(
      child: ListTile(
        title: Text(
          '${c['classRoomName']} ${c['sectionName']} · ${c['subjectName']}',
          style: Theme.of(context).textTheme.titleMedium,
        ),
        subtitle: subtitle,
        trailing: cancelled
            ? StatusPill(label: context.tr('Cancelled'), color: ClassDeskColors.rose)
            : StatusPill(label: context.tr('Substitute'), color: ClassDeskColors.amber),
      ),
    );
  }
}
