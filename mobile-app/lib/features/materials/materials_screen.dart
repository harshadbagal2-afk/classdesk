import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/student_models.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../student/student_providers.dart';
import 'material_actions.dart';
import 'material_downloads.dart';
import 'material_types.dart';
import 'material_widgets.dart';

/// Study material list for students and parents (server scopes it to their sections).
/// Teachers/admins open it with [canManage] to also delete items.
class StudentMaterialsScreen extends ConsumerStatefulWidget {
  const StudentMaterialsScreen({super.key, this.canManage = false});

  /// Adds "Delete" to each item's menu (teachers/admins).
  final bool canManage;

  @override
  ConsumerState<StudentMaterialsScreen> createState() => _StudentMaterialsScreenState();
}

class _StudentMaterialsScreenState extends ConsumerState<StudentMaterialsScreen> {
  MaterialFilter _filter = MaterialFilter.all;
  String? _subject;

  @override
  void initState() {
    super.initState();
    // Pick up files downloaded earlier (or deleted outside the app).
    Future.microtask(() => ref.read(materialDownloadsProvider.notifier).rescan());
  }

  Future<void> _refresh() async {
    final downloads = ref.read(materialDownloadsProvider.notifier);
    try {
      await Future.wait<void>([
        ref.refresh(studentMaterialsProvider.future),
        downloads.rescan(),
      ]);
    } catch (_) {
      // The error state below shows what went wrong.
    }
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(studentMaterialsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Study Material'))),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(studentMaterialsProvider),
        ),
        data: (items) => _buildContent(context, items),
      ),
    );
  }

  Widget _buildContent(BuildContext context, List<StudyMaterialDto> items) {
    final t = ref.watch(termsProvider);
    final downloads = ref.watch(materialDownloadsProvider);

    if (items.isEmpty) {
      return _ScrollableFill(
        onRefresh: _refresh,
        child: EmptyStateView(
          icon: Icons.video_library_outlined,
          title: context.tr('No study material yet'),
          message: widget.canManage
              ? context.tr('Videos, PDFs and notes you upload will appear here.')
              : context.tr('Videos, PDFs and notes shared by your {teachers} will appear here.', {'teachers': t.teachers}),
        ),
      );
    }

    final subjects = <String, String>{};
    for (final m in items) {
      if (m.subjectName.trim().isNotEmpty) subjects.putIfAbsent(m.subjectKey, () => m.subjectName.trim());
    }
    final subjectList = subjects.entries.toList()
      ..sort((a, b) => a.value.toLowerCase().compareTo(b.value.toLowerCase()));
    final subject = subjects.containsKey(_subject) ? _subject : null;

    final sectionKeys = items.map((m) => m.sectionId.isNotEmpty ? m.sectionId : '${m.classRoomName}|${m.sectionName}');
    final showClassSection = widget.canManage || sectionKeys.toSet().length > 1;

    final bySubject = items.where((m) => subject == null || m.subjectKey == subject).toList();
    final counts = <MaterialFilter, int>{
      for (final f in MaterialFilter.values)
        f: f == MaterialFilter.all ? bySubject.length : bySubject.where((m) => m.filterGroup == f).length,
    };
    final visible = bySubject.where((m) => _filter == MaterialFilter.all || m.filterGroup == _filter).toList();

    return Column(
      children: [
        _FilterBar(
          filter: _filter,
          counts: counts,
          onFilter: (f) => setState(() => _filter = f),
          subjects: subjectList,
          subject: subject,
          onSubject: (s) => setState(() => _subject = s),
        ),
        Expanded(
          child: visible.isEmpty
              ? _ScrollableFill(
                  onRefresh: _refresh,
                  child: EmptyStateView(
                    icon: Icons.filter_alt_off_outlined,
                    title: context.tr('Nothing here'),
                    message: context.tr('No items match this filter. Try another one.'),
                  ),
                )
              : RefreshIndicator(
                  onRefresh: _refresh,
                  child: ListView.separated(
                    physics: const AlwaysScrollableScrollPhysics(),
                    padding: const EdgeInsets.fromLTRB(16, 6, 16, 28),
                    itemCount: visible.length,
                    separatorBuilder: (_, __) => const SizedBox(height: 10),
                    itemBuilder: staggeredItems((ctx, i) {
                      final m = visible[i];
                      return _MaterialCard(
                        key: ValueKey(m.id),
                        material: m,
                        downloaded: downloads.isDownloaded(m),
                        transfer: downloads.transferFor(m),
                        showClassSection: showClassSection,
                        canManage: widget.canManage,
                      );
                    }),
                  ),
                ),
        ),
      ],
    );
  }
}

