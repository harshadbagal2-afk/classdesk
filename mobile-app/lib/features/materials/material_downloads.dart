import 'dart:async';
import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:path_provider/path_provider.dart';

import '../../app/i18n.dart';
import '../../core/files/file_helper.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../auth/auth_controller.dart';
import 'material_access.dart';
import 'material_types.dart';

/// Progress of one running transfer.
class MaterialTransfer {
  const MaterialTransfer({required this.received, required this.total, required this.toCache});

  final int received;

  /// Full size in bytes, -1 when unknown.
  final int total;

  /// True when fetching a temporary copy for viewing (downloads not allowed / PDF viewer),
  /// false for "Download for offline".
  final bool toCache;

  double? get fraction => total > 0 ? (received / total).clamp(0.0, 1.0) : null;
}

class MaterialDownloadsState {
  const MaterialDownloadsState({this.offline = const {}, this.transfers = const {}});

  /// attachmentId → absolute path of the file saved for offline use.
  final Map<String, String> offline;

  /// attachmentId → running transfer.
  final Map<String, MaterialTransfer> transfers;

  String? offlinePathFor(StudyMaterialDto m) => m.hasFile ? offline[m.attachmentId] : null;
  bool isDownloaded(StudyMaterialDto m) => offlinePathFor(m) != null;
  MaterialTransfer? transferFor(StudyMaterialDto m) => m.hasFile ? transfers[m.attachmentId] : null;

  MaterialDownloadsState copyWith({Map<String, String>? offline, Map<String, MaterialTransfer>? transfers}) =>
      MaterialDownloadsState(offline: offline ?? this.offline, transfers: transfers ?? this.transfers);
}

/// Offline study material.
///
/// Files are saved to `<app documents>/materials/<attachmentId>/<safeFileName>`. Downloads are
/// written to `<file>.part` and renamed when complete, so a half-finished file is never shown
/// as downloaded; a failed download resumes from the `.part` file (HTTP Range) next time, while
/// a download the user cancels is deleted. View-only copies (teacher turned downloads off, or a
/// PDF opened for reading) go to `<temp>/material_cache/<attachmentId>/` instead.
final materialDownloadsProvider =
    NotifierProvider<MaterialDownloadsController, MaterialDownloadsState>(MaterialDownloadsController.new);

class MaterialDownloadsController extends Notifier<MaterialDownloadsState> {
  final Map<String, CancelToken> _tokens = {};
  final Map<String, Future<File>> _running = {};
  final Set<String> _userCancelled = {};
  final Map<String, DateTime> _lastEmit = {};

  @override
  MaterialDownloadsState build() {
    ref.onDispose(() {
      for (final token in _tokens.values) {
        token.cancel();
      }
    });
    Future.microtask(rescan);
    return const MaterialDownloadsState();
  }

  static Future<Directory> offlineRoot() async =>
      Directory('${(await getApplicationDocumentsDirectory()).path}/materials');

  static Future<Directory> _cacheRoot() async =>
      Directory('${(await getTemporaryDirectory()).path}/material_cache');

  /// Detects files saved earlier. Called on start and whenever the list loads/refreshes.
  Future<void> rescan() async {
    final found = <String, String>{};
    try {
      final root = await offlineRoot();
      if (await root.exists()) {
        await for (final entry in root.list(followLinks: false)) {
          if (entry is! Directory) continue;
          final file = await _completeFileIn(entry);
          if (file != null) found[_baseName(entry.path)] = file.path;
        }
      }
    } on FileSystemException {
      // Storage not readable right now — show nothing as downloaded.
    }
    // Keep anything that finished while we were scanning.
    for (final e in state.offline.entries) {
      if (!found.containsKey(e.key) && File(e.value).existsSync()) found[e.key] = e.value;
    }
    state = state.copyWith(offline: found);
  }

  /// A local file to view/open: the offline copy when there is one, else a temporary copy
  /// fetched with the streaming link (works even when downloads are turned off).
  Future<File> fetchForViewing(StudyMaterialDto m) async {
    final offline = state.offlinePathFor(m);
    if (offline != null && await File(offline).exists()) return File(offline);
    return _once('cache:${m.attachmentId}', () => _transfer(m, toCache: true));
  }

  /// Saves the file for offline use. Throws [ApiException] (`DOWNLOAD_NOT_ALLOWED`,
  /// `CANCELLED`, network/storage errors).
  Future<File> saveOffline(StudyMaterialDto m) async {
    final existing = state.offlinePathFor(m);
    if (existing != null && await File(existing).exists()) return File(existing);
    return _once('offline:${m.attachmentId}', () => _transfer(m, toCache: false));
  }

  /// Stops a running transfer and deletes its partial file.
  void cancel(StudyMaterialDto m) {
    final id = m.attachmentId;
    if (id == null) return;
    final token = _tokens[id];
    if (token == null) return;
    _userCancelled.add(id);
    token.cancel();
  }

  /// Deletes the offline copy (and any partial download) of this material.
  Future<void> remove(StudyMaterialDto m) async {
    final id = m.attachmentId;
    if (id == null) return;
    final transfer = state.transfers[id];
    if (transfer != null && !transfer.toCache) cancel(m);
    try {
      final dir = Directory('${(await offlineRoot()).path}/$id');
      if (await dir.exists()) await dir.delete(recursive: true);
    } on FileSystemException {
      // Already gone or locked by the OS; the state below still hides it.
    }
    state = state.copyWith(offline: {...state.offline}..remove(id));
  }

