import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:servnova_mobile/core/api/api_client.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/auth/data/auth_repository.dart';

HttpAuthRepository repo(MockClient mock) => HttpAuthRepository(ApiClient(
      baseUrl: Uri.parse('https://api.test/api/v1'),
      httpClient: mock,
    ));

http.Response problem(int status, String code) => http.Response(
      jsonEncode({'status': status, 'code': code}),
      status,
      headers: {'content-type': 'application/problem+json'},
    );

void main() {
  test('EP-007: POSTs the phone to /auth/password/forgot and accepts 204', () async {
    late http.Request seen;
    await repo(MockClient((req) async {
      seen = req;
      return http.Response('', 204);
    })).forgotPassword('+242061234567');
    expect(seen.method, 'POST');
    expect(seen.url.toString(), 'https://api.test/api/v1/auth/password/forgot');
    expect(jsonDecode(seen.body), {'phone': '+242061234567'});
  });

  test('EP-007: RATE_LIMITED keeps its code', () {
    expect(
      repo(MockClient((_) async => problem(429, 'RATE_LIMITED'))).forgotPassword('+242061234567'),
      throwsA(isA<ApiException>().having((e) => e.code, 'code', 'RATE_LIMITED')),
    );
  });

  test('EP-008: POSTs phone, code and newPassword to /auth/password/reset and accepts 204', () async {
    late http.Request seen;
    await repo(MockClient((req) async {
      seen = req;
      return http.Response('', 204);
    })).resetPassword(phone: '+242061234567', code: '123456', newPassword: 'new-pw');
    expect(seen.url.toString(), 'https://api.test/api/v1/auth/password/reset');
    expect(jsonDecode(seen.body), {'phone': '+242061234567', 'code': '123456', 'newPassword': 'new-pw'});
  });

  for (final code in ['CODE_INVALID', 'CODE_EXPIRED']) {
    test('EP-008: $code (422) keeps its code', () {
      expect(
        repo(MockClient((_) async => problem(422, code)))
            .resetPassword(phone: '+242061234567', code: '1', newPassword: 'x'),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', code)),
      );
    });
  }
}
