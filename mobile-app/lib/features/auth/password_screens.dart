import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/motion.dart';
import 'auth_controller.dart';

class ChangePasswordScreen extends ConsumerStatefulWidget {
  const ChangePasswordScreen({super.key, this.isForced = false});

  final bool isForced;

  @override
  ConsumerState<ChangePasswordScreen> createState() => _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends ConsumerState<ChangePasswordScreen> {
  final _formKey = GlobalKey<FormState>();
  final _currentCtrl = TextEditingController();
  final _newCtrl = TextEditingController();
  final _confirmCtrl = TextEditingController();
  bool _obscure = true;

  @override
  void dispose() {
    _currentCtrl.dispose();
    _newCtrl.dispose();
    _confirmCtrl.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_formKey.currentState!.validate()) return;
    Motion.primaryHaptic();
    final err = await ref.read(authControllerProvider.notifier).changePassword(
          currentPassword: _currentCtrl.text,
          newPassword: _newCtrl.text,
        );
    if (!mounted) return;
    if (err == null) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Password changed. Please sign in with your new password.'))),
      );
    } else {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(context.tr(err))));
    }
  }

  @override
  Widget build(BuildContext context) {
    final auth = ref.watch(authControllerProvider);
    final s = ref.watch(stringsProvider);
    final t = ref.watch(termsProvider);
    return Scaffold(
      appBar: AppBar(
        title: Text(widget.isForced ? context.tr('Set Your New Password') : s.changePassword),
        automaticallyImplyLeading: !widget.isForced,
      ),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Form(
            key: _formKey,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: staggered(
                [
                if (widget.isForced)
                  Container(
                    margin: const EdgeInsets.only(bottom: 18),
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: ClassDeskColors.amber.withValues(alpha: 0.14),
                      borderRadius: BorderRadius.circular(14),
                      border: Border.all(color: ClassDeskColors.amber.withValues(alpha: 0.4)),
                    ),
                    child: Text(
                      context.tr(
                        'For security, please replace the temporary password provided by your {institute} before continuing.',
                        {'institute': t.institute},
                      ),
                      style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w500),
                    ),
                  ),
                TextFormField(
                  controller: _currentCtrl,
                  obscureText: _obscure,
                  decoration: InputDecoration(
                    labelText: context.tr('Current / Temporary Password'),
                    prefixIcon: const Icon(Icons.lock_outline_rounded),
                    suffixIcon: IconButton(
                      onPressed: () => setState(() => _obscure = !_obscure),
                      icon: Icon(_obscure ? Icons.visibility_outlined : Icons.visibility_off_outlined),
                    ),
                  ),
                  validator: (v) => (v == null || v.isEmpty) ? context.tr('Enter your current password.') : null,
                ),
                const SizedBox(height: 14),
                TextFormField(
                  controller: _newCtrl,
                  obscureText: _obscure,
                  decoration: InputDecoration(
                    labelText: context.tr('New Password (min 8 chars)'),
                    prefixIcon: const Icon(Icons.password_rounded),
                  ),
                  validator: (v) => (v == null || v.length < 8)
                      ? context.tr('Password must be at least 8 characters.')
                      : null,
                ),
                const SizedBox(height: 14),
                TextFormField(
                  controller: _confirmCtrl,
                  obscureText: _obscure,
                  decoration: InputDecoration(
                    labelText: context.tr('Confirm New Password'),
                    prefixIcon: const Icon(Icons.check_circle_outline_rounded),
                  ),
                  validator: (v) => v != _newCtrl.text ? context.tr('Passwords do not match.') : null,
                ),
                const SizedBox(height: 22),
                PressableScale(
                  enabled: !auth.isBusy,
                  scale: 0.98,
                  child: FilledButton(
                    onPressed: auth.isBusy ? null : _save,
                    child: SoftSwitcher(
                      alignment: Alignment.center,
                      drift: 0.35,
                      child: auth.isBusy
                          ? const SizedBox(
                              key: ValueKey('busy'),
                              width: 20,
                              height: 20,
                              child: CircularProgressIndicator(strokeWidth: 2.4, color: Colors.white),
                            )
                          : Text(context.tr('Update Password'), key: const ValueKey('idle')),
                    ),
                  ),
                ),
                if (widget.isForced) ...[
                  const SizedBox(height: 12),
                  TextButton(
                    onPressed: () => ref.read(authControllerProvider.notifier).logout(),
                    child: Text(context.tr('Sign Out Instead')),
                  ),
                ],
                ],
                offset: const Offset(0, 12),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class ForgotPasswordScreen extends ConsumerStatefulWidget {
  const ForgotPasswordScreen({super.key});

  @override
  ConsumerState<ForgotPasswordScreen> createState() => _ForgotPasswordScreenState();
}

class _ForgotPasswordScreenState extends ConsumerState<ForgotPasswordScreen> {
  final _identifierCtrl = TextEditingController();
  final _tokenCtrl = TextEditingController();
  final _newPassCtrl = TextEditingController();
  bool _sent = false;
  bool _busy = false;
  String? _message;

  @override
  void dispose() {
    _identifierCtrl.dispose();
    _tokenCtrl.dispose();
    _newPassCtrl.dispose();
    super.dispose();
  }

  Future<void> _sendCode() async {
    if (_identifierCtrl.text.trim().isEmpty) return;
    setState(() {
      _busy = true;
      _message = null;
    });
    try {
      final res = await ref
          .read(authControllerProvider.notifier)
          .requestPasswordReset(_identifierCtrl.text);
      if (!mounted) return;
      setState(() {
        _sent = true;
        _message = res.message;
        if (res.devResetToken != null) _tokenCtrl.text = res.devResetToken!;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _message = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _confirmReset() async {
    if (_tokenCtrl.text.trim().isEmpty || _newPassCtrl.text.length < 8) {
      // Stored in English and translated when shown (like server messages), so it follows language changes.
      setState(() => _message = 'Enter the reset token and a password of at least 8 characters.');
      return;
    }
    setState(() {
      _busy = true;
      _message = null;
    });
    try {
      await ref.read(authControllerProvider.notifier).resetPassword(
            token: _tokenCtrl.text,
            newPassword: _newPassCtrl.text,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.tr('Password reset! Please sign in.'))),
      );
      context.pop();
    } on ApiException catch (e) {
      if (mounted) setState(() => _message = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Reset Password'))),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: FadeSlideIn(
            offset: const Offset(0, 16),
            child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              SoftSwitcher(
                child: Text(
                  _sent
                      ? context.tr('Enter your reset token and choose a new password.')
                      : context.tr('Enter your registered email address or phone number to receive a reset token.'),
                  key: ValueKey(_sent),
                  style: Theme.of(context).textTheme.bodyMedium,
                ),
              ),
              const SizedBox(height: 18),
              // Messages ease open instead of pushing the form down abruptly.
              AnimatedSize(
                duration: Motion.ui,
                curve: Motion.enter,
                alignment: Alignment.topCenter,
                child: _message == null
                    ? const SizedBox(width: double.infinity)
                    : Padding(
                        padding: const EdgeInsets.only(bottom: 14),
                        child: FadeSlideIn(
                          key: ValueKey(_message),
                          offset: const Offset(0, -6),
                          duration: Motion.ui,
                          child: Card(
                            color: ClassDeskColors.indigo.withValues(alpha: 0.1),
                            child: Padding(
                              padding: const EdgeInsets.all(12),
                              child: Text(context.tr(_message!), style: const TextStyle(fontSize: 13)),
                            ),
                          ),
                        ),
                      ),
              ),
              TextField(
                controller: _identifierCtrl,
                enabled: !_sent,
                decoration: InputDecoration(
                  labelText: s.emailOrPhone,
                  prefixIcon: const Icon(Icons.mail_outline_rounded),
                ),
              ),
              AnimatedSize(
                duration: Motion.ui,
                curve: Motion.enter,
                alignment: Alignment.topCenter,
                child: !_sent
                    ? Column(
                        key: const ValueKey('send'),
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          const SizedBox(height: 18),
                          FilledButton(
                            onPressed: _busy ? null : _sendCode,
                            child: Text(_busy ? context.tr('Sending...') : context.tr('Send Reset Token')),
                          ),
                        ],
                      )
                    : Column(
                        key: const ValueKey('reset'),
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: staggered(
                          [
                            const SizedBox(height: 14),
                            TextField(
                              controller: _tokenCtrl,
                              decoration: InputDecoration(
                                labelText: context.tr('Reset Token'),
                                prefixIcon: const Icon(Icons.key_rounded),
                              ),
                            ),
                            const SizedBox(height: 14),
                            TextField(
                              controller: _newPassCtrl,
                              obscureText: true,
                              decoration: InputDecoration(
                                labelText: context.tr('New Password (min 8 chars)'),
                                prefixIcon: const Icon(Icons.lock_reset_rounded),
                              ),
                            ),
                            const SizedBox(height: 18),
                            FilledButton(
                              onPressed: _busy ? null : _confirmReset,
                              child: Text(_busy ? context.tr('Resetting...') : context.tr('Reset Password')),
                            ),
                          ],
                          offset: const Offset(0, 10),
                        ),
                      ),
              ),
            ],
            ),
          ),
        ),
      ),
    );
  }
}

