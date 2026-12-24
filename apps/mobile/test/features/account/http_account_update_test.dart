import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:servnova_mobile/core/api/api_client.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/account/data/account_repository.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';

HttpAccountRepository repo(Future<http.Response> Function(http.Request) h, List<http.Request> log) => HttpAccountRepository(ApiClient(
      baseUrl: Uri.parse('https://api.test/api/v1'),
      httpClient: MockClient((r) async {
        log.add(r);
        return h(r);
      }),
    ));

void main() {
  test('EP-010: PATCH /users/me with only the changes; the 200 body is not read', () async {
    final log = <http.Request>[];
    await repo(
            (r) async => http.Response(jsonEncode({'displayName': 'x'}), 200, headers: {
                  'content-type': 'application/json',
                }),
            log)
        .updateMe(const AccountChanges({'displayName': 'Awa Nzila'}));
    expect(log.single.method, 'PATCH');
    expect(log.single.url.toString(), 'https://api.test/api/v1/users/me');
    expect(jsonDecode(log.single.body), {'displayName': 'Awa Nzila'});
  });

  test('EP-010: a 422 keeps its field errors', () {
    expect(
      repo(
          (r) async => http.Response(
                jsonEncode({
                  'status': 422,
                  'code': 'VALIDATION_FAILED',
                  'errors': [
                    {'field': 'email', 'code': 'INVALID'}
                  ],
                }),
                422,
                headers: {'content-type': 'application/problem+json'},
              ),
          []).updateMe(const AccountChanges({'email': 'bad'})),
      throwsA(isA<ApiException>().having((e) => e.fieldErrors.single.field, 'field', 'email')),
    );
  });
}
