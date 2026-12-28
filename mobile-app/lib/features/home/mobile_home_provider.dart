import 'dart:async';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/models/mobile_models.dart';
import '../auth/auth_controller.dart';

/// Fetches the single-call role bootstrap payload from `GET /api/v1/mobile/home`.
/// Re-fetches automatically whenever the account, `activeRole` or `selectedChildId` changes
/// (not when the profile is merely reloaded).
final mobileHomeProvider = FutureProvider.autoDispose<MobileHomeResponse>((ref) async {
  final (_, activeRole, selectedChildId) = ref.watch(
    authControllerProvider.select((s) => (s.user?.id, s.activeRole, s.selectedChildId)),
  );
  final api = ref.watch(apiClientProvider);

  final query = <String, dynamic>{};
  if (activeRole != null && activeRole.isNotEmpty) {
    query['activeRole'] = activeRole;
  }
  if (activeRole == 'PARENT' && selectedChildId != null && selectedChildId.isNotEmpty) {
    query['childStudentId'] = selectedChildId;
  }

  return api.getData<MobileHomeResponse>(
    '/mobile/home',
    queryParameters: query.isEmpty ? null : query,
    parser: (json) => MobileHomeResponse.fromJson(json as Map<String, dynamic>),
  );
});

/// Pull-to-refresh on a home tab: the summary, and the profile too (features the platform owner
/// switched on or off meanwhile).
Future<void> refreshHome(WidgetRef ref) {
  unawaited(ref.read(authControllerProvider.notifier).refreshProfile());
  return ref.refresh(mobileHomeProvider.future);
}
