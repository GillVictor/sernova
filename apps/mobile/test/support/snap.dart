import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

/// Screen captures for the design review and the mémoire (D84):
/// `flutter test --dart-define=SNAP=true --update-goldens` writes each
/// [snap] to `build/screens/<name>.png` at phone width, with the real fonts.
/// Without SNAP the calls do nothing, so the ordinary test run is unchanged.
const snapping = bool.fromEnvironment('SNAP');

bool _fontsLoaded = false;

Future<void> _loadFonts() async {
  if (_fontsLoaded) return;
  _fontsLoaded = true;
  Future<void> load(String family, List<String> files) async {
    final loader = FontLoader(family);
    for (final f in files) {
      final bytes = File(f).readAsBytesSync();
      loader.addFont(Future.value(ByteData.view(bytes.buffer)));
    }
    await loader.load();
  }

  await load('Poppins', [for (final w in ['Regular', 'Medium', 'SemiBold', 'Bold']) 'assets/fonts/Poppins-$w.ttf']);
  final flutterRoot = Platform.environment['FLUTTER_ROOT'] ?? '/opt/flutter';
  final icons = '$flutterRoot/bin/cache/artifacts/material_fonts/MaterialIcons-Regular.otf';
  if (File(icons).existsSync()) await load('MaterialIcons', [icons]);
}

/// Captures the current screen at 390 × [height] logical pixels.
Future<void> snap(WidgetTester tester, String name, {double height = 844}) async {
  if (!snapping) return;
  await tester.runAsync(_loadFonts);
  final before = tester.view.physicalSize;
  final ratio = tester.view.devicePixelRatio;
  tester.view.physicalSize = Size(390 * ratio, height * ratio);
  await tester.pumpAndSettle();
  await expectLater(find.byType(MaterialApp).first, matchesGoldenFile(Uri.file('${Directory.current.path}/build/screens/$name.png')));
  tester.view.physicalSize = before;
  await tester.pumpAndSettle();
}
