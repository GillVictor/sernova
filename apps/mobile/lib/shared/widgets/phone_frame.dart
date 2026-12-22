import 'package:flutter/material.dart';

import '../../core/theme/app_colors.dart';

/// On a wide window (web, tablet, desktop) the app keeps the width of a phone,
/// centered, as in the mockups: forms no longer stretch across the screen.
/// Sheets and dialogs stay inside, since the narrower size is passed down.
class PhoneFrame extends StatelessWidget {
  const PhoneFrame({super.key, required this.child, this.maxWidth = 480});
  final Widget child;
  final double maxWidth;

  @override
  Widget build(BuildContext context) {
    final mq = MediaQuery.of(context);
    if (mq.size.width <= maxWidth + 120) return child;
    return ColoredBox(
      color: const Color(0xFFE4E8EF),
      child: Center(
        child: Container(
          width: maxWidth,
          decoration: const BoxDecoration(
            color: AppColors.background,
            boxShadow: [BoxShadow(color: Color(0x1A0F1B33), blurRadius: 24)],
          ),
          clipBehavior: Clip.hardEdge,
          child: MediaQuery(
            data: mq.copyWith(size: Size(maxWidth, mq.size.height)),
            child: child,
          ),
        ),
      ),
    );
  }
}
