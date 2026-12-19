import 'dart:typed_data';

/// A file chosen by the user, read in memory (identity papers and photos are
/// small; the server refuses the oversized ones, FILE_TOO_LARGE).
class PickedFile {
  const PickedFile({required this.name, required this.bytes});
  final String name;
  final Uint8List bytes;
}

/// Where a file comes from. The screens depend on this interface only, so the
/// tests need no plugin; production uses `PlatformFileSource` (D36).
abstract class FileSource {
  /// Null when the user cancels. [imagesOnly] offers photos only (an article
  /// photo, D75); otherwise photos and PDF.
  Future<PickedFile?> pick({bool imagesOnly = false});
}
