import 'dart:math' as math;

import 'package:flutter/gestures.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';
import 'package:intl/intl.dart' show NumberFormat;

/// ClassDesk motion kit — calm, purposeful motion in plain Flutter (no extra packages).
///
/// Shared rules (same as the website):
///  * micro 100–160 ms (press) · UI 200–280 ms (tabs, toggles) · entrances 400–600 ms
///  * stagger 40–60 ms, capped at [Motion.staggerCap] items · counters ~900 ms
///  * ambient loops 18–26 s, only on hero surfaces · exits are faster than entrances
///  * everything settles on its exact final state
///  * "Remove animations" (reduced motion) shows the final state instantly.
///
/// Entrances wait until their tab is actually shown (works with `IndexedStack`,
/// [FadeIndexedStack] and `Visibility`), and an [EntranceScope] stops content that is built
/// later (scrolling, scrolling back) from replaying its entrance.
abstract final class Motion {
  static const Duration press = Duration(milliseconds: 110);
  static const Duration release = Duration(milliseconds: 180);
  static const Duration ui = Duration(milliseconds: 240);
  static const Duration entrance = Duration(milliseconds: 480);
  static const Duration exit = Duration(milliseconds: 160);
  static const Duration staggerStep = Duration(milliseconds: 50);
  static const int staggerCap = 8;
  static const Duration count = Duration(milliseconds: 900);
  static const Duration ambient = Duration(seconds: 22);

  static const Curve enter = Curves.easeOutCubic;
  static const Curve emphasized = Curves.easeOutQuart;
  static const Curve pop = Curves.easeOutBack;
  static const Curve leave = Curves.easeInCubic;

  /// True when the system asks apps to remove animations.
  static bool reduced(BuildContext context) => MediaQuery.maybeDisableAnimationsOf(context) ?? false;

  /// Delay for the [index]-th item of a staggered group, capped so long lists never wait.
  static Duration stagger(int index, {Duration base = Duration.zero, Duration step = staggerStep}) =>
      base + step * math.min(math.max(index, 0), staggerCap);

  /// Light tap feedback for primary actions (sign in, submit…). Use sparingly.
  static void primaryHaptic() => HapticFeedback.lightImpact();

  /// Selection feedback for tabs, toggles and choices.
  static void selectionHaptic() => HapticFeedback.selectionClick();
}

/* -------------------------------------------------------------------------- */
/* Entrance plumbing                                                           */
/* -------------------------------------------------------------------------- */

/// Groups the entrances of one screen or list. Only content that exists when the screen first
/// appears animates; anything built after [window] (lazy list items, items re-created after
/// scrolling back) appears instantly instead of replaying.
///
/// Put it inside the "data" branch of a screen so a reload (error → retry) animates again,
/// while pull-to-refresh (same element) stays calm.
class EntranceScope extends StatefulWidget {
  const EntranceScope({super.key, this.window = const Duration(milliseconds: 700), required this.child});

  final Duration window;
  final Widget child;

  static _EntranceScopeState? _of(BuildContext context) =>
      context.getInheritedWidgetOfExactType<_EntranceScopeMarker>()?.state;

  /// Whether a scope is present above [context].
  static bool existsAbove(BuildContext context) => _of(context) != null;

  @override
  State<EntranceScope> createState() => _EntranceScopeState();
}

class _EntranceScopeState extends State<EntranceScope> {
  Stopwatch? _clock;

  /// Starts the clock on first use; true while still inside the entrance window.
  bool claim() {
    final clock = _clock;
    if (clock == null) {
      _clock = Stopwatch()..start();
      return true;
    }
    return clock.elapsed <= widget.window;
  }

  @override
  Widget build(BuildContext context) => _EntranceScopeMarker(state: this, child: widget.child);
}

class _EntranceScopeMarker extends InheritedWidget {
  const _EntranceScopeMarker({required this.state, required super.child});

  final _EntranceScopeState state;

  @override
  bool updateShouldNotify(_EntranceScopeMarker oldWidget) => false;
}

