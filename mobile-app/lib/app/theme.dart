import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:google_fonts/google_fonts.dart';

/// ClassDesk design tokens — identical hex values to the Admin Web
/// (`admin-web/src/index.css`), so both clients share one brand.
class ClassDeskColors {
  ClassDeskColors._();

  // Royal Iris — primary brand scale
  static const Color brand50 = Color(0xFFF1F4FD);
  static const Color brand100 = Color(0xFFE4EAFC);
  static const Color brand200 = Color(0xFFCDD7FA);
  static const Color brand300 = Color(0xFFAABBF7);
  static const Color brand400 = Color(0xFF7E95F5);
  static const Color brand500 = Color(0xFF5A70F5);
  static const Color brand600 = Color(0xFF4453E2);
  static const Color brand700 = Color(0xFF3843C4);
  static const Color brand800 = Color(0xFF2F379A);
  static const Color brand900 = Color(0xFF272E73);
  static const Color brand950 = Color(0xFF181B45);

  // Ink — low-chroma neutral scale
  static const Color ink50 = Color(0xFFF9FAFB);
  static const Color ink100 = Color(0xFFF3F4F7);
  static const Color ink200 = Color(0xFFE4E7EB);
  static const Color ink300 = Color(0xFFD0D4DC);
  static const Color ink400 = Color(0xFF9BA1AC);
  static const Color ink500 = Color(0xFF6C737F);
  static const Color ink600 = Color(0xFF4E5460);
  static const Color ink700 = Color(0xFF3B404B);
  static const Color ink800 = Color(0xFF242931);
  static const Color ink900 = Color(0xFF14181F);
  static const Color ink950 = Color(0xFF080A0F);

  // Semantic accents (names kept stable for existing screens)
  static const Color indigo = brand600;
  static const Color indigoLight = brand500;
  static const Color violet = Color(0xFF694EDB);
  static const Color violetLight = Color(0xFF998FFB);
  static const Color cyan = Color(0xFF0891B2);
  static const Color emerald = Color(0xFF0E9F6E);
  static const Color amber = Color(0xFFD97706);
  static const Color rose = Color(0xFFE11D48);

  // Light surfaces
  static const Color lightCanvas = Color(0xFFF6F7F9);
  static const Color lightSurface = Color(0xFFFFFFFF);
  static const Color lightSurfaceAlt = Color(0xFFF9FAFB);
  static const Color lightBorder = Color(0xFFE6E8EC);
  static const Color lightBorderStrong = ink300;
  static const Color lightText = ink900;
  static const Color lightMuted = ink500;

  // Dark surfaces
  static const Color darkCanvas = Color(0xFF0B0D11);
  static const Color darkSurface = Color(0xFF14161B);
  static const Color darkSurfaceAlt = Color(0xFF1B1E24);
  static const Color darkBorder = Color(0xFF24272D);
  static const Color darkBorderStrong = Color(0xFF33363E);
  static const Color darkText = ink100;
  static const Color darkMuted = ink400;

  static const LinearGradient brandGradient = LinearGradient(
    begin: Alignment.topLeft,
    end: Alignment.bottomRight,
    colors: [brand400, brand600, brand800],
    stops: [0, 0.55, 1],
  );

  static const LinearGradient heroDarkGradient = LinearGradient(
    begin: Alignment.topLeft,
    end: Alignment.bottomRight,
    colors: [Color(0xFF14183A), Color(0xFF1D2257), Color(0xFF272E73)],
    stops: [0, 0.55, 1],
  );

  /// Ink backdrop used behind the login hero (matches web `.cd-auth-mesh`).
  static const LinearGradient authInkGradient = LinearGradient(
    begin: Alignment.topLeft,
    end: Alignment.bottomRight,
    colors: [Color(0xFF0B0E1C), Color(0xFF111633), Color(0xFF0B0D18)],
    stops: [0, 0.5, 1],
  );
}

/// Layered soft shadows for the "calm premium" depth. Dark mode leans on borders and keeps
/// shadows very low so surfaces never look muddy.
class ClassDeskShadows {
  ClassDeskShadows._();

