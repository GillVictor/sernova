import '../../../core/api/api_client.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/api/routes.dart';
import '../../../core/files/picked_file.dart';
import '../domain/provider_activation.dart';
import '../domain/provider_models.dart';

/// Own professional profile (UC02). Authenticated, role Prestataire.
abstract class ProviderRepository {
  /// EP-011 `POST /users/me/provider`: turns on the provider capacity. The
  /// 201 body (providerProfile) is not read: the app reloads the account.
  Future<void> activate(ProviderActivation activation);

  /// EP-016 `PUT /providers/me/services`: replaces the services of activity (1 to
  /// 3). SERVICE_LIMIT_EXCEEDED / CATEGORY_INACTIVE (422). The 200 body is not read.
  Future<void> setServices(List<String> serviceIds);

  /// EP-014 `GET /providers/me`.
  Future<ProviderProfile> fetchProfile();

  /// EP-015 `PATCH /providers/me`: only the changed fields.
  Future<ProviderProfile> updateProfile(ProfileChanges changes);

  /// EP-018 `GET /providers/me/verifications`.
  Future<List<VerificationRecord>> fetchVerifications();

  /// EP-024 `POST /files` (multipart) then EP-017 `POST /providers/me/verifications`
  /// `{type, fileId}`. FILE_TOO_LARGE (413), FILE_TYPE_NOT_ALLOWED (415),
  /// FILE_NOT_OWNED (403), VERIFICATION_PENDING (409). The 201 body is not read:
  /// the app reloads EP-018. The phone type is never sent (ArgumentError).
  Future<void> requestVerification({required VerificationType type, required PickedFile file});
}

class HttpProviderRepository implements ProviderRepository {
  HttpProviderRepository(this._api);
  final ApiClient _api;

  @override
  Future<void> activate(ProviderActivation activation) async {
    await _api.postJson(ApiRoutes.activateProvider, body: activation.toJson());
  }

  @override
  Future<void> setServices(List<String> serviceIds) async {
    await _api.putJson(ApiRoutes.myServices, body: {'serviceIds': serviceIds});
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

  /// Value of `purpose` for EP-024: assumption OP-60.
  static const filePurpose = 'verification';

  @override
  Future<void> requestVerification({required VerificationType type, required PickedFile file}) async {
    final wire = type.wire;
    if (wire == null) throw ArgumentError.value(type, 'type', 'not requestable');
    final uploaded = await _api.postMultipart(
      ApiRoutes.files,
      FileUpload(
        field: 'file',
        filename: file.name,
        bytes: file.bytes,
        fields: const {'purpose': filePurpose},
      ),
    );
    final fileId = uploaded is Map<String, dynamic> ? uploaded['fileId'] : null;
    if (fileId is! String || fileId.isEmpty) {
      throw ApiException(status: 201, code: 'UNKNOWN');
    }
    await _api.postJson(ApiRoutes.myVerifications, body: {'type': wire, 'fileId': fileId});
  }

  @override
  Future<List<VerificationRecord>> fetchVerifications() async {
    final body = await _api.getJson(ApiRoutes.myVerifications);
    return parseBody(() => [
          for (final e in body as List) VerificationRecord.fromJson(e as Map<String, dynamic>),
        ]);
  }
}
