import '../../../core/api/api_client.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../domain/provider_activation.dart';
import '../domain/provider_models.dart';

/// Own professional profile (UC02). Authenticated, role Prestataire.
abstract class ProviderRepository {
  /// EP-011 `POST /users/me/provider`: turns on the provider capacity. The
  /// 201 body (providerProfile) is not read: the app reloads the account.
  Future<void> activate(ProviderActivation activation);

  /// EP-016 `PUT /providers/me/domains`: replaces the domains of activity (1 to
  /// 5). DOMAIN_LIMIT_EXCEEDED / CATEGORY_INACTIVE (422). The 200 body is not read.
  Future<void> setDomains(List<String> categoryIds);

  /// EP-014 `GET /providers/me`.
  Future<ProviderProfile> fetchProfile();

  /// EP-015 `PATCH /providers/me`: only the changed fields.
  Future<ProviderProfile> updateProfile(ProfileChanges changes);

  /// EP-018 `GET /providers/me/verifications`.
  Future<List<VerificationRecord>> fetchVerifications();
}

class HttpProviderRepository implements ProviderRepository {
  HttpProviderRepository(this._api);
  final ApiClient _api;

  @override
  Future<void> activate(ProviderActivation activation) async {
    await _api.postJson(ApiRoutes.activateProvider, body: activation.toJson());
  }

  @override
  Future<void> setDomains(List<String> categoryIds) async {
    await _api.putJson(ApiRoutes.myDomains, body: {'categoryIds': categoryIds});
  }

  @override
  Future<ProviderProfile> fetchProfile() async {
    final body = await _api.getJson(ApiRoutes.myProvider);
    return parseBody(() => ProviderProfile.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<ProviderProfile> updateProfile(ProfileChanges changes) async {
    final body = await _api.patchJson(ApiRoutes.myProvider, body: changes.values);
    return parseBody(() => ProviderProfile.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<List<VerificationRecord>> fetchVerifications() async {
    final body = await _api.getJson(ApiRoutes.myVerifications);
    return parseBody(() => [
          for (final e in body as List) VerificationRecord.fromJson(e as Map<String, dynamic>),
        ]);
  }
}
