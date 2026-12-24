import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../catalog/presentation/catalog_format.dart';
import '../data/my_offers_repository.dart';
import '../domain/my_offer.dart';
import 'my_offers_controller.dart';

/// "Mes offres" (UC03, EP-030, EP-028, EP-029). [onCreate] shows the
/// "Nouvelle offre" button (hidden while null); it answers true when an offer
/// was created, and the list is then reloaded.
class MyOffersPage extends StatefulWidget {
  const MyOffersPage({super.key, required this.repository, this.onCreate, this.onOpenItems});

  final MyOffersRepository repository;
  final Future<bool?> Function()? onCreate;

  /// Opens the items of a goods offer; the "Articles" button is hidden while null.
  final void Function(MyOffer offer)? onOpenItems;

  @override
  State<MyOffersPage> createState() => _MyOffersPageState();
}

class _MyOffersPageState extends State<MyOffersPage> {
  late final MyOffersController _c = MyOffersController(widget.repository);

  @override
  void initState() {
    super.initState();
    _c.load();
  }

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  Future<void> _create() async {
    final created = await widget.onCreate!();
    if (created == true && mounted) await _c.setFilter(null);
  }

  Future<void> _confirmDeactivate(MyOffer o) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(Strings.t('offers.mine.deactivate.title')),
        content: Text(Strings.t('offers.mine.deactivate.body', params: {'title': o.title})),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: Text(Strings.t('offers.mine.deactivate.cancel')),
          ),
          FilledButton(
            key: const Key('offer-deactivate-confirm'),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text(Strings.t('offers.mine.deactivate.confirm')),
          ),
        ],
      ),
    );
    if (yes == true) await _c.deactivate(o.id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(
          backgroundColor: AppColors.surface,
          automaticallyImplyLeading: false,
          title: Text(Strings.t('offers.mine.title'),
              style: const TextStyle(fontWeight: FontWeight.w800)),
        ),
        floatingActionButton: widget.onCreate == null
            ? null
            : FloatingActionButton.extended(
                key: const Key('offers-create'),
                onPressed: _create,
                icon: const Icon(Icons.add),
                label: Text(Strings.t('offers.mine.create')),
              ),
        body: ListenableBuilder(
          listenable: _c,
          builder: (context, _) => Column(children: [
            _Filters(c: _c),
            if (_c.actionFailure != null)
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
                child: Text(
                  Strings.error(_c.actionFailure!.code,
                      retryAfterSeconds: _c.actionFailure!.retryAfterSeconds),
                  key: const Key('offers-action-error'),
                  style: const TextStyle(color: AppColors.danger),
                ),
              ),
            Expanded(child: _body()),
          ]),
        ),
      );

  Widget _body() {
    switch (_c.status) {
      case MyOffersStatus.loading:
        return const Center(child: CircularProgressIndicator());
      case MyOffersStatus.error:
        return Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              Text(Strings.error(_c.failure!.code, retryAfterSeconds: _c.failure!.retryAfterSeconds),
                  textAlign: TextAlign.center),
              const SizedBox(height: 12),
              OutlinedButton(
                key: const Key('offers-retry'),
                onPressed: _c.load,
                child: Text(Strings.t('offers.mine.retry')),
              ),
            ]),
          ),
        );
      case MyOffersStatus.ready:
        if (_c.items.isEmpty) {
          return Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Text(Strings.t('offers.mine.empty'),
                  textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted)),
            ),
          );
        }
        return ListView(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 96),
          children: [
            for (final o in _c.items) _OfferCard(
                offer: o,
                c: _c,
                onDeactivate: _confirmDeactivate,
                onOpenItems: widget.onOpenItems,
              ),
            if (_c.moreFailure != null)
              Text(Strings.t('offers.mine.moreFailed'), style: const TextStyle(color: AppColors.muted)),
            if (_c.hasMore)
              TextButton(
                key: const Key('offers-more'),
                onPressed: _c.loadingMore ? null : _c.loadMore,
                child: Text(Strings.t('offers.mine.more')),
              ),
          ],
        );
    }
  }
}

