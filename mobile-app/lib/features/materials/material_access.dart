import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/network/api_client.dart';
import '../auth/auth_controller.dart';
import 'material_types.dart';

/// Signed file links for study materials (`GET /materials/{id}/access`).
///
/// Links are valid for ~6 hours. They are cached per material and re-requested 5 minutes
/// before they expire, or immediately with `forceRefresh: true` after the media server
/// answered 403/410 (expired/revoked link). The cache is per signed-in user.
final materialAccessServiceProvider = Provider<MaterialAccessService>((ref) {
  ref.watch(authControllerProvider.select((s) => s.user?.id));
  return MaterialAccessService(ref.watch(apiClientProvider));
});

class MaterialAccessService {
  MaterialAccessService(this._api);

  final ApiClient _api;
  final Map<String, MaterialAccess> _cache = {};
  final Map<String, Future<MaterialAccess>> _pending = {};

  /// Throws [ApiException] (404 when the material has no file).
  Future<MaterialAccess> get(String materialId, {bool forceRefresh = false}) {
    if (!forceRefresh) {
      final cached = _cache[materialId];
      if (cached != null && cached.isFresh) return Future.value(cached);
      final pending = _pending[materialId];
      if (pending != null) return pending;
    }
    final future = _fetch(materialId);
    _pending[materialId] = future;
    return future.whenComplete(() {
      if (identical(_pending[materialId], future)) _pending.remove(materialId);
    });
  }

  /// Last known access for a material, if any (may be stale — use for UI hints only).
  MaterialAccess? peek(String materialId) => _cache[materialId];

  void invalidate(String materialId) => _cache.remove(materialId);

  Future<MaterialAccess> _fetch(String materialId) async {
    final access = await _api.getData<MaterialAccess>(
      '/materials/$materialId/access',
      parser: (json) => MaterialAccess.fromJson(json as Map<String, dynamic>),
    );
    _cache[materialId] = access;
    return access;
  }
}
