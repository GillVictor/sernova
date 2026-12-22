import 'package:flutter/material.dart';

import '../../core/theme/app_colors.dart';
import 'help_tooltip.dart';

/// White card that groups the fields of a form, as in the mockups (D12, D09):
/// thin border, 16 px radius, the fields stacked inside.
class FormSection extends StatelessWidget {
  const FormSection({super.key, required this.children, this.padding = const EdgeInsets.all(16)});
  final List<Widget> children;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 12),
        // A Material (not a coloured box) so that list tiles inside keep
        // their ink.
        child: Material(
          color: AppColors.surface,
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: const BorderSide(color: AppColors.border)),
          child: Padding(
            padding: padding,
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: children),
          ),
        ),
      );
}

/// Grey caption above a field ("Service concerné"), with the help tooltip
/// every input carries.
class FieldCaption extends StatelessWidget {
  const FieldCaption(this.text, {super.key, this.help});
  final String text;
  final String? help;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 6),
        child: Text.rich(
          TextSpan(children: [
            TextSpan(text: text),
            if (help != null)
              WidgetSpan(
                alignment: PlaceholderAlignment.middle,
                child: HelpTooltip(help!, size: 15, padding: 3),
              ),
          ]),
          style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: AppColors.muted, fontSize: 13),
        ),
      );
}

/// A field-like box that opens a picker (service, date…): value or grey
/// placeholder, and an icon on the right.
class PickerBox extends StatelessWidget {
  const PickerBox({
    super.key,
    required this.value,
    required this.placeholder,
    required this.onTap,
    this.icon = Icons.expand_more,
  });
  final String? value;
  final String placeholder;
  final VoidCallback? onTap;
  final IconData icon;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Material(
      color: AppColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(12),
        side: const BorderSide(color: AppColors.border),
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
          child: Row(children: [
            Expanded(
              child: Text(
                value ?? placeholder,
                style: t.bodyLarge?.copyWith(color: value == null ? AppColors.subtle : AppColors.ink),
                overflow: TextOverflow.ellipsis,
              ),
            ),
            const SizedBox(width: 8),
            Icon(icon, color: AppColors.muted, size: 22),
          ]),
        ),
      ),
    );
  }
}

/// Two or three exclusive choices as tiles (mockup D12 "À distance / Sur site"):
/// the chosen one framed in blue on a pale blue background.
class ChoiceTiles<T> extends StatelessWidget {
  const ChoiceTiles({super.key, required this.options, required this.selected, required this.onChanged});
  final List<(T value, String label, Key? key)> options;
  final T selected;
  final ValueChanged<T>? onChanged;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Row(children: [
      for (final (i, (value, label, key)) in options.indexed) ...[
        if (i > 0) const SizedBox(width: 12),
        Expanded(
          child: Semantics(
            button: true,
            selected: value == selected,
            child: Material(
              key: key,
              color: value == selected ? AppColors.tint : AppColors.surface,
              shape: RoundedRectangleBorder(
                borderRadius: BorderRadius.circular(12),
                side: BorderSide(
                  color: value == selected ? AppColors.primary : AppColors.border,
                  width: value == selected ? 1.6 : 1,
                ),
              ),
              child: InkWell(
                borderRadius: BorderRadius.circular(12),
                onTap: onChanged == null ? null : () => onChanged!(value),
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 14),
                  child: Text(
                    label,
                    textAlign: TextAlign.center,
                    style: t.titleSmall?.copyWith(color: value == selected ? AppColors.primary : AppColors.ink),
                  ),
                ),
              ),
            ),
          ),
        ),
      ],
    ]);
  }
}

/// Pale blue box with a bold first line (mockups D12, D18: "Un besoin
/// structuré, pas une annonce.").
class TipBox extends StatelessWidget {
  const TipBox({super.key, required this.title, required this.text});
  final String title;
  final String text;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Container(
      width: double.infinity,
      margin: const EdgeInsets.only(bottom: 12),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.tint,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: AppColors.tintBorder),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(title, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
        const SizedBox(height: 4),
        Text(text, style: t.bodyMedium?.copyWith(color: AppColors.muted)),
      ]),
    );
  }
}

