import 'package:dio/dio.dart';
import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/student_models.dart';
import '../../core/models/teacher_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'teacher_providers.dart';

class TeacherHomeworkTab extends ConsumerWidget {
  const TeacherHomeworkTab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(teacherHomeworkProvider);
    final t = ref.watch(termsProvider);
    final fmt = DateFormat('d MMM, h:mm a');

    return Scaffold(
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () async {
          final created = await showModalBottomSheet<bool>(
            context: context,
            isScrollControlled: true,
            showDragHandle: true,
            builder: (_) => const _PostHomeworkSheet(),
          );
          if (created == true) ref.invalidate(teacherHomeworkProvider);
        },
        icon: const Icon(Icons.add_rounded),
        label: Text(context.tr('Post Homework')),
      ),
      body: async.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(teacherHomeworkProvider),
        ),
        data: (items) {
          if (items.isEmpty) {
            return EmptyStateView(
              icon: Icons.assignment_outlined,
              title: context.tr('No homework posted yet'),
              message: context.tr(
                'Tap “Post Homework” to assign work to one of your assigned {sections}.',
                {'sections': t.sections},
              ),
            );
          }

          return RefreshIndicator(
            onRefresh: () async => ref.refresh(teacherHomeworkProvider.future),
            child: ListView.separated(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 88),
              itemCount: items.length,
              separatorBuilder: (_, __) => const SizedBox(height: 12),
              itemBuilder: staggeredItems((ctx, i) {
                final hw = items[i];
                return Card(
                  child: ListTile(
                    contentPadding: const EdgeInsets.all(14),
                    title: Text(hw.title, style: Theme.of(ctx).textTheme.titleMedium),
                    subtitle: Padding(
                      padding: const EdgeInsets.only(top: 4),
                      child: Text(
                        '${hw.classRoomName} ${hw.sectionName} · ${hw.subjectName}\n'
                        '${ctx.tr('Due {date}', {'date': fmt.format(hw.dueAtUtc.toLocal())})}',
                      ),
                    ),
                    isThreeLine: true,
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: () => Navigator.of(ctx).push(
                      MaterialPageRoute<void>(
                        builder: (_) => _SubmissionRosterScreen(assignment: hw),
                      ),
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

class _PostHomeworkSheet extends ConsumerStatefulWidget {
  const _PostHomeworkSheet();

  @override
  ConsumerState<_PostHomeworkSheet> createState() => _PostHomeworkSheetState();
}

class _PostHomeworkSheetState extends ConsumerState<_PostHomeworkSheet> {
  final _titleCtrl = TextEditingController();
  final _descCtrl = TextEditingController();
  final _marksCtrl = TextEditingController();
  ScopedSectionRef? _section;
  String? _subjectId;
  DateTime _dueDate = DateTime.now().add(const Duration(days: 2));
  PlatformFile? _file;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _titleCtrl.dispose();
    _descCtrl.dispose();
    _marksCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit(TeacherScopeBundle scope) async {
    if (_section == null || _subjectId == null || _titleCtrl.text.trim().isEmpty || _descCtrl.text.trim().isEmpty) {
      final msg = context.tr(
        'Select {section} & subject and enter title and instructions.',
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
      final map = <String, dynamic>{
        'academicYearId': scope.academicYearId,
        'sectionId': _section!.sectionId,
        'subjectId': _subjectId!,
        'title': _titleCtrl.text.trim(),
        'description': _descCtrl.text.trim(),
        'dueAtUtc': _dueDate.toUtc().toIso8601String(),
      };
      final maxM = double.tryParse(_marksCtrl.text.trim());
      if (maxM != null && maxM > 0) map['maxMarks'] = maxM;
      if (_file?.path != null) {
        map['file'] = await MultipartFile.fromFile(_file!.path!, filename: _file!.name);
      }

      await ref.read(apiClientProvider).postMultipart<dynamic>(
            '/homework',
            formData: FormData.fromMap(map),
            parser: (json) => json,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Homework posted & students notified!'))),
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
    final scopeAsync = ref.watch(teacherScopeProvider);
    final t = ref.watch(termsProvider);
    final fmt = DateFormat('d MMM yyyy');

    return SafeArea(
      child: Padding(
        padding: EdgeInsets.fromLTRB(20, 4, 20, MediaQuery.of(context).viewInsets.bottom + 20),
        child: scopeAsync.when(
          loading: () => const SizedBox(height: 160, child: Center(child: CircularProgressIndicator())),
          error: (e, _) => Text(e.toString()),
          data: (scope) {
            if (scope.sections.isEmpty) {
              return Text(context.tr('No assigned {sections} available to post homework.', {'sections': t.sections}));
            }
            _section ??= scope.sections.first;
            _subjectId ??= _section!.subjects.isNotEmpty ? _section!.subjects.first.id : null;

            return SingleChildScrollView(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(context.tr('Post Homework'), style: Theme.of(context).textTheme.titleLarge),
                  const SizedBox(height: 12),
                  if (_error != null) ...[
                    Text(_error!, style: const TextStyle(color: ClassDeskColors.rose, fontSize: 13)),
                    const SizedBox(height: 8),
                  ],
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
                    },
                  ),
                  const SizedBox(height: 10),
                  DropdownButtonFormField<String>(
                    value: _subjectId,
                    decoration: InputDecoration(labelText: context.tr('Subject')),
                    items: _section!.subjects
                        .map((s) => DropdownMenuItem(value: s.id, child: Text(s.name)))
                        .toList(),
                    onChanged: (val) => setState(() => _subjectId = val),
                  ),
                  const SizedBox(height: 10),
                  TextField(
                    controller: _titleCtrl,
                    decoration: InputDecoration(labelText: context.tr('Title')),
                  ),
                  const SizedBox(height: 10),
                  TextField(
                    controller: _descCtrl,
                    maxLines: 3,
                    decoration: InputDecoration(labelText: context.tr('Instructions')),
                  ),
                  const SizedBox(height: 10),
                  Row(
                    children: [
                      Expanded(
                        child: OutlinedButton.icon(
                          onPressed: () async {
                            final picked = await showDatePicker(
                              context: context,
                              initialDate: _dueDate,
                              firstDate: DateTime.now(),
                              lastDate: DateTime.now().add(const Duration(days: 180)),
                            );
                            if (picked != null) setState(() => _dueDate = picked);
                          },
                          icon: const Icon(Icons.event_rounded, size: 17),
                          label: Text(context.tr('Due {date}', {'date': fmt.format(_dueDate)})),
                        ),
                      ),
                      const SizedBox(width: 10),
                      SizedBox(
                        width: 110,
                        child: TextField(
                          controller: _marksCtrl,
                          keyboardType: TextInputType.number,
                          decoration: InputDecoration(labelText: context.tr('Max Marks')),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 10),
                  OutlinedButton.icon(
                    onPressed: () async {
                      final res = await FilePicker.platform.pickFiles();
                      if (res != null && res.files.isNotEmpty) {
                        setState(() => _file = res.files.first);
                      }
                    },
                    icon: const Icon(Icons.attach_file_rounded),
                    label: Text(_file?.name ?? context.tr('Attach Optional File')),
                  ),
                  const SizedBox(height: 14),
                  FilledButton(
                    onPressed: _busy ? null : () => _submit(scope),
                    child: Text(_busy ? context.tr('Posting...') : context.tr('Post Assignment')),
                  ),
                ],
              ),
            );
          },
        ),
      ),
    );
  }
}

class _SubmissionRosterScreen extends ConsumerStatefulWidget {
  const _SubmissionRosterScreen({required this.assignment});

  final AssignmentDto assignment;

  @override
  ConsumerState<_SubmissionRosterScreen> createState() => _SubmissionRosterScreenState();
}

class _SubmissionRosterScreenState extends ConsumerState<_SubmissionRosterScreen> {
  List<SubmissionRosterItemDto>? _items;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final list = await ref.read(apiClientProvider).getData<List<SubmissionRosterItemDto>>(
            '/homework/${widget.assignment.id}/submissions',
            parser: (json) => (json as List<dynamic>? ?? const [])
                .map((e) => SubmissionRosterItemDto.fromJson(e as Map<String, dynamic>))
                .toList(),
          );
      if (mounted) setState(() => _items = list);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _grade(SubmissionRosterItemDto row) async {
    if (row.submissionId == null) return;
    final marksCtrl = TextEditingController(text: row.marksObtained?.toString() ?? '');
    final fbCtrl = TextEditingController(text: row.feedback ?? '');
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(ctx.tr('Grade {name}', {'name': row.fullName})),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            TextField(
              controller: marksCtrl,
              keyboardType: const TextInputType.numberWithOptions(decimal: true),
              decoration: InputDecoration(
                labelText: widget.assignment.maxMarks != null
                    ? ctx.tr('Marks (max {max})', {'max': widget.assignment.maxMarks!.round()})
                    : ctx.tr('Marks'),
              ),
            ),
            const SizedBox(height: 10),
            TextField(
              controller: fbCtrl,
              maxLines: 3,
              decoration: InputDecoration(labelText: ctx.tr('Feedback')),
            ),
          ],
        ),
        actions: [
          TextButton(onPressed: () => Navigator.of(ctx).pop(false), child: Text(ctx.tr('Cancel'))),
          FilledButton(onPressed: () => Navigator.of(ctx).pop(true), child: Text(ctx.tr('Save Grade'))),
        ],
      ),
    );
    if (ok != true) {
      marksCtrl.dispose();
      fbCtrl.dispose();
      return;
    }

    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            '/homework/submissions/${row.submissionId}/grade',
            data: {
              'marksObtained': double.tryParse(marksCtrl.text.trim()),
              'feedback': fbCtrl.text.trim(),
            },
            parser: (json) => json,
          );
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(context.tr('Grade saved!'))));
        _load();
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      marksCtrl.dispose();
      fbCtrl.dispose();
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(widget.assignment.title)),
      body: _error != null
          ? ErrorStateView(message: _error!, onRetry: _load)
          : _items == null
              ? const ListSkeleton()
              : ListView.separated(
                  padding: const EdgeInsets.all(16),
                  itemCount: _items!.length,
                  separatorBuilder: (_, __) => const SizedBox(height: 10),
                  itemBuilder: staggeredItems((ctx, i) {
                    final r = _items![i];
                    final color = switch (r.status.toUpperCase()) {
                      'GRADED' => ClassDeskColors.emerald,
                      'SUBMITTED' => ClassDeskColors.indigoLight,
                      'LATE' => ClassDeskColors.amber,
                      _ => ClassDeskColors.rose,
                    };
                    return Card(
                      child: Padding(
                        padding: const EdgeInsets.all(14),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Row(
                              children: [
                                Expanded(
                                  child: Text('${r.rollNumber}. ${r.fullName}',
                                      style: Theme.of(ctx).textTheme.titleMedium),
                                ),
                                // PENDING / SUBMITTED / LATE / GRADED from the API.
                                StatusPill(label: ctx.tr(r.status), color: color),
                              ],
                            ),
                            if (r.answerText != null && r.answerText!.isNotEmpty) ...[
                              const SizedBox(height: 6),
                              Text(r.answerText!, style: Theme.of(ctx).textTheme.bodySmall),
                            ],
                            if (r.marksObtained != null) ...[
                              const SizedBox(height: 6),
                              Text(
                                '${ctx.tr('Marks: {marks}', {'marks': r.marksObtained})}'
                                '${r.feedback != null ? ' · ${r.feedback}' : ''}',
                                style: const TextStyle(color: ClassDeskColors.emerald, fontWeight: FontWeight.w600),
                              ),
                            ],
                            if (r.submissionId != null) ...[
                              const SizedBox(height: 10),
                              Wrap(
                                spacing: 8,
                                children: [
                                  if (r.attachmentId != null)
                                    OutlinedButton.icon(
                                      onPressed: () async {
                                        final bytes = await ref
                                            .read(apiClientProvider)
                                            .downloadBytes('/homework/attachments/${r.attachmentId}');
                                        await FileHelper.openBytes(bytes, r.attachmentName ?? 'submission');
                                      },
                                      icon: const Icon(Icons.download_rounded, size: 17),
                                      label: Text(r.attachmentName ?? ctx.tr('File')),
                                    ),
                                  FilledButton.icon(
                                    style: FilledButton.styleFrom(minimumSize: const Size(110, 40)),
                                    onPressed: () => _grade(r),
                                    icon: const Icon(Icons.grade_rounded, size: 17),
                                    label: Text(r.status == 'GRADED' ? ctx.tr('Edit Grade') : ctx.tr('Grade')),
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
  }
}
