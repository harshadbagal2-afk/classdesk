/// Exact Dart models matching ClassDesk `.NET 11` Auth DTOs (`camelCase` JSON).
class UserSummary {
  const UserSummary({
    required this.id,
    required this.fullName,
    this.email,
    this.phone,
    required this.roles,
    required this.mustChangePassword,
    required this.preferredLanguage,
    required this.redirectPath,
    this.studentId,
    this.teacherId,
    this.parentId,
    this.lastLoginAtUtc,
    this.instituteType,
    this.enabledModules,
  });

  final String id;
  final String fullName;
  final String? email;
  final String? phone;
  final List<String> roles;
  final bool mustChangePassword;
  final String preferredLanguage;
  final String redirectPath;
  final String? studentId;
  final String? teacherId;
  final String? parentId;
  final DateTime? lastLoginAtUtc;

  /// `"School"` | `"Coaching"` | `null` (platform super admins). Null/unknown is treated as School.
  final String? instituteType;

  bool get isCoaching => instituteType == 'Coaching';

  /// Features switched on for the institute (`InstituteModule` codes such as `FEES`).
  /// Null when the server doesn't say — then everything counts as on.
  final List<String>? enabledModules;

  /// Ordered roles supported in the ClassDesk mobile app.
  /// Accountants and the platform owner (SUPER_ADMIN, who isn't part of any one institute) use the website.
  List<String> get availableMobileRoles {
    final result = <String>[];
    final upper = roles.map((r) => r.toUpperCase()).toSet();
    if (upper.contains('ADMIN')) result.add('ADMIN');
    if (upper.contains('TEACHER')) result.add('TEACHER');
    if (upper.contains('PARENT')) result.add('PARENT');
    if (upper.contains('STUDENT')) result.add('STUDENT');
    return result;
  }

  bool get isAccountantOnly =>
      availableMobileRoles.isEmpty &&
      roles.any((r) => r.toUpperCase() == 'ACCOUNTANT');

  /// Platform owner account (manages all institutes) — website only.
  bool get isPlatformOwnerOnly =>
      availableMobileRoles.isEmpty &&
      roles.any((r) => r.toUpperCase() == 'SUPER_ADMIN');

  factory UserSummary.fromJson(Map<String, dynamic> json) => UserSummary(
        id: json['id'] as String,
        fullName: json['fullName'] as String? ?? 'User',
        email: json['email'] as String?,
        phone: json['phone'] as String?,
        roles: (json['roles'] as List<dynamic>? ?? const []).map((e) => e.toString()).toList(),
        mustChangePassword: json['mustChangePassword'] as bool? ?? false,
        preferredLanguage: json['preferredLanguage'] as String? ?? 'en',
        redirectPath: json['redirectPath'] as String? ?? '/',
        studentId: json['studentId'] as String?,
        teacherId: json['teacherId'] as String?,
        parentId: json['parentId'] as String?,
        lastLoginAtUtc: json['lastLoginAtUtc'] != null
            ? DateTime.tryParse(json['lastLoginAtUtc'] as String)
            : null,
        instituteType: json['instituteType'] as String?,
        enabledModules: (json['enabledModules'] as List<dynamic>?)?.map((e) => e.toString()).toList(),
      );
}

class AuthTokenResponse {
  const AuthTokenResponse({
    required this.accessToken,
    required this.accessTokenExpiresAtUtc,
    required this.refreshToken,
    required this.refreshTokenExpiresAtUtc,
    required this.user,
  });

  final String accessToken;
  final DateTime accessTokenExpiresAtUtc;
  final String refreshToken;
  final DateTime refreshTokenExpiresAtUtc;
  final UserSummary user;

  factory AuthTokenResponse.fromJson(Map<String, dynamic> json) => AuthTokenResponse(
        accessToken: json['accessToken'] as String,
        accessTokenExpiresAtUtc: DateTime.parse(json['accessTokenExpiresAtUtc'] as String),
        refreshToken: json['refreshToken'] as String,
        refreshTokenExpiresAtUtc: DateTime.parse(json['refreshTokenExpiresAtUtc'] as String),
        user: UserSummary.fromJson(json['user'] as Map<String, dynamic>),
      );
}

class ForgotPasswordResponse {
  const ForgotPasswordResponse({required this.message, this.devResetToken});

  final String message;
  final String? devResetToken;

  factory ForgotPasswordResponse.fromJson(Map<String, dynamic> json) => ForgotPasswordResponse(
        message: json['message'] as String? ?? 'If the account exists, reset instructions were sent.',
        devResetToken: json['devResetToken'] as String?,
      );
}
