import 'package:dio/dio.dart';
import 'package:file_picker/file_picker.dart';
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
import '../student/student_providers.dart';
import '../teacher/teacher_providers.dart';
import 'material_types.dart';
import 'materials_screen.dart';

enum _UploadMode { file, link, note }

/// Teachers/admins share a recorded lecture, PDF, notes/document, video link or a text note
/// with one section/batch.
class TeacherUploadMaterialScreen extends ConsumerStatefulWidget {
  const TeacherUploadMaterialScreen({super.key});

  @override
  ConsumerState<TeacherUploadMaterialScreen> createState() => _TeacherUploadMaterialScreenState();
}

class _TeacherUploadMaterialScreenState extends ConsumerState<TeacherUploadMaterialScreen> {
  final _titleCtrl = TextEditingController();
  final _descCtrl = TextEditingController();
  final _urlCtrl = TextEditingController();
  ScopedSectionRef? _section;
  String? _subjectId;
  _UploadMode _mode = _UploadMode.file;
  PlatformFile? _file;
  String? _fileError;
  bool _allowDownload = true;
  bool _preparingFile = false;

  bool _busy = false;
  CancelToken? _cancelToken;
  int _sent = 0;
  int _total = 0;
  DateTime _lastProgress = DateTime.fromMillisecondsSinceEpoch(0);
  String? _error;

  @override
  void dispose() {
    _cancelToken?.cancel();
    _titleCtrl.dispose();
    _descCtrl.dispose();
    _urlCtrl.dispose();
    super.dispose();
  }

  String get _fileExt => fileExtension(_file?.name);
  bool get _isVideo => kVideoExtensions.contains(_fileExt);

  /// Type sent to the API (the server re-checks it from the file extension).
  String get _type => switch (_mode) {
        _UploadMode.link => 'VideoLink',
        _UploadMode.note => 'Note',
        _UploadMode.file => _isVideo ? 'Video' : (_fileExt == 'pdf' ? 'Pdf' : 'Document'),
      };

  Future<void> _pickFile() async {
    setState(() {
      _fileError = null;
      _error = null;
    });
    FilePickerResult? result;
    try {
      result = await FilePicker.platform.pickFiles(
        type: FileType.custom,
        allowedExtensions: const [...kVideoExtensions, ...kDocumentExtensions],
        allowCompression: false,
        onFileLoading: (status) {
          if (mounted) setState(() => _preparingFile = status == FilePickerStatus.picking);
        },
      );
    } catch (_) {
      result = null;
      if (mounted) setState(() => _fileError = context.tr('Could not open the file picker. Please try again.'));
    } finally {
      if (mounted) setState(() => _preparingFile = false);
    }
    if (!mounted || result == null || result.files.isEmpty) return;

    final picked = result.files.first;
    final ext = fileExtension(picked.name);
    final isVideo = kVideoExtensions.contains(ext);
    final sizeText = formatFileSize(context, picked.size);
    String? problem;
    if (picked.path == null) {
      problem = context.tr('Could not read this file. Please pick it again.');
    } else if (!isVideo && !kDocumentExtensions.contains(ext)) {
      problem = context.tr('This file type is not supported. Pick a video (MP4, MOV, WEBM) or a PDF, Word, PowerPoint, Excel, image or ZIP file.');
    } else if (isVideo && picked.size > kMaxVideoBytes) {
      problem = context.tr('This video is {size}. Videos can be up to 1 GB — compress it, or share it as a YouTube/Drive link instead.', {'size': sizeText});
    } else if (!isVideo && picked.size > kMaxDocumentBytes) {
      problem = context.tr('This file is {size}. Files can be up to 50 MB.', {'size': sizeText});
    }
    setState(() {
      if (problem != null) {
        _file = null;
        _fileError = problem;
        return;
      }
      _file = picked;
      // Videos: watch in the app only by default. Other files: downloadable by default.
      _allowDownload = !isVideo;
      if (_titleCtrl.text.trim().isEmpty) {
        final dot = picked.name.lastIndexOf('.');
        _titleCtrl.text = (dot > 0 ? picked.name.substring(0, dot) : picked.name).replaceAll(RegExp(r'[_]+'), ' ').trim();
      }
    });
  }

  String? _validate(Terms t) {
    if (_section == null || _subjectId == null) {
      return context.tr('Select a {section} and subject.', {'section': t.section});
    }
    if (_titleCtrl.text.trim().isEmpty) return context.tr('Enter a title.');
    switch (_mode) {
      case _UploadMode.file:
        if (_file == null) return context.tr('Pick a file to upload.');
      case _UploadMode.link:
        if (!isWebLink(_urlCtrl.text)) return context.tr('Enter a valid link starting with http:// or https://');
      case _UploadMode.note:
        if (_descCtrl.text.trim().isEmpty) return context.tr('Write the note text.');
    }
    return null;
  }

