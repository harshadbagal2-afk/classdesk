import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/institute_modules.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'student_providers.dart';

export '../materials/materials_screen.dart';

class StudentNoticesScreen extends ConsumerStatefulWidget {
  const StudentNoticesScreen({super.key, this.showCalendar = false});

  /// Open on the academic calendar instead of the notices.
  final bool showCalendar;

  @override
  ConsumerState<StudentNoticesScreen> createState() => _StudentNoticesScreenState();
}

class _StudentNoticesScreenState extends ConsumerState<StudentNoticesScreen> {
  late bool _showCalendar = widget.showCalendar;

  @override
  Widget build(BuildContext context) {
    // With notices switched off for the institute, only the calendar is left.
    final noticesOn = ref.watch(moduleAccessProvider).has(InstituteModule.notices);
    final showCalendar = _showCalendar || !noticesOn;
    final calendarAsync = ref.watch(calendarEventsProvider);
    final t = ref.watch(termsProvider);
    final fmt = DateFormat('d MMM yyyy');

    return Scaffold(
      appBar: AppBar(title: Text(noticesOn ? context.tr('Notices & Calendar') : context.tr('Academic Calendar'))),
      body: Column(
        children: [
          if (noticesOn)
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
              child: SegmentedButton<bool>(
                segments: [
                  ButtonSegment(value: false, label: Text(context.tr('Notices')), icon: const Icon(Icons.campaign_outlined)),
                  ButtonSegment(value: true, label: Text(context.tr('Calendar')), icon: const Icon(Icons.event_outlined)),
                ],
                selected: {showCalendar},
                onSelectionChanged: (s) => setState(() => _showCalendar = s.first),
              ),
            ),
          Expanded(
            child: !showCalendar
                ? ref.watch(myNoticesProvider).when(
                    loading: () => const ListSkeleton(),
                    error: (e, _) => ErrorStateView(
                      message: e.toString(),
                      onRetry: () => ref.invalidate(myNoticesProvider),
                    ),
                    data: (items) {
                      if (items.isEmpty) {
                        return EmptyStateView(
                          icon: Icons.campaign_outlined,
                          title: context.tr('No notices yet'),
                          message: context.tr(
                            '{Institute} announcements and {cls} updates will appear here.',
                            {'Institute': t.Institute, 'cls': t.cls},
                          ),
                        );
                      }
                      return RefreshIndicator(
                        onRefresh: () async => ref.refresh(myNoticesProvider.future),
                        child: ListView.separated(
                          padding: const EdgeInsets.all(16),
                          itemCount: items.length,
                          separatorBuilder: (_, __) => const SizedBox(height: 10),
                          itemBuilder: staggeredItems((ctx, i) {
                            final n = items[i];
                            return Card(
                              child: InkWell(
                                borderRadius: BorderRadius.circular(18),
                                onTap: () async {
                                  if (!n.isRead) {
                                    try {
                                      await ref.read(apiClientProvider).postData<dynamic>(
                                            '/notices/${n.id}/read',
                                            parser: (json) => json,
                                          );
                                      ref.invalidate(myNoticesProvider);
                                    } catch (_) {}
                                  }
                                },
                                child: Padding(
                                  padding: const EdgeInsets.all(15),
                                  child: Column(
                                    crossAxisAlignment: CrossAxisAlignment.start,
                                    children: [
                                      Row(
                                        children: [
                                          if (n.isPinned) ...[
                                            StatusPill(label: context.tr('Pinned'), color: ClassDeskColors.amber),
                                            const SizedBox(width: 6),
                                          ],
                                          if (!n.isRead)
                                            StatusPill(label: context.tr('New'), color: ClassDeskColors.indigoLight),
                                          const Spacer(),
                                          Text(fmt.format(n.publishedAtUtc.toLocal()),
                                              style: Theme.of(ctx).textTheme.bodySmall),
                                        ],
                                      ),
                                      const SizedBox(height: 8),
                                      Text(n.title, style: Theme.of(ctx).textTheme.titleMedium),
                                      const SizedBox(height: 4),
                                      Text(n.body, style: Theme.of(ctx).textTheme.bodyMedium),
                                      const SizedBox(height: 8),
                                      Row(
                                        children: [
                                          Text(
                                            context.tr('By {name}', {'name': n.authorName}),
                                            style: Theme.of(ctx).textTheme.bodySmall,
                                          ),
                                          const Spacer(),
                                          if (n.attachmentId != null)
                                            TextButton.icon(
                                              onPressed: () async {
                                                try {
                                                  final bytes = await ref
                                                      .read(apiClientProvider)
                                                      .downloadBytes('/homework/attachments/${n.attachmentId}');
                                                  await FileHelper.openBytes(bytes, n.attachmentName ?? 'notice-file');
                                                } on ApiException catch (e) {
                                                  if (ctx.mounted) {
                                                    ScaffoldMessenger.of(ctx).showSnackBar(SnackBar(content: Text(e.message)));
                                                  }
                                                }
                                              },
                                              icon: const Icon(Icons.download_rounded, size: 16),
                                              label: Text(n.attachmentName ?? context.tr('Attachment')),
                                            ),
                                        ],
                                      ),
                                    ],
                                  ),
                                ),
                              ),
                            );
                          }),
                        ),
                      );
                    },
                  )
                : calendarAsync.when(
                    loading: () => const ListSkeleton(),
                    error: (e, _) => ErrorStateView(
                      message: e.toString(),
                      onRetry: () => ref.invalidate(calendarEventsProvider),
                    ),
                    data: (events) {
                      if (events.isEmpty) {
                        return EmptyStateView(
                          icon: Icons.event_outlined,
                          title: context.tr('No calendar events'),
                          message: context.tr(
                            '{Institute} holidays, exam dates, and events will appear here.',
                            {'Institute': t.Institute},
                          ),
                        );
                      }
                      return ListView.separated(
                        padding: const EdgeInsets.all(16),
                        itemCount: events.length,
                        separatorBuilder: (_, __) => const SizedBox(height: 10),
                        itemBuilder: staggeredItems((ctx, i) {
                          final ev = events[i];
                          final color = switch (ev.type.toLowerCase()) {
                            'holiday' => ClassDeskColors.emerald,
                            'exam' => ClassDeskColors.rose,
                            _ => ClassDeskColors.indigoLight,
                          };
                          final range = ev.endDate != ev.startDate
                              ? context.tr('{start} to {end}', {'start': ev.startDate, 'end': ev.endDate})
                              : ev.startDate;
                          return Card(
                            child: ListTile(
                              leading: StatusPill(label: context.tr(ev.type), color: color),
                              title: Text(ev.title, style: Theme.of(ctx).textTheme.titleMedium),
                              subtitle: Text(
                                '$range${ev.description != null ? '\n${ev.description}' : ''}',
                              ),
                            ),
                          );
                        }),
                      );
                    },
                  ),
          ),
        ],
      ),
    );
  }
}
