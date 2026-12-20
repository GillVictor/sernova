// Live check of the HTTP repositories against a running backend (lot 1b).
// Skipped unless LIVE_API_BASE_URL, LIVE_PHONE and LIVE_PASSWORD are set, e.g.
//   LIVE_API_BASE_URL=http://localhost:5080/api/v1 LIVE_PHONE=+242060000001 \
//   LIVE_PASSWORD=... flutter test test/live
// The account must exist and be verified; it becomes a provider if it is not one.
@Tags(['live'])
library;

import 'dart:io';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_client.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/account/data/account_repository.dart';
import 'package:servnova_mobile/features/auth/data/auth_repository.dart';
import 'package:servnova_mobile/features/catalog/data/http_catalog_repository.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/provider/data/provider_repository.dart';
import 'package:servnova_mobile/features/provider/domain/provider_activation.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';

void main() {
  final env = Platform.environment;
  final base = env['LIVE_API_BASE_URL'] ?? '';
  final phone = env['LIVE_PHONE'] ?? '';
  final password = env['LIVE_PASSWORD'] ?? '';
  final skip = base.isEmpty || phone.isEmpty || password.isEmpty ? 'LIVE_API_BASE_URL not set' : null;

  test('sign in, account, catalog, provider profile and services against the real API', () async {
    String? token;
    final api = ApiClient(baseUrl: Uri.parse(base), allowInsecure: true, accessToken: () => token);
    final auth = HttpAuthRepository(api);
    final account = HttpAccountRepository(api);
    final catalog = HttpCatalogRepository(api);
    final provider = HttpProviderRepository(api);

    final tokens = await auth.login(phone: phone, password: password);
    token = tokens.accessToken;

    final renewed = await auth.refresh(tokens.refreshToken);
    token = renewed.accessToken;
    final fresh = renewed; // reuse detection is covered by the backend tests (D47)

    final me = await account.fetchMe();
    expect(me.displayName, isNotEmpty);

    final tree = await catalog.fetchCategories();
    CategoryNode? find(List<CategoryNode> nodes, String name) {
      for (final n in nodes) {
        if (n.name == name) return n;
        final hit = find(n.children, name);
        if (hit != null) return hit;
      }
      return null;
    }

    final plumbing = find(tree, 'Plomberie')!;
    final cleaning = find(tree, 'Ménage et repassage')!;
    expect(await catalog.fetchCategoryAttributes(plumbing.id), isA<List>());

    final cities = await catalog.searchLocations(countryCode: 'CG', q: 'Brazza');
    expect(cities, isNotEmpty);

    if (me.providerStatus != ProviderStatus.active) {
      await provider.activate(ProviderActivation(
        businessName: 'Démo Plomberie',
        workLocationId: cities.first.id,
        coverageMode: CoverageMode.city,
        serviceIds: [plumbing.id],
      ));
    }
    await provider.setServices([plumbing.id, cleaning.id]);
    final profile = await provider.fetchProfile();
    expect(profile.services.map((s) => s.id), containsAll([plumbing.id, cleaning.id]));
    expect(profile.workLocation, isNotNull);

    final updated = await provider.updateProfile(const ProfileChanges({'description': 'Dépannage rapide à Brazzaville.'}));
    expect(updated.description, 'Dépannage rapide à Brazzaville.');

    final raw = await api.getJson('/providers/me') as Map<String, dynamic>;
    final public = await catalog.fetchProviderProfile(raw['userId'] as String);
    expect(public.businessName, profile.businessName);

    await expectLater(
      provider.setServices([for (final n in tree.expand((r) => r.children).take(4)) n.id]),
      throwsA(isA<ApiException>().having((e) => e.code, 'code', 'SERVICE_LIMIT_EXCEEDED')),
    );

    // A minimal valid PNG as identity paper.
    final png = Uint8List.fromList([
      0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4,
      0x89, //
      0, 0, 0, 0x0D, 0x49, 0x44, 0x41, 0x54, 0x78, 0x9C, 0x63, 0, 1, 0, 0, 5, 0, 1, 0x0D, 0x0A, 0x2D, 0xB4, 0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE,
      0x42, 0x60, 0x82,
    ]);
    final before = await provider.fetchVerifications();
    if (!before.any((v) => v.state == ValidationState.pending && v.type == VerificationType.identity)) {
      await provider.requestVerification(type: VerificationType.identity, file: PickedFile(name: 'cni.png', bytes: png));
    }
    final after = await provider.fetchVerifications();
    expect(after.any((v) => v.type == VerificationType.identity && v.state == ValidationState.pending), isTrue);

    await auth.logout(fresh.refreshToken);
  }, skip: skip);
}
