import 'dart:convert';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/mobile_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'admin_providers.dart';

class AdminBroadcastNoticeScreen extends ConsumerStatefulWidget {
  const AdminBroadcastNoticeScreen({super.key});

  @override
  ConsumerState<AdminBroadcastNoticeScreen> createState() => _AdminBroadcastNoticeScreenState();
}

class _AdminBroadcastNoticeScreenState extends ConsumerState<AdminBroadcastNoticeScreen> {
  final _titleCtrl = TextEditingController();
  final _bodyCtrl = TextEditingController();
  String _audience = 'All'; // All | STUDENT | TEACHER | PARENT
  bool _pinned = false;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _titleCtrl.dispose();
    _bodyCtrl.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    if (_titleCtrl.text.trim().isEmpty || _bodyCtrl.text.trim().isEmpty) {
      setState(() => _error = context.tr('Enter both a title and message.'));
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    final targets = _audience == 'All'
        ? [
            {'targetType': 'All'}
          ]
        : [
            {'targetType': 'Role', 'targetValue': _audience}
          ];
    try {
      await ref.read(apiClientProvider).postMultipart<dynamic>(
            '/notices',
            formData: FormData.fromMap({
              'title': _titleCtrl.text.trim(),
              'body': _bodyCtrl.text.trim(),
              'isPinned': _pinned.toString(),
              'targetsJson': jsonEncode(targets),
            }),
            parser: (json) => json,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Notice broadcast & push notifications queued!'))),
      );
      Navigator.of(context).pop();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = ref.watch(termsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Broadcast {Institute} Notice', {'Institute': t.Institute}))),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          if (_error != null) ...[
            Text(_error!, style: const TextStyle(color: ClassDeskColors.rose)),
            const SizedBox(height: 8),
          ],
          DropdownButtonFormField<String>(
            value: _audience,
            decoration: InputDecoration(labelText: context.tr('Audience')),
            items: [
              DropdownMenuItem(value: 'All', child: Text(context.tr('Entire {Institute} (All Users)', {'Institute': t.Institute}))),
              DropdownMenuItem(value: 'STUDENT', child: Text(context.tr('All Students'))),
              DropdownMenuItem(value: 'TEACHER', child: Text(context.tr('All {Teachers}', {'Teachers': t.Teachers}))),
              DropdownMenuItem(value: 'PARENT', child: Text(context.tr('All Parents'))),
            ],
            onChanged: (v) => setState(() => _audience = v ?? 'All'),
          ),
          const SizedBox(height: 12),
          TextField(controller: _titleCtrl, decoration: InputDecoration(labelText: context.tr('Title'))),
          const SizedBox(height: 12),
          TextField(
            controller: _bodyCtrl,
            maxLines: 5,
            decoration: InputDecoration(labelText: context.tr('Announcement'), alignLabelWithHint: true),
          ),
          SwitchListTile(
            value: _pinned,
            onChanged: (v) => setState(() => _pinned = v),
            title: Text(context.tr('Pin to top of Notice Board')),
          ),
          const SizedBox(height: 12),
          FilledButton.icon(
            onPressed: _busy ? null : _send,
            icon: const Icon(Icons.campaign_rounded),
            label: Text(_busy ? context.tr('Broadcasting...') : context.tr('Broadcast Notice')),
          ),
        ],
      ),
    );
  }
}

class AdminFeeReportScreen extends ConsumerWidget {
  const AdminFeeReportScreen({super.key});

