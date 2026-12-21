import 'package:flutter/material.dart';

import '../../core/l10n/strings.dart';
import '../../core/theme/app_colors.dart';

/// Mark of ServNova: a rounded blue square with a white "S" and a small
/// four-point star, drawn in code (no image asset to keep in sync).
class BrandLogo extends StatelessWidget {
  const BrandLogo({super.key, this.size = 40, this.color = AppColors.primary, this.onColor = Colors.white});

  /// Background of the mark.
  final Color color;

  /// Letter and star.
  final Color onColor;
  final double size;

  @override
  Widget build(BuildContext context) => SizedBox.square(
        dimension: size,
        child: DecoratedBox(
          decoration: BoxDecoration(color: color, borderRadius: BorderRadius.circular(size * 0.28)),
          child: Stack(children: [
            Center(
              child: Text(
                'S',
                style: TextStyle(
                  fontFamily: 'Poppins',
                  fontWeight: FontWeight.w700,
                  fontSize: size * 0.62,
                  height: 1.1,
                  color: onColor,
                ),
              ),
            ),
            Positioned(
              right: size * 0.12,
              top: size * 0.1,
              child: Icon(Icons.auto_awesome, size: size * 0.26, color: onColor),
            ),
          ]),
        ),
      );
}

/// "ServNova" as in the header of the mockups, optionally after the mark.
class BrandWordmark extends StatelessWidget {
  const BrandWordmark({
    super.key,
    this.fontSize = 22,
    this.color = AppColors.primary,
    this.withLogo = true,
    this.logoLetterColor = Colors.white,
  });
  final double fontSize;
  final Color color;
  final bool withLogo;

  /// Letter of the mark; the primary blue when the wordmark is white.
  final Color logoLetterColor;

  @override
  Widget build(BuildContext context) => Semantics(
        header: true,
        label: Strings.t('app.name'),
        excludeSemantics: true,
        child: Row(mainAxisSize: MainAxisSize.min, children: [
          if (withLogo) ...[
            BrandLogo(size: fontSize * 1.35, color: color, onColor: logoLetterColor),
            SizedBox(width: fontSize * 0.4),
          ],
          Text(
            Strings.t('app.name'),
            style: TextStyle(
              fontFamily: 'Poppins',
              fontWeight: FontWeight.w700,
              fontSize: fontSize,
              letterSpacing: -0.3,
              color: color,
            ),
          ),
        ]),
      );
}
