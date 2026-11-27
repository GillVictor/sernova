import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/public_profile.dart';
import 'package:servnova_mobile/features/catalog/presentation/public_profile_controller.dart';

import '../../support/stub_catalog_repository.dart';

const profile = PublicProfile(businessName: 'Jean', level: VerificationLevel.n1);
Review review(String id) => Review(id: id, rating: 5);

void main() {
  test('load reads the profile and the first page of reviews', () async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile,
      onFetchReviews: (_, __) async => ReviewPage(items: [review('r1')], nextCursor: 'c2'),
    );
    final c = PublicProfileController(repository: repo, providerId: 'p1');
    await c.load();
    expect(c.status, ProfileLoadStatus.ready);
    expect(c.profile?.businessName, 'Jean');
    expect(c.reviews.map((r) => r.id), ['r1']);
    expect(c.hasMoreReviews, isTrue);
    expect(repo.reviewCalls.single, (id: 'p1', cursor: null));
  });

  test('loadMoreReviews appends the next page with the cursor, until there is none', () async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile,
      onFetchReviews: (_, cursor) async => cursor == null
          ? ReviewPage(items: [review('r1')], nextCursor: 'c2')
          : ReviewPage(items: [review('r2')]),
    );
    final c = PublicProfileController(repository: repo, providerId: 'p1');
    await c.load();
    await c.loadMoreReviews();
    expect(c.reviews.map((r) => r.id), ['r1', 'r2']);
    expect(c.hasMoreReviews, isFalse);
    await c.loadMoreReviews(); // nothing more: no call
    expect(repo.reviewCalls, hasLength(2));
    expect(repo.reviewCalls.last.cursor, 'c2');
  });

  test('404 means notFound', () async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => throw const ApiException(status: 404, code: 'NOT_FOUND'),
    );
    final c = PublicProfileController(repository: repo, providerId: 'p1');
    await c.load();
    expect(c.status, ProfileLoadStatus.notFound);
  });

  test('another failure means error, and load can be retried', () async {
    var fail = true;
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async {
        if (fail) throw const NetworkException();
        return profile;
      },
    );
    final c = PublicProfileController(repository: repo, providerId: 'p1');
    await c.load();
    expect(c.status, ProfileLoadStatus.error);
    expect(c.failure?.code, 'NETWORK');
    fail = false;
    await c.load();
    expect(c.status, ProfileLoadStatus.ready);
  });

  test('a failing reviews call does not hide the profile', () async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile,
      onFetchReviews: (_, __) async => throw const NetworkException(),
    );
    final c = PublicProfileController(repository: repo, providerId: 'p1');
    await c.load();
    expect(c.status, ProfileLoadStatus.ready);
    expect(c.reviewsFailed, isTrue);
    expect(c.reviews, isEmpty);
  });

  test('a failing "more" keeps the reviews already shown and allows a retry', () async {
    var fail = false;
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile,
      onFetchReviews: (_, cursor) async {
        if (cursor != null && fail) throw const NetworkException();
        return cursor == null
            ? ReviewPage(items: [review('r1')], nextCursor: 'c2')
            : ReviewPage(items: [review('r2')]);
      },
    );
    final c = PublicProfileController(repository: repo, providerId: 'p1');
    await c.load();
    fail = true;
    await c.loadMoreReviews();
    expect(c.reviews.map((r) => r.id), ['r1']);
    expect(c.reviewsFailed, isTrue);
    expect(c.hasMoreReviews, isTrue);
    fail = false;
    await c.loadMoreReviews();
    expect(c.reviews.map((r) => r.id), ['r1', 'r2']);
    expect(c.reviewsFailed, isFalse);
  });
}
