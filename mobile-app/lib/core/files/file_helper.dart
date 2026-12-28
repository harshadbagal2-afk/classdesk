import 'dart:io';
import 'dart:typed_data';
import 'dart:ui' show Rect;
import 'package:open_filex/open_filex.dart';
import 'package:path_provider/path_provider.dart';
import 'package:share_plus/share_plus.dart';

/// Saves authenticated binary downloads (QuestPDF report cards, fee receipts,
/// homework attachments) to the app cache folder and opens or shares them.
class FileHelper {
  FileHelper._();

  static Future<File> saveTempFile(Uint8List bytes, String fileName) async {
    final dir = await getTemporaryDirectory();
    final safeName = fileName.replaceAll(RegExp(r'[^a-zA-Z0-9._-]'), '_');
    final file = File('${dir.path}/$safeName');
    await file.writeAsBytes(bytes, flush: true);
    return file;
  }

  /// A file-system-safe version of [fileName] (keeps the extension, max ~120 chars).
  static String safeFileName(String fileName, {String fallback = 'file'}) {
    var name = fileName.trim().replaceAll(RegExp(r'[^a-zA-Z0-9._-]'), '_');
    name = name.replaceAll(RegExp(r'_+'), '_').replaceAll(RegExp(r'^[._]+'), '');
    if (name.isEmpty) return fallback;
    if (name.length > 120) {
      final dot = name.lastIndexOf('.');
      final ext = dot > 0 && name.length - dot <= 10 ? name.substring(dot) : '';
      name = '${name.substring(0, 120 - ext.length)}$ext';
    }
    return name;
  }

  /// Opens a file that is already on disk with the phone's default app.
  static Future<OpenResult> openFile(String path) => OpenFilex.open(path);

  /// Shares a file that is already on disk. [origin] is required on iPad (share popover anchor).
  static Future<void> shareFile(String path, {String? text, String? mimeType, Rect? origin}) async {
    await Share.shareXFiles([XFile(path, mimeType: mimeType)], text: text, sharePositionOrigin: origin);
  }

  static Future<void> openBytes(Uint8List bytes, String fileName) async {
    final file = await saveTempFile(bytes, fileName);
    await OpenFilex.open(file.path);
  }

  static Future<void> shareBytes(Uint8List bytes, String fileName, {String? text}) async {
    final file = await saveTempFile(bytes, fileName);
    await Share.shareXFiles([XFile(file.path)], text: text);
  }
}
