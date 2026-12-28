import 'dart:convert';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/teacher_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'teacher_providers.dart';

export '../materials/upload_material_screen.dart';

class TeacherScheduleScreen extends ConsumerWidget {
  const TeacherScheduleScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(teacherTimetableProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('My Schedule & Substitutions'))),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(teacherTimetableProvider)),
        data: (slots) {
          if (slots.isEmpty) {
            return EmptyStateView(
              icon: Icons.calendar_view_week_rounded,
              title: context.tr('No timetable slots assigned'),
              message: context.tr('Your assigned classes and substitute periods will appear here.'),
            );
          }
          const order = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
          final grouped = <String, List<dynamic>>{};
          for (final s in slots) {
            grouped.putIfAbsent(s.dayOfWeek, () => []).add(s);
          }
          return ListView(
            padding: const EdgeInsets.all(16),
            children: order.where(grouped.containsKey).map((day) {
              final list = slots.where((x) => x.dayOfWeek == day).toList()
                ..sort((a, b) => a.periodNumber.compareTo(b.periodNumber));
              return Padding(
                padding: const EdgeInsets.only(bottom: 16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    SectionHeader(
                      title: context.tr(day),
                      // Names the date, since substitutes / cancelled periods shown are for it.
                      subtitle: timetableDaySubtitle(context, day, list.length),
                    ),
                    const SizedBox(height: 8),
                    TimetableStripCard(slots: list, showClassSection: true, emptyText: context.tr('Free day')),
                  ],
                ),
              );
            }).toList(),
          );
        },
      ),
    );
  }
}

class TeacherMarksEntryScreen extends ConsumerStatefulWidget {
  const TeacherMarksEntryScreen({super.key});

  @override
  ConsumerState<TeacherMarksEntryScreen> createState() => _TeacherMarksEntryScreenState();
}

class _TeacherMarksEntryScreenState extends ConsumerState<TeacherMarksEntryScreen> {
  ScopedSectionRef? _section;
  String? _subjectId;
  String? _examTypeId;
  final _maxMarksCtrl = TextEditingController(text: '100');

  List<MarkSheetRowDto>? _rows;
  final Map<String, TextEditingController> _markCtrls = {};
  final Map<String, bool> _absent = {};
  bool _loading = false;
  bool _saving = false;
  String? _error;

