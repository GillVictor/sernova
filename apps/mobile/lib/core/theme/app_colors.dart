import 'package:flutter/material.dart';

/// ServNova palette, read from the deposited mockups (D09, D11, D18, D32):
/// one blue for actions and selection, a navy ink, a blue-grey page and white
/// cards with a thin border. Status colors come in soft pairs (text on a pale
/// background) so a badge never shouts.
class AppColors {
  AppColors._();

  // Brand
  static const primary = Color(0xFF1E4FA3);
  static const primaryDark = Color(0xFF163C7E);
  static const navy = Color(0xFF14295A);
  static const headerNavy = navy;
  static const tint = Color(0xFFEDF2FB);
  static const tintBorder = Color(0xFFBFD0EE);
  static const iconBubble = Color(0xFFE6EDF9);

  // Text and surfaces
  static const ink = Color(0xFF0F1B33);
  static const muted = Color(0xFF667085);
  static const subtle = Color(0xFF98A2B3);
  static const border = Color(0xFFE3E8F0);
  static const background = Color(0xFFF2F4F8);
  static const surface = Colors.white;

  // Status pairs (text, background, border)
  static const success = Color(0xFF1E7B3C);
  static const successBg = Color(0xFFE6F4EA);
  static const successBorder = Color(0xFFA6D9B4);
  static const warning = Color(0xFF8A5300);
  static const warningBg = Color(0xFFFFF3DC);
  static const warningBorder = Color(0xFFF2D08A);
  static const danger = Color(0xFFC62828);
  static const dangerBg = Color(0xFFFDECEC);
  static const dangerBorder = Color(0xFFF3B8B8);
  static const neutral = Color(0xFF475467);
  static const neutralBg = Color(0xFFF2F4F7);
  static const neutralBorder = Color(0xFFD0D5DD);

  // Accents
  static const verified = Color(0xFF2E6BD6);
  static const star = Color(0xFFF5A300);
}
