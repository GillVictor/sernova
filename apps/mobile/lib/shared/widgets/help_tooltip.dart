import 'package:flutter/material.dart';
import '../../core/theme/app_colors.dart';

/// "i" icon showing a help message on tap. Mandatory next to every input.
class HelpTooltip extends StatelessWidget {
  const HelpTooltip(this.message, {super.key, this.size = 20, this.padding = 8});
  final String message;
  final double size;
  final double padding;

  @override
  Widget build(BuildContext context) => Tooltip(
        message: message,
        triggerMode: TooltipTriggerMode.tap,
        showDuration: const Duration(seconds: 6),
        child: Padding(
          padding: EdgeInsets.all(padding),
          child: Icon(Icons.info_outline, size: size, color: AppColors.muted),
        ),
      );
}
