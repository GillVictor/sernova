import 'enums.dart';
import 'offer_models.dart';

/// EP-019 `GET /providers/{id}`: `{businessName, level, rating, reviewCount,
/// quartier, offers[]}` (contract). Field details are assumptions (OP-45);
/// `offers[]` items are read like the offer part of EP-035. Never carries a
/// phone, an e-mail or a precise address.
class PublicProfile {
  const PublicProfile({
    required this.businessName,
    required this.level,
    this.rating,
    this.reviewCount = 0,
    this.quartier,
    this.offers = const [],
  });

  final String businessName;
  final VerificationLevel level;
  final double? rating;
  final int reviewCount;
  final String? quartier;
  final List<OfferSummary> offers;

  factory PublicProfile.fromJson(Map<String, dynamic> j) => PublicProfile(
        businessName: (j['businessName'] as String?) ?? '',
        level: VerificationLevel.parse(j['level']),
        rating: (j['rating'] as num?)?.toDouble(),
        reviewCount: (j['reviewCount'] as num?)?.toInt() ?? 0,
        quartier: j['quartier'] as String?,
        offers: [
          for (final o in (j['offers'] as List? ?? const []))
            OfferSummary.fromJson(o as Map<String, dynamic>),
        ],
      );
}

/// One review of EP-020 (assumed `{id, rating, comment?, authorName?, createdAt?}`, OP-45).
class Review {
  const Review({
    required this.id,
    required this.rating,
    this.comment,
    this.authorName,
    this.createdAt,
  });

  final String id;

  /// 1 to 5.
  final int rating;
  final String? comment;
  final String? authorName;
  final DateTime? createdAt;

  factory Review.fromJson(Map<String, dynamic> j) => Review(
        id: j['id'] as String,
        rating: (j['rating'] as num?)?.toInt() ?? 0,
        comment: j['comment'] as String?,
        authorName: j['authorName'] as String?,
        createdAt: DateTime.tryParse((j['createdAt'] as String?) ?? ''),
      );
}

/// `{items, nextCursor}` (cursor pagination, contract "Pagination").
class ReviewPage {
  const ReviewPage({required this.items, this.nextCursor});

  final List<Review> items;
  final String? nextCursor;

  factory ReviewPage.fromJson(Map<String, dynamic> j) => ReviewPage(
        items: [
          for (final e in (j['items'] as List? ?? const [])) Review.fromJson(e as Map<String, dynamic>),
        ],
        nextCursor: j['nextCursor'] as String?,
      );
}
