import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'student_providers.dart';

class StudentLeavesScreen extends ConsumerWidget {
  const StudentLeavesScreen({super.key, this.childStudentId});

  /// Null for Student self-service; populated by Parent shell in M5.
  final String? childStudentId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(studentLeavesProvider);
    final t = ref.watch(termsProvider);

    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Leave Requests'))),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () async {
          final created = await showModalBottomSheet<bool>(
            context: context,
            isScrollControlled: true,
            showDragHandle: true,
            builder: (_) => _ApplyLeaveSheet(studentId: childStudentId),
          );
          if (created == true) ref.invalidate(studentLeavesProvider);
        },
        icon: const Icon(Icons.add_rounded),
        label: Text(context.tr('Apply Leave')),
      ),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(studentLeavesProvider),
        ),
        data: (items) {
          final filtered = childStudentId == null
              ? items
              : items.where((l) => l.studentId == childStudentId).toList();
          if (filtered.isEmpty) {
            return EmptyStateView(
              icon: Icons.event_note_outlined,
              title: context.tr('No leave requests yet'),
              message: context.tr('Tap “Apply Leave” below to notify your {teacher} in advance.', {'teacher': t.teacher}),
            );
          }

          return RefreshIndicator(
            onRefresh: () async => ref.refresh(studentLeavesProvider.future),
            child: ListView.separated(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 88),
              itemCount: filtered.length,
              separatorBuilder: (_, __) => const SizedBox(height: 10),
              itemBuilder: staggeredItems((ctx, i) {
                final l = filtered[i];
                final color = switch (l.status.toLowerCase()) {
                  'approved' => ClassDeskColors.emerald,
                  'rejected' => ClassDeskColors.rose,
                  _ => ClassDeskColors.amber,
                };
                return Card(
                  child: Padding(
                    padding: const EdgeInsets.all(15),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Text(
                              l.fromDate == l.toDate ? l.fromDate : '${l.fromDate} → ${l.toDate}',
                              style: Theme.of(ctx).textTheme.titleMedium,
                            ),
                            const Spacer(),
                            StatusPill(label: context.tr(l.status), color: color),
                          ],
                        ),
                        const SizedBox(height: 6),
                        Text(l.reason),
                        if (l.reviewNote != null && l.reviewNote!.isNotEmpty) ...[
                          const SizedBox(height: 6),
                          Text(
                            context.tr('{Teacher} note: {note}', {'Teacher': t.Teacher, 'note': l.reviewNote}),
                            style: Theme.of(ctx).textTheme.bodySmall,
                          ),
                        ],
                      ],
                    ),
                  ),
                );
              }),
            ),
          );
        },
      ),
    );
  }
}

class _ApplyLeaveSheet extends ConsumerStatefulWidget {
  const _ApplyLeaveSheet({this.studentId});

  final String? studentId;

  @override
  ConsumerState<_ApplyLeaveSheet> createState() => _ApplyLeaveSheetState();
}

class _ApplyLeaveSheetState extends ConsumerState<_ApplyLeaveSheet> {
  final _reasonCtrl = TextEditingController();
  DateTime _fromDate = DateTime.now().add(const Duration(days: 1));
  DateTime _toDate = DateTime.now().add(const Duration(days: 1));
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _reasonCtrl.dispose();
    super.dispose();
  }

  Future<void> _pickDate(bool isFrom) async {
    final picked = await showDatePicker(
      context: context,
      initialDate: isFrom ? _fromDate : _toDate,
      firstDate: DateTime.now().subtract(const Duration(days: 7)),
      lastDate: DateTime.now().add(const Duration(days: 180)),
    );
    if (picked == null) return;
    setState(() {
      if (isFrom) {
        _fromDate = picked;
        if (_toDate.isBefore(_fromDate)) _toDate = _fromDate;
      } else {
        _toDate = picked;
      }
    });
  }

  Future<void> _submit() async {
    final reason = _reasonCtrl.text.trim();
    if (reason.isEmpty) {
      setState(() => _error = context.tr('Enter a brief reason for leave.'));
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    final fmt = DateFormat('yyyy-MM-dd');
    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            '/leaves',
            data: {
              'studentId': widget.studentId,
              'fromDate': fmt.format(_fromDate),
              'toDate': fmt.format(_toDate),
              'reason': reason,
            },
            parser: (json) => json,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Leave request submitted!'))),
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
    final fmt = DateFormat('d MMM yyyy');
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
            Text(context.tr('Apply for Leave'), style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 12),
            if (_error != null) ...[
              Text(_error!, style: const TextStyle(color: ClassDeskColors.rose, fontSize: 13)),
              const SizedBox(height: 8),
            ],
            Row(
              children: [
                Expanded(
                  child: OutlinedButton.icon(
                    onPressed: () => _pickDate(true),
                    icon: const Icon(Icons.date_range_rounded, size: 18),
                    label: Text(fmt.format(_fromDate)),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: OutlinedButton.icon(
                    onPressed: () => _pickDate(false),
                    icon: const Icon(Icons.event_rounded, size: 18),
                    label: Text(fmt.format(_toDate)),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),
            TextField(
              controller: _reasonCtrl,
              maxLines: 3,
              decoration: InputDecoration(
                labelText: context.tr('Reason'),
                hintText: context.tr('Medical appointment, family event...'),
              ),
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _busy ? null : _submit,
              child: Text(_busy ? context.tr('Submitting...') : context.tr('Submit Request')),
            ),
          ],
        ),
      ),
    );
  }
}
