import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/public_profile.dart';

void main() {
  test('PublicProfile reads the EP-019 fields and tolerates missing ones', () {
    final p = PublicProfile.fromJson({
      'businessName': 'Jean M. – Plomberie',
      'level': 'N2',
      'rating': 4.7,
      'reviewCount': 52,
      'quartier': 'Poto-Poto',
      'offers': [
        {'id': 'o1', 'title': 'Fuite', 'pricingMode': 'Fixe', 'modality': 'ADomicile'},
      ],
    });
    expect(p.businessName, 'Jean M. – Plomberie');
    expect(p.level, VerificationLevel.n2);
    expect(p.rating, 4.7);
    expect(p.reviewCount, 52);
    expect(p.quartier, 'Poto-Poto');
    expect(p.offers.single.id, 'o1');

    final bare = PublicProfile.fromJson({'businessName': 'A'});
    expect(bare.level, VerificationLevel.unknown);
    expect(bare.rating, isNull);
    expect(bare.reviewCount, 0);
    expect(bare.offers, isEmpty);
  });

  test('Review and ReviewPage read {items, nextCursor}', () {
    final page = ReviewPage.fromJson({
      'items': [
        {'id': 'r1', 'rating': 5, 'comment': 'Parfait', 'authorName': 'Awa N.', 'createdAt': '2026-11-20T10:00:00Z'},
        {'id': 'r2', 'rating': 3},
      ],
      'nextCursor': 'c2',
    });
    expect(page.nextCursor, 'c2');
    expect(page.items.first.rating, 5);
    expect(page.items.first.comment, 'Parfait');
    expect(page.items.first.authorName, 'Awa N.');
    expect(page.items.first.createdAt, DateTime.utc(2026, 11, 20, 10));
    expect(page.items.last.comment, isNull);
    expect(page.items.last.authorName, isNull);
    expect(page.items.last.createdAt, isNull);
    expect(ReviewPage.fromJson({'items': []}).nextCursor, isNull);
  });

  test('an unreadable date is ignored, not fatal', () {
    final r = Review.fromJson({'id': 'r', 'rating': 4, 'createdAt': 'not a date'});
    expect(r.createdAt, isNull);
  });
}