  Future<void> _upload(TeacherScopeBundle scope) async {
    final t = ref.read(termsProvider);
    final problem = _validate(t);
    if (problem != null) {
      setState(() => _error = problem);
      return;
    }
    FocusScope.of(context).unfocus();

    final file = _mode == _UploadMode.file ? _file : null;
    final token = CancelToken();
    setState(() {
      _busy = true;
      _error = null;
      _cancelToken = token;
      _sent = 0;
      _total = file?.size ?? 0;
    });

    final fields = <String, dynamic>{
      'academicYearId': scope.academicYearId,
      'sectionId': _section!.sectionId,
      'subjectId': _subjectId!,
      'title': _titleCtrl.text.trim(),
      if (_descCtrl.text.trim().isNotEmpty) 'description': _descCtrl.text.trim(),
      'type': _type,
      if (_mode == _UploadMode.link) 'externalUrl': _urlCtrl.text.trim(),
      'allowDownload': (file == null || _allowDownload) ? 'true' : 'false',
    };

    try {
      await ref.read(apiClientProvider).postMultipartWithProgress<dynamic>(
            '/materials',
            buildFormData: () async => FormData.fromMap({
              ...fields,
              if (file != null)
                'file': await MultipartFile.fromFile(
                  file.path!,
                  filename: file.name,
                  contentType: DioMediaType.parse(mimeTypeForExtension(fileExtension(file.name))),
                ),
            }),
            parser: (json) => json,
            cancelToken: token,
            onSendProgress: _onSendProgress,
          );
      ref.invalidate(studentMaterialsProvider);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Study material published!'))),
      );
      Navigator.of(context).pop();
    } on ApiException catch (e) {
      if (!mounted) return;
      if (e.code == 'CANCELLED') {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(context.tr('Upload cancelled'))));
      } else {
        setState(() => _error = context.tr(e.message));
      }
    } finally {
      if (mounted) {
        setState(() {
          _busy = false;
          _cancelToken = null;
        });
      }
    }
  }

  void _onSendProgress(int sent, int total) {
    if (!mounted) return;
    final now = DateTime.now();
    final finished = total > 0 && sent >= total;
    if (!finished && now.difference(_lastProgress) < const Duration(milliseconds: 150)) return;
    _lastProgress = now;
    setState(() {
      _sent = sent;
      if (total > 0) _total = total;
    });
  }

  Future<bool> _confirmCancel() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(c.tr('Cancel upload?')),
        content: Text(c.tr('The upload will stop and nothing will be published.')),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: Text(c.tr('Keep uploading'))),
          FilledButton(onPressed: () => Navigator.pop(c, true), child: Text(c.tr('Cancel upload'))),
        ],
      ),
    );
    return ok == true;
  }

  Future<void> _cancelUpload() async {
    if (!await _confirmCancel()) return;
    _cancelToken?.cancel();
  }

  @override
  Widget build(BuildContext context) {
    final scopeAsync = ref.watch(teacherScopeProvider);
    final t = ref.watch(termsProvider);
    return PopScope(
      canPop: !_busy,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        if (!await _confirmCancel()) return;
        _cancelToken?.cancel();
        if (mounted) Navigator.of(context).pop();
      },
      child: Scaffold(
        appBar: AppBar(
          title: Text(context.tr('Upload Study Material')),
          actions: [
            IconButton(
              tooltip: context.tr('Shared material'),
              icon: const Icon(Icons.video_library_outlined),
              onPressed: _busy
                  ? null
                  : () => Navigator.of(context).push(
                        MaterialPageRoute<void>(builder: (_) => const StudentMaterialsScreen(canManage: true)),
                      ),
            ),
          ],
        ),
        body: scopeAsync.when(
          loading: () => const ListSkeleton(),
          error: (e, _) => ErrorStateView(message: e.toString(), onRetry: () => ref.invalidate(teacherScopeProvider)),
          data: (scope) {
            if (scope.sections.isEmpty) {
              return EmptyStateView(
                icon: Icons.menu_book_outlined,
                title: context.tr('No assigned {sections}', {'sections': t.sections}),
                message: context.tr(
                  'Ask your {institute} admin to assign {sections} before uploading material.',
                  {'institute': t.institute, 'sections': t.sections},
                ),
              );
            }
            _section ??= scope.sections.first;
            _subjectId ??= _section!.subjects.isNotEmpty ? _section!.subjects.first.id : null;
            return _buildForm(context, scope, t);
          },
        ),
      ),
    );
  }

  Widget _buildForm(BuildContext context, TeacherScopeBundle scope, Terms t) {
    final theme = Theme.of(context);
    return AbsorbPointer(
      absorbing: _busy,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          SegmentedButton<_UploadMode>(
            segments: [
              ButtonSegment(
                value: _UploadMode.file,
                icon: const Icon(Icons.upload_file_rounded),
                label: Text(context.tr('Upload file')),
              ),
              ButtonSegment(
                value: _UploadMode.link,
                icon: const Icon(Icons.smart_display_outlined),
                label: Text(context.tr('Video link')),
              ),
              ButtonSegment(
                value: _UploadMode.note,
                icon: const Icon(Icons.sticky_note_2_outlined),
                label: Text(context.tr('Text note')),
              ),
            ],
            selected: {_mode},
            showSelectedIcon: false,
            onSelectionChanged: (s) => setState(() {
              _mode = s.first;
              _error = null;
            }),
          ),
          const SizedBox(height: 16),
          DropdownButtonFormField<String>(
            initialValue: _section!.sectionId,
            isExpanded: true,
            decoration: InputDecoration(labelText: t.Section),
            items: scope.sections
                .map((s) => DropdownMenuItem(value: s.sectionId, child: Text(s.label(t), overflow: TextOverflow.ellipsis)))
                .toList(),
            onChanged: (id) {
              final next = scope.sections.firstWhere((s) => s.sectionId == id);
              setState(() {
                _section = next;
                _subjectId = next.subjects.isNotEmpty ? next.subjects.first.id : null;
              });
            },
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<String>(
            key: ValueKey('subject-${_section!.sectionId}'),
            initialValue: _subjectId,
            isExpanded: true,
            decoration: InputDecoration(labelText: context.tr('Subject')),
            items: _section!.subjects
                .map((s) => DropdownMenuItem(value: s.id, child: Text(s.name, overflow: TextOverflow.ellipsis)))
                .toList(),
            onChanged: (v) => setState(() => _subjectId = v),
          ),
          const SizedBox(height: 16),
          if (_mode == _UploadMode.file) ...[
            _buildFilePicker(context),
            const SizedBox(height: 16),
          ],
          TextField(
            controller: _titleCtrl,
            textCapitalization: TextCapitalization.sentences,
            maxLength: 200,
            decoration: InputDecoration(labelText: context.tr('Title'), counterText: ''),
          ),
          const SizedBox(height: 12),
          if (_mode == _UploadMode.link) ...[
            TextField(
              controller: _urlCtrl,
              keyboardType: TextInputType.url,
              autocorrect: false,
              decoration: InputDecoration(
                labelText: context.tr('Video link'),
                hintText: 'https://youtube.com/…',
                helperText: context.tr('YouTube, Google Drive or any https:// link'),
                prefixIcon: const Icon(Icons.link_rounded),
              ),
            ),
            const SizedBox(height: 12),
          ],
          TextField(
            controller: _descCtrl,
            textCapitalization: TextCapitalization.sentences,
            minLines: _mode == _UploadMode.note ? 6 : 2,
            maxLines: _mode == _UploadMode.note ? 16 : 4,
            decoration: InputDecoration(
              labelText: _mode == _UploadMode.note ? context.tr('Note text') : context.tr('Description (optional)'),
              alignLabelWithHint: true,
            ),
          ),
          if (_mode == _UploadMode.file && _file != null) ...[
            const SizedBox(height: 8),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              value: _allowDownload,
              onChanged: (v) => setState(() => _allowDownload = v),
              title: Text(context.tr('Students can download')),
              subtitle: Text(
                _allowDownload
                    ? context.tr('Students can save it on their phone and use it offline.')
                    : (_isVideo
                        ? context.tr('Students can watch it in the app but cannot save the file.')
                        : context.tr('Students can open it in the app but cannot save the file.')),
              ),
            ),
          ],
          const SizedBox(height: 8),
          Text(
            context.tr('Students in this {section} can open it', {'section': t.section}),
            style: theme.textTheme.bodySmall,
          ),
          const SizedBox(height: 16),
          if (_error != null) ...[
            Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: ClassDeskColors.rose.withValues(alpha: 0.08),
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: ClassDeskColors.rose.withValues(alpha: 0.25)),
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(Icons.error_outline_rounded, color: ClassDeskColors.rose, size: 20),
                  const SizedBox(width: 8),
                  Expanded(child: Text(_error!, style: const TextStyle(color: ClassDeskColors.rose))),
                ],
              ),
            ),
            const SizedBox(height: 12),
          ],
          if (_busy)
            // Progress card settles in where the button was.
            FadeSlideIn(
              offset: const Offset(0, 8),
              duration: const Duration(milliseconds: 320),
              child: _UploadProgress(
                sent: _sent,
                total: _total,
                hasFile: _mode == _UploadMode.file,
                onCancel: _cancelUpload,
              ),
            )
          else
            PressableScale(
              scale: 0.98,
              child: FilledButton.icon(
                onPressed: () {
                  Motion.primaryHaptic();
                  _upload(scope);
                },
                icon: const Icon(Icons.publish_rounded),
                label: Text(context.tr('Publish Material')),
              ),
            ),
        ],
      ),
    );
  }

  Widget _buildFilePicker(BuildContext context) {
    final theme = Theme.of(context);
    final file = _file;
    final children = <Widget>[];
    if (_preparingFile) {
      children.add(
        Row(
          children: [
            const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2.4)),
            const SizedBox(width: 12),
            Expanded(child: Text(context.tr('Preparing file…'))),
          ],
        ),
      );
    } else if (file == null) {
      children.add(
        OutlinedButton.icon(
          onPressed: _pickFile,
          style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(52)),
          icon: const Icon(Icons.upload_file_rounded),
          label: Text(context.tr('Choose video, PDF or notes file')),
        ),
      );
    } else {
      final typeLabel = _isVideo
          ? context.tr('Video')
          : (_fileExt == 'pdf' ? context.tr('PDF') : context.tr('Document'));
      final color = _isVideo
          ? ClassDeskColors.violet
          : (_fileExt == 'pdf' ? ClassDeskColors.rose : ClassDeskColors.cyan);
      children.add(
        Card(
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.fromLTRB(12, 10, 4, 10),
            child: Row(
              children: [
                Icon(
                  _isVideo
                      ? Icons.play_circle_fill_rounded
                      : (_fileExt == 'pdf' ? Icons.picture_as_pdf_rounded : Icons.description_rounded),
                  color: color,
                  size: 32,
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(file.name, maxLines: 2, overflow: TextOverflow.ellipsis, style: theme.textTheme.titleSmall),
                      const SizedBox(height: 4),
                      Row(
                        children: [
                          StatusPill(label: typeLabel, color: color),
                          const SizedBox(width: 8),
                          Text(formatFileSize(context, file.size), style: theme.textTheme.bodySmall),
                        ],
                      ),
                    ],
                  ),
                ),
                IconButton(
                  tooltip: context.tr('Change file'),
                  icon: const Icon(Icons.swap_horiz_rounded),
                  onPressed: _pickFile,
                ),
                IconButton(
                  tooltip: context.tr('Remove'),
                  icon: const Icon(Icons.close_rounded),
                  onPressed: () => setState(() => _file = null),
                ),
              ],
            ),
          ),
        ),
      );
    }
    if (_fileError != null) {
      children.add(Padding(
        padding: const EdgeInsets.only(top: 8),
        child: Text(_fileError!, style: const TextStyle(color: ClassDeskColors.rose)),
      ));
    }
    children.add(Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Text(
        context.tr('Videos: MP4, M4V, WEBM, MOV up to 1 GB. Files: PDF, Word, PowerPoint, Excel, CSV, TXT, images, ZIP up to 50 MB.'),
        style: theme.textTheme.bodySmall,
      ),
    ));
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: children);
  }
}

