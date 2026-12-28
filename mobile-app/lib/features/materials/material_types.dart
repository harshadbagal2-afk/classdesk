import 'package:flutter/material.dart';

import '../../app/config.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/student_models.dart';

/// What a study material item is, as far as the app is concerned.
enum MaterialKind { video, pdf, document, note, link }

/// Filter chips on the materials list.
enum MaterialFilter { all, videos, pdfs, notesAndFiles, links }

/// Upload limits — keep in sync with the API (`POST /materials`).
const List<String> kVideoExtensions = ['mp4', 'm4v', 'webm', 'mov'];
const List<String> kDocumentExtensions = [
  'pdf', 'doc', 'docx', 'ppt', 'pptx', 'xls', 'xlsx', 'csv', 'txt', 'png', 'jpg', 'jpeg', 'webp', 'zip',
];
const int kMaxVideoBytes = 1024 * 1024 * 1024; // 1 GB
const int kMaxDocumentBytes = 50 * 1024 * 1024; // 50 MB

/// Lower-case extension without the dot (`"Notes.PDF"` → `"pdf"`), or `''`.
String fileExtension(String? name) {
  if (name == null) return '';
  final dot = name.lastIndexOf('.');
  if (dot < 0 || dot == name.length - 1) return '';
  return name.substring(dot + 1).toLowerCase();
}

/// MIME type for an upload, from the file extension.
String mimeTypeForExtension(String ext) => switch (ext) {
      'mp4' || 'm4v' => 'video/mp4',
      'webm' => 'video/webm',
      'mov' => 'video/quicktime',
      'pdf' => 'application/pdf',
      'doc' => 'application/msword',
      'docx' => 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
      'ppt' => 'application/vnd.ms-powerpoint',
      'pptx' => 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
      'xls' => 'application/vnd.ms-excel',
      'xlsx' => 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
      'csv' => 'text/csv',
      'txt' => 'text/plain',
      'png' => 'image/png',
      'jpg' || 'jpeg' => 'image/jpeg',
      'webp' => 'image/webp',
      'zip' => 'application/zip',
      _ => 'application/octet-stream',
    };

/// Turns a server path such as `/media/<id>?exp=…&sig=…` into a full URL.
String resolveMediaUrl(String path) {
  if (path.startsWith('http://') || path.startsWith('https://')) return path;
  return '${AppConfig.apiBaseUrl}${path.startsWith('/') ? '' : '/'}$path';
}

/// True for http/https links only (never open `javascript:`, `file:` and the like).
bool isWebLink(String? url) {
  final uri = url == null ? null : Uri.tryParse(url.trim());
  return uri != null && (uri.scheme == 'http' || uri.scheme == 'https') && uri.host.isNotEmpty;
}

extension StudyMaterialX on StudyMaterialDto {
  MaterialKind get kind => switch (type.toLowerCase()) {
        'video' => MaterialKind.video,
        'pdf' => MaterialKind.pdf,
        'videolink' || 'link' => MaterialKind.link,
        'note' || 'notes' => MaterialKind.note,
        'document' => MaterialKind.document,
        _ => hasFile ? MaterialKind.document : (isWebLink(externalUrl) ? MaterialKind.link : MaterialKind.note),
      };

  bool get hasFile => attachmentId != null && attachmentId!.isNotEmpty;

  String get fileExt => fileExtension(attachmentName);

  /// A note with no file — the description holds the text.
  bool get isTextNote => !hasFile && kind == MaterialKind.note;

  bool get isVideoFile =>
      hasFile &&
      (kind == MaterialKind.video ||
          (attachmentContentType?.toLowerCase().startsWith('video/') ?? false) ||
          kVideoExtensions.contains(fileExt));

  bool get isPdfFile =>
      hasFile &&
      !isVideoFile &&
      (kind == MaterialKind.pdf ||
          (attachmentContentType?.toLowerCase().contains('pdf') ?? false) ||
          fileExt == 'pdf');

  MaterialFilter get filterGroup => switch (kind) {
        MaterialKind.video => MaterialFilter.videos,
        MaterialKind.pdf => MaterialFilter.pdfs,
        MaterialKind.link => MaterialFilter.links,
        MaterialKind.document || MaterialKind.note => MaterialFilter.notesAndFiles,
      };

  /// Key used by the subject filter (id when present, else the name).
  String get subjectKey => subjectId.isNotEmpty ? subjectId : subjectName;

  /// "Class 8 · Section A" / "JEE 2027 · Batch A".
  String classSectionLabel(Terms t) {
    final parts = [
      if (classRoomName.trim().isNotEmpty) classRoomName.trim(),
      if (sectionName.trim().isNotEmpty) t.sectionLabel(sectionName),
    ];
    return parts.join(' · ');
  }
}

/// `GET /materials/{id}/access` — short-lived signed links for one material's file.
class MaterialAccess {
  const MaterialAccess({
    required this.streamPath,
    required this.downloadPath,
    required this.fileName,
    required this.contentType,
    required this.sizeBytes,
    required this.expiresAtUtc,
  });