  /// Resting cards and tiles.
  static List<BoxShadow> soft(bool isDark) => isDark
      ? const [BoxShadow(color: Color(0x3D000000), blurRadius: 14, offset: Offset(0, 6), spreadRadius: -6)]
      : const [
          BoxShadow(color: Color(0x0A101828), blurRadius: 2, offset: Offset(0, 1)),
          BoxShadow(color: Color(0x10101828), blurRadius: 20, offset: Offset(0, 8), spreadRadius: -8),
        ];

  /// Raised surfaces (hero cards, highlighted rows).
  static List<BoxShadow> raised(bool isDark) => isDark
      ? const [BoxShadow(color: Color(0x59000000), blurRadius: 24, offset: Offset(0, 12), spreadRadius: -10)]
      : const [
          BoxShadow(color: Color(0x0D101828), blurRadius: 3, offset: Offset(0, 1)),
          BoxShadow(color: Color(0x1A101828), blurRadius: 32, offset: Offset(0, 16), spreadRadius: -12),
        ];

  /// Coloured glow under an accent element (selected pill, primary chip).
  static List<BoxShadow> glow(Color color, {double strength = 1}) => [
        BoxShadow(
          color: color.withValues(alpha: 0.34 * strength),
          blurRadius: 18,
          offset: const Offset(0, 8),
          spreadRadius: -8,
        ),
      ];
}

/// Shared font helpers so custom widgets match the theme typography.
class ClassDeskType {
  ClassDeskType._();

  static TextStyle display({double size = 20, FontWeight weight = FontWeight.w800, Color? color, double? letterSpacing, double? height}) =>
      GoogleFonts.manrope(
        fontSize: size,
        fontWeight: weight,
        color: color,
        letterSpacing: letterSpacing ?? -size * 0.025,
        height: height,
        fontFeatures: const [FontFeature.tabularFigures()],
      );

  static TextStyle serif({double size = 28, Color? color, FontStyle style = FontStyle.italic}) =>
      GoogleFonts.instrumentSerif(fontSize: size, color: color, fontStyle: style, height: 1.05);
}

class ClassDeskTheme {
  ClassDeskTheme._();

  static ThemeData light() => _build(Brightness.light);
  static ThemeData dark() => _build(Brightness.dark);

  static TextTheme _textTheme(Color text, Color muted) {
    final devanagari = GoogleFonts.notoSansDevanagari().fontFamily;

    TextStyle display(double size, FontWeight weight, double spacing, double height) =>
        GoogleFonts.manrope(fontSize: size, fontWeight: weight, letterSpacing: spacing, height: height, color: text);
    TextStyle body(double size, FontWeight weight, {Color? color, double height = 1.45, double spacing = 0}) =>
        GoogleFonts.inter(fontSize: size, fontWeight: weight, color: color ?? text, height: height, letterSpacing: spacing);

    return TextTheme(
      displayLarge: display(44, FontWeight.w800, -1.4, 1.08),
      displayMedium: display(36, FontWeight.w800, -1.1, 1.1),
      displaySmall: display(30, FontWeight.w800, -0.9, 1.15),
      headlineLarge: display(28, FontWeight.w800, -0.8, 1.15),
      headlineMedium: display(24, FontWeight.w800, -0.6, 1.2),
      headlineSmall: display(20, FontWeight.w700, -0.4, 1.25),
      titleLarge: display(18, FontWeight.w700, -0.3, 1.3),
      titleMedium: display(15.5, FontWeight.w700, -0.15, 1.3),
      titleSmall: body(14, FontWeight.w600, height: 1.35),
      bodyLarge: body(15.5, FontWeight.w400, height: 1.5),
      bodyMedium: body(14, FontWeight.w400),
      bodySmall: body(12.5, FontWeight.w400, color: muted, height: 1.4),
      labelLarge: body(14, FontWeight.w600, spacing: -0.1, height: 1.3),
      labelMedium: body(12.5, FontWeight.w600, height: 1.3),
      labelSmall: body(11, FontWeight.w600, spacing: 0.3, height: 1.3),
    ).apply(fontFamilyFallback: devanagari == null ? null : [devanagari]);
  }

