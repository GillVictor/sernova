import 'dart:async';

import 'package:flutter/widgets.dart';

import 'support/snap.dart';

/// Runs before every test file. Only the screen captures (SNAP) change
/// anything: no debug banner on the pictures.
Future<void> testExecutable(FutureOr<void> Function() testMain) async {
  if (snapping) WidgetsApp.debugAllowBannerOverride = false;
  await testMain();
}
