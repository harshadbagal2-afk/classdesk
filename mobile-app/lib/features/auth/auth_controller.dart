import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/l10n.dart';
import '../../core/models/auth_models.dart';
import '../../core/models/institute_modules.dart';
import '../../core/network/api_client.dart';
import '../../core/storage/token_storage.dart';

final tokenStorageProvider = Provider<TokenStorage>((ref) => TokenStorage());

final apiClientProvider = Provider<ApiClient>((ref) {
  final storage = ref.watch(tokenStorageProvider);
  return ApiClient(
    tokenStorage: storage,
    onSessionExpired: () => ref.read(authControllerProvider.notifier).forceLocalSignOut(),
    onModuleDisabled: () => unawaited(ref.read(authControllerProvider.notifier).refreshProfile()),
  );
});

/// Features switched on for the signed-in person's institute. Screens watch this to show or hide a
/// feature's tabs, cards and shortcuts; it only changes when the list itself changes.
final moduleAccessProvider = Provider<ModuleAccess>((ref) {
  final codes = ref.watch(authControllerProvider.select((s) => s.user?.enabledModules?.join(',')));
  return codes == null
      ? const ModuleAccess.all()
      : ModuleAccess(codes.split(',').where((c) => c.isNotEmpty).toSet());
});

final themeModeProvider = NotifierProvider<ThemeModeController, ThemeMode>(ThemeModeController.new);

class ThemeModeController extends Notifier<ThemeMode> {
  @override
  ThemeMode build() {
    _hydrate();
    return ThemeMode.system;
  }

  Future<void> _hydrate() async {
    final raw = await ref.read(tokenStorageProvider).readThemeMode();
    state = switch (raw) {
      'light' => ThemeMode.light,
      'dark' => ThemeMode.dark,
      _ => ThemeMode.system,
    };
  }

  Future<void> setMode(ThemeMode mode) async {
    state = mode;
    final key = switch (mode) {
      ThemeMode.light => 'light',
      ThemeMode.dark => 'dark',
      ThemeMode.system => 'system',
    };
    await ref.read(tokenStorageProvider).saveThemeMode(key);
  }
}

final localeProvider = NotifierProvider<LocaleController, Locale>(LocaleController.new);

class LocaleController extends Notifier<Locale> {
  @override
  Locale build() {
    _hydrate();
    return const Locale('en');
  }

  Future<void> _hydrate() async {
    final code = await ref.read(tokenStorageProvider).readLocale();
    if (code != null && (code == 'hi' || code == 'mr' || code == 'en')) {
      state = Locale(code);
    }
  }

  /// Switch the app language. It is saved on this phone and, when signed in, on the account —
  /// so the website and other devices use the same language.
  Future<void> setLocale(String code, {bool saveToAccount = true}) async {
    if (!_isSupported(code)) return;
    state = Locale(code);
    await ref.read(tokenStorageProvider).saveLocale(code);
    if (saveToAccount) await _saveToAccount(code);
  }

  /// After sign-in: if this phone never picked a language, use the account's; if it did and the
  /// account differs, save this phone's choice to the account.
  Future<void> syncWithAccount(String? accountLanguage) async {
    final stored = await ref.read(tokenStorageProvider).readLocale();
    if (stored == null || !_isSupported(stored)) {
      if (accountLanguage != null && _isSupported(accountLanguage) && accountLanguage != state.languageCode) {
        await setLocale(accountLanguage, saveToAccount: false);
      }
    } else if (accountLanguage != stored) {
      await _saveToAccount(stored);
    }
  }

  static bool _isSupported(String code) => code == 'en' || code == 'hi' || code == 'mr';

  Future<void> _saveToAccount(String code) async {
    final token = await ref.read(tokenStorageProvider).readAccessToken();
    if (token == null || token.isEmpty) return;
    try {
      await ref.read(apiClientProvider).putData<dynamic>(
            '/auth/me/language',
            data: {'language': code},
            parser: (json) => json,
          );
    } catch (_) {
      // Not critical — the phone keeps its own choice either way.
    }
  }
}

