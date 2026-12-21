import 'package:flutter/material.dart';

import '../../core/theme/app_colors.dart';
import 'brand_logo.dart';

/// Blue banner of the screens before the login (D85): gradient from the brand
/// blue to the navy, two soft circles, the white wordmark, a title and a line
/// of text. The page below starts with a rounded sheet that overlaps it by
/// [overlap] pixels.
class BrandBanner extends StatelessWidget {
  const BrandBanner({
    super.key,
    required this.title,
    this.subtitle,
    this.leading,
    this.badge,
    this.compact = false,
  });

  static const overlap = 28.0;

  final String title;
  final String? subtitle;

  /// E.g. a back button, above the wordmark.
  final Widget? leading;

  /// E.g. the chosen space, under the title.
  final Widget? badge;

  /// Smaller title (login page).
  final bool compact;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Container(
      decoration: const BoxDecoration(
        gradient: LinearGradient(
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
          colors: [AppColors.primary, AppColors.navy],
        ),
      ),
      child: Stack(children: [
        Positioned(right: -70, top: -50, child: _circle(220)),
        Positioned(left: -40, bottom: -10, child: _circle(120)),
        SafeArea(
          bottom: false,
          child: Padding(
            padding: EdgeInsets.fromLTRB(20, leading != null ? 4 : (compact ? 28 : 44), 20, overlap + (compact ? 26 : 40)),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              if (leading != null) ...[leading!, const SizedBox(height: 4)],
              const BrandWordmark(fontSize: 26, color: Colors.white, logoLetterColor: AppColors.primary),
              SizedBox(height: compact ? 18 : 34),
              Text(
                title,
                style: (compact ? t.headlineSmall : t.headlineMedium)?.copyWith(color: Colors.white, height: 1.25),
              ),
              if (subtitle != null) ...[
                const SizedBox(height: 6),
                Text(subtitle!, style: t.bodyMedium?.copyWith(color: Colors.white.withValues(alpha: 0.78))),
              ],
              if (badge != null) ...[const SizedBox(height: 14), badge!],
            ]),
          ),
        ),
      ]),
    );
  }

  static Widget _circle(double size) => Container(
        width: size,
        height: size,
        decoration: BoxDecoration(shape: BoxShape.circle, color: Colors.white.withValues(alpha: 0.06)),
      );
}

/// The rounded sheet that follows a [BrandBanner], pulled up over it.
class BannerSheet extends StatelessWidget {
  const BannerSheet({super.key, required this.child, this.color = AppColors.background});
  final Widget child;
  final Color color;

  @override
  Widget build(BuildContext context) => Transform.translate(
        offset: const Offset(0, -BrandBanner.overlap),
        child: Container(
          width: double.infinity,
          decoration: BoxDecoration(
            color: color,
            borderRadius: const BorderRadius.vertical(top: Radius.circular(26)),
          ),
          padding: const EdgeInsets.fromLTRB(20, 24, 20, 8),
          child: Center(
            child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 460), child: child),
          ),
        ),
      );
}