  static ThemeData _build(Brightness brightness) {
    final isDark = brightness == Brightness.dark;
    final canvas = isDark ? ClassDeskColors.darkCanvas : ClassDeskColors.lightCanvas;
    final surface = isDark ? ClassDeskColors.darkSurface : ClassDeskColors.lightSurface;
    final surfaceAlt = isDark ? ClassDeskColors.darkSurfaceAlt : ClassDeskColors.lightSurfaceAlt;
    final border = isDark ? ClassDeskColors.darkBorder : ClassDeskColors.lightBorder;
    final borderStrong = isDark ? ClassDeskColors.darkBorderStrong : ClassDeskColors.lightBorderStrong;
    final text = isDark ? ClassDeskColors.darkText : ClassDeskColors.lightText;
    final muted = isDark ? ClassDeskColors.darkMuted : ClassDeskColors.lightMuted;
    final primary = isDark ? ClassDeskColors.brand500 : ClassDeskColors.brand600;
    final primaryContainer = isDark ? const Color(0xFF1E2458) : ClassDeskColors.brand100;
    final onPrimaryContainer = isDark ? ClassDeskColors.brand200 : ClassDeskColors.brand800;

    final scheme = ColorScheme(
      brightness: brightness,
      primary: primary,
      onPrimary: Colors.white,
      primaryContainer: primaryContainer,
      onPrimaryContainer: onPrimaryContainer,
      secondary: isDark ? ClassDeskColors.violetLight : ClassDeskColors.violet,
      onSecondary: Colors.white,
      secondaryContainer: isDark ? const Color(0xFF282053) : const Color(0xFFEBEAFD),
      onSecondaryContainer: isDark ? const Color(0xFFD9D7FB) : const Color(0xFF483298),
      tertiary: ClassDeskColors.emerald,
      onTertiary: Colors.white,
      error: ClassDeskColors.rose,
      onError: Colors.white,
      errorContainer: isDark ? const Color(0xFF3A1520) : const Color(0xFFFFE4E8),
      onErrorContainer: isDark ? const Color(0xFFFFB3C1) : const Color(0xFF9F1239),
      surface: surface,
      onSurface: text,
      onSurfaceVariant: muted,
      surfaceContainerLowest: isDark ? ClassDeskColors.darkCanvas : Colors.white,
      surfaceContainerLow: isDark ? const Color(0xFF111318) : ClassDeskColors.lightSurfaceAlt,
      surfaceContainer: isDark ? ClassDeskColors.darkSurface : ClassDeskColors.ink100,
      surfaceContainerHigh: isDark ? ClassDeskColors.darkSurfaceAlt : const Color(0xFFEEF0F3),
      surfaceContainerHighest: isDark ? const Color(0xFF22252C) : ClassDeskColors.ink200,
      outline: borderStrong,
      outlineVariant: border,
      shadow: Colors.black,
      scrim: Colors.black,
      inverseSurface: isDark ? ClassDeskColors.ink100 : ClassDeskColors.ink900,
      onInverseSurface: isDark ? ClassDeskColors.ink900 : ClassDeskColors.ink100,
      inversePrimary: isDark ? ClassDeskColors.brand600 : ClassDeskColors.brand300,
      surfaceTint: Colors.transparent,
    );

    final textTheme = _textTheme(text, muted);
    final radius14 = BorderRadius.circular(14);

    OutlineInputBorder outline(Color c, [double w = 1]) =>
        OutlineInputBorder(borderRadius: radius14, borderSide: BorderSide(color: c, width: w));

    return ThemeData(
      useMaterial3: true,
      brightness: brightness,
      colorScheme: scheme,
      scaffoldBackgroundColor: canvas,
      canvasColor: canvas,
      textTheme: textTheme,
      dividerColor: border,
      // iOS/macOS are left out on purpose: Flutter falls back to the native
      // Cupertino transition (with swipe-back) for platforms not listed here.
      pageTransitionsTheme: const PageTransitionsTheme(
        builders: {
          TargetPlatform.android: FadeForwardsPageTransitionsBuilder(),
        },
      ),
      appBarTheme: AppBarTheme(
        backgroundColor: canvas,
        foregroundColor: text,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        // Soft shadow fades in once content scrolls under the bar.
        scrolledUnderElevation: 3,
        shadowColor: isDark ? Colors.black : const Color(0x24101828),
        centerTitle: false,
        titleTextStyle: GoogleFonts.manrope(fontSize: 20, fontWeight: FontWeight.w800, letterSpacing: -0.5, color: text),
        iconTheme: IconThemeData(color: text, size: 22),
        actionsIconTheme: IconThemeData(color: text, size: 22),
        systemOverlayStyle: (isDark ? SystemUiOverlayStyle.light : SystemUiOverlayStyle.dark).copyWith(
          statusBarColor: Colors.transparent,
          systemNavigationBarColor: surface,
          systemNavigationBarIconBrightness: isDark ? Brightness.light : Brightness.dark,
        ),
      ),
      cardTheme: CardThemeData(
        color: surface,
        surfaceTintColor: Colors.transparent,
        elevation: isDark ? 0 : 1,
        shadowColor: isDark ? Colors.transparent : const Color(0x1A101828),
        margin: EdgeInsets.zero,
        clipBehavior: Clip.antiAlias,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(20),
          side: BorderSide(color: border),
        ),
      ),
      listTileTheme: ListTileThemeData(
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 2),
        iconColor: muted,
        textColor: text,
        selectedColor: primary,
        titleTextStyle: GoogleFonts.inter(fontSize: 14.5, fontWeight: FontWeight.w600, color: text, height: 1.35),
        subtitleTextStyle: GoogleFonts.inter(fontSize: 12.5, color: muted, height: 1.35),
        leadingAndTrailingTextStyle: GoogleFonts.inter(fontSize: 12.5, color: muted, fontWeight: FontWeight.w500),
        minLeadingWidth: 24,
        horizontalTitleGap: 14,
        minVerticalPadding: 10,
      ),
      dividerTheme: DividerThemeData(color: border, thickness: 1, space: 1),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: surfaceAlt,
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 16),
        border: outline(border),
        enabledBorder: outline(border),
        disabledBorder: outline(border.withValues(alpha: 0.6)),
        focusedBorder: outline(primary, 1.6),
        errorBorder: outline(ClassDeskColors.rose.withValues(alpha: 0.8)),
        focusedErrorBorder: outline(ClassDeskColors.rose, 1.6),
        labelStyle: GoogleFonts.inter(color: muted, fontSize: 14, fontWeight: FontWeight.w500),
        floatingLabelStyle: WidgetStateTextStyle.resolveWith((states) => GoogleFonts.inter(
              fontWeight: FontWeight.w600,
              color: states.contains(WidgetState.error)
                  ? ClassDeskColors.rose
                  : states.contains(WidgetState.focused)
                      ? primary
                      : muted,
            )),
        hintStyle: GoogleFonts.inter(color: muted.withValues(alpha: 0.75), fontSize: 14),
        helperStyle: GoogleFonts.inter(color: muted, fontSize: 12),
        errorStyle: GoogleFonts.inter(color: ClassDeskColors.rose, fontSize: 12, fontWeight: FontWeight.w500),
        prefixIconColor: WidgetStateColor.resolveWith((states) => states.contains(WidgetState.focused) ? primary : muted),
        suffixIconColor: muted,
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          minimumSize: const Size.fromHeight(52),
          padding: const EdgeInsets.symmetric(horizontal: 20),
          backgroundColor: primary,
          foregroundColor: Colors.white,
          disabledBackgroundColor: primary.withValues(alpha: 0.38),
          disabledForegroundColor: Colors.white.withValues(alpha: 0.85),
          elevation: 0,
          shape: RoundedRectangleBorder(borderRadius: radius14),
          textStyle: GoogleFonts.manrope(fontSize: 15, fontWeight: FontWeight.w700, letterSpacing: -0.1),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          minimumSize: const Size.fromHeight(50),
          padding: const EdgeInsets.symmetric(horizontal: 18),
          foregroundColor: text,
          backgroundColor: surface,
          side: BorderSide(color: borderStrong),
          shape: RoundedRectangleBorder(borderRadius: radius14),
          textStyle: GoogleFonts.manrope(fontSize: 14.5, fontWeight: FontWeight.w700, letterSpacing: -0.1),
        ),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(
          foregroundColor: primary,
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(10)),
          textStyle: GoogleFonts.inter(fontSize: 14, fontWeight: FontWeight.w600),
        ),
      ),
      floatingActionButtonTheme: FloatingActionButtonThemeData(
        backgroundColor: primary,
        foregroundColor: Colors.white,
        elevation: 2,
        focusElevation: 3,
        hoverElevation: 3,
        highlightElevation: 2,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
        extendedTextStyle: GoogleFonts.manrope(fontSize: 14.5, fontWeight: FontWeight.w700),
      ),
      chipTheme: ChipThemeData(
        backgroundColor: surface,
        selectedColor: primaryContainer,
        disabledColor: surfaceAlt,
        checkmarkColor: onPrimaryContainer,
        side: BorderSide(color: border),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
        labelStyle: GoogleFonts.inter(fontSize: 13, fontWeight: FontWeight.w600, color: text),
        secondaryLabelStyle: GoogleFonts.inter(fontSize: 13, fontWeight: FontWeight.w600, color: onPrimaryContainer),
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
        iconTheme: IconThemeData(color: primary, size: 17),
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        pressElevation: 0,
      ),
      segmentedButtonTheme: SegmentedButtonThemeData(
        style: ButtonStyle(
          shape: WidgetStatePropertyAll(RoundedRectangleBorder(borderRadius: BorderRadius.circular(12))),
          side: WidgetStatePropertyAll(BorderSide(color: border)),
          backgroundColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? primaryContainer : surface),
          foregroundColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? onPrimaryContainer : muted),
          iconColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? onPrimaryContainer : muted),
          textStyle: WidgetStatePropertyAll(GoogleFonts.inter(fontSize: 13, fontWeight: FontWeight.w600)),
        ),
      ),
      navigationBarTheme: NavigationBarThemeData(
        height: 72,
        backgroundColor: surface,
        surfaceTintColor: Colors.transparent,
        shadowColor: Colors.transparent,
        elevation: 0,
        indicatorColor: primary.withValues(alpha: isDark ? 0.22 : 0.11),
        indicatorShape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
        labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
        labelTextStyle: WidgetStateProperty.resolveWith((states) {
          final selected = states.contains(WidgetState.selected);
          return GoogleFonts.inter(
            fontSize: 11.5,
            fontWeight: selected ? FontWeight.w700 : FontWeight.w500,
            color: selected ? text : muted,
          );
        }),
        iconTheme: WidgetStateProperty.resolveWith((states) {
          final selected = states.contains(WidgetState.selected);
          return IconThemeData(size: 24, color: selected ? primary : muted);
        }),
      ),
      tabBarTheme: TabBarThemeData(
        labelColor: primary,
        unselectedLabelColor: muted,
        indicatorColor: primary,
        indicatorSize: TabBarIndicatorSize.label,
        dividerColor: border,
        labelStyle: GoogleFonts.manrope(fontSize: 14, fontWeight: FontWeight.w700),
        unselectedLabelStyle: GoogleFonts.manrope(fontSize: 14, fontWeight: FontWeight.w600),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: surface,
        surfaceTintColor: Colors.transparent,
        elevation: 10,
        shadowColor: Colors.black.withValues(alpha: isDark ? 0.5 : 0.18),
        // Softer scrim than the default black54 — calmer, content stays legible behind.
        barrierColor: Colors.black.withValues(alpha: isDark ? 0.6 : 0.38),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24)),
        titleTextStyle: GoogleFonts.manrope(fontSize: 19, fontWeight: FontWeight.w800, letterSpacing: -0.4, color: text),
        contentTextStyle: GoogleFonts.inter(fontSize: 14, height: 1.5, color: muted),
      ),
      bottomSheetTheme: BottomSheetThemeData(
        backgroundColor: surface,
        modalBackgroundColor: surface,
        surfaceTintColor: Colors.transparent,
        shape: const RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(28))),
        dragHandleColor: borderStrong,
        dragHandleSize: const Size(36, 4),
        clipBehavior: Clip.antiAlias,
        modalBarrierColor: Colors.black.withValues(alpha: isDark ? 0.6 : 0.38),
      ),
      popupMenuTheme: PopupMenuThemeData(
        color: surface,
        surfaceTintColor: Colors.transparent,
        elevation: 8,
        shadowColor: Colors.black.withValues(alpha: 0.25),
        shape: RoundedRectangleBorder(borderRadius: radius14, side: BorderSide(color: border)),
        textStyle: GoogleFonts.inter(fontSize: 14, color: text),
      ),
      datePickerTheme: DatePickerThemeData(
        backgroundColor: surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24)),
        headerHeadlineStyle: GoogleFonts.manrope(fontSize: 26, fontWeight: FontWeight.w800, color: text),
      ),
      timePickerTheme: TimePickerThemeData(
        backgroundColor: surface,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24)),
      ),
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        backgroundColor: isDark ? const Color(0xFF262A32) : ClassDeskColors.ink900,
        contentTextStyle: GoogleFonts.inter(fontSize: 13.5, fontWeight: FontWeight.w500, color: Colors.white, height: 1.4),
        actionTextColor: ClassDeskColors.brand300,
        elevation: 6,
        insetPadding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        shape: RoundedRectangleBorder(borderRadius: radius14),
      ),
      progressIndicatorTheme: ProgressIndicatorThemeData(
        color: primary,
        linearTrackColor: isDark ? Colors.white.withValues(alpha: 0.08) : ClassDeskColors.ink100,
        circularTrackColor: Colors.transparent,
        refreshBackgroundColor: surface,
      ),
      switchTheme: SwitchThemeData(
        thumbColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? Colors.white : (isDark ? ClassDeskColors.ink400 : Colors.white)),
        trackColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? primary : (isDark ? ClassDeskColors.ink700 : ClassDeskColors.ink200)),
        trackOutlineColor: const WidgetStatePropertyAll(Colors.transparent),
      ),
      checkboxTheme: CheckboxThemeData(
        fillColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? primary : Colors.transparent),
        checkColor: const WidgetStatePropertyAll(Colors.white),
        side: BorderSide(color: borderStrong, width: 1.5),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(5)),
      ),
      radioTheme: RadioThemeData(
        fillColor: WidgetStateProperty.resolveWith((s) => s.contains(WidgetState.selected) ? primary : borderStrong),
      ),
      badgeTheme: BadgeThemeData(
        backgroundColor: ClassDeskColors.rose,
        textColor: Colors.white,
        textStyle: GoogleFonts.inter(fontSize: 10.5, fontWeight: FontWeight.w700),
      ),
      tooltipTheme: TooltipThemeData(
        decoration: BoxDecoration(
          color: isDark ? const Color(0xFF2A2E36) : ClassDeskColors.ink900,
          borderRadius: BorderRadius.circular(8),
        ),
        textStyle: GoogleFonts.inter(fontSize: 12, fontWeight: FontWeight.w500, color: Colors.white),
      ),
      expansionTileTheme: ExpansionTileThemeData(
        shape: const RoundedRectangleBorder(),
        collapsedShape: const RoundedRectangleBorder(),
        iconColor: primary,
        collapsedIconColor: muted,
        textColor: text,
        collapsedTextColor: text,
      ),
    );
  }
}
