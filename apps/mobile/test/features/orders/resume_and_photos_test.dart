import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/media_urls.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/catalog/presentation/widgets/photo_gallery.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';
import 'package:servnova_mobile/features/offers/domain/item_draft.dart';
import 'package:servnova_mobile/features/offers/presentation/offer_items_controller.dart';
import 'package:servnova_mobile/features/orders/data/fake_order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/orders/presentation/order_form_controller.dart';
import 'package:servnova_mobile/features/orders/presentation/prestation_page.dart';

import '../offers/my_offers_test.dart' show StubMyOffers;
import 'order_screens_test.dart' show good, pump;

final _now = DateTime.utc(2026, 12, 18, 9);

Order _previous() => Order(
      id: 'o1',
      reference: 'CMD-2026-000001',
      offerId: 'off2',
      title: 'Lot de vaisselle',
      status: TransactionStatus.accepted,
      role: 'client',
      lines: const [
        OrderLine(itemId: 'i1', designation: 'Assiette', quantity: 4),
        OrderLine(itemId: 'i2', designation: 'Plat', quantity: 1),
      ],
      plannedPaymentMode: PaymentMode.mobileMoney,
      expiresAt: _now,
      handover: Handover.sellerDelivery,
      address: '12 rue Mbochi',
      locationId: 'loc1',
      locationName: 'Brazzaville',
      details: 'Le matin.',
    );

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('article photos (D75)', () {
    test('a link of the API is read from its origin; an absolute one stays', () {
      MediaUrls.configure(Uri.parse('http://localhost:5080/api/v1'));
      final item = OfferItem.fromJson({
        'id': 'i1',
        'designation': 'Assiette',
        'price': {'amount': 500, 'currency': 'XAF'},
        'available': true,
        'photoUrl': '/api/v1/files/content/abc',
      });
      expect(item.photoUrl, 'http://localhost:5080/api/v1/files/content/abc');
      expect(MediaUrls.resolve('https://cdn.test/x.png'), 'https://cdn.test/x.png');
      expect(MediaUrls.resolve(null), isNull);
      expect(item.copyWith(available: false).photoUrl, item.photoUrl);
    });

    test('a new photo or its removal is sent; nothing else changes', () {
      expect(const ItemChanges(photoFileId: 'f1').toJson(currency: 'XAF'), {'photoFileId': 'f1'});
      final removed = const ItemChanges(removePhoto: true).toJson(currency: 'XAF');
      expect(removed.containsKey('photoFileId'), isTrue);
      expect(removed['photoFileId'], isNull);
      expect(const ItemChanges().isEmpty, isTrue);
    });

    test('the photo is sent first, then linked to the new article; removing it sends null', () async {
      final repo = StubMyOffers();
      final c = OfferItemsController(repo, 'o1');
      final photo = PickedFile(name: 'assiette.png', bytes: Uint8List.fromList([1, 2, 3]));
      expect(await c.add(designation: 'Assiette', priceText: '500', available: true, photo: photo), isTrue);
      expect(repo.uploadedPhotos, ['assiette.png']);
      expect(repo.addedPhotos, ['f1']);
      expect(c.items.single.photoUrl, 'https://files.test/f1');

      expect(await c.edit(c.items.single, designation: 'Assiette', priceText: '500', removePhoto: true), isTrue);
      expect(repo.itemUpdates.last.changes.removePhoto, isTrue);
      expect(c.items.single.photoUrl, isNull);
    });

    testWidgets('the gallery writes the article, its price and its availability', (tester) async {
      await pump(
        tester,
        const Scaffold(
          body: PhotoGallery(urls: [
            'http://x.test/1.png',
            'http://x.test/2.png'
          ], captions: [
            GalleryCaption(title: 'Assiette', price: '500 FCFA', available: true),
            GalleryCaption(title: 'Plat', price: '2 000 FCFA', available: false),
          ]),
        ),
      );
      expect(find.text('Assiette'), findsOneWidget);
      expect(find.textContaining('Disponible'), findsOneWidget);
      expect(find.text('1 / 2'), findsOneWidget);
    });
  });

  group('resuming a revoked prestation (D75)', () {
    test('the form starts from the old order, keeps only available articles and sends the link', () async {
      final orders = FakeOrderRepository(now: () => _now, role: 'client');
      final c = OrderFormController(
        offer: good(),
        orders: orders,
        resume: ResumeOrder(prestationId: 'p9', prestationReference: 'SN-2026-000009', previous: _previous()),
      );
      expect(c.quantities, {'i1': 4}); // the dish is no longer available
      expect(c.handover, Handover.sellerDelivery);
      expect(c.address, '12 rue Mbochi');
      expect(c.location?.id, 'loc1');
      expect(c.paymentMode, PaymentMode.mobileMoney);
      expect(c.details, 'Le matin.');

      await c.submit();
      expect(orders.created.single.input.resumesPrestationId, 'p9');
      expect(orders.created.single.input.toJson()['resumesPrestationId'], 'p9');
    });

    test('who may resume: the client orders again, the provider proposes unless they revoked', () {
      Prestation p({required String role, String? revokedBy, DateTime? proposed}) => Prestation.fromJson({
            'id': 'p1',
            'reference': 'SN-1',
            'title': 'Fuite',
            'status': 'Revoquee',
            'role': role,
            'orderId': 'o1',
            'terms': const <String, dynamic>{},
            'revokedBy': revokedBy,
            if (proposed != null) 'resumeProposedAt': proposed.toIso8601String(),
          });
      expect(p(role: 'client', revokedBy: 'client').canOrderAgain, isTrue);
      expect(p(role: 'provider', revokedBy: 'client').canProposeResume, isTrue);
      expect(p(role: 'provider', revokedBy: 'system').canProposeResume, isTrue);
      expect(p(role: 'provider', revokedBy: 'provider').canProposeResume, isFalse);
      expect(p(role: 'provider', revokedBy: 'client', proposed: _now).canProposeResume, isFalse);
    });

    testWidgets('the provider proposes to resume once, then sees when they did', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'provider');
      final p = orders.seedPrestation(status: TransactionStatus.revoked, role: 'provider', orderId: 'o1', revokedBy: 'client');
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, now: () => _now));

      expect(find.text(Strings.t('orders.prestation.info.revokedProvider')), findsOneWidget);
      await tester.tap(find.byKey(const Key('prestation-proposeResume')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('prestation-proposeResume')), findsNothing);
      expect(find.textContaining('Vous avez proposé au client'), findsOneWidget);
    });

    testWidgets('the client orders again from the revoked prestation', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'client');
      final p = orders.seedPrestation(status: TransactionStatus.revoked, orderId: 'o1', revokedBy: 'provider');
      Prestation? asked;
      await pump(
        tester,
        PrestationPage(orders: orders, prestationId: p.id, now: () => _now, onOrderAgain: (x) async => asked = x),
      );
      await tester.tap(find.byKey(const Key('prestation-orderAgain')));
      await tester.pumpAndSettle();
      expect(asked?.id, p.id);
      expect(find.byKey(const Key('prestation-proposeResume')), findsNothing);
    });
  });

  test('money stays an integer in the copied article', () {
    const i = OfferItem(id: 'i', designation: 'A', available: true, price: Money(amount: 500, currency: 'XAF'));
    expect(i.copyWith(available: false).price?.amount, 500);
  });
}