final stringsProvider = Provider<AppStrings>((ref) {
  final locale = ref.watch(localeProvider);
  return AppStrings(locale);
});

enum AuthStatus { initializing, unauthenticated, webOnly, mustChangePassword, authenticated }

class AuthState {
  const AuthState({
    required this.status,
    this.user,
    this.activeRole,
    this.selectedChildId,
    this.isBusy = false,
    this.errorMessage,
  });

  const AuthState.initializing() : this(status: AuthStatus.initializing);
  const AuthState.unauthenticated({String? errorMessage})
      : this(status: AuthStatus.unauthenticated, errorMessage: errorMessage);

  final AuthStatus status;
  final UserSummary? user;
  final String? activeRole;
  final String? selectedChildId;
  final bool isBusy;
  final String? errorMessage;

  List<String> get availableRoles => user?.availableMobileRoles ?? const [];

  AuthState copyWith({
    AuthStatus? status,
    UserSummary? user,
    String? activeRole,
    String? selectedChildId,
    bool? isBusy,
    String? errorMessage,
    bool clearError = false,
  }) =>
      AuthState(
        status: status ?? this.status,
        user: user ?? this.user,
        activeRole: activeRole ?? this.activeRole,
        selectedChildId: selectedChildId ?? this.selectedChildId,
        isBusy: isBusy ?? this.isBusy,
        errorMessage: clearError ? null : (errorMessage ?? this.errorMessage),
      );
}

final authControllerProvider = NotifierProvider<AuthController, AuthState>(AuthController.new);

class AuthController extends Notifier<AuthState> {
  @override
  AuthState build() {
    // Back in the app after a while: pick up features the platform owner switched on or off meanwhile.
    final lifecycle = AppLifecycleListener(
      onResume: () => unawaited(refreshProfile(minGap: const Duration(minutes: 1))),
    );
    ref.onDispose(lifecycle.dispose);
    Future.microtask(restoreSession);
    return const AuthState.initializing();
  }

  TokenStorage get _storage => ref.read(tokenStorageProvider);
  ApiClient get _api => ref.read(apiClientProvider);

  DateTime? _profileLoadedAt;

  /// Loads the profile again — e.g. a feature was switched off for the institute, so its tabs should go.
  /// Keeps the current workspace and child. Skipped when the profile was loaded within [minGap];
  /// failures are ignored (the screens keep what they show, and the next request reports any problem).
  Future<void> refreshProfile({Duration minGap = const Duration(seconds: 5)}) async {
    if (state.status != AuthStatus.authenticated) return;
    final now = DateTime.now();
    final last = _profileLoadedAt;
    if (last != null && now.difference(last) < minGap) return;
    _profileLoadedAt = now;
    try {
      final user = await _api.getData<UserSummary>(
        '/auth/me',
        parser: (json) => UserSummary.fromJson(json as Map<String, dynamic>),
      );
      final current = state;
      // Signed out, or signed in as someone else, while this was loading.
      if (current.status != AuthStatus.authenticated || current.user?.id != user.id) return;
      state = _resolveStateForUser(
        user,
        preferredRole: current.activeRole,
        selectedChildId: current.selectedChildId,
      );
    } catch (_) {
      // Not critical — see above.
    }
  }

  Future<void> restoreSession() async {
    try {
      final token = await _storage.readAccessToken();
      if (token == null || token.isEmpty) {
        state = const AuthState.unauthenticated();
        return;
      }
      final user = await _api.getData<UserSummary>(
        '/auth/me',
        parser: (json) => UserSummary.fromJson(json as Map<String, dynamic>),
      );
      final savedRole = await _storage.readActiveRole();
      final savedChild = await _storage.readSelectedChildId();
      _profileLoadedAt = DateTime.now();
      state = _resolveStateForUser(user, preferredRole: savedRole, selectedChildId: savedChild);
      unawaited(ref.read(localeProvider.notifier).syncWithAccount(user.preferredLanguage));
    } on ApiException {
      await _storage.clearSession();
      state = const AuthState.unauthenticated();
    } catch (_) {
      await _storage.clearSession();
      state = const AuthState.unauthenticated();
    }
  }

