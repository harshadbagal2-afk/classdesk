import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/l10n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/mobile_models.dart';
import '../../features/auth/auth_controller.dart';
import '../../features/auth/password_screens.dart';
import 'motion.dart';

/* -------------------------------------------------------------------------- */
/* Brand                                                                       */
/* -------------------------------------------------------------------------- */

/// ClassDesk monogram — the same mark as the web favicon/logo.
class BrandMark extends StatelessWidget {
  const BrandMark({super.key, this.size = 40, this.glow = true});

  final double size;
  final bool glow;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: size,
      height: size,
      decoration: glow
          ? BoxDecoration(
              borderRadius: BorderRadius.circular(size * 0.28),
              boxShadow: [
                BoxShadow(
                  color: ClassDeskColors.brand600.withValues(alpha: 0.38),
                  blurRadius: size * 0.5,
                  offset: Offset(0, size * 0.18),
                  spreadRadius: -size * 0.08,
                ),
              ],
            )
          : null,
      child: CustomPaint(painter: _BrandMarkPainter()),
    );
  }
}

class _BrandMarkPainter extends CustomPainter {
  @override
  void paint(Canvas canvas, Size size) {
    final s = size.width / 32;
    final rect = Offset.zero & size;
    final rrect = RRect.fromRectAndRadius(rect, Radius.circular(9 * s));

    canvas.drawRRect(rrect, Paint()..shader = ClassDeskColors.brandGradient.createShader(rect));

    // Soft top highlight
    final highlight = Rect.fromLTWH(0, 0, size.width, size.height * 0.5);
    canvas.save();
    canvas.clipRRect(rrect);
    canvas.drawRect(
      highlight,
      Paint()
        ..shader = LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [Colors.white.withValues(alpha: 0.26), Colors.white.withValues(alpha: 0)],
        ).createShader(highlight),
    );
    canvas.restore();

    canvas.drawRRect(
      rrect.deflate(0.5 * s),
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = 1 * s
        ..color = Colors.white.withValues(alpha: 0.16),
    );

    // Open "C"
    const deg = math.pi / 180;
    canvas.drawArc(
      Rect.fromCircle(center: Offset(16 * s, 16 * s), radius: 7 * s),
      43.3 * deg,
      273.4 * deg,
      false,
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = 2.6 * s
        ..strokeCap = StrokeCap.round
        ..color = Colors.white,
    );

    // Spark
    canvas.drawCircle(Offset(22.4 * s, 16 * s), 1.9 * s, Paint()..color = const Color(0xFFC7D2FE));
  }

  @override
  bool shouldRepaint(covariant CustomPainter oldDelegate) => false;
}

/// Hairline plus a soft upward shadow above a bottom NavigationBar so it floats over content.
class NavBarFrame extends StatelessWidget {
  const NavBarFrame({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    return DecoratedBox(
      decoration: BoxDecoration(
        border: Border(top: BorderSide(color: theme.dividerColor.withValues(alpha: isDark ? 1 : 0.75))),
        boxShadow: [
          BoxShadow(
            color: isDark ? const Color(0x47000000) : const Color(0x0F101828),
            blurRadius: 24,
            offset: const Offset(0, -6),
            spreadRadius: -6,
          ),
        ],
      ),
      child: child,
    );
  }
}

/// One tab of a role's bottom bar. Tabs are told apart by [id], so when a feature is switched off
/// for the institute and its tab disappears, the other tabs keep their place and state.
class ShellTab {
  const ShellTab({
    required this.id,
    required this.label,
    required this.icon,
    required this.selectedIcon,
    required this.page,
  });

  final String id;
  final String label;
  final Widget icon;
  final Widget selectedIcon;
  final Widget page;
}

/// Position of the tab [id] in [tabs]; the first tab (home) when it's gone because its feature
/// was switched off.
int shellTabIndex(List<ShellTab> tabs, String id) {
  final i = tabs.indexWhere((t) => t.id == id);
  return i < 0 ? 0 : i;
}

/// The pages of [tabs] for a [FadeIndexedStack], keyed by tab so each keeps its own state.
List<Widget> shellTabPages(List<ShellTab> tabs) =>
    [for (final t in tabs) KeyedSubtree(key: ValueKey('tab:${t.id}'), child: t.page)];

/// The bottom-bar buttons for [tabs].
List<NavigationDestination> shellTabDestinations(List<ShellTab> tabs) => [
      for (final t in tabs) NavigationDestination(icon: t.icon, selectedIcon: t.selectedIcon, label: t.label),
    ];

/// KPI cards two to a row (a card left alone takes the whole row), so the cards of a switched-off
/// feature leave no gap. Returns the rows with 12px between them.
List<Widget> kpiRows(List<Widget> cards) => [
      for (var i = 0; i < cards.length; i += 2) ...[
        if (i > 0) const SizedBox(height: 12),
        IntrinsicHeight(
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Expanded(child: cards[i]),
              if (i + 1 < cards.length) ...[
                const SizedBox(width: 12),
                Expanded(child: cards[i + 1]),
              ],
            ],
          ),
        ),
      ],
    ];

/// Bottom navigation used by every role shell: selection haptic, icon pop on select and the
/// soft frame. Same destinations/behaviour as a plain [NavigationBar].
class ClassDeskNavBar extends StatelessWidget {
  const ClassDeskNavBar({
    super.key,
    required this.selectedIndex,
    required this.onDestinationSelected,
    required this.destinations,
  });

  final int selectedIndex;
  final ValueChanged<int> onDestinationSelected;
  final List<NavigationDestination> destinations;