/// Decides once whether an entrance animates. Waits until the widget's tab is visible, and jumps
/// to the final state when motion is reduced, the widget is disabled or the scope window passed.
mixin EntranceGateMixin<T extends StatefulWidget> on State<T> {
  bool _entranceResolved = false;

  bool get entranceResolved => _entranceResolved;

  /// Override to switch the entrance off (final state immediately).
  bool get entranceEnabled => true;

  /// Called exactly once. [animate] is false when the final state should show instantly.
  void onEntrance(bool animate);

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_entranceResolved) return;
    if (!entranceEnabled || Motion.reduced(context)) {
      _entranceResolved = true;
      onEntrance(false);
      return;
    }
    // Hidden tab (IndexedStack / Visibility): wait until it is shown.
    if (!Visibility.of(context)) return;
    _entranceResolved = true;
    onEntrance(EntranceScope._of(context)?.claim() ?? true);
  }
}

double _intervalStart(Duration delay, Duration total) =>
    total == Duration.zero ? 0.0 : delay.inMicroseconds / total.inMicroseconds;

/// Start time of the enclosing [FadeSlideIn], so nested entrances (rows inside a staggered block,
/// a count-up inside a card) begin relative to their parent instead of all at once.
class _EntranceDelay extends InheritedWidget {
  const _EntranceDelay({required this.delay, required super.child});

  final Duration delay;

  static Duration of(BuildContext context) =>
      context.getInheritedWidgetOfExactType<_EntranceDelay>()?.delay ?? Duration.zero;

  @override
  bool updateShouldNotify(_EntranceDelay oldWidget) => false;
}

/* -------------------------------------------------------------------------- */
/* FadeSlideIn + stagger                                                       */
/* -------------------------------------------------------------------------- */

/// Fades and rises its child into place once (opacity leads, motion settles).
class FadeSlideIn extends StatefulWidget {
  const FadeSlideIn({
    super.key,
    required this.child,
    this.delay = Duration.zero,
    this.duration = Motion.entrance,
    this.offset = const Offset(0, 14),
    this.beginScale = 1,
    this.curve = Motion.enter,
    this.enabled = true,
  });

  final Widget child;
  final Duration delay;
  final Duration duration;

  /// Starting offset in logical pixels.
  final Offset offset;

  /// Starting scale (1 = no scale).
  final double beginScale;
  final Curve curve;
  final bool enabled;

  @override
  State<FadeSlideIn> createState() => _FadeSlideInState();
}

class _FadeSlideInState extends State<FadeSlideIn> with SingleTickerProviderStateMixin, EntranceGateMixin<FadeSlideIn> {
  AnimationController? _controller;
  CurvedAnimation? _moveCurve;
  CurvedAnimation? _fadeCurve;
  Animation<double> _move = kAlwaysDismissedAnimation;
  Animation<double> _fade = kAlwaysDismissedAnimation;
  Duration _startsAt = Duration.zero;

  @override
  bool get entranceEnabled => widget.enabled;

  @override
  void onEntrance(bool animate) {
    if (!animate) {
      _move = kAlwaysCompleteAnimation;
      _fade = kAlwaysCompleteAnimation;
      return;
    }
    final delay = _EntranceDelay.of(context) + widget.delay;
    _startsAt = delay;
    final total = delay + widget.duration;
    final controller = _controller = AnimationController(vsync: this, duration: total);
    final start = _intervalStart(delay, total);
    _move = _moveCurve = CurvedAnimation(parent: controller, curve: Interval(start, 1, curve: widget.curve));
    _fade = _fadeCurve = CurvedAnimation(
      parent: controller,
      curve: Interval(start, start + (1 - start) * 0.62, curve: Curves.easeOut),
    );
    controller.forward();
  }

  @override
  void dispose() {
    _moveCurve?.dispose();
    _fadeCurve?.dispose();
    _controller?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return FadeTransition(
      opacity: _fade,
      child: AnimatedBuilder(
        animation: _move,
        child: _EntranceDelay(delay: _startsAt, child: widget.child),
        builder: (context, child) {
          final t = _move.value;
          final s = widget.beginScale + (1 - widget.beginScale) * t;
          final dx = widget.offset.dx * (1 - t);
          final dy = widget.offset.dy * (1 - t);
          // One stable Transform (identity when settled) keeps the child's state intact.
          return Transform(
            alignment: Alignment.center,
            transform: Matrix4(s, 0, 0, 0, 0, s, 0, 0, 0, 0, 1, 0, dx, dy, 0, 1),
            child: child,
          );
        },
      ),
    );
  }
}