/// Pull-to-refresh around a full-height empty/explainer view.
class _ScrollableFill extends StatelessWidget {
  const _ScrollableFill({required this.onRefresh, required this.child});

  final Future<void> Function() onRefresh;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return RefreshIndicator(
      onRefresh: onRefresh,
      child: LayoutBuilder(
        builder: (ctx, constraints) => SingleChildScrollView(
          physics: const AlwaysScrollableScrollPhysics(),
          child: SizedBox(height: constraints.maxHeight, child: child),
        ),
      ),
    );
  }
}

class _FilterBar extends StatelessWidget {
  const _FilterBar({
    required this.filter,
    required this.counts,
    required this.onFilter,
    required this.subjects,
    required this.subject,
    required this.onSubject,
  });

  final MaterialFilter filter;
  final Map<MaterialFilter, int> counts;
  final ValueChanged<MaterialFilter> onFilter;
  final List<MapEntry<String, String>> subjects;
  final String? subject;
  final ValueChanged<String?> onSubject;

  String _label(BuildContext context, MaterialFilter f) => switch (f) {
        MaterialFilter.all => context.tr('All'),
        MaterialFilter.videos => context.tr('Videos'),
        MaterialFilter.pdfs => context.tr('PDFs'),
        MaterialFilter.notesAndFiles => context.tr('Notes & files'),
        MaterialFilter.links => context.tr('Links'),
      };

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SingleChildScrollView(
          scrollDirection: Axis.horizontal,
          padding: const EdgeInsets.fromLTRB(16, 10, 16, 4),
          child: Row(
            children: [
              for (final f in MaterialFilter.values)
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: ChoiceChip(
                    label: Text(
                      f == MaterialFilter.all || (counts[f] ?? 0) == 0
                          ? _label(context, f)
                          : '${_label(context, f)} · ${counts[f]}',
                    ),
                    selected: filter == f,
                    onSelected: (_) => onFilter(f),
                  ),
                ),
            ],
          ),
        ),
        if (subjects.length > 1)
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 4),
            child: Row(
              children: [
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: FilterChip(
                    avatar: const Icon(Icons.menu_book_rounded, size: 16),
                    label: Text(context.tr('All subjects')),
                    selected: subject == null,
                    showCheckmark: false,
                    onSelected: (_) => onSubject(null),
                  ),
                ),
                for (final s in subjects)
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: FilterChip(
                      label: Text(s.value),
                      selected: subject == s.key,
                      showCheckmark: false,
                      onSelected: (_) => onSubject(subject == s.key ? null : s.key),
                    ),
                  ),
              ],
            ),
          ),
        const SizedBox(height: 4),
      ],
    );
  }
}

enum _CardAction { download, cancelDownload, removeDownload, share, delete }

class _MaterialCard extends ConsumerWidget {
  const _MaterialCard({
    super.key,
    required this.material,
    required this.downloaded,
    required this.transfer,
    required this.showClassSection,
    required this.canManage,
  });

  final StudyMaterialDto material;
  final bool downloaded;
  final MaterialTransfer? transfer;
  final bool showClassSection;
  final bool canManage;

  String _dateLabel(BuildContext context, DateTime utc) {
    final local = utc.toLocal();
    final now = DateTime.now();
    final day = DateTime(local.year, local.month, local.day);
    final diff = DateTime(now.year, now.month, now.day).difference(day).inDays;
    if (diff == 0) return context.tr('Today');
    if (diff == 1) return context.tr('Yesterday');
    return DateFormat(local.year == now.year ? 'd MMM' : 'd MMM yyyy').format(local);
  }

  Future<void> _onAction(BuildContext context, WidgetRef ref, _CardAction action) async {
    final m = material;
    switch (action) {
      case _CardAction.download:
        await downloadMaterial(context, ref, m);
      case _CardAction.cancelDownload:
        ref.read(materialDownloadsProvider.notifier).cancel(m);
      case _CardAction.removeDownload:
        await removeMaterialDownload(context, ref, m);
      case _CardAction.share:
        await shareMaterial(context, ref, m, origin: shareOriginOf(context));
      case _CardAction.delete:
        await deleteMaterial(context, ref, m);
    }
  }