  Future<File> _once(String key, Future<File> Function() run) {
    final running = _running[key];
    if (running != null) return running;
    final future = run();
    _running[key] = future;
    return future.whenComplete(() => _running.remove(key));
  }

  Future<File> _transfer(StudyMaterialDto m, {required bool toCache}) async {
    final id = m.attachmentId;
    if (id == null || id.isEmpty) {
      throw ApiException(code: 'NO_FILE', message: ref.tr('This item has no file.'));
    }
    final accessService = ref.read(materialAccessServiceProvider);
    var access = await accessService.get(m.id);
    _ensureAllowed(access, toCache);

    final fileName = FileHelper.safeFileName(
      access.fileName.isNotEmpty ? access.fileName : (m.attachmentName ?? ''),
      fallback: 'study-material',
    );
    final File target;
    try {
      final dir = Directory('${(toCache ? await _cacheRoot() : await offlineRoot()).path}/$id');
      await dir.create(recursive: true);
      target = File('${dir.path}/$fileName');

      if (toCache && await target.exists()) return target;

      if (!toCache) {
        // Already fetched for viewing? Copy it instead of downloading again.
        final cached = await _completeFileIn(Directory('${(await _cacheRoot()).path}/$id'));
        if (cached != null) {
          final copied = await _copyInto(cached, target);
          await _removeOthers(dir, keep: copied.path);
          _markOffline(id, copied.path);
          return copied;
        }
      }
    } on FileSystemException {
      throw _storageError();
    }

    final partial = File('${target.path}.part');
    final token = CancelToken();
    _tokens[id] = token;
    _userCancelled.remove(id);
    _emit(id, MaterialTransfer(received: 0, total: access.sizeBytes > 0 ? access.sizeBytes : -1, toCache: toCache),
        force: true);

    Future<void> run(MaterialAccess a) => ref.read(apiClientProvider).downloadSignedFile(
          toCache ? a.streamUrl : (a.downloadUrl ?? a.streamUrl),
          partial.path,
          cancelToken: token,
          onProgress: (received, total) => _emit(
            id,
            MaterialTransfer(
              received: received,
              total: total > 0 ? total : (a.sizeBytes > 0 ? a.sizeBytes : -1),
              toCache: toCache,
            ),
          ),
        );

    try {
      try {
        await run(access);
      } on ApiException catch (e) {
        if (e.code != 'LINK_EXPIRED') rethrow;
        // The signed link expired (or was revoked) — get a fresh one and resume.
        access = await accessService.get(m.id, forceRefresh: true);
        _ensureAllowed(access, toCache);
        await run(access);
      }
      if (await target.exists()) await target.delete();
      final done = await partial.rename(target.path);
      if (!toCache) {
        await _removeOthers(done.parent, keep: done.path);
        _markOffline(id, done.path);
      }
      return done;
    } on ApiException catch (e) {
      if (e.code == 'CANCELLED' && _userCancelled.remove(id)) {
        try {
          if (await partial.exists()) await partial.delete();
        } on FileSystemException {
          // ignore — will be overwritten or resumed next time
        }
      }
      rethrow;
    } on FileSystemException {
      throw _storageError();
    } finally {
      if (identical(_tokens[id], token)) _tokens.remove(id);
      _clearTransfer(id);
    }
  }

  void _ensureAllowed(MaterialAccess access, bool toCache) {
    if (!toCache && !access.canDownload) {
      throw ApiException(
        code: 'DOWNLOAD_NOT_ALLOWED',
        message: ref.tr('Downloads are turned off for this file. You can still open it in the app.'),
      );
    }
  }

  ApiException _storageError() => ApiException(
        code: 'STORAGE_ERROR',
        message: ref.tr('Could not save the file. Check free space on your phone.'),
      );

  void _markOffline(String id, String path) {
    state = state.copyWith(offline: {...state.offline, id: path});
  }

  void _emit(String id, MaterialTransfer t, {bool force = false}) {
    final now = DateTime.now();
    final last = _lastEmit[id];
    final finished = t.total > 0 && t.received >= t.total;
    if (!force && !finished && last != null && now.difference(last) < const Duration(milliseconds: 200)) return;
    _lastEmit[id] = now;
    state = state.copyWith(transfers: {...state.transfers, id: t});
  }

  void _clearTransfer(String id) {
    _lastEmit.remove(id);
    if (state.transfers.containsKey(id)) {
      state = state.copyWith(transfers: {...state.transfers}..remove(id));
    }
  }

  static Future<File?> _completeFileIn(Directory dir) async {
    if (!await dir.exists()) return null;
    await for (final entry in dir.list(followLinks: false)) {
      if (entry is File && !entry.path.endsWith('.part')) return entry;
    }
    return null;
  }

  static Future<File> _copyInto(File source, File target) async {
    final partial = File('${target.path}.part');
    await source.copy(partial.path);
    if (await target.exists()) await target.delete();
    return partial.rename(target.path);
  }

  static Future<void> _removeOthers(Directory dir, {required String keep}) async {
    await for (final entry in dir.list(followLinks: false)) {
      if (entry is File && entry.path != keep && !entry.path.endsWith('.part')) {
        await entry.delete();
      }
    }
  }

  static String _baseName(String path) => path.replaceAll('\\', '/').split('/').last;
}