  @override
  void dispose() {
    _maxMarksCtrl.dispose();
    for (final c in _markCtrls.values) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _loadSheet(TeacherScopeBundle scope) async {
    if (_section == null || _subjectId == null || _examTypeId == null) return;
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final rows = await ref.read(apiClientProvider).getData<List<MarkSheetRowDto>>(
            '/marks/sheet',
            queryParameters: {
              'academicYearId': scope.academicYearId,
              'examTypeId': _examTypeId,
              'sectionId': _section!.sectionId,
              'subjectId': _subjectId,
            },
            parser: (json) => (json as List<dynamic>? ?? const [])
                .map((e) => MarkSheetRowDto.fromJson(e as Map<String, dynamic>))
                .toList(),
          );
      for (final c in _markCtrls.values) {
        c.dispose();
      }
      _markCtrls.clear();
      _absent.clear();
      for (final r in rows) {
        _markCtrls[r.studentId] = TextEditingController(text: r.marksObtained.toString());
        _absent[r.studentId] = r.isAbsent;
      }
      if (mounted) {
        setState(() {
          _rows = rows;
          if (rows.isNotEmpty) _maxMarksCtrl.text = rows.first.maxMarks.toStringAsFixed(0);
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

  Future<void> _saveSheet(TeacherScopeBundle scope) async {
    final rows = _rows;
    if (rows == null || _section == null || _subjectId == null || _examTypeId == null) return;
    final maxMarks = double.tryParse(_maxMarksCtrl.text.trim()) ?? 100;
    setState(() => _saving = true);
    try {
      final entries = rows
          .map((r) => {
                'studentId': r.studentId,
                'marksObtained': _absent[r.studentId] == true
                    ? 0
                    : (double.tryParse(_markCtrls[r.studentId]?.text.trim() ?? '0') ?? 0),
                'isAbsent': _absent[r.studentId] == true,
              })
          .toList();
      await ref.read(apiClientProvider).postData<dynamic>(
            '/marks/sheet',
            data: {
              'academicYearId': scope.academicYearId,
              'examTypeId': _examTypeId,
              'sectionId': _section!.sectionId,
              'subjectId': _subjectId,
              'maxMarks': maxMarks,
              'entries': entries,
            },
            parser: (json) => json,
          );
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Marks saved & grades recalculated!'))),
        );
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final scopeAsync = ref.watch(teacherScopeProvider);
    final t = ref.watch(termsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Marks Entry Keypad'))),
      body: scopeAsync.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(teacherScopeProvider)),
        data: (scope) {
          final examTypesAsync = ref.watch(teacherExamTypesProvider(scope.academicYearId));
          if (scope.sections.isEmpty) {
            return EmptyStateView(
              icon: Icons.edit_note_rounded,
              title: context.tr('No assigned {sections}', {'sections': t.sections}),
              message: context.tr(
                'You can enter marks only for {sections} and subjects assigned to you.',
                {'sections': t.sections},
              ),
            );
          }
          _section ??= scope.sections.first;
          _subjectId ??= _section!.subjects.isNotEmpty ? _section!.subjects.first.id : null;

          return examTypesAsync.when(
            loading: () => const Center(child: CircularProgressIndicator()),
            error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(teacherExamTypesProvider(scope.academicYearId))),
            data: (examTypes) {
              if (_examTypeId == null && examTypes.isNotEmpty) {
                _examTypeId = examTypes.first.id;
                Future.microtask(() => _loadSheet(scope));
              }
              return Column(
                children: [
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
                    child: Column(
                      children: [
                        DropdownButtonFormField<String>(
                          value: _section!.sectionId,
                          decoration: InputDecoration(labelText: t.Section),
                          items: scope.sections
                              .map((s) => DropdownMenuItem(value: s.sectionId, child: Text(s.label(t))))
                              .toList(),
                          onChanged: (id) {
                            final next = scope.sections.firstWhere((s) => s.sectionId == id);
                            setState(() {
                              _section = next;
                              _subjectId = next.subjects.isNotEmpty ? next.subjects.first.id : null;
                            });
                            _loadSheet(scope);
                          },
                        ),
                        const SizedBox(height: 10),
                        Row(
                          children: [
                            Expanded(
                              child: DropdownButtonFormField<String>(
                                value: _subjectId,
                                decoration: InputDecoration(labelText: context.tr('Subject')),
                                items: _section!.subjects
                                    .map((s) => DropdownMenuItem(value: s.id, child: Text(s.name)))
                                    .toList(),
                                onChanged: (v) {
                                  setState(() => _subjectId = v);
                                  _loadSheet(scope);
                                },
                              ),
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: DropdownButtonFormField<String>(
                                value: _examTypeId,
                                decoration: InputDecoration(labelText: context.tr('Exam Type')),
                                items: examTypes
                                    .map((e) => DropdownMenuItem(value: e.id, child: Text(e.name)))
                                    .toList(),
                                onChanged: (v) {
                                  setState(() => _examTypeId = v);
                                  _loadSheet(scope);
                                },
                              ),
                            ),
                          ],
                        ),
                        const SizedBox(height: 10),
                        TextField(
                          controller: _maxMarksCtrl,
                          keyboardType: TextInputType.number,
                          decoration: InputDecoration(labelText: context.tr('Max Marks')),
                        ),
                      ],
                    ),
                  ),
                  Expanded(
                    child: _loading
                        ? const ListSkeleton()
                        : _error != null
                            ? ErrorStateView(message: _error!, onRetry: () => _loadSheet(scope))
                            : ListView.separated(
                                padding: const EdgeInsets.all(16),
                                itemCount: _rows?.length ?? 0,
                                separatorBuilder: (_, __) => const SizedBox(height: 8),
                                itemBuilder: staggeredItems((_, i) {
                                  final r = _rows![i];
                                  final isAb = _absent[r.studentId] == true;
                                  return Card(
                                    child: Padding(
                                      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                                      child: Row(
                                        children: [
                                          Expanded(
                                            child: Text('${r.rollNumber}. ${r.fullName}',
                                                style: Theme.of(context).textTheme.titleMedium),
                                          ),
                                          SizedBox(
                                            width: 82,
                                            child: TextField(
                                              controller: _markCtrls[r.studentId],
                                              enabled: !isAb,
                                              keyboardType: const TextInputType.numberWithOptions(decimal: true),
                                              decoration: const InputDecoration(
                                                isDense: true,
                                                contentPadding: EdgeInsets.symmetric(horizontal: 10, vertical: 10),
                                              ),
                                            ),
                                          ),
                                          const SizedBox(width: 8),
                                          FilterChip(
                                            label: Text(context.tr('AB')),
                                            selected: isAb,
                                            onSelected: (v) => setState(() => _absent[r.studentId] = v),
                                          ),
                                        ],
                                      ),
                                    ),
                                  );
                                }),
                              ),
                  ),
                  if (_rows != null && _rows!.isNotEmpty)
                    Container(
                      padding: const EdgeInsets.fromLTRB(16, 10, 16, 14),
                      decoration: BoxDecoration(
                        color: Theme.of(context).colorScheme.surface,
                        border: Border(top: BorderSide(color: Theme.of(context).dividerColor)),
                      ),
                      child: FilledButton.icon(
                        onPressed: _saving ? null : () => _saveSheet(scope),
                        icon: const Icon(Icons.save_rounded),
                        label: Text(_saving ? context.tr('Saving...') : context.tr('Save Marks Sheet')),
                      ),
                    ),
                ],
              );
            },
          );
        },
      ),
    );
  }
}

class TeacherLeavesReviewScreen extends ConsumerWidget {
  const TeacherLeavesReviewScreen({super.key});