  @override
  Widget build(BuildContext context) {
    return NavBarFrame(
      child: NavigationBar(
        selectedIndex: selectedIndex,
        animationDuration: const Duration(milliseconds: 340),
        onDestinationSelected: (i) {
          if (i != selectedIndex) Motion.selectionHaptic();
          onDestinationSelected(i);
        },
        destinations: [
          for (final d in destinations)
            NavigationDestination(
              key: d.key,
              icon: d.icon,
              selectedIcon: PopIn(from: 0.78, child: d.selectedIcon ?? d.icon),
              label: d.label,
              tooltip: d.tooltip,
              enabled: d.enabled,
            ),
        ],
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Identity                                                                    */
/* -------------------------------------------------------------------------- */

class AvatarInitials extends StatelessWidget {
  const AvatarInitials({super.key, required this.name, this.size = 44});

  final String name;
  final double size;

  String get _initials {
    final parts = name.trim().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
    if (parts.isEmpty) return 'C';
    if (parts.length == 1) return parts[0].substring(0, 1).toUpperCase();
    return '${parts.first[0]}${parts.last[0]}'.toUpperCase();
  }

  @override
  Widget build(BuildContext context) {
    return Container(
      width: size,
      height: size,
      alignment: Alignment.center,
      decoration: BoxDecoration(
        gradient: ClassDeskColors.brandGradient,
        borderRadius: BorderRadius.circular(size * 0.32),
        border: Border.all(color: Colors.white.withValues(alpha: 0.18)),
      ),
      child: Text(
        _initials,
        style: ClassDeskType.display(size: size * 0.36, weight: FontWeight.w800, color: Colors.white, letterSpacing: 0),
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Hero                                                                        */
/* -------------------------------------------------------------------------- */

/// Two soft aurora glows (top-right violet, bottom-left iris). At rest they sit exactly where the
/// static design placed them; when animated they drift on slow figure-eights.
class _AuroraPainter extends CustomPainter {
  _AuroraPainter(this.drift) : super(repaint: drift);

  final Animation<double> drift;

  static const Color _violet = Color(0x737D68F0);
  static const Color _iris = Color(0x665A70F5);

  @override
  void paint(Canvas canvas, Size size) {
    final a = drift.value * 2 * math.pi;
    canvas.clipRect(Offset.zero & size);
    _glow(
      canvas,
      Offset(size.width - 60 + 22 * math.sin(a), 30 + 14 * math.sin(2 * a)),
      120 * (1 + 0.06 * math.sin(a)),
      _violet,
    );
    _glow(
      canvas,
      Offset(60 - 20 * math.sin(a), size.height - 20 - 12 * math.sin(2 * a)),
      130 * (1 - 0.05 * math.sin(a)),
      _iris,
    );
  }

  void _glow(Canvas canvas, Offset center, double radius, Color color) {
    final rect = Rect.fromCircle(center: center, radius: radius);
    canvas.drawCircle(
      center,
      radius,
      Paint()..shader = RadialGradient(colors: [color, color.withValues(alpha: 0)]).createShader(rect),
    );
  }

  @override
  bool shouldRepaint(covariant _AuroraPainter oldDelegate) => oldDelegate.drift != drift;
}

class _GridPainter extends CustomPainter {
  const _GridPainter();

  static const double step = 28;

  @override
  void paint(Canvas canvas, Size size) {
    final paint = Paint()
      ..color = Colors.white.withValues(alpha: 0.045)
      ..strokeWidth = 1;
    for (double x = step; x < size.width; x += step) {
      canvas.drawLine(Offset(x, 0), Offset(x, size.height), paint);
    }
    for (double y = step; y < size.height; y += step) {
      canvas.drawLine(Offset(0, y), Offset(size.width, y), paint);
    }
  }

  @override
  bool shouldRepaint(covariant _GridPainter oldDelegate) => false;
}

/// Ink + aurora backdrop shared by the hero card and the login screen.
/// The glows drift slowly (22 s loop) unless [animate] is false or motion is reduced; the loop
/// pauses automatically while the surface is covered or in a hidden tab.
class AuroraBackdrop extends StatefulWidget {
  const AuroraBackdrop({
    super.key,
    this.gradient = ClassDeskColors.heroDarkGradient,
    this.showGrid = true,
    this.animate = true,
    required this.child,
  });

  final Gradient gradient;
  final bool showGrid;
  final bool animate;
  final Widget child;

  @override
  State<AuroraBackdrop> createState() => _AuroraBackdropState();
}

class _AuroraBackdropState extends State<AuroraBackdrop> with SingleTickerProviderStateMixin {
  late final AnimationController _drift = AnimationController(vsync: this, duration: Motion.ambient);

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _sync();
  }

  @override
  void didUpdateWidget(covariant AuroraBackdrop oldWidget) {
    super.didUpdateWidget(oldWidget);
    _sync();
  }

  void _sync() {
    final run = widget.animate && !Motion.reduced(context);
    if (run && !_drift.isAnimating) {
      _drift.repeat();
    } else if (!run && _drift.isAnimating) {
      _drift
        ..stop()
        ..value = 0;
    }
  }

  @override
  void dispose() {
    _drift.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      decoration: BoxDecoration(gradient: widget.gradient),
      child: Stack(
        children: [
          // Own layer so the drifting glows never repaint the content above them.
          Positioned.fill(
            child: IgnorePointer(child: RepaintBoundary(child: CustomPaint(painter: _AuroraPainter(_drift)))),
          ),
          if (widget.showGrid) const Positioned.fill(child: IgnorePointer(child: CustomPaint(painter: _GridPainter()))),
          widget.child,
        ],
      ),
    );
  }
}

class GradientHeroCard extends StatelessWidget {
  const GradientHeroCard({
    super.key,
    required this.title,
    required this.subtitle,
    required this.badgeLabel,
    this.trailing,
    this.bottom,
    this.animateTitle = false,
  });

  final String title;
  final String subtitle;
  final String badgeLabel;
  final Widget? trailing;
  final Widget? bottom;

  /// Count the number in [title] up on first show (for amounts and percentages).
  final bool animateTitle;

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(24),
        boxShadow: [
          BoxShadow(
            color: ClassDeskColors.brand800.withValues(alpha: 0.30),
            blurRadius: 32,
            offset: const Offset(0, 16),
            spreadRadius: -10,
          ),
          BoxShadow(
            color: ClassDeskColors.brand950.withValues(alpha: 0.16),
            blurRadius: 6,
            offset: const Offset(0, 2),
          ),
        ],
      ),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(24),
        child: AuroraBackdrop(
          child: Container(
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(24),
              border: Border.all(color: Colors.white.withValues(alpha: 0.09)),
              // Glass sheen across the top edge.
              gradient: LinearGradient(
                begin: Alignment.topCenter,
                end: Alignment.bottomCenter,
                colors: [Colors.white.withValues(alpha: 0.075), Colors.white.withValues(alpha: 0)],
                stops: const [0, 0.42],
              ),
            ),
            padding: const EdgeInsets.fromLTRB(20, 18, 20, 20),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(child: Align(alignment: Alignment.centerLeft, child: _GlassBadge(label: badgeLabel))),
                    if (trailing != null) ...[const SizedBox(width: 12), trailing!],
                  ],
                ),
                const SizedBox(height: 16),
                CountUpText(
                  title,
                  enabled: animateTitle,
                  style: ClassDeskType.display(size: 25, color: Colors.white, height: 1.15),
                ),
                const SizedBox(height: 5),
                Text(
                  subtitle,
                  style: TextStyle(color: Colors.white.withValues(alpha: 0.7), fontSize: 13.5, height: 1.4),
                ),
                if (bottom != null) ...[
                  const SizedBox(height: 16),
                  bottom!,
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _GlassBadge extends StatelessWidget {
  const _GlassBadge({required this.label});

  final String label;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
      decoration: BoxDecoration(
        color: Colors.white.withValues(alpha: 0.1),
        borderRadius: BorderRadius.circular(999),
        border: Border.all(color: Colors.white.withValues(alpha: 0.14)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 6,
            height: 6,
            decoration: const BoxDecoration(color: ClassDeskColors.brand300, shape: BoxShape.circle),
          ),
          const SizedBox(width: 7),
          Flexible(
            child: Text(
              label,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                color: Colors.white.withValues(alpha: 0.92),
                fontSize: 11.5,
                fontWeight: FontWeight.w600,
                letterSpacing: 0.2,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Metrics                                                                     */
/* -------------------------------------------------------------------------- */

/// Card surface with the soft layered shadow. With [onTap] it gets an ink ripple and a gentle
/// press scale; the tap behaviour itself is a plain [InkWell].
class SurfaceCard extends StatelessWidget {
  const SurfaceCard({
    super.key,
    required this.child,
    this.onTap,
    this.padding = EdgeInsets.zero,
    this.radius = 20,
    this.color,
    this.borderColor,
    this.pressScale = 0.975,
    this.raised = false,
  });

  final Widget child;
  final VoidCallback? onTap;
  final EdgeInsetsGeometry padding;
  final double radius;
  final Color? color;
  final Color? borderColor;
  final double pressScale;

  /// Stronger shadow for highlighted surfaces.
  final bool raised;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    final r = BorderRadius.circular(radius);
    return PressableScale(
      enabled: onTap != null,
      scale: pressScale,
      child: AnimatedContainer(
        duration: Motion.ui,
        curve: Motion.enter,
        decoration: BoxDecoration(
          borderRadius: r,
          boxShadow: raised ? ClassDeskShadows.raised(isDark) : ClassDeskShadows.soft(isDark),
        ),
        child: Material(
          color: color ?? theme.colorScheme.surface,
          shape: RoundedRectangleBorder(borderRadius: r, side: BorderSide(color: borderColor ?? theme.dividerColor)),
          clipBehavior: Clip.antiAlias,
          child: InkWell(onTap: onTap, child: Padding(padding: padding, child: child)),
        ),
      ),
    );
  }
}

class KpiMetricCard extends StatelessWidget {
  const KpiMetricCard({
    super.key,
    required this.label,
    required this.value,
    required this.icon,
    required this.accentColor,
    this.caption,
    this.onTap,
    this.animateValue = true,
  });

  final String label;
  final String value;
  final IconData icon;
  final Color accentColor;
  final String? caption;

  /// When set, the card shows an ink ripple and a chevron affordance.
  final VoidCallback? onTap;

  /// Count the number in [value] up when the card first appears (₹/% formatting is kept).
  final bool animateValue;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    final content = Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 36,
                height: 36,
                decoration: BoxDecoration(
                  gradient: LinearGradient(
                    begin: Alignment.topLeft,
                    end: Alignment.bottomRight,
                    colors: [
                      accentColor.withValues(alpha: isDark ? 0.24 : 0.14),
                      accentColor.withValues(alpha: isDark ? 0.12 : 0.06),
                    ],
                  ),
                  borderRadius: BorderRadius.circular(11),
                  border: Border.all(color: accentColor.withValues(alpha: 0.16)),
                ),
                child: Icon(icon, color: accentColor, size: 19),
              ),
              const Spacer(),
              if (onTap != null)
                Icon(Icons.arrow_outward_rounded, size: 16, color: theme.colorScheme.onSurfaceVariant.withValues(alpha: 0.7)),
            ],
          ),
          const SizedBox(height: 14),
          CountUpText(
            value,
            enabled: animateValue,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: ClassDeskType.display(size: 22, color: theme.colorScheme.onSurface),
          ),
          const SizedBox(height: 3),
          Text(label, maxLines: 1, overflow: TextOverflow.ellipsis, style: theme.textTheme.bodySmall),
          if (caption != null) ...[
            const SizedBox(height: 8),
            Row(
              children: [
                Container(width: 6, height: 6, decoration: BoxDecoration(color: accentColor, shape: BoxShape.circle)),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    caption!,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.w600, color: accentColor),
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );

    return SurfaceCard(onTap: onTap, child: content);
  }
}

class AttendanceRing extends StatelessWidget {
  const AttendanceRing({
    super.key,
    required this.percent,
    required this.isLow,
    this.size = 64,
  });

  final double percent;
  final bool isLow;
  final double size;

  @override
  Widget build(BuildContext context) {
    // Lighter tints read better on the dark hero surface.
    final color = isLow ? const Color(0xFFFB7185) : const Color(0xFF34D399);
    final target = percent.clamp(0, 100).toDouble();
    final label = '${percent.round()}%';
    return SizedBox(
      width: size,
      height: size,
      child: Semantics(
        label: label,
        child: ExcludeSemantics(
          // Sweeps from empty and counts up together; settles on the exact value.
          child: EntranceTween(
            value: target,
            duration: const Duration(milliseconds: 1000),
            delay: const Duration(milliseconds: 120),
            curve: Motion.emphasized,
            builder: (context, v, _) => CustomPaint(
              painter: _RingPainter(
                progress: v / 100.0,
                color: color,
                trackColor: Colors.white.withValues(alpha: 0.14),
              ),
              child: Center(
                child: Text(
                  v == target ? label : '${v.round()}%',
                  style: ClassDeskType.display(size: 14, color: Colors.white, letterSpacing: -0.2),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _RingPainter extends CustomPainter {
  const _RingPainter({
    required this.progress,
    required this.color,
    required this.trackColor,
  });

  final double progress;
  final Color color;
  final Color trackColor;

  @override
  void paint(Canvas canvas, Size size) {
    const stroke = 6.0;
    final rect = Offset.zero & size;
    final deflated = rect.deflate(stroke / 2);

    final trackPaint = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = stroke
      ..color = trackColor;

    canvas.drawArc(deflated, 0, 2 * math.pi, false, trackPaint);
    if (progress > 0.002) {
      final sweep = 2 * math.pi * progress.clamp(0.0, 1.0);
      // Soft halo under the arc, then the arc itself.
      canvas.drawArc(
        deflated,
        -math.pi / 2,
        sweep,
        false,
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = stroke + 5
          ..strokeCap = StrokeCap.round
          ..color = color.withValues(alpha: 0.16),
      );
      canvas.drawArc(
        deflated,
        -math.pi / 2,
        sweep,
        false,
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = stroke
          ..strokeCap = StrokeCap.round
          ..color = color,
      );
    }
  }

  @override
  bool shouldRepaint(covariant _RingPainter oldDelegate) =>
      oldDelegate.progress != progress || oldDelegate.color != color;
}

/* -------------------------------------------------------------------------- */
/* Text & status                                                               */
/* -------------------------------------------------------------------------- */

/// Home shortcut chip: a regular [ActionChip] with a gentle press scale.
class QuickActionChip extends StatelessWidget {
  const QuickActionChip({super.key, required this.icon, required this.label, required this.onPressed});

  final IconData icon;
  final String label;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    return PressableScale(
      scale: 0.95,
      child: ActionChip(
        avatar: Icon(icon, size: 17),
        label: Text(label),
        onPressed: onPressed,
      ),
    );
  }
}

class SectionHeader extends StatelessWidget {
  const SectionHeader({
    super.key,
    required this.title,
    this.subtitle,
    this.actionLabel,
    this.onAction,
    this.trailing,
  });

  final String title;
  final String? subtitle;
  final String? actionLabel;
  final VoidCallback? onAction;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Row(
      crossAxisAlignment: CrossAxisAlignment.end,
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(title, style: ClassDeskType.display(size: 16.5, color: theme.colorScheme.onSurface)),
              if (subtitle != null) ...[
                const SizedBox(height: 2),
                Text(subtitle!, style: theme.textTheme.bodySmall),
              ],
            ],
          ),
        ),
        if (trailing != null)
          trailing!
        else if (actionLabel != null)
          TextButton(
            onPressed: onAction,
            style: TextButton.styleFrom(
              padding: const EdgeInsets.symmetric(horizontal: 8),
              minimumSize: const Size(0, 32),
              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
              visualDensity: VisualDensity.compact,
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(actionLabel!),
                const Icon(Icons.chevron_right_rounded, size: 18),
              ],
            ),
          ),
      ],
    );
  }
}

class StatusPill extends StatelessWidget {
  const StatusPill({super.key, required this.label, required this.color, this.dot = false, this.pulse = false});

  final String label;
  final Color color;
  final bool dot;

  /// Live status: shows a softly pulsing dot (implies [dot]).
  final bool pulse;

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return AnimatedContainer(
      duration: Motion.ui,
      curve: Motion.enter,
      padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: isDark ? 0.18 : 0.1),
        borderRadius: BorderRadius.circular(999),
        border: Border.all(color: color.withValues(alpha: 0.22)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (pulse) ...[
            PulseDot(color: color, size: 6),
            const SizedBox(width: 6),
          ] else if (dot) ...[
            Container(width: 6, height: 6, decoration: BoxDecoration(color: color, shape: BoxShape.circle)),
            const SizedBox(width: 5),
          ],
          Text(
            label,
            style: TextStyle(color: color, fontSize: 11, fontWeight: FontWeight.w700, letterSpacing: 0.2),
          ),
        ],
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Timetable                                                                   */
/* -------------------------------------------------------------------------- */

/// Subtitle under a weekday heading on a weekly timetable, e.g. "Today · 3 period(s)" or
/// "28 Dec · 3 period(s)". Substitutes and cancelled periods shown for that day are for this date
/// (the next time the day comes round), so naming it keeps "Cancelled" unambiguous.
String timetableDaySubtitle(BuildContext context, String dayName, int periodCount) {
  final count = context.tr('{n} period(s)', {'n': periodCount});
  final date = TimetableWeek.dateFor(dayName);
  if (date == null) return count;
  final when = TimetableWeek.isToday(date) ? context.tr('Today') : TimetableWeek.shortDate(date);
  return '$when · $count';
}

class TimetableStripCard extends StatefulWidget {
  const TimetableStripCard({
    super.key,
    required this.slots,
    required this.emptyText,
    this.showClassSection = false,
    this.highlightNow = false,
  });

  final List<TimetableSlotDto> slots;
  final String emptyText;
  final bool showClassSection;

  /// For today's list: marks the class running right now (live dot + progress through the period).
  /// Cancelled periods are never marked as running.
  final bool highlightNow;

  @override
  State<TimetableStripCard> createState() => _TimetableStripCardState();
}

class _TimetableStripCardState extends State<TimetableStripCard> {
  Timer? _clock;
  DateTime _now = DateTime.now();

  @override
  void initState() {
    super.initState();
    _syncClock();
  }

  @override
  void didUpdateWidget(covariant TimetableStripCard oldWidget) {
    super.didUpdateWidget(oldWidget);
    _syncClock();
  }

  void _syncClock() {
    // Only tick while some period can actually be running (cancelled ones never are).
    final needed = widget.highlightNow && widget.slots.any((s) => !s.isCancelled);
    if (needed && _clock == null) {
      _now = DateTime.now();
      _clock = Timer.periodic(const Duration(seconds: 30), (_) {
        if (mounted) setState(() => _now = DateTime.now());
      });
    } else if (!needed && _clock != null) {
      _clock!.cancel();
      _clock = null;
    }
  }

  @override
  void dispose() {
    _clock?.cancel();
    super.dispose();
  }

  static int? _seconds(String time) {
    final parts = time.trim().split(':');
    if (parts.length < 2) return null;
    final h = int.tryParse(parts[0]);
    final m = int.tryParse(parts[1]);
    if (h == null || m == null) return null;
    final s = parts.length > 2 ? (double.tryParse(parts[2])?.floor() ?? 0) : 0;
    return h * 3600 + m * 60 + s;
  }

  /// How far (0–1) the period has run when it is in progress right now; otherwise null.
  /// Always null for a cancelled period, so it is never shown as "Now".
  double? _liveProgress(TimetableSlotDto slot) {
    if (!widget.highlightNow || slot.isCancelled) return null;
    final start = _seconds(slot.startTime);
    final end = _seconds(slot.endTime);
    if (start == null || end == null || end <= start) return null;
    final now = _now.hour * 3600 + _now.minute * 60 + _now.second;
    if (now < start || now >= end) return null;
    return (now - start) / (end - start);
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    final slots = widget.slots;

    if (slots.isEmpty) {
      return SurfaceCard(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Row(
            children: [
              Container(
                width: 40,
                height: 40,
                decoration: BoxDecoration(
                  color: ClassDeskColors.emerald.withValues(alpha: isDark ? 0.18 : 0.1),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: const Icon(Icons.event_available_rounded, color: ClassDeskColors.emerald, size: 20),
              ),
              const SizedBox(width: 14),
              Expanded(child: Text(widget.emptyText, style: theme.textTheme.bodySmall?.copyWith(fontSize: 13))),
            ],
          ),
        ),
      );
    }

    // "P" (period) above the number. A bare "P" key would clash with other screens' "P" (= Present),
    // so Hindi/Marathi show the translated word "Period" instead.
    final periodLabel = Localizations.localeOf(context).languageCode == 'en' ? 'P' : context.tr('Period');

    return Column(
      children: [
        for (var i = 0; i < slots.length; i++)
          Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: FadeSlideIn(
              delay: Motion.stagger(i, base: const Duration(milliseconds: 60)),
              offset: const Offset(0, 10),
              child: _slotCard(context, slots[i], periodLabel),
            ),
          ),
      ],
    );
  }

  Widget _slotCard(BuildContext context, TimetableSlotDto slot, String periodLabel) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    final primary = theme.colorScheme.primary;
    final muted = theme.colorScheme.onSurfaceVariant;
    final cancelled = slot.isCancelled;
    // Null for cancelled periods: no Now pill, progress bar, gradient or glow.
    final live = _liveProgress(slot);
    final isLive = live != null;
    final reason = cancelled ? (slot.cancelReason?.trim() ?? '') : '';
    final detail = widget.showClassSection
        ? '${slot.classRoomName} ${slot.sectionName} · ${slot.room ?? context.tr('Classroom')}'
        : '${slot.displayTeacher}${slot.room != null ? ' · ${context.tr('Room {room}', {'room': slot.room})}' : ''}';

    // Period-number box; a cancelled period keeps the layout but fades the box.
    final boxFill = primary.withValues(alpha: cancelled ? (isDark ? 0.08 : 0.035) : (isDark ? 0.18 : 0.08));
    final boxBorder = primary.withValues(alpha: isLive ? 0.0 : (cancelled ? 0.07 : 0.14));
    final boxLabel = isLive ? Colors.white.withValues(alpha: 0.75) : primary.withValues(alpha: cancelled ? 0.4 : 0.7);
    final boxNumber = isLive ? Colors.white : (cancelled ? primary.withValues(alpha: 0.45) : primary);

    return SurfaceCard(
      raised: isLive,
      borderColor: isLive ? primary.withValues(alpha: isDark ? 0.55 : 0.38) : null,
      color: isLive ? Color.alphaBlend(primary.withValues(alpha: isDark ? 0.10 : 0.035), theme.colorScheme.surface) : null,
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Padding(
            padding: const EdgeInsets.all(12),
            child: Row(
              children: [
                AnimatedContainer(
                  duration: Motion.ui,
                  curve: Motion.enter,
                  width: 48,
                  height: 52,
                  decoration: BoxDecoration(
                    color: isLive ? null : boxFill,
                    gradient: isLive
                        ? const LinearGradient(
                            begin: Alignment.topLeft,
                            end: Alignment.bottomRight,
                            colors: [ClassDeskColors.brand500, ClassDeskColors.brand700],
                          )
                        : null,
                    borderRadius: BorderRadius.circular(14),
                    border: Border.all(color: boxBorder),
                    boxShadow: isLive ? ClassDeskShadows.glow(primary) : null,
                  ),
                  child: Column(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      Text(
                        periodLabel,
                        maxLines: 1,
                        style: TextStyle(
                          color: boxLabel,
                          fontSize: 10,
                          fontWeight: FontWeight.w700,
                          height: 1,
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        '${slot.periodNumber}',
                        style: ClassDeskType.display(size: 18, color: boxNumber, height: 1),
                      ),
                    ],
                  ),
                ),
                const SizedBox(width: 14),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        slot.subjectName,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: cancelled
                            ? theme.textTheme.titleMedium?.copyWith(
                                color: muted,
                                decoration: TextDecoration.lineThrough,
                                decorationColor: muted,
                              )
                            : theme.textTheme.titleMedium,
                      ),
                      const SizedBox(height: 3),
                      Text(detail, maxLines: 1, overflow: TextOverflow.ellipsis, style: theme.textTheme.bodySmall),
                      if (reason.isNotEmpty) ...[
                        const SizedBox(height: 2),
                        Text(
                          context.tr('Reason: {reason}', {'reason': reason}),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: theme.textTheme.bodySmall?.copyWith(color: muted),
                        ),
                      ],
                    ],
                  ),
                ),
                const SizedBox(width: 8),
                Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    if (isLive) ...[
                      StatusPill(label: context.tr('Now'), color: ClassDeskColors.emerald, pulse: true),
                      const SizedBox(height: 6),
                    ],
                    Row(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Icon(Icons.schedule_rounded, size: 13, color: theme.colorScheme.onSurfaceVariant),
                        const SizedBox(width: 4),
                        Text(
                          slot.timeRange,
                          style: theme.textTheme.labelMedium?.copyWith(fontFeatures: const [FontFeature.tabularFigures()]),
                        ),
                      ],
                    ),
                    if (cancelled) ...[
                      const SizedBox(height: 6),
                      StatusPill(label: context.tr('Cancelled'), color: ClassDeskColors.rose, dot: true),
                    ] else if (slot.isSubstituted) ...[
                      const SizedBox(height: 6),
                      StatusPill(label: context.tr('Substitute'), color: ClassDeskColors.amber, dot: true),
                    ],
                  ],
                ),
              ],
            ),
          ),
          if (isLive)
            Padding(
              padding: const EdgeInsets.fromLTRB(12, 0, 12, 12),
              child: AnimatedProgressBar(
                value: live,
                color: primary,
                trackColor: primary.withValues(alpha: isDark ? 0.18 : 0.1),
                height: 4,
                delay: const Duration(milliseconds: 260),
              ),
            ),
        ],
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* States                                                                      */
/* -------------------------------------------------------------------------- */

class _StateIcon extends StatelessWidget {
  const _StateIcon({required this.icon, required this.color});

  final IconData icon;
  final Color color;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return SizedBox(
      width: 92,
      height: 92,
      child: Stack(
        alignment: Alignment.center,
        children: [
          Container(
            width: 92,
            height: 92,
            decoration: BoxDecoration(shape: BoxShape.circle, color: color.withValues(alpha: 0.06)),
          ),
          Container(
            width: 64,
            height: 64,
            decoration: BoxDecoration(
              color: theme.colorScheme.surface,
              borderRadius: BorderRadius.circular(20),
              border: Border.all(color: theme.dividerColor),
              boxShadow: [
                BoxShadow(color: color.withValues(alpha: 0.14), blurRadius: 18, offset: const Offset(0, 8), spreadRadius: -4),
              ],
            ),
            child: Icon(icon, size: 28, color: color),
          ),
        ],
      ),
    );
  }
}

/// Lets the empty-state icon float gently for a few slow breaths after it appears, then rest.
class _FloatingIcon extends StatefulWidget {
  const _FloatingIcon({required this.child});

