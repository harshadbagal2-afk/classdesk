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
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'student_providers.dart';

class StudentHomeworkScreen extends ConsumerWidget {
  const StudentHomeworkScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final hwAsync = ref.watch(studentHomeworkProvider);
    final t = ref.watch(termsProvider);
    final fmt = DateFormat('d MMM, h:mm a');

    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Homework & Assignments'))),
      body: hwAsync.when(
        loading: () => const ListSkeleton(),
        error: (e, _) => ErrorStateView(
          message: e.toString(),
          onRetry: () => ref.invalidate(studentHomeworkProvider),
        ),
        data: (items) {
          if (items.isEmpty) {
            return EmptyStateView(
              icon: Icons.assignment_outlined,
              title: context.tr('No homework posted yet'),
              message: context.tr(
                'Assignments from your {teachers} will appear here with due dates and attachments.',
                {'teachers': t.teachers},
              ),
            );
          }

          return RefreshIndicator(
            onRefresh: () async => ref.refresh(studentHomeworkProvider.future),
            child: ListView.separated(
              padding: const EdgeInsets.all(16),
              itemCount: items.length,
              separatorBuilder: (_, __) => const SizedBox(height: 12),
              itemBuilder: staggeredItems((ctx, i) {
                final hw = items[i];
                final status = (hw.myStatus ?? 'PENDING').toUpperCase();
                final statusColor = switch (status) {
                  'GRADED' => ClassDeskColors.emerald,
                  'SUBMITTED' => ClassDeskColors.indigoLight,
                  'LATE' => ClassDeskColors.amber,
                  _ => ClassDeskColors.rose,
                };
                final byLine = context.tr('By {teacher} · Due {due}', {
                  'teacher': hw.teacherName,
                  'due': fmt.format(hw.dueAtUtc.toLocal()),
                });

                return Card(
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            StatusPill(label: hw.subjectName, color: ClassDeskColors.violet),
                            const Spacer(),
                            StatusPill(label: context.tr(status), color: statusColor),
                          ],
                        ),
                        const SizedBox(height: 10),
                        Text(hw.title, style: Theme.of(ctx).textTheme.titleMedium),
                        const SizedBox(height: 4),
                        Text(hw.description, style: Theme.of(ctx).textTheme.bodySmall),
                        const SizedBox(height: 10),
                        Text(
                          hw.maxMarks != null ? '$byLine · ${context.tr('{n} marks', {'n': hw.maxMarks!.round()})}' : byLine,
                          style: Theme.of(ctx).textTheme.bodySmall?.copyWith(fontWeight: FontWeight.w600),
                        ),
                        if (hw.myMarks != null) ...[
                          const SizedBox(height: 6),
                          Text(
                            hw.maxMarks != null
                                ? context.tr('Score: {score} / {max}', {
                                    'score': hw.myMarks!.toStringAsFixed(1),
                                    'max': hw.maxMarks!.round(),
                                  })
                                : context.tr('Score: {score}', {'score': hw.myMarks!.toStringAsFixed(1)}),
                            style: const TextStyle(color: ClassDeskColors.emerald, fontWeight: FontWeight.w700),
                          ),
                        ],
                        const SizedBox(height: 12),
                        Wrap(
                          spacing: 8,
                          runSpacing: 8,
                          children: [
                            if (hw.attachmentId != null)
                              OutlinedButton.icon(
                                onPressed: () => _downloadAttachment(ctx, ref, hw),
                                icon: const Icon(Icons.download_rounded, size: 18),
                                label: Text(hw.attachmentName ?? context.tr('Attachment')),
                              ),
                            FilledButton.icon(
                              style: FilledButton.styleFrom(minimumSize: const Size(130, 42)),
                              onPressed: () async {
                                final submitted = await showModalBottomSheet<bool>(
                                  context: ctx,
                                  isScrollControlled: true,
                                  showDragHandle: true,
                                  builder: (_) => _SubmitHomeworkSheet(assignment: hw),
                                );
                                if (submitted == true) ref.invalidate(studentHomeworkProvider);
                              },
                              icon: Icon(status == 'PENDING' ? Icons.upload_rounded : Icons.edit_rounded, size: 18),
                              label: Text(status == 'PENDING' ? context.tr('Submit') : context.tr('Update')),
                            ),
                          ],
                        ),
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

  Future<void> _downloadAttachment(BuildContext context, WidgetRef ref, AssignmentDto hw) async {
    try {
      final bytes = await ref.read(apiClientProvider).downloadBytes('/homework/attachments/${hw.attachmentId}');
      await FileHelper.openBytes(bytes, hw.attachmentName ?? 'homework-file');
    } on ApiException catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
      }
    }
  }
}

class _SubmitHomeworkSheet extends ConsumerStatefulWidget {
  const _SubmitHomeworkSheet({required this.assignment});

  final AssignmentDto assignment;

  @override
  ConsumerState<_SubmitHomeworkSheet> createState() => _SubmitHomeworkSheetState();
}

class _SubmitHomeworkSheetState extends ConsumerState<_SubmitHomeworkSheet> {
  final _answerCtrl = TextEditingController();
  PlatformFile? _pickedFile;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _answerCtrl.dispose();
    super.dispose();
  }

  Future<void> _pickFile() async {
    final result = await FilePicker.platform.pickFiles(
      type: FileType.custom,
      allowedExtensions: ['pdf', 'png', 'jpg', 'jpeg', 'webp', 'txt', 'doc', 'docx'],
    );
    if (result != null && result.files.isNotEmpty) {
      setState(() => _pickedFile = result.files.first);
    }
  }

  Future<void> _submit() async {
    final text = _answerCtrl.text.trim();
    if (text.isEmpty && _pickedFile == null) {
      setState(() => _error = context.tr('Write your answer or attach a file before submitting.'));
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final map = <String, dynamic>{};
      if (text.isNotEmpty) map['answerText'] = text;
      if (_pickedFile?.path != null) {
        map['file'] = await MultipartFile.fromFile(
          _pickedFile!.path!,
          filename: _pickedFile!.name,
        );
      }

      await ref.read(apiClientProvider).postMultipart<dynamic>(
            '/homework/${widget.assignment.id}/submit',
            formData: FormData.fromMap(map),
            parser: (json) => json,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Homework submitted successfully!'))),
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
            Text(
              context.tr('Submit: {title}', {'title': widget.assignment.title}),
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 12),
            if (_error != null) ...[
              Text(_error!, style: const TextStyle(color: ClassDeskColors.rose, fontSize: 13)),
              const SizedBox(height: 8),
            ],
            TextField(
              controller: _answerCtrl,
              maxLines: 4,
              decoration: InputDecoration(
                labelText: context.tr('Answer / Notes'),
                hintText: context.tr('Write your solution or summary here...'),
                alignLabelWithHint: true,
              ),
            ),
            const SizedBox(height: 12),
            OutlinedButton.icon(
              onPressed: _pickFile,
              icon: const Icon(Icons.attach_file_rounded),
              label: Text(_pickedFile != null ? _pickedFile!.name : context.tr('Attach File (PDF / Image / Doc)')),
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _busy ? null : _submit,
              child: Text(_busy ? context.tr('Uploading...') : context.tr('Submit Homework')),
            ),
          ],
        ),
      ),
    );
  }
}
