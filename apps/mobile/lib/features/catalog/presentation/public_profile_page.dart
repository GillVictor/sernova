import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../data/catalog_repository.dart';
import '../domain/offer_models.dart';
import '../domain/public_profile.dart';
import 'catalog_format.dart';
import 'public_profile_controller.dart';

/// Public provider profile (UC03, EP-019) with its reviews (EP-020). Shows only
/// what the contract makes public: name, level, rating, quartier, offers and
/// reviews; never a phone, an e-mail or a precise address.
class PublicProviderPage extends StatefulWidget {
  const PublicProviderPage({
    super.key,
    required this.repository,
    required this.provider,
    this.onOpenOffer,
  });

  final CatalogRepository repository;

  /// What the previous screen already knows: gives the title while loading.
  final ProviderSummary provider;

  /// Opens an offer of this provider. Offers are not tappable while null.
  final void Function(OfferSummary offer)? onOpenOffer;

  @override
  State<PublicProviderPage> createState() => _PublicProviderPageState();
}

class _PublicProviderPageState extends State<PublicProviderPage> {
  late final PublicProfileController _c =
      PublicProfileController(repository: widget.repository, providerId: widget.provider.id)..load();

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  String _date(DateTime d) {
    final l = d.toLocal();
    return '${l.day.toString().padLeft(2, '0')}/${l.month.toString().padLeft(2, '0')}/${l.year}';
  }

  Widget _stars(int rating) => Row(mainAxisSize: MainAxisSize.min, children: [
        for (var i = 1; i <= 5; i++)
          Icon(i <= rating ? Icons.star : Icons.star_border, size: 16, color: AppColors.star),
      ]);

  Widget _review(Review r, TextTheme t) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 8),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            _stars(r.rating),
            const SizedBox(width: 8),
            Flexible(
              child: Text(
                r.authorName?.isNotEmpty == true ? r.authorName! : Strings.t('publicProfile.anonymous'),
                style: t.bodyMedium?.copyWith(fontWeight: FontWeight.w700),
              ),
            ),
            if (r.createdAt != null) ...[
              const SizedBox(width: 8),
              Text(_date(r.createdAt!), style: t.bodySmall?.copyWith(color: AppColors.muted)),
            ],
          ]),
          if (r.comment != null && r.comment!.isNotEmpty) ...[
            const SizedBox(height: 4),
            Text(r.comment!, style: t.bodyMedium),
          ],
        ]),
      );

  Widget _offer(OfferSummary o, TextTheme t) {
    final price = priceDisplay(o.pricingMode, o.price);
    return ListTile(
      key: Key('public-offer-${o.id}'),
      contentPadding: EdgeInsets.zero,
      title: Text(o.title, style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700)),
      subtitle: o.categoryName == null ? null : Text(o.categoryName!),
      trailing: Text(price.text, style: t.titleSmall?.copyWith(color: AppColors.primary)),
      onTap: widget.onOpenOffer == null ? null : () => widget.onOpenOffer!(o),
    );
  }

  Widget _body(BuildContext context) {
    final t = Theme.of(context).textTheme;
    switch (_c.status) {
      case ProfileLoadStatus.loading:
        return Center(
          child: Semantics(
            label: Strings.t('common.loading'),
            child: const CircularProgressIndicator(),
          ),
        );
      case ProfileLoadStatus.notFound:
        return Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              Text(Strings.t('publicProfile.notFound.title'),
                  style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800)),
              const SizedBox(height: 8),
              Text(Strings.t('publicProfile.notFound.subtitle'), textAlign: TextAlign.center),
            ]),
          ),
        );
      case ProfileLoadStatus.error:
        return Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              Text(
                Strings.error(_c.failure?.code ?? 'UNKNOWN', retryAfterSeconds: _c.failure?.retryAfterSeconds),
                textAlign: TextAlign.center,
              ),
              const SizedBox(height: 12),
              OutlinedButton(onPressed: _c.load, child: Text(Strings.t('common.retry'))),
            ]),
          ),
        );
      case ProfileLoadStatus.ready:
        final p = _c.profile!;
        return ListView(padding: const EdgeInsets.all(16), children: [
          Row(children: [
            Flexible(
              child: Text(p.businessName, style: t.headlineSmall?.copyWith(fontWeight: FontWeight.w800)),
            ),
            if (p.level.showsVerifiedBadge) ...[
              const SizedBox(width: 6),
              const Icon(Icons.verified, color: AppColors.verified, size: 24),
            ],
          ]),
          const SizedBox(height: 8),
          if (p.rating != null || p.reviewCount > 0)
            Row(children: [
              const Icon(Icons.star, size: 18, color: AppColors.star),
              const SizedBox(width: 4),
              Text(p.rating == null ? '' : '${formatRating(p.rating!)} · ', style: t.bodyMedium),
              Text(Strings.t('publicProfile.reviewsCount', params: {'count': p.reviewCount}),
                  style: t.bodyMedium?.copyWith(color: AppColors.muted)),
            ]),
          if (p.quartier != null && p.quartier!.isNotEmpty) ...[
            const SizedBox(height: 4),
            Row(children: [
              const Icon(Icons.place_outlined, size: 18, color: AppColors.muted),
              const SizedBox(width: 4),
              Text(p.quartier!, style: t.bodyMedium?.copyWith(color: AppColors.muted)),
            ]),
          ],
          const SizedBox(height: 24),
          Text(Strings.t('publicProfile.offers'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800)),
          const SizedBox(height: 4),
          if (p.offers.isEmpty)
            Text(Strings.t('publicProfile.noOffers'), style: t.bodyMedium?.copyWith(color: AppColors.muted))
          else
            for (final o in p.offers) _offer(o, t),
          const SizedBox(height: 24),
          Text(Strings.t('publicProfile.reviews'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800)),
          const SizedBox(height: 4),
          if (_c.reviews.isEmpty && !_c.reviewsFailed)
            Text(Strings.t('publicProfile.noReviews'), style: t.bodyMedium?.copyWith(color: AppColors.muted))
          else
            for (final r in _c.reviews) _review(r, t),
          if (_c.reviewsFailed)
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(Strings.t('publicProfile.reviewsFailed'),
                  style: t.bodyMedium?.copyWith(color: AppColors.danger)),
            ),
          if (_c.hasMoreReviews || (_c.reviewsFailed && _c.reviews.isEmpty))
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton(
                key: const Key('reviews-more'),
                onPressed: _c.loadingMore
                    ? null
                    : (_c.reviews.isEmpty && _c.reviewsFailed ? _c.load : _c.loadMoreReviews),
                child: _c.loadingMore
                    ? const SizedBox(height: 18, width: 18, child: CircularProgressIndicator(strokeWidth: 2))
                    : Text(Strings.t(_c.reviewsFailed ? 'common.retry' : 'publicProfile.moreReviews')),
              ),
            ),
        ]);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(Strings.t('publicProfile.title'))),
        body: SafeArea(
          child: ListenableBuilder(listenable: _c, builder: (context, _) => _body(context)),
        ),
      );
}
