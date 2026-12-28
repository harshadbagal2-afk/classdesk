import 'dart:io';
import 'package:flutter/foundation.dart';

/// Environment configuration for ClassDesk mobile app.
///
/// Override at build/run time with:
/// `flutter run --dart-define=API_BASE_URL=https://api.yourdomain.com/api/v1`
class AppConfig {
  AppConfig._();

  static const String _envBaseUrl = String.fromEnvironment('API_BASE_URL');

  static String get apiBaseUrl {
    if (_envBaseUrl.isNotEmpty) {
      return _envBaseUrl.endsWith('/')
          ? _envBaseUrl.substring(0, _envBaseUrl.length - 1)
          : _envBaseUrl;
    }
    if (kIsWeb) return 'http://localhost:5000/api/v1';
    if (Platform.isAndroid) return 'http://10.0.2.2:5000/api/v1';
    return 'http://localhost:5000/api/v1';
  }

  /// Derives the SignalR hub URL from the REST API base URL.
  static String get signalRHubUrl {
    final uri = Uri.parse(apiBaseUrl);
    return uri.replace(path: '/hubs/classdesk', query: null, fragment: null).toString();
  }

  static const Duration connectTimeout = Duration(seconds: 15);
  static const Duration receiveTimeout = Duration(seconds: 25);

  /// Public school demo hint shown ONLY in debug builds on the login screen.
  static bool get showDemoAccounts => kDebugMode;
}