class _Filters extends StatelessWidget {
  const _Filters({required this.c});
  final MyOffersController c;

  @override
  Widget build(BuildContext context) => SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
        child: Row(children: [
          for (final s in const [
            null,
            OfferStatus.draft,
            OfferStatus.underReview,
            OfferStatus.published,
            OfferStatus.deactivated,
          ])
            Padding(
              padding: const EdgeInsets.only(right: 8),
              child: ChoiceChip(
                key: Key('offers-filter-${s?.wire ?? 'all'}'),
                label: Text(Strings.t('offers.mine.filters.${s?.wire ?? 'all'}')),
                selected: c.filter == s,
                onSelected: (_) => c.setFilter(s),
              ),
            ),
        ]),
      );
}

class _OfferCard extends StatelessWidget {
  const _OfferCard({
    required this.offer,
    required this.c,
    required this.onDeactivate,
    this.onOpenItems,
  });
  final MyOffer offer;
  final MyOffersController c;
  final Future<void> Function(MyOffer) onDeactivate;
  final void Function(MyOffer)? onOpenItems;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final busy = c.busyId == offer.id;
    final price = priceDisplay(offer.pricingMode, offer.price).text;
    final meta = [
      if (offer.categoryName != null) offer.categoryName!,
      price,
      if (modalityLabel(offer.modality) != null) modalityLabel(offer.modality)!,
    ].join(' · ');
    return Card(
      margin: const EdgeInsets.only(top: 12),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            Expanded(
              child: Text(offer.title,
                  style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
            ),
            const SizedBox(width: 8),
            _StatusChip(offer.status),
          ]),
          const SizedBox(height: 4),
          Text(meta, style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          if (offer.status == OfferStatus.underReview)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text(Strings.t('offers.mine.reviewPending'),
                  style: t.bodySmall?.copyWith(color: const Color(0xFFB45309))),
            ),
          if (offer.status == OfferStatus.draft && offer.rejectionReason != null)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text(Strings.t('offers.mine.rejected', params: {'reason': offer.rejectionReason!}),
                  style: t.bodySmall?.copyWith(color: AppColors.danger)),
            ),
          const SizedBox(height: 8),
          Wrap(alignment: WrapAlignment.end, spacing: 8, children: [
            if (offer.isGood && onOpenItems != null)
              TextButton(
                key: Key('offer-items-${offer.id}'),
                onPressed: () => onOpenItems!(offer),
                child: Text(Strings.t('offers.mine.items')),
              ),
            switch (offer.status) {
              OfferStatus.published || OfferStatus.underReview => OutlinedButton(
                  key: Key('offer-deactivate-${offer.id}'),
                  onPressed: busy ? null : () => onDeactivate(offer),
                  child: Text(Strings.t('offers.mine.deactivate.action')),
                ),
              OfferStatus.draft || OfferStatus.deactivated => FilledButton(
                  key: Key('offer-publish-${offer.id}'),
                  onPressed: busy ? null : () => c.publish(offer.id),
                  child: busy
                      ? const SizedBox(
                          height: 18, width: 18, child: CircularProgressIndicator(strokeWidth: 2))
                      : Text(Strings.t('offers.mine.publish')),
                ),
              OfferStatus.unknown => const SizedBox.shrink(),
            },
          ]),
        ]),
      ),
    );
  }
}

class _StatusChip extends StatelessWidget {
  const _StatusChip(this.status);
  final OfferStatus status;

  @override
  Widget build(BuildContext context) {
    final (key, color) = switch (status) {
      OfferStatus.published => ('published', AppColors.success),
      OfferStatus.draft => ('draft', AppColors.muted),
      OfferStatus.underReview => ('underReview', const Color(0xFFB45309)),
      OfferStatus.deactivated => ('deactivated', AppColors.danger),
      OfferStatus.unknown => ('unknown', AppColors.muted),
    };
    return Text(Strings.t('offers.mine.status.$key'),
        style: TextStyle(color: color, fontWeight: FontWeight.w700));
  }
}