  Future<void> _export(BuildContext context, WidgetRef ref, {required bool pdf}) async {
    try {
      final path = pdf ? '/fees/reports/export/pdf' : '/fees/reports/export/excel';
      final file = pdf ? 'ClassDesk-Fee-Report.pdf' : 'ClassDesk-Fee-Report.xlsx';
      final bytes = await ref.read(apiClientProvider).downloadBytes(path);
      await FileHelper.shareBytes(bytes, file, text: 'ClassDesk Fee Report');
    } on ApiException catch (e) {
      if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(adminFeeReportProvider);
    final t = ref.watch(termsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Fee Collection Snapshot'))),
      body: async.when(
        loading: () => const ListSkeleton(header: true),
        error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(adminFeeReportProvider)),
        data: (r) {
          final byClass = (r['byClass'] as List<dynamic>? ?? const []).cast<Map<String, dynamic>>();
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              IntrinsicHeight(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Expanded(
                      child: KpiMetricCard(
                        label: context.tr('Collected'),
                        value: MoneyFormat.formatPaise((r['collectedMinor'] as num?)?.toInt() ?? 0),
                        icon: Icons.payments_rounded,
                        accentColor: ClassDeskColors.emerald,
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: KpiMetricCard(
                        label: context.tr('Pending'),
                        value: MoneyFormat.formatPaise((r['pendingMinor'] as num?)?.toInt() ?? 0),
                        icon: Icons.hourglass_bottom_rounded,
                        accentColor: ClassDeskColors.amber,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 10),
              IntrinsicHeight(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Expanded(
                      child: KpiMetricCard(
                        label: context.tr('Overdue'),
                        value: MoneyFormat.formatPaise((r['overdueMinor'] as num?)?.toInt() ?? 0),
                        icon: Icons.warning_amber_rounded,
                        accentColor: ClassDeskColors.rose,
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: KpiMetricCard(
                        label: context.tr('Discounts'),
                        value: MoneyFormat.formatPaise((r['discountsGivenMinor'] as num?)?.toInt() ?? 0),
                        icon: Icons.discount_outlined,
                        accentColor: ClassDeskColors.violet,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 14),
              Row(
                children: [
                  Expanded(
                    child: FilledButton.icon(
                      onPressed: () => _export(context, ref, pdf: true),
                      icon: const Icon(Icons.picture_as_pdf_rounded, size: 18),
                      label: Text(context.tr('Share PDF')),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () => _export(context, ref, pdf: false),
                      icon: const Icon(Icons.table_chart_outlined, size: 18),
                      label: Text(context.tr('Share Excel')),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 18),
              SectionHeader(title: context.tr('{Cls}-Wise Dues', {'Cls': t.Cls})),
              const SizedBox(height: 8),
              ...byClass.map((c) => Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Card(
                      child: ListTile(
                        title: Text(c['classRoomName']?.toString() ?? '', style: Theme.of(context).textTheme.titleMedium),
                        subtitle: Text(
                          context.tr('Collected {collected} / {expected}', {
                            'collected': MoneyFormat.formatPaise((c['collectedMinor'] as num?)?.toInt() ?? 0),
                            'expected': MoneyFormat.formatPaise((c['expectedMinor'] as num?)?.toInt() ?? 0),
                          }),
                        ),
                        trailing: StatusPill(
                          label: MoneyFormat.formatPaise((c['pendingMinor'] as num?)?.toInt() ?? 0),
                          color: ClassDeskColors.amber,
                        ),
                      ),
                    ),
                  )),
            ],
          );
        },
      ),
    );
  }
}

class AdminAuditLogScreen extends ConsumerStatefulWidget {
  const AdminAuditLogScreen({super.key});

  @override
  ConsumerState<AdminAuditLogScreen> createState() => _AdminAuditLogScreenState();
}

class _AdminAuditLogScreenState extends ConsumerState<AdminAuditLogScreen> {
  String _search = '';

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(adminAuditLogsProvider(_search));
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Audit Log Feed'))),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.all(16),
            child: TextField(
              onChanged: (v) => setState(() => _search = v),
              decoration: InputDecoration(
                labelText: context.tr('Filter by action, entity, or actor'),
                prefixIcon: const Icon(Icons.filter_list_rounded),
              ),
            ),
          ),
          Expanded(
            child: async.when(
              loading: () => const ListSkeleton(),
              error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(adminAuditLogsProvider(_search))),
              data: (items) => ListView.separated(
                padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                itemCount: items.length,
                separatorBuilder: (_, __) => const SizedBox(height: 8),
                itemBuilder: staggeredItems((ctx, i) {
                  final log = items[i];
                  return Card(
                    child: ListTile(
                      leading: const Icon(Icons.history_rounded, color: ClassDeskColors.indigoLight),
                      title: Text(log['action']?.toString() ?? '', style: Theme.of(ctx).textTheme.titleMedium),
                      subtitle: Text('${log['actorName']} · ${log['entityType']}\n${log['occurredAtUtc']}'),
                      isThreeLine: true,
                    ),
                  );
                }),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
