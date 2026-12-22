import 'package:flutter/material.dart';
import 'app_colors.dart';

/// ServNova theme (D84): Poppins, the palette of [AppColors], white cards with
/// a thin border and no heavy shadow, full-width rounded buttons, soft status
/// badges. Screens should read their styles from here rather than hard-code
/// them, so a change of brand touches one file.
class AppTheme {
  AppTheme._();

  static const fontFamily = 'Poppins';

  /// Corner radii shared by cards, fields and buttons.
  static const radiusCard = 16.0;
  static const radiusControl = 12.0;

  static ThemeData light() {
    final scheme = ColorScheme.fromSeed(
      seedColor: AppColors.primary,
      primary: AppColors.primary,
      onPrimary: Colors.white,
      primaryContainer: AppColors.tint,
      onPrimaryContainer: AppColors.primaryDark,
      secondary: AppColors.navy,
      secondaryContainer: AppColors.tint,
      onSecondaryContainer: AppColors.primaryDark,
      surface: AppColors.surface,
      onSurface: AppColors.ink,
      onSurfaceVariant: AppColors.muted,
      surfaceContainerLowest: AppColors.surface,
      surfaceContainerLow: AppColors.surface,
      surfaceContainer: AppColors.surface,
      surfaceContainerHigh: AppColors.surface,
      surfaceContainerHighest: AppColors.neutralBg,
      outline: AppColors.neutralBorder,
      outlineVariant: AppColors.border,
      error: AppColors.danger,
      errorContainer: AppColors.dangerBg,
    );
    final base = ThemeData(
      useMaterial3: true,
      fontFamily: fontFamily,
      colorScheme: scheme,
      scaffoldBackgroundColor: AppColors.background,
      splashFactory: InkSparkle.splashFactory,
    );
    final text = _text(base.textTheme);

    OutlineInputBorder border(Color c, [double w = 1]) => OutlineInputBorder(
          borderRadius: BorderRadius.circular(radiusControl),
          borderSide: BorderSide(color: c, width: w),
        );
    final controlShape = RoundedRectangleBorder(borderRadius: BorderRadius.circular(radiusControl));
    final label = text.titleMedium?.copyWith(fontWeight: FontWeight.w600, fontSize: 15);

    return base.copyWith(
      textTheme: text,
      primaryTextTheme: text,
      dividerColor: AppColors.border,
      // "‹ Publier une demande": the mockups use a chevron for "back".
      actionIconTheme: ActionIconThemeData(
        backButtonIconBuilder: (_) => const Icon(Icons.chevron_left, size: 30),
      ),
      appBarTheme: AppBarTheme(
        backgroundColor: AppColors.background,
        foregroundColor: AppColors.ink,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        scrolledUnderElevation: 0,
        centerTitle: false,
        titleSpacing: 16,
        leadingWidth: 48,
        titleTextStyle: text.titleLarge?.copyWith(fontWeight: FontWeight.w700, fontSize: 20, color: AppColors.ink),
        iconTheme: const IconThemeData(color: AppColors.ink),
        actionsIconTheme: const IconThemeData(color: AppColors.primary),
      ),
      cardTheme: CardThemeData(
        color: AppColors.surface,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        margin: const EdgeInsets.symmetric(vertical: 6),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(radiusCard),
          side: const BorderSide(color: AppColors.border),
        ),
        clipBehavior: Clip.antiAlias,
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: AppColors.surface,
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
        hintStyle: text.bodyLarge?.copyWith(color: AppColors.subtle),
        labelStyle: text.bodyLarge?.copyWith(color: AppColors.muted),
        floatingLabelStyle: text.bodyLarge?.copyWith(color: AppColors.primary, fontWeight: FontWeight.w500),
        helperStyle: text.bodySmall?.copyWith(color: AppColors.muted),
        prefixIconColor: AppColors.muted,
        suffixIconColor: AppColors.muted,
        border: border(AppColors.border),
        enabledBorder: border(AppColors.border),
        focusedBorder: border(AppColors.primary, 1.6),
        errorBorder: border(AppColors.danger),
        focusedErrorBorder: border(AppColors.danger, 1.6),
        disabledBorder: border(AppColors.border),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: AppColors.primary,
          foregroundColor: Colors.white,
          disabledBackgroundColor: AppColors.border,
          disabledForegroundColor: AppColors.subtle,
          minimumSize: const Size(64, 50),
          padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 12),
          shape: controlShape,
          textStyle: label,
          elevation: 0,
        ),
      ),
      elevatedButtonTheme: ElevatedButtonThemeData(
        style: ElevatedButton.styleFrom(
          backgroundColor: AppColors.primary,
          foregroundColor: Colors.white,
          minimumSize: const Size(64, 50),
          shape: controlShape,
          textStyle: label,
          elevation: 0,
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          foregroundColor: AppColors.primary,
          backgroundColor: AppColors.surface,
          minimumSize: const Size(64, 46),
          padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 10),
          side: const BorderSide(color: AppColors.tintBorder),
          shape: controlShape,
          textStyle: label,
        ),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(
          foregroundColor: AppColors.primary,
          shape: controlShape,
          textStyle: label,
        ),
      ),
      iconButtonTheme: IconButtonThemeData(
        style: IconButton.styleFrom(foregroundColor: AppColors.ink),
      ),
      floatingActionButtonTheme: FloatingActionButtonThemeData(
        backgroundColor: AppColors.primary,
        foregroundColor: Colors.white,
        elevation: 2,
        highlightElevation: 4,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(radiusCard)),
        extendedTextStyle: label,
      ),
      chipTheme: ChipThemeData(
        backgroundColor: AppColors.surface,
        selectedColor: AppColors.tint,
        disabledColor: AppColors.neutralBg,
        checkmarkColor: AppColors.primary,
        side: const BorderSide(color: AppColors.border),
        shape: const StadiumBorder(),
        labelStyle: text.bodyMedium?.copyWith(fontWeight: FontWeight.w500, color: AppColors.ink),
        secondaryLabelStyle: text.bodyMedium?.copyWith(fontWeight: FontWeight.w600, color: AppColors.primary),
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
      ),
      segmentedButtonTheme: SegmentedButtonThemeData(
        style: SegmentedButton.styleFrom(
          backgroundColor: AppColors.surface,
          selectedBackgroundColor: AppColors.tint,
          selectedForegroundColor: AppColors.primaryDark,
          foregroundColor: AppColors.ink,
          side: const BorderSide(color: AppColors.border),
          textStyle: text.bodyMedium?.copyWith(fontWeight: FontWeight.w600),
        ),
      ),
      navigationBarTheme: NavigationBarThemeData(
        height: 68,
        backgroundColor: AppColors.surface,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        indicatorColor: AppColors.tint,
        indicatorShape: const StadiumBorder(),
        labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
        iconTheme: WidgetStateProperty.resolveWith((s) => IconThemeData(
              size: 24,
              color: s.contains(WidgetState.selected) ? AppColors.primary : AppColors.muted,
            )),
        labelTextStyle: WidgetStateProperty.resolveWith((s) => text.labelSmall?.copyWith(
              fontSize: 11.5,
              fontWeight: s.contains(WidgetState.selected) ? FontWeight.w600 : FontWeight.w500,
              color: s.contains(WidgetState.selected) ? AppColors.primary : AppColors.muted,
            )),
      ),
      navigationRailTheme: NavigationRailThemeData(
        backgroundColor: AppColors.surface,
        indicatorColor: AppColors.tint,
        selectedIconTheme: const IconThemeData(color: AppColors.primary),
        unselectedIconTheme: const IconThemeData(color: AppColors.muted),
        selectedLabelTextStyle: text.labelSmall?.copyWith(color: AppColors.primary, fontWeight: FontWeight.w600),
        unselectedLabelTextStyle: text.labelSmall?.copyWith(color: AppColors.muted),
      ),
      tabBarTheme: TabBarThemeData(
        labelColor: AppColors.primary,
        unselectedLabelColor: AppColors.muted,
        labelStyle: text.titleSmall?.copyWith(fontWeight: FontWeight.w600),
        unselectedLabelStyle: text.titleSmall?.copyWith(fontWeight: FontWeight.w500),
        indicatorColor: AppColors.primary,
        indicatorSize: TabBarIndicatorSize.label,
        dividerColor: AppColors.border,
      ),
      dividerTheme: const DividerThemeData(color: AppColors.border, thickness: 1, space: 24),
      listTileTheme: ListTileThemeData(
        iconColor: AppColors.primary,
        textColor: AppColors.ink,
        titleTextStyle: text.titleSmall?.copyWith(fontWeight: FontWeight.w600),
        subtitleTextStyle: text.bodySmall?.copyWith(color: AppColors.muted),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(radiusControl)),
      ),
      expansionTileTheme: const ExpansionTileThemeData(
        iconColor: AppColors.primary,
        collapsedIconColor: AppColors.muted,
        shape: Border(),
        collapsedShape: Border(),
      ),
      radioTheme: RadioThemeData(
        fillColor: WidgetStateProperty.resolveWith(
            (s) => s.contains(WidgetState.selected) ? AppColors.primary : AppColors.subtle),
      ),
      checkboxTheme: CheckboxThemeData(
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(5)),
        side: const BorderSide(color: AppColors.subtle, width: 1.5),
      ),
      switchTheme: SwitchThemeData(
        trackOutlineColor: WidgetStateProperty.resolveWith(
            (s) => s.contains(WidgetState.selected) ? AppColors.primary : AppColors.neutralBorder),
      ),
      progressIndicatorTheme: const ProgressIndicatorThemeData(
        color: AppColors.primary,
        linearTrackColor: AppColors.tint,
        circularTrackColor: Colors.transparent,
      ),
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        backgroundColor: AppColors.ink,
        contentTextStyle: text.bodyMedium?.copyWith(color: Colors.white),
        actionTextColor: const Color(0xFF9DB8F0),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(radiusControl)),
      ),
      bottomSheetTheme: const BottomSheetThemeData(
        backgroundColor: AppColors.surface,
        surfaceTintColor: Colors.transparent,
        modalBackgroundColor: AppColors.surface,
        dragHandleColor: AppColors.neutralBorder,
        showDragHandle: true,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(24))),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: AppColors.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20)),
        titleTextStyle: text.titleLarge?.copyWith(fontWeight: FontWeight.w700),
        contentTextStyle: text.bodyMedium?.copyWith(color: AppColors.ink),
      ),
      popupMenuTheme: PopupMenuThemeData(
        color: AppColors.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(radiusControl),
          side: const BorderSide(color: AppColors.border),
        ),
        textStyle: text.bodyMedium,
      ),
      badgeTheme: const BadgeThemeData(backgroundColor: AppColors.danger),
      tooltipTheme: TooltipThemeData(
        decoration: BoxDecoration(
          color: AppColors.navy,
          borderRadius: BorderRadius.circular(10),
        ),
        textStyle: text.bodySmall?.copyWith(color: Colors.white),
        padding: const EdgeInsets.all(12),
        margin: const EdgeInsets.symmetric(horizontal: 24),
      ),
    );
  }

  /// Poppins runs wider than Roboto: sizes are a notch smaller than the
  /// Material defaults, titles are semi-bold and the body keeps 1.45 line
  /// height for French text.
  static TextTheme _text(TextTheme t) {
    TextStyle? s(TextStyle? x, double size, FontWeight w, [double height = 1.3]) =>
        x?.copyWith(fontSize: size, fontWeight: w, height: height, color: AppColors.ink, letterSpacing: 0);
    return t.copyWith(
      displayLarge: s(t.displayLarge, 48, FontWeight.w700, 1.1),
      displayMedium: s(t.displayMedium, 40, FontWeight.w700, 1.1),
      displaySmall: s(t.displaySmall, 32, FontWeight.w700, 1.15),
      headlineLarge: s(t.headlineLarge, 28, FontWeight.w700, 1.2),
      headlineMedium: s(t.headlineMedium, 24, FontWeight.w700, 1.2),
      headlineSmall: s(t.headlineSmall, 21, FontWeight.w700, 1.25),
      titleLarge: s(t.titleLarge, 19, FontWeight.w600),
      titleMedium: s(t.titleMedium, 16, FontWeight.w600),
      titleSmall: s(t.titleSmall, 14, FontWeight.w600),
      bodyLarge: s(t.bodyLarge, 15, FontWeight.w400, 1.45),
      bodyMedium: s(t.bodyMedium, 14, FontWeight.w400, 1.45),
      bodySmall: s(t.bodySmall, 12.5, FontWeight.w400, 1.4),
      labelLarge: s(t.labelLarge, 14, FontWeight.w600),
      labelMedium: s(t.labelMedium, 12.5, FontWeight.w500),
      labelSmall: s(t.labelSmall, 11.5, FontWeight.w500),
    );
  }
}
