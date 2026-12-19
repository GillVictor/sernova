import 'offer_draft.dart';

const maxDesignationLength = 120;

/// Local checks of an item (EP-031, EP-032). Keys `designation` and `price`;
/// values `required`, `tooLong`, `invalid`.
Map<String, String> validateItemFields(String designation, String priceText) {
  final out = <String, String>{};
  final d = designation.trim();
  if (d.isEmpty) {
    out['designation'] = 'required';
  } else if (d.length > maxDesignationLength) {
    out['designation'] = 'tooLong';
  }
  if (priceText.trim().isEmpty) {
    out['price'] = 'required';
  } else {
    final p = parseWholeAmount(priceText);
    if (p == null || p <= 0) out['price'] = 'invalid';
  }
  return out;
}

/// Fields of EP-032 that changed; only those are sent.
class ItemChanges {
  const ItemChanges({this.designation, this.price, this.available, this.photoFileId, this.removePhoto = false});
  final String? designation;
  final int? price;
  final bool? available;

  /// A new photo (file id from EP-024), or [removePhoto] to take it off (D75).
  final String? photoFileId;
  final bool removePhoto;

  bool get isEmpty => designation == null && price == null && available == null && photoFileId == null && !removePhoto;

  /// [currency] is the offer's: an article is priced in it (`{amount, currency}`).
  Map<String, Object?> toJson({required String currency}) => {
        if (designation != null) 'designation': designation,
        if (price != null) 'price': {'amount': price, 'currency': currency},
        if (available != null) 'available': available,
        if (photoFileId != null) 'photoFileId': photoFileId else if (removePhoto) 'photoFileId': null,
      };
}
