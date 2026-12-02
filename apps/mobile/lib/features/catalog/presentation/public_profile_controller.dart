import 'package:flutter/foundation.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/api/api_failure.dart';
import '../data/catalog_repository.dart';
import '../domain/public_profile.dart';

enum ProfileLoadStatus { loading, ready, notFound, error }

/// State of the public provider profile (EP-019) and its reviews (EP-020).
/// The profile and the first page of reviews load together; a reviews failure
/// never hides the profile.
class PublicProfileController extends ChangeNotifier {
  PublicProfileController({required CatalogRepository repository, required this.providerId})
      : _repo = repository;

  static const pageSize = 20;

  final CatalogRepository _repo;
  final String providerId;

  ProfileLoadStatus status = ProfileLoadStatus.loading;
  PublicProfile? profile;
  ApiFailure? failure;

  List<Review> reviews = const [];
  String? _nextCursor;
  bool loadingMore = false;
  bool reviewsFailed = false;

  int _generation = 0;
  bool _disposed = false;

  bool get hasMoreReviews => _nextCursor != null;

  Future<void> load() async {
    final gen = ++_generation;
    status = ProfileLoadStatus.loading;
    failure = null;
    reviews = const [];
    _nextCursor = null;
    reviewsFailed = false;
    loadingMore = false;
    _notify();

    final reviewsFuture = _repo.fetchProviderReviews(providerId, limit: pageSize).then<ReviewPage?>(
          (p) => p,
          onError: (Object _) => null, // handled below, never thrown
        );
    try {
      final p = await _repo.fetchProviderProfile(providerId);
      if (gen != _generation) return;
      profile = p;
      status = ProfileLoadStatus.ready;
    } catch (e) {
      if (gen != _generation) return;
      status = e is ApiException && e.status == 404 ? ProfileLoadStatus.notFound : ProfileLoadStatus.error;
      failure = ApiFailure.from(e);
      _notify();
      return;
    }
    final page = await reviewsFuture;
    if (gen != _generation) return;
    if (page == null) {
      reviewsFailed = true;
    } else {
      reviews = page.items;
      _nextCursor = page.nextCursor;
    }
    _notify();
  }

  /// Next page of reviews. Does nothing when there is none or one is loading.
  /// On failure the reviews already shown stay and the same page can be retried.
  Future<void> loadMoreReviews() async {
    final cursor = _nextCursor;
    if (cursor == null || loadingMore) return;
    final gen = _generation;
    loadingMore = true;
    reviewsFailed = false;
    _notify();
    try {
      final page = await _repo.fetchProviderReviews(providerId, limit: pageSize, cursor: cursor);
      if (gen != _generation) return;
      reviews = [...reviews, ...page.items];
      _nextCursor = page.nextCursor;
    } catch (_) {
      if (gen != _generation) return;
      reviewsFailed = true;
    }
    loadingMore = false;
    _notify();
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