/// Wraps blocks so they rise in one after another. Plain spacer `SizedBox`es are passed through
/// untouched and don't take a stagger slot. Delays are capped at [Motion.staggerCap].
List<Widget> staggered(
  Iterable<Widget> children, {
  Duration initialDelay = Duration.zero,
  Duration step = Motion.staggerStep,
  Offset offset = const Offset(0, 14),
  Duration duration = Motion.entrance,
}) {
  var slot = 0;
  return [
    for (final child in children)
      if (child is SizedBox && child.child == null)
        child
      else
        FadeSlideIn(
          delay: Motion.stagger(slot++, base: initialDelay, step: step),
          offset: offset,
          duration: duration,
          child: child,
        ),
  ];
}

/// Entrance for the [index]-th item of a lazily built list (`ListView.builder/separated`).
/// Items built while the list is still at its start (the first screenful) rise in with capped
/// delays; items built after the user scrolled — further down, or re-created when scrolling
/// back — appear instantly, so nothing replays.
class StaggerItem extends StatefulWidget {
  const StaggerItem({
    super.key,
    required this.index,
    required this.child,
    this.baseDelay = Duration.zero,
    this.offset = const Offset(0, 12),
  });

  final int index;
  final Widget child;
  final Duration baseDelay;
  final Offset offset;

  @override
  State<StaggerItem> createState() => _StaggerItemState();
}

class _StaggerItemState extends State<StaggerItem> {
  bool? _animate;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_animate != null) return;
    final position = Scrollable.maybeOf(context)?.position;
    var scrolled = false;
    if (position != null && position.hasPixels) {
      final start = position.hasContentDimensions ? position.minScrollExtent : 0.0;
      scrolled = position.pixels > start + 1;
    }
    _animate = !scrolled;
  }

  @override
  Widget build(BuildContext context) {
    return FadeSlideIn(
      enabled: _animate ?? true,
      delay: Motion.stagger(widget.index, base: widget.baseDelay),
      offset: widget.offset,
      child: widget.child,
    );
  }
}

/// Wraps a list item builder so the first screenful of items rises in one after another.
/// `itemBuilder: staggeredItems((context, i) { ... })`
///
/// The item is built inside its own [Builder], so `Theme.of` / `context.tr` used in the item
/// resolve against the item's element. That element rebuilds on a theme or language switch even
/// while its tab is hidden (lazily built sliver items otherwise kept the old colours/strings).
IndexedWidgetBuilder staggeredItems(IndexedWidgetBuilder builder) => (context, index) => StaggerItem(
      index: index,
      child: Builder(builder: (itemContext) => builder(itemContext, index)),
    );

/// Small "pop" (scale + fade) used for icons and badges. Runs once when it appears.
class PopIn extends StatefulWidget {
  const PopIn({
    super.key,
    required this.child,
    this.from = 0.82,
    this.delay = Duration.zero,
    this.duration = const Duration(milliseconds: 340),
    this.curve = Motion.pop,
  });

  final Widget child;
  final double from;
  final Duration delay;
  final Duration duration;
  final Curve curve;

  @override
  State<PopIn> createState() => _PopInState();
}

class _PopInState extends State<PopIn> with SingleTickerProviderStateMixin, EntranceGateMixin<PopIn> {
  late final AnimationController _controller = AnimationController(vsync: this);
  CurvedAnimation? _scaleCurve;
  CurvedAnimation? _fadeCurve;
  Animation<double> _scale = kAlwaysCompleteAnimation;
  Animation<double> _fade = kAlwaysCompleteAnimation;

  @override
  void onEntrance(bool animate) {
    if (!animate) return;
    final delay = _EntranceDelay.of(context) + widget.delay;
    final total = delay + widget.duration;
    _controller.duration = total;
    final start = _intervalStart(delay, total);
    _scale = _scaleCurve = CurvedAnimation(parent: _controller, curve: Interval(start, 1, curve: widget.curve));
    _fade = _fadeCurve = CurvedAnimation(
      parent: _controller,
      curve: Interval(start, start + (1 - start) * 0.5, curve: Curves.easeOut),
    );
    _controller.forward(from: 0);
  }

