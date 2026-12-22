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
  Widget build(BuildContext context) => Container(
        width: double.infinity,
        margin: const EdgeInsets.only(bottom: 12),
        padding: padding,
        decoration: BoxDecoration(
          color: AppColors.surface,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: AppColors.border),
        ),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: children),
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
                child: HelpTooltip(help!, size: 16, padding: 4),
              ),
          ]),
          style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: AppColors.muted),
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