  Future<bool> login({required String identifier, required String password}) async {
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      final res = await _api.postData<AuthTokenResponse>(
        '/auth/login',
        data: {
          'identifier': identifier.trim(),
          'password': password,
          'deviceInfo': 'ClassDesk Flutter Mobile',
        },
        parser: (json) => AuthTokenResponse.fromJson(json as Map<String, dynamic>),
      );
      await _storage.saveTokens(accessToken: res.accessToken, refreshToken: res.refreshToken);
      _profileLoadedAt = DateTime.now();
      final next = _resolveStateForUser(res.user);
      if (next.activeRole != null) {
        await _storage.saveActiveRole(next.activeRole!);
      }
      state = next;
      unawaited(ref.read(localeProvider.notifier).syncWithAccount(res.user.preferredLanguage));
      return true;
    } on ApiException catch (e) {
      state = AuthState.unauthenticated(errorMessage: e.message);
      return false;
    } catch (_) {
      state = const AuthState.unauthenticated(
        errorMessage: 'Unable to sign in right now. Please try again.',
      );
      return false;
    }
  }

  Future<String?> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      await _api.postData<dynamic>(
        '/auth/change-password',
        data: {'currentPassword': currentPassword, 'newPassword': newPassword},
        parser: (json) => json,
      );
      // Backend revokes tokens after password change; ask user to sign in cleanly.
      await _storage.clearSession();
      state = const AuthState.unauthenticated();
      return null;
    } on ApiException catch (e) {
      state = state.copyWith(isBusy: false, errorMessage: e.message);
      return e.message;
    }
  }

  Future<ForgotPasswordResponse> requestPasswordReset(String identifier) =>
      _api.postData<ForgotPasswordResponse>(
        '/auth/forgot-password',
        data: {'identifier': identifier.trim()},
        parser: (json) => ForgotPasswordResponse.fromJson(json as Map<String, dynamic>),
      );

  Future<void> resetPassword({required String token, required String newPassword}) async {
    await _api.postData<dynamic>(
      '/auth/reset-password',
      data: {'token': token.trim(), 'newPassword': newPassword},
      parser: (json) => json,
    );
  }

  Future<void> switchActiveRole(String role) async {
    final upper = role.toUpperCase();
    if (!state.availableRoles.contains(upper)) return;
    await _storage.saveActiveRole(upper);
    state = state.copyWith(activeRole: upper);
  }

  Future<void> selectChild(String studentId) async {
    await _storage.saveSelectedChildId(studentId);
    state = state.copyWith(selectedChildId: studentId);
  }

  Future<void> logout() async {
    final refresh = await _storage.readRefreshToken();
    try {
      await _api.postData<dynamic>(
        '/auth/logout',
        data: {'refreshToken': refresh},
        parser: (json) => json,
      );
    } catch (_) {}
    await _storage.clearSession();
    state = const AuthState.unauthenticated();
  }

  Future<void> logoutAllDevices() async {
    try {
      await _api.postData<dynamic>('/auth/logout-all', parser: (json) => json);
    } catch (_) {}
    await _storage.clearSession();
    state = const AuthState.unauthenticated();
  }

  void forceLocalSignOut() {
    if (state.status != AuthStatus.unauthenticated) {
      state = const AuthState.unauthenticated(
        errorMessage: 'Your session expired. Please sign in again.',
      );
    }
  }

  AuthState _resolveStateForUser(
    UserSummary user, {
    String? preferredRole,
    String? selectedChildId,
  }) {
    if (user.mustChangePassword) {
      return AuthState(status: AuthStatus.mustChangePassword, user: user);
    }
    if (user.isAccountantOnly || user.availableMobileRoles.isEmpty) {
      return AuthState(status: AuthStatus.webOnly, user: user);
    }
    final available = user.availableMobileRoles;
    final active = (preferredRole != null && available.contains(preferredRole.toUpperCase()))
        ? preferredRole.toUpperCase()
        : available.first;
    return AuthState(
      status: AuthStatus.authenticated,
      user: user,
      activeRole: active,
      selectedChildId: selectedChildId,
    );
  }
}