  final Widget child;

  @override
  State<_FloatingIcon> createState() => _FloatingIconState();
}

class _FloatingIconState extends State<_FloatingIcon>
    with SingleTickerProviderStateMixin, EntranceGateMixin<_FloatingIcon> {
  static const int _breaths = 3;
  late final AnimationController _controller =
      AnimationController(vsync: this, duration: const Duration(milliseconds: 4200 * _breaths));

  @override
  void onEntrance(bool animate) {
    if (animate) _controller.forward();
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: _controller,
      child: widget.child,
      builder: (context, child) {
        final t = _controller.value;
        // Decaying sine: drifts ±4 px and settles exactly at rest.
        final dy = t == 0 || t == 1 ? 0.0 : -4 * math.sin(t * _breaths * 2 * math.pi) * (1 - t);
        return Transform.translate(offset: Offset(0, dy), child: child);
      },
    );
  }
}

class EmptyStateView extends StatelessWidget {
  const EmptyStateView({
    super.key,
    required this.icon,
    required this.title,
    required this.message,
    this.badge,
  });

  final IconData icon;
  final String title;
  final String message;
  final String? badge;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(28),
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 340),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              FadeSlideIn(
                beginScale: 0.9,
                offset: const Offset(0, 8),
                duration: const Duration(milliseconds: 560),
                child: _FloatingIcon(child: _StateIcon(icon: icon, color: theme.colorScheme.primary)),
              ),
              const SizedBox(height: 18),
              if (badge != null) ...[
                FadeSlideIn(
                  delay: const Duration(milliseconds: 60),
                  child: StatusPill(label: badge!, color: ClassDeskColors.violet, dot: true),
                ),
                const SizedBox(height: 10),
              ],
              FadeSlideIn(
                delay: const Duration(milliseconds: 90),
                offset: const Offset(0, 10),
                child: Text(title, textAlign: TextAlign.center, style: theme.textTheme.titleLarge),
              ),
              const SizedBox(height: 8),
              FadeSlideIn(
                delay: const Duration(milliseconds: 140),
                offset: const Offset(0, 10),
                child: Text(
                  message,
                  textAlign: TextAlign.center,
                  style: theme.textTheme.bodySmall?.copyWith(fontSize: 13.5, height: 1.5),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class ErrorStateView extends ConsumerWidget {
  const ErrorStateView({super.key, required this.message, required this.onRetry});

  final String message;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final terms = ref.watch(termsProvider);
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(28),
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 340),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            // Calm entrance: icon settles first, then the message and the retry button.
            children: staggered(
              [
                const _StateIcon(icon: Icons.cloud_off_rounded, color: ClassDeskColors.rose),
                const SizedBox(height: 18),
                Text(context.tr('Unable to load data'), textAlign: TextAlign.center, style: theme.textTheme.titleLarge),
                const SizedBox(height: 8),
                Text(
                  // Known app/server error messages have translations; anything else shows as received.
                  trServerIn(Localizations.localeOf(context).languageCode, message, institute: terms.institute, terms: terms),
                  textAlign: TextAlign.center,
                  maxLines: 4,
                  overflow: TextOverflow.ellipsis,
                  style: theme.textTheme.bodySmall?.copyWith(fontSize: 13.5, height: 1.5),
                ),
                const SizedBox(height: 20),
                SizedBox(
                  width: 180,
                  child: OutlinedButton.icon(
                    onPressed: onRetry,
                    icon: const Icon(Icons.refresh_rounded, size: 18),
                    label: Text(context.tr('Try Again')),
                  ),
                ),
              ],
              offset: const Offset(0, 10),
              step: const Duration(milliseconds: 60),
            ),
          ),
        ),
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Parent child switcher                                                       */
/* -------------------------------------------------------------------------- */