/// The big button at the bottom of a screen (mockups: "Publier la demande",
/// "Envoyer la commande"), kept above the keyboard and the system bar.
class BottomAction extends StatelessWidget {
  const BottomAction({super.key, required this.child});
  final Widget child;

  @override
  Widget build(BuildContext context) => SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
          child: child,
        ),
      );
}

/// Grey box of key figures side by side (mockup D13 "Acompte 40 % / Solde à
/// la fin", D23): a small grey label above a bold value; the last one is
/// aligned to the right.
class FigureBox extends StatelessWidget {
  const FigureBox({super.key, required this.figures});
  final List<(String label, String value)> figures;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
      decoration: BoxDecoration(color: AppColors.background, borderRadius: BorderRadius.circular(12)),
      child: Row(children: [
        for (final (i, (label, value)) in figures.indexed) ...[
          if (i > 0) const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: i == figures.length - 1 && i > 0 ? CrossAxisAlignment.end : CrossAxisAlignment.start,
              children: [
                Text(label, style: t.bodySmall?.copyWith(color: AppColors.muted)),
                Text(value, style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700, color: AppColors.ink)),
              ],
            ),
          ),
        ],
      ]),
    );
  }
}

/// Dashed "+ Ajouter…" button of the mockups (D03, D05, D16, D27).
class DashedButton extends StatelessWidget {
  const DashedButton({super.key, required this.label, required this.onPressed});
  final String label;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final color = onPressed == null ? AppColors.subtle : AppColors.primary;
    return Semantics(
      button: true,
      enabled: onPressed != null,
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onPressed,
        child: CustomPaint(
          painter: _DashedBorder(color),
          child: Container(
            constraints: const BoxConstraints(minHeight: 50),
            alignment: Alignment.center,
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
            child: Text(label,
                textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleSmall?.copyWith(color: color, fontWeight: FontWeight.w600)),
          ),
        ),
      ),
    );
  }
}

class _DashedBorder extends CustomPainter {
  _DashedBorder(this.color);
  final Color color;

  @override
  void paint(Canvas canvas, Size size) {
    final paint = Paint()
      ..color = color
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1.5;
    final path = Path()..addRRect(RRect.fromRectAndRadius(Offset.zero & size, const Radius.circular(12)));
    for (final metric in path.computeMetrics()) {
      for (var d = 0.0; d < metric.length; d += 10) {
        canvas.drawPath(metric.extractPath(d, d + 6), paint);
      }
    }
  }

  @override
  bool shouldRepaint(_DashedBorder old) => old.color != color;
}

/// One choice of a list as a bordered row with a radio dot (mockups D09,
/// D20, D27): framed in blue when chosen; an optional detail on the right.
class RadioCard extends StatelessWidget {
  const RadioCard({super.key, required this.label, required this.selected, required this.onTap, this.subtitle, this.trailing});
  final String label;
  final String? subtitle;
  final Widget? trailing;
  final bool selected;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Semantics(
      inMutuallyExclusiveGroup: true,
      checked: selected,
      child: Material(
        color: selected ? AppColors.tint : AppColors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(12),
          side: BorderSide(color: selected ? AppColors.primary : AppColors.border, width: selected ? 1.6 : 1),
        ),
        child: InkWell(
          borderRadius: BorderRadius.circular(12),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
            child: Row(children: [
              Icon(selected ? Icons.radio_button_checked : Icons.radio_button_unchecked,
                  color: selected ? AppColors.primary : AppColors.subtle, size: 22),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(label, style: t.bodyLarge?.copyWith(color: AppColors.ink)),
                  if (subtitle != null) Text(subtitle!, style: t.bodySmall?.copyWith(color: AppColors.muted)),
                ]),
              ),
              if (trailing != null) ...[const SizedBox(width: 8), trailing!],
            ]),
          ),
        ),
      ),
    );
  }
}