class _UploadProgress extends StatelessWidget {
  const _UploadProgress({required this.sent, required this.total, required this.hasFile, required this.onCancel});

  final int sent;
  final int total;
  final bool hasFile;
  final VoidCallback onCancel;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final fraction = total > 0 ? (sent / total).clamp(0.0, 1.0) : null;
    final processing = fraction != null && fraction >= 1;
    final String headline;
    if (!hasFile) {
      headline = context.tr('Publishing…');
    } else if (processing) {
      headline = context.tr('Finishing up on the server…');
    } else {
      headline = context.tr('Uploading… {percent}%', {'percent': ((fraction ?? 0) * 100).floor()});
    }
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 12, 8, 14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(Icons.cloud_upload_outlined, color: ClassDeskColors.brand500),
                const SizedBox(width: 10),
                Expanded(child: Text(headline, style: theme.textTheme.titleSmall)),
                TextButton(onPressed: onCancel, child: Text(context.tr('Cancel'))),
              ],
            ),
            const SizedBox(height: 8),
            Padding(
              padding: const EdgeInsets.only(right: 8),
              child: ClipRRect(
                borderRadius: BorderRadius.circular(99),
                child: LinearProgressIndicator(value: hasFile && !processing ? fraction : null, minHeight: 8),
              ),
            ),
            if (hasFile && total > 0) ...[
              const SizedBox(height: 8),
              Text(
                context.tr('{sent} of {total} sent', {
                  'sent': formatFileSize(context, sent),
                  'total': formatFileSize(context, total),
                }),
                style: theme.textTheme.bodySmall,
              ),
              const SizedBox(height: 2),
              Text(context.tr('Keep the app open until the upload finishes.'), style: theme.textTheme.bodySmall),
            ],
          ],
        ),
      ),
    );
  }
}