/// Persistent sibling switcher shown in Parent shell header.
class ChildSwitcherBar extends StatelessWidget {
  const ChildSwitcherBar({
    super.key,
    required this.children,
    required this.selectedChildId,
    required this.onSelect,
  });

  final List<ParentChildDto> children;
  final String? selectedChildId;
  final ValueChanged<String> onSelect;

  @override
  Widget build(BuildContext context) {
    if (children.isEmpty) return const SizedBox.shrink();
    final theme = Theme.of(context);
    final primary = theme.colorScheme.primary;
    return SizedBox(
      height: 44,
      child: ListView.separated(
        scrollDirection: Axis.horizontal,
        itemCount: children.length,
        separatorBuilder: (_, __) => const SizedBox(width: 8),
        itemBuilder: (context, idx) {
          final child = children[idx];
          final selected = child.studentId == selectedChildId;
          return Semantics(
            button: true,
            selected: selected,
            label: '${child.fullName}, ${child.classRoomName}',
            child: PressableScale(
              scale: 0.96,
              child: Material(
                color: Colors.transparent,
                child: InkWell(
                  borderRadius: BorderRadius.circular(999),
                  onTap: () {
                    if (!selected) Motion.selectionHaptic();
                    onSelect(child.studentId);
                  },
                  child: AnimatedContainer(
                    duration: Motion.ui,
                    curve: Curves.easeOutCubic,
                    padding: const EdgeInsets.fromLTRB(4, 4, 14, 4),
                    decoration: BoxDecoration(
                      color: selected ? primary : theme.colorScheme.surface,
                      borderRadius: BorderRadius.circular(999),
                      border: Border.all(color: selected ? primary : theme.dividerColor),
                      boxShadow: selected ? ClassDeskShadows.glow(primary, strength: 0.8) : const [],
                    ),
                    child: Row(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        AvatarInitials(name: child.fullName, size: 32),
                        const SizedBox(width: 8),
                        Column(
                          mainAxisAlignment: MainAxisAlignment.center,
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              child.fullName.split(' ').first,
                              style: TextStyle(
                                fontSize: 13,
                                fontWeight: FontWeight.w700,
                                height: 1.1,
                                color: selected ? Colors.white : theme.colorScheme.onSurface,
                              ),
                            ),
                            Text(
                              child.classRoomName,
                              style: TextStyle(
                                fontSize: 10.5,
                                height: 1.2,
                                color: selected ? Colors.white.withValues(alpha: 0.75) : theme.colorScheme.onSurfaceVariant,
                              ),
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          );
        },
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Account / More tab                                                          */
/* -------------------------------------------------------------------------- */

class _IconTile extends StatelessWidget {
  const _IconTile({required this.icon, required this.color});

  final IconData icon;
  final Color color;

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Container(
      width: 36,
      height: 36,
      decoration: BoxDecoration(
        color: color.withValues(alpha: isDark ? 0.18 : 0.1),
        borderRadius: BorderRadius.circular(11),
      ),
      child: Icon(icon, color: color, size: 19),
    );
  }
}

class _SettingsGroup extends StatelessWidget {
  const _SettingsGroup({required this.title, required this.children});

  final String title;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final items = <Widget>[];
    for (var i = 0; i < children.length; i++) {
      if (i > 0) items.add(const Divider(height: 1, indent: 66));
      items.add(children[i]);
    }
    return Padding(
      padding: const EdgeInsets.only(top: 22),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(
            padding: const EdgeInsets.only(left: 4, bottom: 8),
            child: Text(
              title.toUpperCase(),
              style: theme.textTheme.labelSmall?.copyWith(color: theme.colorScheme.onSurfaceVariant, letterSpacing: 0.9),
            ),
          ),
          Card(child: Column(children: items)),
        ],
      ),
    );
  }
}

/// One feature in the More tab's list.
class MoreModule {
  const MoreModule({required this.icon, required this.title, required this.subtitle, this.open});

  final IconData icon;
  final String title;
  final String subtitle;

  /// Builds the screen it opens; without one, the app says it's coming soon.
  final WidgetBuilder? open;
}

/// Shared `More` / Profile tab used across all 4 mobile roles.
class MoreAccountTab extends ConsumerWidget {
  const MoreAccountTab({
    super.key,
    required this.roleCode,
    required this.modules,
  });

  final String roleCode;

  /// The role's features that are switched on for the institute (the list hides when it's empty).
  final List<MoreModule> modules;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final auth = ref.watch(authControllerProvider);
    final s = ref.watch(stringsProvider);
    final coaching = ref.watch(termsProvider).isCoaching;
    final themeMode = ref.watch(themeModeProvider);
    final locale = ref.watch(localeProvider);
    final user = auth.user;
    final theme = Theme.of(context);
    final primary = theme.colorScheme.primary;

    return EntranceScope(
      child: ListView(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
      children: staggered([
        // Profile header
        ClipRRect(
          borderRadius: BorderRadius.circular(24),
          child: AuroraBackdrop(
            child: Padding(
              padding: const EdgeInsets.all(18),
              child: Row(
                children: [
                  Container(
                    padding: const EdgeInsets.all(2),
                    decoration: BoxDecoration(
                      borderRadius: BorderRadius.circular(20),
                      border: Border.all(color: Colors.white.withValues(alpha: 0.25)),
                    ),
                    child: AvatarInitials(name: user?.fullName ?? 'ClassDesk', size: 54),
                  ),
                  const SizedBox(width: 14),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          user?.fullName ?? context.tr('User'),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: ClassDeskType.display(size: 19, color: Colors.white),
                        ),
                        const SizedBox(height: 2),
                        Text(
                          user?.email ?? user?.phone ?? '',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(color: Colors.white.withValues(alpha: 0.65), fontSize: 12.5),
                        ),
                        const SizedBox(height: 8),
                        _GlassBadge(label: s.roleLabel(roleCode, coaching: coaching)),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),

        if (auth.availableRoles.length > 1)
          _SettingsGroup(
            title: context.tr('Workspaces'),
            children: auth.availableRoles.map((r) {
              final active = r == auth.activeRole;
              return ListTile(
                leading: _IconTile(
                  icon: active ? Icons.check_circle_rounded : Icons.swap_horiz_rounded,
                  color: active ? ClassDeskColors.emerald : primary,
                ),
                title: Text(s.roleLabel(r, coaching: coaching)),
                subtitle: Text(active ? context.tr('Current workspace') : context.tr('Switch without signing out')),
                trailing: active
                    ? StatusPill(label: context.tr('Active'), color: ClassDeskColors.emerald, dot: true)
                    : const Icon(Icons.chevron_right_rounded),
                onTap: active ? null : () => ref.read(authControllerProvider.notifier).switchActiveRole(r),
              );
            }).toList(),
          ),

        if (modules.isNotEmpty)
          _SettingsGroup(
            title: context.tr('Modules'),
            children: [
              for (final item in modules)
                ListTile(
                  leading: _IconTile(icon: item.icon, color: primary),
                  title: Text(item.title),
                  subtitle: Text(item.subtitle, maxLines: 2, overflow: TextOverflow.ellipsis),
                  trailing: Icon(Icons.chevron_right_rounded, color: theme.colorScheme.onSurfaceVariant),
                  onTap: item.open != null
                      ? () => Navigator.of(context).push(MaterialPageRoute<void>(builder: item.open!))
                      : () => ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(content: Text(context.tr('{module} is coming soon to the app.', {'module': item.title}))),
                          ),
                ),
            ],
          ),

        _SettingsGroup(
          title: context.tr('Appearance'),
          children: [
            Padding(
              padding: const EdgeInsets.all(14),
              child: SizedBox(
                width: double.infinity,
                child: SegmentedButton<ThemeMode>(
                  showSelectedIcon: false,
                  segments: [
                    ButtonSegment(
                      value: ThemeMode.system,
                      icon: const Icon(Icons.brightness_auto_rounded, size: 18),
                      label: Text(context.tr('System')),
                    ),
                    ButtonSegment(
                      value: ThemeMode.light,
                      icon: const Icon(Icons.light_mode_rounded, size: 18),
                      label: Text(context.tr('Light')),
                    ),
                    ButtonSegment(
                      value: ThemeMode.dark,
                      icon: const Icon(Icons.dark_mode_rounded, size: 18),
                      label: Text(context.tr('Dark')),
                    ),
                  ],
                  selected: {themeMode},
                  onSelectionChanged: (set) {
                    Motion.selectionHaptic();
                    ref.read(themeModeProvider.notifier).setMode(set.first);
                  },
                ),
              ),
            ),
          ],
        ),

        _SettingsGroup(
          title: context.tr('Language'),
          children: [
            Padding(
              padding: const EdgeInsets.all(14),
              child: SizedBox(
                width: double.infinity,
                child: SegmentedButton<String>(
                  showSelectedIcon: false,
                  segments: AppStrings.supportedLocales
                      .map((l) => ButtonSegment<String>(
                            value: l.languageCode,
                            label: Text(AppStrings.languageLabel(l.languageCode).split(' (').first),
                          ))
                      .toList(),
                  selected: {locale.languageCode},
                  onSelectionChanged: (set) {
                    Motion.selectionHaptic();
                    ref.read(localeProvider.notifier).setLocale(set.first);
                  },
                ),
              ),
            ),
          ],
        ),

        _SettingsGroup(
          title: context.tr('Security'),
          children: [
            ListTile(
              leading: _IconTile(icon: Icons.lock_reset_rounded, color: primary),
              title: Text(s.changePassword),
              trailing: Icon(Icons.chevron_right_rounded, color: theme.colorScheme.onSurfaceVariant),
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const ChangePasswordScreen()),
              ),
            ),
            ListTile(
              leading: const _IconTile(icon: Icons.devices_rounded, color: ClassDeskColors.amber),
              title: Text(s.signOutAll),
              onTap: () => ref.read(authControllerProvider.notifier).logoutAllDevices(),
            ),
            ListTile(
              leading: const _IconTile(icon: Icons.logout_rounded, color: ClassDeskColors.rose),
              title: Text(s.signOut, style: const TextStyle(color: ClassDeskColors.rose)),
              onTap: () => ref.read(authControllerProvider.notifier).logout(),
            ),
          ],
        ),

        const SizedBox(height: 28),
        Row(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            const BrandMark(size: 18, glow: false),
            const SizedBox(width: 8),
            Text('ClassDesk', style: theme.textTheme.labelMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
          ],
        ),
      ]),
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Loading skeletons                                                           */
/* -------------------------------------------------------------------------- */

Color _skeletonBase(bool isDark) => isDark ? const Color(0xFF1A1D23) : const Color(0xFFE8EBF0);
Color _skeletonHighlight(bool isDark) => isDark ? const Color(0xFF262A32) : const Color(0xFFF6F7F9);

/// A solid placeholder block; place inside [SkeletonShimmer].
class SkeletonBlock extends StatelessWidget {
  const SkeletonBlock({super.key, this.width, required this.height, this.radius = 12});

  final double? width;
  final double height;
  final double radius;

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Container(
      width: width,
      height: height,
      decoration: BoxDecoration(color: _skeletonBase(isDark), borderRadius: BorderRadius.circular(radius)),
    );
  }
}

/// Theme-aware shimmer for skeleton layouts.
class SkeletonShimmer extends StatelessWidget {
  const SkeletonShimmer({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Shimmer(baseColor: _skeletonBase(isDark), highlightColor: _skeletonHighlight(isDark), child: child);
  }
}

/// Loading placeholder shaped like a role home: hero, KPI cards, chips and a short list.
class HomeSkeleton extends StatelessWidget {
  const HomeSkeleton({super.key, this.kpiRows = 1, this.listItems = 3});

  final int kpiRows;
  final int listItems;

  @override
  Widget build(BuildContext context) {
    return SkeletonShimmer(
      child: ListView(
        physics: const NeverScrollableScrollPhysics(),
        padding: const EdgeInsets.all(16),
        children: [
          const SkeletonBlock(height: 176, radius: 24),
          const SizedBox(height: 16),
          for (var r = 0; r < kpiRows; r++) ...[
            const Row(
              children: [
                Expanded(child: SkeletonBlock(height: 122, radius: 20)),
                SizedBox(width: 12),
                Expanded(child: SkeletonBlock(height: 122, radius: 20)),
              ],
            ),
            const SizedBox(height: 12),
          ],
          const SizedBox(height: 2),
          const Row(
            children: [
              SkeletonBlock(width: 118, height: 34, radius: 12),
              SizedBox(width: 8),
              SkeletonBlock(width: 104, height: 34, radius: 12),
              SizedBox(width: 8),
              Expanded(child: SkeletonBlock(height: 34, radius: 12)),
            ],
          ),
          const SizedBox(height: 24),
          const SkeletonBlock(width: 150, height: 16, radius: 6),
          const SizedBox(height: 12),
          for (var i = 0; i < listItems; i++) ...[
            const SkeletonBlock(height: 76, radius: 20),
            const SizedBox(height: 10),
          ],
        ],
      ),
    );
  }
}

/// Loading placeholder for list screens: optional header block plus card rows.
class ListSkeleton extends StatelessWidget {
  const ListSkeleton({
    super.key,
    this.itemCount = 6,
    this.itemHeight = 76,
    this.header = false,
    this.padding = const EdgeInsets.all(16),
  });

  final int itemCount;
  final double itemHeight;
  final bool header;
  final EdgeInsetsGeometry padding;

  @override
  Widget build(BuildContext context) {
    return SkeletonShimmer(
      child: ListView(
        physics: const NeverScrollableScrollPhysics(),
        padding: padding,
        children: [
          if (header) ...[
            const SkeletonBlock(height: 150, radius: 24),
            const SizedBox(height: 18),
          ],
          for (var i = 0; i < itemCount; i++) ...[
            SkeletonBlock(height: itemHeight, radius: 20),
            const SizedBox(height: 10),
          ],
        ],
      ),
    );
  }
}