  final String streamPath;

  /// Null when this user may not download the file (view/stream in the app only).
  final String? downloadPath;
  final String fileName;
  final String contentType;
  final int sizeBytes;
  final DateTime expiresAtUtc;

  factory MaterialAccess.fromJson(Map<String, dynamic> json) {
    final download = json['downloadPath'] as String?;
    return MaterialAccess(
      streamPath: json['streamPath'] as String? ?? '',
      downloadPath: download == null || download.isEmpty ? null : download,
      fileName: json['fileName'] as String? ?? '',
      contentType: json['contentType'] as String? ?? '',
      sizeBytes: (json['sizeBytes'] as num?)?.toInt() ?? 0,
      expiresAtUtc: DateTime.tryParse(json['expiresAtUtc'] as String? ?? '')?.toUtc() ??
          DateTime.now().toUtc().add(const Duration(minutes: 30)),
    );
  }

  String get streamUrl => resolveMediaUrl(streamPath);
  String? get downloadUrl => downloadPath == null ? null : resolveMediaUrl(downloadPath!);
  bool get canDownload => downloadPath != null;

  /// Still usable for a while — a fresh link is requested 5 minutes before expiry.
  bool get isFresh => DateTime.now().toUtc().isBefore(expiresAtUtc.subtract(const Duration(minutes: 5)));
}

/* -------------------------------------------------------------------------- */
/* Shared presentation helpers                                                 */
/* -------------------------------------------------------------------------- */

/// "245 MB", "1.2 GB", "820 KB".
String formatFileSize(BuildContext context, int bytes) {
  const kb = 1024;
  const mb = kb * 1024;
  const gb = mb * 1024;
  if (bytes >= gb) return context.tr('{n} GB', {'n': _trim(bytes / gb, 1)});
  if (bytes >= mb) return context.tr('{n} MB', {'n': _trim(bytes / mb, bytes >= 100 * mb ? 0 : 1)});
  if (bytes >= kb) return context.tr('{n} KB', {'n': (bytes / kb).round()});
  return context.tr('{n} bytes', {'n': bytes});
}

String _trim(double value, int decimals) {
  final s = value.toStringAsFixed(decimals);
  return s.contains('.') ? s.replaceAll(RegExp(r'\.?0+$'), '') : s;
}

/// Short type label for a chip ("Video", "PDF", "Notes"…).
String materialTypeLabel(BuildContext context, StudyMaterialDto m) => switch (m.kind) {
      MaterialKind.video => context.tr('Video'),
      MaterialKind.pdf => context.tr('PDF'),
      MaterialKind.document => context.tr('Document'),
      MaterialKind.note => context.tr('Notes'),
      MaterialKind.link => context.tr('Video link'),
    };

class MaterialVisual {
  const MaterialVisual(this.icon, this.color);
  final IconData icon;
  final Color color;
}

MaterialVisual materialVisual(StudyMaterialDto m) {
  if (m.isVideoFile) return const MaterialVisual(Icons.play_circle_fill_rounded, ClassDeskColors.violet);
  if (m.isPdfFile) return const MaterialVisual(Icons.picture_as_pdf_rounded, ClassDeskColors.rose);
  switch (m.kind) {
    case MaterialKind.link:
      return const MaterialVisual(Icons.smart_display_rounded, ClassDeskColors.indigo);
    case MaterialKind.note when !m.hasFile:
      return const MaterialVisual(Icons.sticky_note_2_rounded, ClassDeskColors.amber);
    default:
      break;
  }
  return switch (m.fileExt) {
    'ppt' || 'pptx' => const MaterialVisual(Icons.slideshow_rounded, ClassDeskColors.amber),
    'xls' || 'xlsx' || 'csv' => const MaterialVisual(Icons.table_chart_rounded, ClassDeskColors.emerald),
    'png' || 'jpg' || 'jpeg' || 'webp' => const MaterialVisual(Icons.image_rounded, ClassDeskColors.cyan),
    'zip' => const MaterialVisual(Icons.folder_zip_rounded, ClassDeskColors.ink500),
    _ => m.kind == MaterialKind.note
        ? const MaterialVisual(Icons.sticky_note_2_rounded, ClassDeskColors.amber)
        : const MaterialVisual(Icons.description_rounded, ClassDeskColors.cyan),
  };
}

/// Coloured rounded tile with the material's icon.
class MaterialTypeTile extends StatelessWidget {
  const MaterialTypeTile({super.key, required this.material, this.size = 46});

  final StudyMaterialDto material;
  final double size;

  @override
  Widget build(BuildContext context) {
    final v = materialVisual(material);
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: v.color.withValues(alpha: isDark ? 0.2 : 0.12),
        borderRadius: BorderRadius.circular(size * 0.28),
        border: Border.all(color: v.color.withValues(alpha: 0.18)),
      ),
      child: Icon(v.icon, color: v.color, size: size * 0.52),
    );
  }
}