  @override
  void dispose() {
    _scaleCurve?.dispose();
    _fadeCurve?.dispose();
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return FadeTransition(
      opacity: _fade,
      child: AnimatedBuilder(
        animation: _scale,
        child: widget.child,
        builder: (context, child) => Transform.scale(
          scale: widget.from + (1 - widget.from) * _scale.value,
          child: child,
        ),
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Press feedback                                                              */
/* -------------------------------------------------------------------------- */

enum PressHaptic { none, selection, light }

/// Scales its child down slightly while pressed. Listens to raw pointers only, so the wrapped
/// InkWell / GestureDetector keeps working exactly as before. A drag (scroll) cancels the press.
class PressableScale extends StatefulWidget {
  const PressableScale({
    super.key,
    required this.child,
    this.enabled = true,
    this.scale = 0.97,
    this.haptic = PressHaptic.none,
  });

  final Widget child;
  final bool enabled;
  final double scale;

  /// Haptic fired when a press ends as a tap.
  final PressHaptic haptic;

  @override
  State<PressableScale> createState() => _PressableScaleState();
}

class _PressableScaleState extends State<PressableScale> with SingleTickerProviderStateMixin {
  late final AnimationController _controller =
      AnimationController(vsync: this, duration: Motion.press, reverseDuration: Motion.release);
  late final CurvedAnimation _curve =
      CurvedAnimation(parent: _controller, curve: Curves.easeOutCubic, reverseCurve: Curves.easeInBack);
  int? _pointer;
  Offset _downAt = Offset.zero;

  @override
  void dispose() {
    _curve.dispose();
    _controller.dispose();
    super.dispose();
  }

  void _down(PointerDownEvent e) {
    if (!widget.enabled || _pointer != null) return;
    _pointer = e.pointer;
    _downAt = e.position;
    if (!Motion.reduced(context)) _controller.forward();
  }

  void _move(PointerMoveEvent e) {
    if (e.pointer != _pointer) return;
    if ((e.position - _downAt).distance > kTouchSlop) _release(tap: false);
  }

  void _up(PointerUpEvent e) {
    if (e.pointer == _pointer) _release(tap: true);
  }

  void _cancel(PointerCancelEvent e) {
    if (e.pointer == _pointer) _release(tap: false);
  }

  void _release({required bool tap}) {
    _pointer = null;
    if (tap) {
      switch (widget.haptic) {
        case PressHaptic.selection:
          HapticFeedback.selectionClick();
        case PressHaptic.light:
          HapticFeedback.lightImpact();
        case PressHaptic.none:
          break;
      }
    }
    // Let a quick tap finish its press-in so the feedback is visible, then spring back.
    if (_controller.status == AnimationStatus.forward) {
      _controller.forward().whenCompleteOrCancel(() {
        if (mounted && _pointer == null) _controller.reverse();
      });
    } else {
      _controller.reverse();
    }
  }

  @override
  Widget build(BuildContext context) {
    return Listener(
      onPointerDown: _down,
      onPointerMove: _move,
      onPointerUp: _up,
      onPointerCancel: _cancel,
      child: AnimatedBuilder(
        animation: _curve,
        child: widget.child,
        builder: (context, child) => Transform.scale(
          scale: 1 - (1 - widget.scale) * _curve.value,
          child: child,
        ),
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Values: tween, count-up, progress                                           */
/* -------------------------------------------------------------------------- */

/// Animates a number from [from] to [value] when it first appears (900 ms by default) and from
/// the current value to the new one when [value] changes. Always ends exactly on [value].
class EntranceTween extends StatefulWidget {
  const EntranceTween({
    super.key,
    required this.value,
    required this.builder,
    this.from = 0,
    this.duration = Motion.count,
    this.delay = Duration.zero,
    this.curve = Motion.enter,
    this.enabled = true,
    this.child,
  });

  final double value;
  final double from;
  final ValueWidgetBuilder<double> builder;
  final Duration duration;
  final Duration delay;
  final Curve curve;
  final bool enabled;
  final Widget? child;

  @override
  State<EntranceTween> createState() => _EntranceTweenState();
}

class _EntranceTweenState extends State<EntranceTween>
    with SingleTickerProviderStateMixin, EntranceGateMixin<EntranceTween> {
  late final AnimationController _controller = AnimationController(vsync: this);
  late CurvedAnimation _curve = CurvedAnimation(parent: _controller, curve: widget.curve);
  late Tween<double> _tween = Tween<double>(begin: widget.from, end: widget.from);

  @override
  bool get entranceEnabled => widget.enabled;

  @override
  void onEntrance(bool animate) {
    if (animate) {
      _run(from: widget.from, delay: _EntranceDelay.of(context) + widget.delay);
    } else {
      _jump();
    }
  }

  void _jump() {
    _tween = Tween<double>(begin: widget.value, end: widget.value);
    _controller.value = 1;
  }

  void _run({required double from, Duration delay = Duration.zero}) {
    final total = delay + widget.duration;
    _controller.duration = total;
    _curve.dispose();
    _curve = CurvedAnimation(parent: _controller, curve: Interval(_intervalStart(delay, total), 1, curve: widget.curve));
    _tween = Tween<double>(begin: from, end: widget.value);
    _controller.forward(from: 0);
  }

  @override
  void didUpdateWidget(covariant EntranceTween oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.value == widget.value || !entranceResolved) return;
    if (!widget.enabled || Motion.reduced(context)) {
      _jump();
    } else {
      _run(from: _tween.transform(_curve.value));
    }
  }

  @override
  void dispose() {
    _curve.dispose();
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: _controller,
      child: widget.child,
      builder: (context, child) => widget.builder(context, _tween.transform(_curve.value), child),
    );
  }
}

/// Number found inside a display string such as "₹1,25,000", "86.5%" or "12".
class _ParsedNumber {
  _ParsedNumber(this.prefix, this.value, this.suffix, this.decimals, this.grouping);

  final String prefix;
  final double value;
  final String suffix;
  final int decimals;

  /// 0 = none, 1 = Indian (1,25,000), 2 = western (125,000).
  final int grouping;

  static final RegExp _number = RegExp(r'\d[\d,]*(?:\.\d+)?');

  static _ParsedNumber? tryParse(String text) {
    final m = _number.firstMatch(text);
    if (m == null) return null;
    final raw = m.group(0)!;
    final value = double.tryParse(raw.replaceAll(',', ''));
    if (value == null) return null;
    final dot = raw.indexOf('.');
    final decimals = dot < 0 ? 0 : raw.length - dot - 1;
    final intPart = dot < 0 ? raw : raw.substring(0, dot);
    var grouping = 0;
    if (intPart.contains(',')) {
      final groups = intPart.split(',');
      grouping = groups.skip(1).take(groups.length - 2).any((g) => g.length == 2) ? 1 : (groups.length > 2 ? 2 : 1);
    }
    return _ParsedNumber(text.substring(0, m.start), value, text.substring(m.end), decimals, grouping);
  }

  String format(double v) {
    final pattern = StringBuffer(grouping == 1 ? '#,##,##0' : (grouping == 2 ? '#,##0' : '0'));
    if (decimals > 0) pattern.write('.${'0' * decimals}');
    final body = NumberFormat(pattern.toString(), grouping == 1 ? 'en_IN' : 'en_US').format(v);
    return '$prefix$body$suffix';
  }
}

/// Counts the number inside [text] up from zero (₹, %, Indian grouping and decimals are kept)
/// and always finishes on the exact original [text]. Text without a number shows as-is.
class CountUpText extends StatelessWidget {
  const CountUpText(
    this.text, {
    super.key,
    this.style,
    this.maxLines,
    this.overflow,
    this.textAlign,
    this.duration = Motion.count,
    this.delay = Duration.zero,
    this.enabled = true,
  });

  final String text;
  final TextStyle? style;
  final int? maxLines;
  final TextOverflow? overflow;
  final TextAlign? textAlign;
  final Duration duration;
  final Duration delay;
  final bool enabled;

  @override
  Widget build(BuildContext context) {
    final parsed = enabled ? _ParsedNumber.tryParse(text) : null;
    if (parsed == null) {
      return Text(text, style: style, maxLines: maxLines, overflow: overflow, textAlign: textAlign);
    }
    return Semantics(
      label: text,
      child: ExcludeSemantics(
        child: EntranceTween(
          value: parsed.value,
          duration: duration,
          delay: delay,
          curve: Motion.emphasized,
          builder: (context, v, _) => Text(
            v == parsed.value ? text : parsed.format(v),
            style: style,
            maxLines: maxLines,
            overflow: overflow,
            textAlign: textAlign,
          ),
        ),
      ),
    );
  }
}

/// Count-up for a raw number with a custom [format] (defaults to Indian grouping).
class AnimatedCount extends StatelessWidget {
  const AnimatedCount({
    super.key,
    required this.value,
    this.format,
    this.style,
    this.duration = Motion.count,
    this.delay = Duration.zero,
    this.maxLines,
    this.overflow,
  });

  final num value;
  final String Function(num value)? format;
  final TextStyle? style;
  final Duration duration;
  final Duration delay;
  final int? maxLines;
  final TextOverflow? overflow;

  static final NumberFormat _indian = NumberFormat('#,##,##0', 'en_IN');

  @override
  Widget build(BuildContext context) {
    final fmt = format ?? (num v) => _indian.format(v.round());
    final target = value.toDouble();
    return Semantics(
      label: fmt(value),
      child: ExcludeSemantics(
        child: EntranceTween(
          value: target,
          duration: duration,
          delay: delay,
          curve: Motion.emphasized,
          builder: (context, v, _) => Text(
            v == target ? fmt(value) : fmt(value is int ? v.round() : v),
            style: style,
            maxLines: maxLines,
            overflow: overflow,
          ),
        ),
      ),
    );
  }
}

/// Rounded progress bar that fills from empty on first show and glides between values.
class AnimatedProgressBar extends StatelessWidget {
  const AnimatedProgressBar({
    super.key,
    required this.value,
    required this.color,
    required this.trackColor,
    this.height = 6,
    this.duration = Motion.count,
    this.delay = Duration.zero,
    this.gradient,
  });

  /// 0–1.
  final double value;
  final Color color;
  final Color trackColor;
  final double height;
  final Duration duration;
  final Duration delay;

  /// Optional fill gradient (overrides [color]).
  final Gradient? gradient;

  @override
  Widget build(BuildContext context) {
    final radius = BorderRadius.circular(height);
    return ClipRRect(
      borderRadius: radius,
      child: SizedBox(
        height: height,
        child: DecoratedBox(
          decoration: BoxDecoration(color: trackColor),
          child: EntranceTween(
            value: value.clamp(0.0, 1.0).toDouble(),
            duration: duration,
            delay: delay,
            curve: Motion.emphasized,
            builder: (context, v, _) => Align(
              alignment: AlignmentDirectional.centerStart,
              child: FractionallySizedBox(
                widthFactor: v.clamp(0.0, 1.0),
                heightFactor: 1,
                child: DecoratedBox(
                  decoration: BoxDecoration(color: gradient == null ? color : null, gradient: gradient, borderRadius: radius),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/* -------------------------------------------------------------------------- */
/* Live & loading                                                              */
/* -------------------------------------------------------------------------- */

/// "Live now" dot with a soft expanding ring. Static when motion is reduced.
class PulseDot extends StatefulWidget {
  const PulseDot({super.key, required this.color, this.size = 8, this.enabled = true});

  final Color color;
  final double size;
  final bool enabled;

  @override
  State<PulseDot> createState() => _PulseDotState();
}

class _PulseDotState extends State<PulseDot> with SingleTickerProviderStateMixin {
  late final AnimationController _controller =
      AnimationController(vsync: this, duration: const Duration(milliseconds: 1800));

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _sync();
  }

  @override
  void didUpdateWidget(covariant PulseDot oldWidget) {
    super.didUpdateWidget(oldWidget);
    _sync();
  }

  void _sync() {
    final run = widget.enabled && !Motion.reduced(context);
    if (run && !_controller.isAnimating) {
      _controller.repeat();
    } else if (!run && _controller.isAnimating) {
      _controller
        ..stop()
        ..value = 0;
    }
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return SizedBox.square(
      dimension: widget.size,
      child: CustomPaint(painter: _PulsePainter(_controller, widget.color, widget.enabled)),
    );
  }
}

class _PulsePainter extends CustomPainter {
  _PulsePainter(this.animation, this.color, this.ring) : super(repaint: animation);

  final Animation<double> animation;
  final Color color;
  final bool ring;

  @override
  void paint(Canvas canvas, Size size) {
    final center = size.center(Offset.zero);
    final r = size.shortestSide / 2;
    final t = animation.value;
    if (ring && t > 0) {
      final eased = Curves.easeOutCubic.transform(t);
      canvas.drawCircle(
        center,
        r * (1 + 1.5 * eased),
        Paint()..color = color.withValues(alpha: 0.4 * (1 - eased)),
      );
    }
    canvas.drawCircle(center, r, Paint()..color = color);
  }

  @override
  bool shouldRepaint(covariant _PulsePainter oldDelegate) =>
      oldDelegate.color != color || oldDelegate.ring != ring || oldDelegate.animation != animation;
}

/// Sweeps a soft highlight across its (solid) child — for skeleton placeholders.
/// With reduced motion the child shows as-is.
class Shimmer extends StatefulWidget {
  const Shimmer({
    super.key,
    required this.child,
    required this.baseColor,
    required this.highlightColor,
    this.period = const Duration(milliseconds: 1500),
  });

  final Widget child;
  final Color baseColor;
  final Color highlightColor;
  final Duration period;

  @override
  State<Shimmer> createState() => _ShimmerState();
}

class _ShimmerState extends State<Shimmer> with SingleTickerProviderStateMixin {
  late final AnimationController _controller = AnimationController(vsync: this, duration: widget.period);
  bool _reduced = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _reduced = Motion.reduced(context);
    if (_reduced) {
      _controller.stop();
    } else if (!_controller.isAnimating) {
      _controller.repeat();
    }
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
        final t = _reduced ? -1.0 : _controller.value;
        return ShaderMask(
          blendMode: BlendMode.srcATop,
          shaderCallback: (rect) => LinearGradient(
            begin: Alignment.centerLeft,
            end: Alignment.centerRight,
            colors: [widget.baseColor, widget.highlightColor, widget.baseColor],
            stops: const [0.35, 0.5, 0.65],
            transform: _SlideGradient(t),
          ).createShader(rect),
          child: child,
        );
      },
    );
  }
}

class _SlideGradient extends GradientTransform {
  const _SlideGradient(this.t);

  final double t;

  @override
  Matrix4? transform(Rect bounds, {TextDirection? textDirection}) =>
      Matrix4.translationValues(bounds.width * (t * 2.2 - 1.1), 0, 0);
}

/* -------------------------------------------------------------------------- */
/* Switchers & shakes                                                          */
/* -------------------------------------------------------------------------- */

/// Keeps every tab alive (like `IndexedStack`) and fades through on change: the old tab fades out
/// quickly, the new one fades in with a slight rise. Hidden tabs keep their state; their tickers
/// pause while hidden. Children report hidden via `Visibility.of`, so entrances wait for the tab.
class FadeIndexedStack extends StatefulWidget {
  const FadeIndexedStack({
    super.key,
    required this.index,
    required this.children,
    this.duration = const Duration(milliseconds: 280),
  });

  final int index;
  final List<Widget> children;
  final Duration duration;

  @override
  State<FadeIndexedStack> createState() => _FadeIndexedStackState();
}

class _FadeIndexedStackState extends State<FadeIndexedStack> with SingleTickerProviderStateMixin {
  late final AnimationController _controller = AnimationController(vsync: this, duration: widget.duration, value: 1);
  late final CurvedAnimation _in =
      CurvedAnimation(parent: _controller, curve: const Interval(0.22, 1, curve: Curves.easeOutCubic));
  late final CurvedAnimation _outCurve =
      CurvedAnimation(parent: _controller, curve: const Interval(0, 0.42, curve: Curves.easeInCubic));
  late final Animation<double> _out = ReverseAnimation(_outCurve);
  int? _outgoing;
  int _transition = 0;

  @override
  void didUpdateWidget(covariant FadeIndexedStack oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.index == widget.index) return;
    final token = ++_transition;
    if (Motion.reduced(context)) {
      _outgoing = null;
      _controller.value = 1;
      return;
    }
    _outgoing = oldWidget.index;
    _controller.forward(from: 0).whenCompleteOrCancel(() {
      if (mounted && token == _transition) setState(() => _outgoing = null);
    });
  }

  @override
  void dispose() {
    _in.dispose();
    _outCurve.dispose();
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Stack(
      children: [
        for (var i = 0; i < widget.children.length; i++) _layer(i),
      ],
    );
  }

  Widget _layer(int i) {
    final current = i == widget.index;
    final outgoing = !current && i == _outgoing;
    return Visibility(
      // A keyed tab keeps its state when tabs before it come or go.
      key: widget.children[i].key,
      visible: current || outgoing,
      maintainState: true,
      child: IgnorePointer(
        ignoring: !current,
        child: FadeTransition(
          opacity: current ? _in : (outgoing ? _out : kAlwaysCompleteAnimation),
          child: AnimatedBuilder(
            animation: current ? _in : kAlwaysCompleteAnimation,
            child: widget.children[i],
            builder: (context, child) {
              final t = current ? _in.value : 1.0;
              final s = 0.985 + 0.015 * t;
              return Transform(
                alignment: Alignment.topCenter,
                transform: Matrix4(s, 0, 0, 0, 0, s, 0, 0, 0, 0, 1, 0, 0, 8 * (1 - t), 0, 1),
                child: child,
              );
            },
          ),
        ),
      ),
    );
  }
}

/// Cross-fades small pieces of UI (titles, labels, icons) with a slight vertical drift.
/// Give each distinct child its own key, e.g. `Text(title, key: ValueKey(title))`.
class SoftSwitcher extends StatelessWidget {
  const SoftSwitcher({
    super.key,
    required this.child,
    this.duration = Motion.ui,
    this.alignment = AlignmentDirectional.centerStart,
    this.drift = 0.18,
  });

  final Widget child;
  final Duration duration;
  final AlignmentGeometry alignment;

  /// Vertical drift as a fraction of the child's height.
  final double drift;

  @override
  Widget build(BuildContext context) {
    final reduced = Motion.reduced(context);
    return AnimatedSwitcher(
      duration: reduced ? Duration.zero : duration,
      reverseDuration: reduced ? Duration.zero : Motion.exit,
      switchInCurve: Motion.enter,
      switchOutCurve: Motion.leave,
      layoutBuilder: (current, previous) => Stack(
        alignment: alignment,
        children: [...previous, if (current != null) current],
      ),
      transitionBuilder: (child, animation) => FadeTransition(
        opacity: animation,
        child: SlideTransition(
          position: Tween<Offset>(begin: Offset(0, drift), end: Offset.zero).animate(animation),
          child: child,
        ),
      ),
      child: child,
    );
  }
}

/// Replays a short slide + fade each time [trigger] changes, keeping the same child elements
/// (fields keep focus/state). With an increasing int trigger it slides in from the right,
/// with a decreasing one from the left — e.g. moving between questions.
class ReplayEntrance extends StatefulWidget {
  const ReplayEntrance({
    super.key,
    required this.trigger,
    required this.child,
    this.distance = 18,
    this.duration = const Duration(milliseconds: 300),
    this.beginOpacity = 0.0,
  });

  final int trigger;
  final Widget child;
  final double distance;
  final Duration duration;
  final double beginOpacity;

  @override
  State<ReplayEntrance> createState() => _ReplayEntranceState();
}

class _ReplayEntranceState extends State<ReplayEntrance> with SingleTickerProviderStateMixin {
  late final AnimationController _controller = AnimationController(vsync: this, duration: widget.duration, value: 1);
  late final CurvedAnimation _curve = CurvedAnimation(parent: _controller, curve: Motion.enter);
  double _direction = 1;

  @override
  void didUpdateWidget(covariant ReplayEntrance oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.trigger == widget.trigger) return;
    _direction = widget.trigger > oldWidget.trigger ? 1 : -1;
    if (Motion.reduced(context)) {
      _controller.value = 1;
    } else {
      _controller.forward(from: 0);
    }
  }

  @override
  void dispose() {
    _curve.dispose();
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: _curve,
      child: widget.child,
      builder: (context, child) {
        final t = _curve.value;
        return Opacity(
          opacity: (widget.beginOpacity + (1 - widget.beginOpacity) * t).clamp(0.0, 1.0),
          child: Transform.translate(offset: Offset(widget.distance * _direction * (1 - t), 0), child: child),
        );
      },
    );
  }
}

/// Shakes its child horizontally (damped) each time [trigger] changes — e.g. a wrong password.
class Shake extends StatefulWidget {
  const Shake({
    super.key,
    required this.trigger,
    required this.child,
    this.distance = 9,
    this.duration = const Duration(milliseconds: 460),
  });

  final int trigger;
  final Widget child;
  final double distance;
  final Duration duration;

  @override
  State<Shake> createState() => _ShakeState();
}

class _ShakeState extends State<Shake> with SingleTickerProviderStateMixin {
  late final AnimationController _controller = AnimationController(vsync: this, duration: widget.duration);

  @override
  void didUpdateWidget(covariant Shake oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.trigger != widget.trigger && !Motion.reduced(context)) {
      _controller.forward(from: 0);
    }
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
        final dx = t == 0 || t == 1 ? 0.0 : math.sin(t * math.pi * 5) * widget.distance * (1 - t);
        return Transform.translate(offset: Offset(dx, 0), child: child);
      },
    );
  }
}
