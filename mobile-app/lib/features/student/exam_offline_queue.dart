import 'dart:convert';
import 'dart:io';
import 'package:path_provider/path_provider.dart';
import '../../core/models/exam_models.dart';

/// Crash-safe local disk queue for unsynced exam answers.
///
/// Uses JSON files inside the app documents directory (zero extra native
/// dependencies) so answers survive temporary internet drops AND app restarts
/// until `POST /exams/attempts/{attemptId}/sync` confirms receipt.
class ExamOfflineQueue {
  ExamOfflineQueue._();

  static Future<File> _fileFor(String attemptId) async {
    final dir = await getApplicationDocumentsDirectory();
    final safe = attemptId.replaceAll(RegExp(r'[^a-zA-Z0-9_-]'), '_');
    return File('${dir.path}/exam_queue_$safe.json');
  }

  static Future<Map<String, DraftAnswer>> loadPending(String attemptId) async {
    try {
      final file = await _fileFor(attemptId);
      if (!await file.exists()) return {};
      final raw = await file.readAsString();
      if (raw.trim().isEmpty) return {};
      final map = jsonDecode(raw) as Map<String, dynamic>;
      return map.map(
        (key, val) => MapEntry(key, DraftAnswer.fromJson(val as Map<String, dynamic>)),
      );
    } catch (_) {
      return {};
    }
  }

  static Future<void> savePending(
    String attemptId,
    Map<String, DraftAnswer> pending,
  ) async {
    try {
      final file = await _fileFor(attemptId);
      if (pending.isEmpty) {
        if (await file.exists()) await file.delete();
        return;
      }
      final encoded = jsonEncode(pending.map((k, v) => MapEntry(k, v.toJson())));
      await file.writeAsString(encoded, flush: true);
    } catch (_) {}
  }

  static Future<void> clear(String attemptId) async {
    try {
      final file = await _fileFor(attemptId);
      if (await file.exists()) await file.delete();
    } catch (_) {}
  }
}
