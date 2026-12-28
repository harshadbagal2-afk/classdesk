import 'dart:io';
import 'package:flutter/foundation.dart';
import '../network/api_client.dart';

/// Parsed deep-link target from a Firebase Cloud Messaging (FCM) data payload.
enum PushTargetType { notice, homework, fee, exam, leave, attendance, unknown }

class PushDeepLink {
  const PushDeepLink({required this.type, this.entityId});

  final PushTargetType type;
  final String? entityId;

  factory PushDeepLink.fromData(Map<String, dynamic> data) {
    final rawType = (data['type'] ?? data['category'] ?? '').toString().toLowerCase();
    final target = switch (rawType) {
      'notice' => PushTargetType.notice,
      'homework' || 'assignment' => PushTargetType.homework,
      'fee' || 'payment' || 'invoice' => PushTargetType.fee,
      'exam' => PushTargetType.exam,
      'leave' => PushTargetType.leave,
      'attendance' || 'low_attendance' => PushTargetType.attendance,
      _ => PushTargetType.unknown,
    };
    final entityId = data['entityId']?.toString() ?? data['id']?.toString();
    return PushDeepLink(type: target, entityId: entityId);
  }
}

/// Manages push-notification device token registration against ClassDesk's
/// `.NET 11` API (`POST/DELETE /api/v1/notifications/device-tokens`).
///
/// Swap-in guide for live Firebase Cloud Messaging (FCM):
/// 1. Add `firebase_core` and `firebase_messaging` to `pubspec.yaml`.
/// 2. Add `android/app/google-services.json` and `ios/Runner/GoogleService-Info.plist`.
/// 3. Request notification permission, fetch `FirebaseMessaging.instance.getToken()`,
///    and pass it to `registerDeviceToken(api, token)`.
/// 4. Call `unregisterDeviceToken(api, token)` right before logout.
/// 5. Route `FirebaseMessaging.onMessageOpenedApp` payloads through
///    `PushDeepLink.fromData(message.data)`.
class PushNotificationBridge {
  PushNotificationBridge._();

  static String get currentPlatform {
    if (kIsWeb) return 'web';
    if (Platform.isIOS) return 'ios';
    return 'android';
  }

  static Future<void> registerDeviceToken(ApiClient api, String token) async {
    final trimmed = token.trim();
    if (trimmed.isEmpty) return;
    try {
      await api.postData<dynamic>(
        '/notifications/device-tokens',
        data: {'token': trimmed, 'platform': currentPlatform},
        parser: (json) => json,
      );
    } catch (_) {
      // Never block sign-in if push registration fails transiently.
    }
  }

  static Future<void> unregisterDeviceToken(ApiClient api, String token) async {
    final trimmed = token.trim();
    if (trimmed.isEmpty) return;
    try {
      await api.dio.delete<dynamic>(
        '/notifications/device-tokens',
        data: {'token': trimmed},
      );
    } catch (_) {}
  }
}
