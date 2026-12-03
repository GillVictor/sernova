import 'package:file_picker/file_picker.dart';

import 'picked_file.dart';

/// The only file of the app that imports `file_picker` (D36).
class PlatformFileSource implements FileSource {
  const PlatformFileSource();

  /// Types offered to the user. The contract only says "liste blanche de types"
  /// (OP-48): the server stays the judge (FILE_TYPE_NOT_ALLOWED).
  static const extensions = ['jpg', 'jpeg', 'png', 'pdf'];

  @override
  Future<PickedFile?> pick() async {
    final f = await FilePicker.pickFile(type: FileType.custom, allowedExtensions: extensions);
    if (f == null) return null;
    return PickedFile(name: f.name, bytes: await f.readAsBytes());
  }
}
