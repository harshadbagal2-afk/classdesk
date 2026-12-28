import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// Persists authentication tokens and lightweight user preferences securely
/// using Android EncryptedSharedPreferences / iOS Keychain.
class TokenStorage {
  TokenStorage([FlutterSecureStorage? storage])
      : _storage = storage ??
            const FlutterSecureStorage(
              aOptions: AndroidOptions(encryptedSharedPreferences: true),
              iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock),
            );

  final FlutterSecureStorage _storage;

  static const _kAccessToken = 'cd_access_token';
  static const _kRefreshToken = 'cd_refresh_token';
  static const _kActiveRole = 'cd_active_role';
  static const _kSelectedChildId = 'cd_selected_child_id';
  static const _kThemeMode = 'cd_theme_mode';
  static const _kLocale = 'cd_locale';

  Future<String?> readAccessToken() => _storage.read(key: _kAccessToken);
  Future<String?> readRefreshToken() => _storage.read(key: _kRefreshToken);
  Future<String?> readActiveRole() => _storage.read(key: _kActiveRole);
  Future<String?> readSelectedChildId() => _storage.read(key: _kSelectedChildId);
  Future<String?> readThemeMode() => _storage.read(key: _kThemeMode);
  Future<String?> readLocale() => _storage.read(key: _kLocale);

  Future<void> saveTokens({
    required String accessToken,
    required String refreshToken,
  }) async {
    await Future.wait([
      _storage.write(key: _kAccessToken, value: accessToken),
      _storage.write(key: _kRefreshToken, value: refreshToken),
    ]);
  }

  Future<void> saveActiveRole(String role) => _storage.write(key: _kActiveRole, value: role);
  Future<void> saveSelectedChildId(String studentId) =>
      _storage.write(key: _kSelectedChildId, value: studentId);
  Future<void> saveThemeMode(String mode) => _storage.write(key: _kThemeMode, value: mode);
  Future<void> saveLocale(String code) => _storage.write(key: _kLocale, value: code);

  Future<void> clearSession() async {
    await Future.wait([
      _storage.delete(key: _kAccessToken),
      _storage.delete(key: _kRefreshToken),
      _storage.delete(key: _kActiveRole),
      _storage.delete(key: _kSelectedChildId),
    ]);
  }
}