class WebOnlyAccountScreen extends ConsumerWidget {
  const WebOnlyAccountScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final user = ref.watch(authControllerProvider).user;
    final t = ref.watch(termsProvider);
    final name = user?.fullName ?? '';
    final message = user?.isPlatformOwnerOnly == true
        ? context.tr('Hi {name}, institutes, plans and admin accounts are managed on the ClassDesk website. Sign in there with this account.', {'name': name})
        : user?.isAccountantOnly == true
            ? context.tr('Hi {name}, fees, receipts and reports are on the ClassDesk website. Sign in there with this account. The app is for students, parents, {teachers} and admins.', {'name': name, 'teachers': t.teachers})
            : context.tr('Hi {name}, your account doesn’t have a role in the app yet. Ask your {institute} office to set it up.', {'name': name, 'institute': t.institute});
    final isDark = Theme.of(context).brightness == Brightness.dark;
    // No app bar here, so this screen sets its own status bar icons (otherwise the login
    // screen's white icons carried over onto the light canvas).
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: (isDark ? SystemUiOverlayStyle.light : SystemUiOverlayStyle.dark)
          .copyWith(statusBarColor: Colors.transparent),
      child: Scaffold(
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(28),
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 400),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: staggered(
                  [
                  PopIn(
                    from: 0.7,
                    duration: const Duration(milliseconds: 560),
                    child: Container(
                      width: 72,
                      height: 72,
                      decoration: BoxDecoration(
                        color: ClassDeskColors.indigo.withValues(alpha: 0.14),
                        borderRadius: BorderRadius.circular(22),
                        boxShadow: ClassDeskShadows.glow(ClassDeskColors.indigoLight, strength: 0.6),
                      ),
                      child: const Icon(Icons.desktop_windows_rounded,
                          size: 36, color: ClassDeskColors.indigoLight),
                    ),
                  ),
                  const SizedBox(height: 20),
                  Text(
                    context.tr('Use the ClassDesk website'),
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 10),
                  Text(
                    message,
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.bodySmall?.copyWith(fontSize: 13.5),
                  ),
                  const SizedBox(height: 24),
                  PressableScale(
                    scale: 0.98,
                    child: FilledButton.icon(
                      onPressed: () => ref.read(authControllerProvider.notifier).logout(),
                      icon: const Icon(Icons.logout_rounded),
                      label: Text(context.tr('Sign Out')),
                    ),
                  ),
                  ],
                  offset: const Offset(0, 12),
                  step: const Duration(milliseconds: 70),
                ),
              ),
            ),
          ),
        ),
      ),
      ),
    );
  }
}