  void _onTap(BuildContext context, WidgetRef ref) {
    final m = material;
    // A document that is already downloading opens by itself when it finishes.
    final opensExternally = m.hasFile && !m.isVideoFile && !m.isPdfFile;
    if (opensExternally && transfer != null) return;
    unawaited(openMaterial(context, ref, m));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final m = material;
    final theme = Theme.of(context);
    final t = ref.watch(termsProvider);
    final muted = theme.colorScheme.onSurfaceVariant;
    final small = theme.textTheme.bodySmall;
    final description = (m.description ?? '').trim();
    final classSection = showClassSection ? m.classSectionLabel(t) : '';
    final size = m.attachmentSizeBytes;
    final visual = materialVisual(m);
    final byLine = [m.subjectName, m.teacherName].where((s) => s.trim().isNotEmpty).join(' · ');

    final menu = <PopupMenuEntry<_CardAction>>[
      if (m.hasFile && m.allowDownload && !downloaded && transfer == null)
        _menuItem(_CardAction.download, Icons.download_for_offline_outlined, context.tr('Download for offline')),
      if (transfer != null) _menuItem(_CardAction.cancelDownload, Icons.close_rounded, context.tr('Cancel download')),
      if (downloaded) _menuItem(_CardAction.removeDownload, Icons.delete_sweep_outlined, context.tr('Remove download')),
      if (m.hasFile && m.allowDownload) _menuItem(_CardAction.share, Icons.share_rounded, context.tr('Share')),
      if (canManage) _menuItem(_CardAction.delete, Icons.delete_outline_rounded, context.tr('Delete')),
    ];

    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: () => _onTap(context, ref),
        child: Padding(
          padding: EdgeInsets.fromLTRB(14, 14, menu.isEmpty ? 14 : 2, 14),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  MaterialTypeTile(material: m),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          m.title,
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: theme.textTheme.titleMedium,
                        ),
                        if (byLine.isNotEmpty) ...[
                          const SizedBox(height: 2),
                          Text(byLine, maxLines: 1, overflow: TextOverflow.ellipsis, style: small),
                        ],
                        if (classSection.isNotEmpty) ...[
                          const SizedBox(height: 2),
                          Row(
                            children: [
                              Icon(Icons.groups_2_outlined, size: 14, color: muted),
                              const SizedBox(width: 4),
                              Flexible(
                                child: Text(classSection, maxLines: 1, overflow: TextOverflow.ellipsis, style: small),
                              ),
                            ],
                          ),
                        ],
                        const SizedBox(height: 8),
                        Wrap(
                          spacing: 8,
                          runSpacing: 6,
                          crossAxisAlignment: WrapCrossAlignment.center,
                          children: [
                            StatusPill(label: materialTypeLabel(context, m), color: visual.color),
                            Text(_dateLabel(context, m.createdAtUtc), style: small),
                            if (size != null && size > 0) Text(formatFileSize(context, size), style: small),
                            if (downloaded)
                              StatusPill(label: context.tr('Downloaded'), color: ClassDeskColors.emerald, dot: true),
                            if (m.hasFile && !m.allowDownload)
                              Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Icon(Icons.lock_outline_rounded, size: 13, color: muted),
                                  const SizedBox(width: 3),
                                  Text(context.tr('View only'), style: small),
                                ],
                              ),
                          ],
                        ),
                      ],
                    ),
                  ),
                  if (menu.isNotEmpty)
                    PopupMenuButton<_CardAction>(
                      tooltip: context.tr('More options'),
                      icon: Icon(Icons.more_vert_rounded, color: muted),
                      itemBuilder: (_) => menu,
                      onSelected: (a) => _onAction(context, ref, a),
                    ),
                ],
              ),
              if (description.isNotEmpty)
                Padding(
                  padding: EdgeInsets.only(top: 10, right: menu.isEmpty ? 0 : 12),
                  child: Text(
                    description,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.bodyMedium?.copyWith(color: muted, height: 1.4),
                  ),
                ),
              if (transfer != null)
                Padding(
                  padding: EdgeInsets.only(top: 10, right: menu.isEmpty ? 0 : 6),
                  child: MaterialTransferBar(
                    transfer: transfer!,
                    onCancel: () => ref.read(materialDownloadsProvider.notifier).cancel(m),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }

  PopupMenuItem<_CardAction> _menuItem(_CardAction value, IconData icon, String label) => PopupMenuItem(
        value: value,
        child: Row(
          children: [
            Icon(icon, size: 20),
            const SizedBox(width: 12),
            Flexible(child: Text(label)),
          ],
        ),
      );
}
