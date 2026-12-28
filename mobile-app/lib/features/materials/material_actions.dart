import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:open_filex/open_filex.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../app/i18n.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../auth/auth_controller.dart';
import '../student/student_providers.dart';
import 'material_access.dart';
import 'material_downloads.dart';
import 'material_pdf_screen.dart';
import 'material_types.dart';
import 'material_video_screen.dart';
import 'material_widgets.dart';

void _snack(BuildContext context, String message) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(message)));
}

/// Shows an error from a material action (ignores user cancellations).
void showMaterialError(BuildContext context, Object error) {
  if (!context.mounted) return;
  if (error is ApiException && error.code == 'CANCELLED') return;
  final message = error is ApiException
      // Known app/server messages have translations; anything else shows as received.
      ? context.tr(error.message)
      : context.tr('Something went wrong. Please try again.');
  _snack(context, message);
}

/// Where the share sheet should point on iPad.
Rect? shareOriginOf(BuildContext context) {
  final box = context.findRenderObject();
  if (box is RenderBox && box.hasSize) return box.localToGlobal(Offset.zero) & box.size;
  return null;
}

/// Tap on a material: play video / read PDF in the app, open documents with the phone's app,
/// show text notes, open links externally.
Future<void> openMaterial(BuildContext context, WidgetRef ref, StudyMaterialDto m) async {
  if (m.isTextNote) {
    await showTextNoteSheet(context, m);
    return;
  }
  if (!m.hasFile) {
    if (isWebLink(m.externalUrl)) {
      await openExternalLink(context, m.externalUrl);
    } else if ((m.description ?? '').trim().isNotEmpty) {
      await showTextNoteSheet(context, m);
    } else {
      _snack(context, context.tr('This item has no file.'));
    }
    return;
  }
  if (m.isVideoFile) {
    await Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => MaterialVideoScreen(material: m)));
  } else if (m.isPdfFile) {
    await Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => MaterialPdfScreen(material: m)));
  } else {
    await openDocument(context, ref, m);
  }
}

/// Opens an http/https link in the browser / YouTube / Drive app.
Future<void> openExternalLink(BuildContext context, String? url) async {
  if (!isWebLink(url)) {
    _snack(context, context.tr('This link cannot be opened.'));
    return;
  }
  var opened = false;
  try {
    opened = await launchUrl(Uri.parse(url!.trim()), mode: LaunchMode.externalApplication);
  } on PlatformException {
    opened = false;
  }
  if (!opened && context.mounted) _snack(context, context.tr('This link cannot be opened.'));
}

/// Downloads (to offline storage when allowed, else a temporary copy) and opens the file
/// with the phone's app (Word, PowerPoint, Sheets, Gallery…).
Future<void> openDocument(BuildContext context, WidgetRef ref, StudyMaterialDto m) async {
  final downloads = ref.read(materialDownloadsProvider.notifier);
  File file;
  try {
    if (m.allowDownload) {
      try {
        file = await downloads.saveOffline(m);
      } on ApiException catch (e) {
        if (e.code != 'DOWNLOAD_NOT_ALLOWED') rethrow;
        file = await downloads.fetchForViewing(m);
      }
    } else {
      file = await downloads.fetchForViewing(m);
    }
  } catch (e) {
    if (context.mounted) showMaterialError(context, e);
    return;
  }
  final result = await FileHelper.openFile(file.path);
  if (!context.mounted) return;
  switch (result.type) {
    case ResultType.done:
      break;
    case ResultType.noAppToOpen:
      _snack(context, context.tr('No app on your phone can open this file.'));
    case ResultType.fileNotFound:
      await ref.read(materialDownloadsProvider.notifier).rescan();
      if (context.mounted) _snack(context, context.tr('The file was not found. Please download it again.'));
    case ResultType.permissionDenied:
    case ResultType.error:
      _snack(context, context.tr('Could not open this file.'));
  }
}

/// "Download for offline".
Future<void> downloadMaterial(BuildContext context, WidgetRef ref, StudyMaterialDto m) async {
  try {
    await ref.read(materialDownloadsProvider.notifier).saveOffline(m);
    if (context.mounted) _snack(context, context.tr('Saved for offline use'));
  } catch (e) {
    if (context.mounted) showMaterialError(context, e);
  }
}

/// "Remove download" (asks first).
Future<void> removeMaterialDownload(BuildContext context, WidgetRef ref, StudyMaterialDto m) async {
  final ok = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(c.tr('Remove download?')),
      content: Text(c.tr('The offline copy will be deleted from this phone. You can download it again any time.')),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: Text(c.tr('Cancel'))),
        FilledButton(onPressed: () => Navigator.pop(c, true), child: Text(c.tr('Remove'))),
      ],
    ),
  );
  if (ok != true) return;
  await ref.read(materialDownloadsProvider.notifier).remove(m);
  if (context.mounted) _snack(context, context.tr('Download removed'));
}

/// Shares the file (only when the teacher allows downloads).
Future<void> shareMaterial(BuildContext context, WidgetRef ref, StudyMaterialDto m, {Rect? origin}) async {
  final downloads = ref.read(materialDownloadsProvider.notifier);
  try {
    final offline = ref.read(materialDownloadsProvider).offlinePathFor(m);
    File file;
    String? mime = m.attachmentContentType;
    if (offline != null && await File(offline).exists()) {
      file = File(offline);
    } else {
      final access = await ref.read(materialAccessServiceProvider).get(m.id);
      if (!access.canDownload) {
        if (context.mounted) {
          _snack(context, context.tr('Downloads are turned off for this file. You can still open it in the app.'));
        }
        return;
      }
      mime = access.contentType.isNotEmpty ? access.contentType : mime;
      file = await downloads.fetchForViewing(m);
    }
    await FileHelper.shareFile(file.path, text: m.title, mimeType: mime, origin: origin);
  } catch (e) {
    if (context.mounted) showMaterialError(context, e);
  }
}

/// Teacher/admin: deletes the material for everyone (asks first). Returns true when deleted.
Future<bool> deleteMaterial(BuildContext context, WidgetRef ref, StudyMaterialDto m) async {
  final ok = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(c.tr('Delete this material?')),
      content: Text(c.tr('"{title}" will be removed for students and parents.', {'title': m.title})),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: Text(c.tr('Cancel'))),
        FilledButton(
          style: FilledButton.styleFrom(backgroundColor: Theme.of(c).colorScheme.error),
          onPressed: () => Navigator.pop(c, true),
          child: Text(c.tr('Delete')),
        ),
      ],
    ),
  );
  if (ok != true) return false;
  try {
    await ref.read(apiClientProvider).deleteData('/materials/${m.id}');
    await ref.read(materialDownloadsProvider.notifier).remove(m);
    ref.invalidate(studentMaterialsProvider);
    if (context.mounted) _snack(context, context.tr('Material deleted'));
    return true;
  } catch (e) {
    if (context.mounted) showMaterialError(context, e);
    return false;
  }
}
