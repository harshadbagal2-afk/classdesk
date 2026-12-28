import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../features/admin_mobile/admin_shell.dart';
import '../features/auth/auth_controller.dart';
import '../features/auth/login_screen.dart';
import '../features/auth/password_screens.dart';
import '../features/parent/parent_shell.dart';
import '../features/student/student_shell.dart';
import '../features/teacher/teacher_shell.dart';

final routerProvider = Provider<GoRouter>((ref) {
  final authNotifier = _RouterRefreshNotifier(ref);
  ref.onDispose(authNotifier.dispose);

  return GoRouter(
    initialLocation: '/splash',
    refreshListenable: authNotifier,
    redirect: (context, state) {
      final auth = ref.read(authControllerProvider);
      final loc = state.matchedLocation;

      if (auth.status == AuthStatus.initializing) {
        return loc == '/splash' ? null : '/splash';
      }
      if (auth.status == AuthStatus.unauthenticated) {
        return (loc == '/login' || loc == '/forgot-password') ? null : '/login';
      }
      if (auth.status == AuthStatus.mustChangePassword) {
        return loc == '/change-password' ? null : '/change-password';
      }
      if (auth.status == AuthStatus.webOnly) {
        return loc == '/web-only' ? null : '/web-only';
      }

      final target = switch (auth.activeRole) {
        'ADMIN' => '/admin',
        'TEACHER' => '/teacher',
        'PARENT' => '/parent',
        _ => '/student',
      };
      return loc == target ? null : target;
    },
    routes: [
      GoRoute(
        path: '/splash',
        builder: (_, __) => const Scaffold(
          body: Center(child: CircularProgressIndicator()),
        ),
      ),
      GoRoute(path: '/login', builder: (_, __) => const LoginScreen()),
      GoRoute(path: '/forgot-password', builder: (_, __) => const ForgotPasswordScreen()),
      GoRoute(path: '/change-password', builder: (_, __) => const ChangePasswordScreen(isForced: true)),
      GoRoute(path: '/web-only', builder: (_, __) => const WebOnlyAccountScreen()),
      GoRoute(path: '/student', builder: (_, __) => const StudentShell()),
      GoRoute(path: '/teacher', builder: (_, __) => const TeacherShell()),
      GoRoute(path: '/parent', builder: (_, __) => const ParentShell()),
      GoRoute(path: '/admin', builder: (_, __) => const AdminShell()),
    ],
  );
});

class _RouterRefreshNotifier extends ChangeNotifier {
  _RouterRefreshNotifier(Ref ref) {
    ref.listen<AuthState>(authControllerProvider, (_, __) => notifyListeners());
  }
}
