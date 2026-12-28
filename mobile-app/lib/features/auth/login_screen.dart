import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../app/config.dart';
import '../../app/i18n.dart';
import '../../app/l10n.dart';
import '../../app/theme.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import 'auth_controller.dart';

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _formKey = GlobalKey<FormState>();
  final _identifierCtrl = TextEditingController();
  final _passwordCtrl = TextEditingController();
  bool _obscurePassword = true;

  /// Bumped after a failed sign-in so the form gives a gentle shake.
  int _shakes = 0;

  @override
  void dispose() {
    _identifierCtrl.dispose();
    _passwordCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    FocusScope.of(context).unfocus();
    Motion.primaryHaptic();
    final ok = await ref.read(authControllerProvider.notifier).login(
          identifier: _identifierCtrl.text,
          password: _passwordCtrl.text,
        );
    if (!ok && mounted) {
      HapticFeedback.mediumImpact();
      setState(() => _shakes++);
    }
  }

  void _fillDemo(String email) {
    Motion.selectionHaptic();
    setState(() {
      _identifierCtrl.text = email;
      _passwordCtrl.text = 'Password@123';
    });
  }

  void _toggleTheme(bool isDark) {
    final themeMode = ref.read(themeModeProvider);
    final next = themeMode == ThemeMode.dark || (themeMode == ThemeMode.system && isDark) ? ThemeMode.light : ThemeMode.dark;
    ref.read(themeModeProvider.notifier).setMode(next);
  }

  @override
  Widget build(BuildContext context) {
    final auth = ref.watch(authControllerProvider);
    final s = ref.watch(stringsProvider);
    final locale = ref.watch(localeProvider);
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    // Very narrow phones (< 360 dp) get an icon-only language button so the brand row never overflows.
    final compactHeader = MediaQuery.sizeOf(context).width < 360;
    final topInset = MediaQuery.paddingOf(context).top;
    final bottomInset = MediaQuery.paddingOf(context).bottom;

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.light.copyWith(statusBarColor: Colors.transparent),
      child: Scaffold(
        backgroundColor: theme.colorScheme.surface,
        body: SingleChildScrollView(
          keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              // Hero
              AuroraBackdrop(
                gradient: ClassDeskColors.authInkGradient,
                child: Padding(
                  padding: EdgeInsets.fromLTRB(24, topInset + 14, 24, 60),
                  child: Center(
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 440),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: staggered(
                          [
                          Row(
                            children: [
                              const PopIn(
                                from: 0.6,
                                duration: Duration(milliseconds: 620),
                                child: BrandMark(size: 40),
                              ),
                              const SizedBox(width: 12),
                              Expanded(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(s.appName, style: ClassDeskType.display(size: 17, color: Colors.white)),
                                    Text(
                                      context.tr('For schools & coaching classes'),
                                      style: TextStyle(color: Colors.white.withValues(alpha: 0.6), fontSize: 11.5),
                                    ),
                                  ],
                                ),
                              ),
                              const SizedBox(width: 8),
                              _LanguageMenuButton(
                                current: locale.languageCode,
                                compact: compactHeader,
                                onSelected: (code) => ref.read(localeProvider.notifier).setLocale(code),
                              ),
                              const SizedBox(width: 8),
                              _GlassIconButton(
                                tooltip: isDark ? context.tr('Switch to light mode') : context.tr('Switch to dark mode'),
                                icon: isDark ? Icons.light_mode_rounded : Icons.dark_mode_rounded,
                                onPressed: () => _toggleTheme(isDark),
                              ),
                            ],
                          ),
                          const SizedBox(height: 44),
                          Text(
                            context.tr('Run your institute,'),
                            style: ClassDeskType.display(size: 30, color: Colors.white, height: 1.1),
                          ),
                          Text(
                            context.tr('beautifully.'),
                            style: ClassDeskType.serif(size: 40, color: ClassDeskColors.brand200),
                          ),
                          const SizedBox(height: 12),
                          Text(
                            context.tr(
                              'Attendance, timetables, exams, results and fees — one calm app for students, parents, teachers and admins.',
                            ),
                            style: TextStyle(color: Colors.white.withValues(alpha: 0.62), fontSize: 14, height: 1.5),
                          ),
                          ],
                          offset: const Offset(0, 12),
                          step: const Duration(milliseconds: 70),
                          duration: const Duration(milliseconds: 560),
                        ),
                      ),
                    ),
                  ),
                ),
              ),

              // Sign-in sheet (overlaps the hero) — rises in just after the hero copy.
              FadeSlideIn(
                delay: const Duration(milliseconds: 180),
                duration: const Duration(milliseconds: 600),
                offset: const Offset(0, 40),
                curve: Motion.emphasized,
                child: Transform.translate(
                offset: const Offset(0, -28),
                child: Container(
                  decoration: BoxDecoration(
                    color: theme.colorScheme.surface,
                    borderRadius: const BorderRadius.vertical(top: Radius.circular(28)),
                    boxShadow: [
                      BoxShadow(
                        color: Colors.black.withValues(alpha: isDark ? 0.35 : 0.12),
                        blurRadius: 30,
                        offset: const Offset(0, -8),
                        spreadRadius: -12,
                      ),
                    ],
                  ),
                  padding: EdgeInsets.fromLTRB(24, 30, 24, 16 + bottomInset),
                  child: Center(
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 440),
                      child: Form(
                        key: _formKey,
                        child: AutofillGroup(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.stretch,
                            children: [
                              Text(s.signIn, style: theme.textTheme.headlineMedium),
                              const SizedBox(height: 6),
                              Text(
                                context.tr('Use the email or phone number registered with your institute.'),
                                style: theme.textTheme.bodySmall?.copyWith(fontSize: 14),
                              ),
                              const SizedBox(height: 24),
                              // Error banner eases open; the fields below slide down smoothly.
                              AnimatedSize(
                                duration: Motion.ui,
                                curve: Motion.enter,
                                alignment: Alignment.topCenter,
                                child: auth.errorMessage == null
                                    ? const SizedBox(width: double.infinity)
                                    : Padding(
                                        padding: const EdgeInsets.only(bottom: 16),
                                        child: FadeSlideIn(
                                          key: ValueKey(auth.errorMessage),
                                          offset: const Offset(0, -6),
                                          duration: Motion.ui,
                                          child: _ErrorBanner(message: auth.errorMessage!),
                                        ),
                                      ),
                              ),
                              Shake(
                                trigger: _shakes,
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.stretch,
                                  children: [
                              TextFormField(
                                controller: _identifierCtrl,
                                keyboardType: TextInputType.emailAddress,
                                textInputAction: TextInputAction.next,
                                autofillHints: const [AutofillHints.username],
                                decoration: InputDecoration(
                                  labelText: s.emailOrPhone,
                                  hintText: 'you@example.com',
                                  prefixIcon: const Icon(Icons.alternate_email_rounded, size: 20),
                                ),
                                validator: (v) => (v == null || v.trim().isEmpty)
                                    ? context.tr('Enter your email address or phone number.')
                                    : null,
                              ),
                              const SizedBox(height: 14),
                              TextFormField(
                                controller: _passwordCtrl,
                                obscureText: _obscurePassword,
                                textInputAction: TextInputAction.done,
                                onFieldSubmitted: (_) => _submit(),
                                autofillHints: const [AutofillHints.password],
                                decoration: InputDecoration(
                                  labelText: s.password,
                                  prefixIcon: const Icon(Icons.lock_outline_rounded, size: 20),
                                  suffixIcon: IconButton(
                                    tooltip: _obscurePassword ? context.tr('Show password') : context.tr('Hide password'),
                                    onPressed: () => setState(() => _obscurePassword = !_obscurePassword),
                                    icon: Icon(
                                      _obscurePassword ? Icons.visibility_outlined : Icons.visibility_off_outlined,
                                      size: 20,
                                    ),
                                  ),
                                ),
                                validator: (v) => (v == null || v.isEmpty) ? context.tr('Enter your password.') : null,
                              ),
                                  ],
                                ),
                              ),
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton(
                                  onPressed: () => context.push('/forgot-password'),
                                  child: Text(s.forgotPassword),
                                ),
                              ),
                              const SizedBox(height: 4),
                              PressableScale(
                                enabled: !auth.isBusy,
                                scale: 0.98,
                                child: FilledButton(
                                  onPressed: auth.isBusy ? null : _submit,
                                  // Label → spinner → check (signed in) with a soft cross-fade.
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
                                        : auth.status != AuthStatus.unauthenticated
                                            ? const PopIn(
                                                key: ValueKey('done'),
                                                child: Icon(Icons.check_rounded, size: 22, color: Colors.white),
                                              )
                                            : Row(
                                                key: const ValueKey('idle'),
                                                mainAxisSize: MainAxisSize.min,
                                                children: [
                                                  Text(s.signIn),
                                                  const SizedBox(width: 8),
                                                  const Icon(Icons.arrow_forward_rounded, size: 18),
                                                ],
                                              ),
                                  ),
                                ),
                              ),
                              const SizedBox(height: 20),
                              Row(
                                mainAxisAlignment: MainAxisAlignment.center,
                                children: [
                                  Icon(Icons.verified_user_outlined, size: 15, color: theme.colorScheme.onSurfaceVariant),
                                  const SizedBox(width: 6),
                                  Flexible(
                                    child: Text(context.tr('Encrypted, role-based access'), style: theme.textTheme.bodySmall),
                                  ),
                                ],
                              ),
                              if (AppConfig.showDemoAccounts) ...[
                                const SizedBox(height: 28),
                                FadeSlideIn(
                                  delay: const Duration(milliseconds: 140),
                                  offset: const Offset(0, 12),
                                  child: _DemoAccounts(onPick: _fillDemo, selected: _identifierCtrl.text),
                                ),
                                const SizedBox(height: 14),
                                Text(
                                  'API: ${AppConfig.apiBaseUrl}',
                                  textAlign: TextAlign.center,
                                  style: theme.textTheme.bodySmall?.copyWith(fontSize: 11),
                                ),
                              ],
                            ],
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
              ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _GlassIconButton extends StatelessWidget {
  const _GlassIconButton({required this.icon, required this.onPressed, required this.tooltip});

  final IconData icon;
  final VoidCallback onPressed;
  final String tooltip;

  @override
  Widget build(BuildContext context) {
    return Tooltip(
      message: tooltip,
      child: PressableScale(
        scale: 0.9,
        haptic: PressHaptic.selection,
        child: Material(
          color: Colors.white.withValues(alpha: 0.1),
          shape: CircleBorder(side: BorderSide(color: Colors.white.withValues(alpha: 0.16))),
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onTap: onPressed,
            child: SizedBox(
              width: 42,
              height: 42,
              // Sun ↔ moon swap turns softly.
              child: AnimatedSwitcher(
                duration: Motion.ui,
                transitionBuilder: (child, animation) => RotationTransition(
                  turns: Tween<double>(begin: -0.12, end: 0).animate(animation),
                  child: FadeTransition(opacity: animation, child: child),
                ),
                child: Icon(icon, key: ValueKey(icon), color: Colors.white, size: 20),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Language picker shown before sign-in (top-right of the hero). Shows the current language in its own
/// script ("English" / "हिन्दी" / "मराठी"); on very narrow screens only the translate icon is shown.
class _LanguageMenuButton extends StatelessWidget {
  const _LanguageMenuButton({required this.current, required this.onSelected, this.compact = false});

  final String current;
  final ValueChanged<String> onSelected;
  final bool compact;

  static String _nativeName(String code) => AppStrings.languageLabel(code).split(' (').first;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final label = _nativeName(current);
    return PressableScale(
      scale: 0.95,
      child: Material(
      color: Colors.white.withValues(alpha: 0.1),
      shape: StadiumBorder(side: BorderSide(color: Colors.white.withValues(alpha: 0.16))),
      clipBehavior: Clip.antiAlias,
      child: PopupMenuButton<String>(
        tooltip: context.tr('Change language'),
        initialValue: current,
        onSelected: onSelected,
        position: PopupMenuPosition.under,
        offset: const Offset(0, 6),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
        itemBuilder: (_) => [
          for (final l in AppStrings.supportedLocales)
            PopupMenuItem<String>(
              value: l.languageCode,
              child: Row(
                children: [
                  SizedBox(
                    width: 24,
                    child: l.languageCode == current
                        ? Icon(Icons.check_rounded, size: 18, color: theme.colorScheme.primary)
                        : null,
                  ),
                  const SizedBox(width: 8),
                  Text(AppStrings.languageLabel(l.languageCode)),
                ],
              ),
            ),
        ],
        child: Semantics(
          label: compact ? label : null,
          child: SizedBox(
            height: 42,
            width: compact ? 42 : null,
            child: compact
                ? const Icon(Icons.translate_rounded, color: Colors.white, size: 19)
                : Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 12),
                    child: Row(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        const Icon(Icons.translate_rounded, color: Colors.white, size: 17),
                        const SizedBox(width: 6),
                        Text(
                          label,
                          maxLines: 1,
                          style: const TextStyle(color: Colors.white, fontSize: 12.5, fontWeight: FontWeight.w600),
                        ),
                      ],
                    ),
                  ),
          ),
        ),
      ),
      ),
    );
  }
}

class _ErrorBanner extends StatelessWidget {
  const _ErrorBanner({required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: ClassDeskColors.rose.withValues(alpha: isDark ? 0.14 : 0.07),
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: ClassDeskColors.rose.withValues(alpha: 0.28)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(Icons.error_outline_rounded, color: ClassDeskColors.rose, size: 20),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              // Known sign-in messages (from the app or the server) have translations; others show as sent.
              context.tr(message),
              style: TextStyle(
                color: isDark ? const Color(0xFFFDA4AF) : const Color(0xFF9F1239),
                fontSize: 13,
                fontWeight: FontWeight.w500,
                height: 1.4,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _DemoAccounts extends StatelessWidget {
  const _DemoAccounts({required this.onPick, required this.selected});

  final ValueChanged<String> onPick;
  final String selected;

  static const _accounts = [
    ('Student', 'student1@classdesk.school', Icons.backpack_rounded, ClassDeskColors.brand600),
    ('Teacher', 'teacher1@classdesk.school', Icons.co_present_rounded, ClassDeskColors.violet),
    ('Parent', 'parent1@classdesk.school', Icons.family_restroom_rounded, ClassDeskColors.emerald),
    ('Admin', 'admin@classdesk.school', Icons.admin_panel_settings_rounded, ClassDeskColors.amber),
  ];

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Row(
          children: [
            const Expanded(child: Divider()),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 10),
              child: Text(
                'DEMO ACCOUNTS · DEBUG',
                style: theme.textTheme.labelSmall?.copyWith(color: theme.colorScheme.onSurfaceVariant, letterSpacing: 0.9),
              ),
            ),
            const Expanded(child: Divider()),
          ],
        ),
        const SizedBox(height: 12),
        Card(
          child: Column(
            children: [
              for (var i = 0; i < _accounts.length; i++) ...[
                if (i > 0) const Divider(height: 1, indent: 62),
                PressableScale(
                  scale: 0.98,
                  child: ListTile(
                    dense: true,
                    onTap: () => onPick(_accounts[i].$2),
                    leading: Container(
                      width: 34,
                      height: 34,
                      decoration: BoxDecoration(
                        color: _accounts[i].$4.withValues(alpha: isDark ? 0.18 : 0.1),
                        borderRadius: BorderRadius.circular(10),
                      ),
                      child: Icon(_accounts[i].$3, size: 18, color: _accounts[i].$4),
                    ),
                    title: Text(_accounts[i].$1),
                    subtitle: Text(_accounts[i].$2, maxLines: 1, overflow: TextOverflow.ellipsis),
                    trailing: SizedBox(
                      width: 22,
                      height: 22,
                      child: AnimatedSwitcher(
                        duration: Motion.ui,
                        switchInCurve: Motion.pop,
                        transitionBuilder: (child, animation) => ScaleTransition(
                          scale: animation,
                          child: FadeTransition(opacity: animation, child: child),
                        ),
                        child: selected.toLowerCase() == _accounts[i].$2
                            ? Icon(Icons.check_circle_rounded, key: const ValueKey('on'), color: theme.colorScheme.primary, size: 20)
                            : Icon(Icons.north_west_rounded, key: const ValueKey('off'), size: 16, color: theme.colorScheme.onSurfaceVariant),
                      ),
                    ),
                  ),
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 10),
        Text(
          'Password for all demo accounts: Password@123',
          textAlign: TextAlign.center,
          style: theme.textTheme.bodySmall?.copyWith(fontSize: 11.5),
        ),
      ],
    );
  }
}