  Future<void> _review(BuildContext context, WidgetRef ref, String id, bool approve) async {
    final noteCtrl = TextEditingController();
    final confirm = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(approve ? ctx.tr('Approve Leave?') : ctx.tr('Reject Leave?')),
        content: TextField(
          controller: noteCtrl,
          decoration: InputDecoration(labelText: ctx.tr('Optional Review Note')),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.of(ctx).pop(false), child: Text(ctx.tr('Cancel'))),
          FilledButton(
            style: FilledButton.styleFrom(
              backgroundColor: approve ? ClassDeskColors.emerald : ClassDeskColors.rose,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text(approve ? ctx.tr('Approve') : ctx.tr('Reject')),
          ),
        ],
      ),
    );
    if (confirm != true) {
      noteCtrl.dispose();
      return;
    }

    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            '/leaves/$id/review',
            data: {'approve': approve, 'reviewNote': noteCtrl.text.trim()},
            parser: (json) => json,
          );
      ref.invalidate(teacherLeavesProvider);
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              approve ? context.tr('Leave approved & attendance marked!') : context.tr('Leave rejected.'),
            ),
          ),
        );
      }
    } on ApiException catch (e) {
      if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      noteCtrl.dispose();
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(teacherLeavesProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Class Leave Requests'))),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(teacherLeavesProvider)),
        data: (items) {
          if (items.isEmpty) {
            return EmptyStateView(
              icon: Icons.event_available_outlined,
              title: context.tr('No leave requests'),
              message: context.tr('Leave requests submitted by students or parents in your assigned classes appear here.'),
            );
          }
          return RefreshIndicator(
            onRefresh: () async => ref.refresh(teacherLeavesProvider.future),
            child: ListView.separated(
              padding: const EdgeInsets.all(16),
              itemCount: items.length,
              separatorBuilder: (_, __) => const SizedBox(height: 10),
              itemBuilder: staggeredItems((ctx, i) {
                final l = items[i];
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
                            Expanded(
                              child: Text('${l.studentName} · ${l.classRoomName} ${l.sectionName}',
                                  style: Theme.of(ctx).textTheme.titleMedium),
                            ),
                            StatusPill(label: ctx.tr(l.status), color: color),
                          ],
                        ),
                        const SizedBox(height: 4),
                        Text('${l.fromDate} → ${l.toDate}', style: Theme.of(ctx).textTheme.bodySmall),
                        const SizedBox(height: 6),
                        Text(l.reason),
                        if (l.status.toLowerCase() == 'pending') ...[
                          const SizedBox(height: 12),
                          Row(
                            children: [
                              Expanded(
                                child: OutlinedButton(
                                  onPressed: () => _review(ctx, ref, l.id, false),
                                  child: Text(ctx.tr('Reject')),
                                ),
                              ),
                              const SizedBox(width: 10),
                              Expanded(
                                child: FilledButton(
                                  style: FilledButton.styleFrom(backgroundColor: ClassDeskColors.emerald),
                                  onPressed: () => _review(ctx, ref, l.id, true),
                                  child: Text(ctx.tr('Approve')),
                                ),
                              ),
                            ],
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

class TeacherPostNoticeScreen extends ConsumerStatefulWidget {
  const TeacherPostNoticeScreen({super.key});

  @override
  ConsumerState<TeacherPostNoticeScreen> createState() => _TeacherPostNoticeScreenState();
}

class _TeacherPostNoticeScreenState extends ConsumerState<TeacherPostNoticeScreen> {
  final _titleCtrl = TextEditingController();
  final _bodyCtrl = TextEditingController();
  String? _sectionId;
  bool _pinned = false;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _titleCtrl.dispose();
    _bodyCtrl.dispose();
    super.dispose();
  }

  Future<void> _post() async {
    if (_sectionId == null || _titleCtrl.text.trim().isEmpty || _bodyCtrl.text.trim().isEmpty) {
      final msg = context.tr(
        'Choose a {section} and enter both title and message.',
        {'section': ref.read(termsProvider).section},
      );
      setState(() => _error = msg);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final form = FormData.fromMap({
        'title': _titleCtrl.text.trim(),
        'body': _bodyCtrl.text.trim(),
        'isPinned': _pinned.toString(),
        'targetsJson': jsonEncode([
          {'targetType': 'Section', 'targetValue': _sectionId}
        ]),
      });
      await ref.read(apiClientProvider).postMultipart<dynamic>(
            '/notices',
            formData: form,
            parser: (json) => json,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Class notice posted!'))),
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
    final scopeAsync = ref.watch(teacherScopeProvider);
    final t = ref.watch(termsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Post Class Notice'))),
      body: scopeAsync.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(teacherScopeProvider)),
        data: (scope) {
          if (scope.sections.isEmpty) {
            return EmptyStateView(
              icon: Icons.campaign_outlined,
              title: context.tr('No assigned {sections}', {'sections': t.sections}),
              message: t.isCoaching
                  ? context.tr('Faculty can post notices strictly to the batches they teach or are in-charge of.')
                  : context.tr('Teachers can post notices strictly to their assigned or class-teacher sections.'),
            );
          }
          _sectionId ??= scope.sections.first.sectionId;
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              Card(
                color: ClassDeskColors.indigo.withValues(alpha: 0.1),
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Text(
                    context.tr(
                      '{Teacher} notices are scoped strictly to your assigned {sections} ({institute}-wide broadcasts are Admin only).',
                      {'Teacher': t.Teacher, 'sections': t.sections, 'institute': t.institute},
                    ),
                    style: const TextStyle(fontSize: 12.5),
                  ),
                ),
              ),
              const SizedBox(height: 14),
              if (_error != null) ...[
                Text(_error!, style: const TextStyle(color: ClassDeskColors.rose)),
                const SizedBox(height: 8),
              ],
              DropdownButtonFormField<String>(
                value: _sectionId,
                decoration: InputDecoration(labelText: context.tr('Target {Section}', {'Section': t.Section})),
                items: scope.sections
                    .map((s) => DropdownMenuItem(value: s.sectionId, child: Text(s.label(t))))
                    .toList(),
                onChanged: (v) => setState(() => _sectionId = v),
              ),
              const SizedBox(height: 12),
              TextField(controller: _titleCtrl, decoration: InputDecoration(labelText: context.tr('Notice Title'))),
              const SizedBox(height: 12),
              TextField(
                controller: _bodyCtrl,
                maxLines: 5,
                decoration: InputDecoration(labelText: context.tr('Message'), alignLabelWithHint: true),
              ),
              SwitchListTile(
                value: _pinned,
                onChanged: (v) => setState(() => _pinned = v),
                title: Text(context.tr('Pin to top')),
              ),
              const SizedBox(height: 12),
              FilledButton.icon(
                onPressed: _busy ? null : _post,
                icon: const Icon(Icons.send_rounded),
                label: Text(_busy ? context.tr('Posting...') : context.tr('Publish Class Notice')),
              ),
            ],
          );
        },
      ),
    );
  }
}
