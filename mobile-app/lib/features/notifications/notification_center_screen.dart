import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/theme.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';

class NotificationLogItem {
  const NotificationLogItem({
    required this.id,
    required this.channel,
    required this.title,
    required this.body,
    required this.status,
    this.sentAtUtc,
    required this.createdAtUtc,
  });

  final String id;
  final String channel;
  final String title;
  final String body;
  final String status;
  final DateTime? sentAtUtc;
  final DateTime createdAtUtc;

  factory NotificationLogItem.fromJson(Map<String, dynamic> json) => NotificationLogItem(
        id: json['id'] as String? ?? '',
        channel: json['channel']?.toString() ?? 'Push',
        title: json['title'] as String? ?? '',
        body: json['body'] as String? ?? '',
        status: json['status']?.toString() ?? 'Sent',
        sentAtUtc: json['sentAtUtc'] != null
            ? DateTime.tryParse(json['sentAtUtc'] as String)
            : null,
        createdAtUtc: DateTime.parse(json['createdAtUtc'] as String),
      );
}

final myNotificationLogsProvider =
    FutureProvider.autoDispose<List<NotificationLogItem>>((ref) async {
  final api = ref.watch(apiClientProvider);
  return api.getData<List<NotificationLogItem>>(
    '/notifications/my',
    queryParameters: {'limit': 50},
    parser: (json) => (json as List<dynamic>? ?? const [])
        .map((e) => NotificationLogItem.fromJson(e as Map<String, dynamic>))
        .toList(),
  );
});

class NotificationCenterScreen extends ConsumerWidget {
  const NotificationCenterScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(myNotificationLogsProvider);
    final s = ref.watch(stringsProvider);
    final fmt = DateFormat('d MMM, h:mm a');

    return Scaffold(
      appBar: AppBar(title: Text(s.notifications)),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(myNotificationLogsProvider),
        ),
        data: (items) {
          if (items.isEmpty) {
            return EmptyStateView(
              icon: Icons.notifications_none_rounded,
              title: context.tr('All caught up'),
              message: context.tr('Homework alerts, fee reminders, leave updates, and notices will appear here.'),
            );
          }

          return RefreshIndicator(
            onRefresh: () async => ref.refresh(myNotificationLogsProvider.future),
            child: ListView.separated(
              padding: const EdgeInsets.all(16),
              itemCount: items.length,
              separatorBuilder: (_, __) => const SizedBox(height: 10),
              itemBuilder: staggeredItems((ctx, i) {
                final n = items[i];
                final icon = switch (n.channel.toLowerCase()) {
                  'email' => Icons.email_outlined,
                  'sms' => Icons.sms_outlined,
                  _ => Icons.notifications_active_outlined,
                };
                final when = (n.sentAtUtc ?? n.createdAtUtc).toLocal();
                return Card(
                  child: ListTile(
                    leading: Container(
                      width: 42,
                      height: 42,
                      decoration: BoxDecoration(
                        color: ClassDeskColors.indigo.withValues(alpha: 0.14),
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: Icon(icon, color: ClassDeskColors.indigoLight, size: 20),
                    ),
                    title: Text(n.title, style: Theme.of(ctx).textTheme.titleMedium),
                    subtitle: Padding(
                      padding: const EdgeInsets.only(top: 3),
                      // Channel (Push / Email / Sms) and status (Queued / Sent / Failed) are API values.
                      child: Text('${n.body}\n${fmt.format(when)} · ${ctx.tr(n.channel)}'),
                    ),
                    isThreeLine: true,
                    trailing: StatusPill(
                      label: ctx.tr(n.status),
                      color: n.status.toLowerCase() == 'failed'
                          ? ClassDeskColors.rose
                          : ClassDeskColors.emerald,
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
