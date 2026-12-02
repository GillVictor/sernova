import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:servnova_mobile/core/api/api_client.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/catalog/data/http_catalog_repository.dart';

HttpCatalogRepository repo(Future<http.Response> Function(http.Request) h, List<http.Request> log) =>
    HttpCatalogRepository(ApiClient(
      baseUrl: Uri.parse('https://api.test/api/v1'),
      httpClient: MockClient((r) async {
        log.add(r);
        return h(r);
      }),
    ));

http.Response ok(Object body) => http.Response.bytes(utf8.encode(jsonEncode(body)), 200,
    headers: {'content-type': 'application/json; charset=utf-8'});

void main() {
  test('EP-019: GET /providers/{id}, the id is encoded, no token needed', () async {
    final log = <http.Request>[];
    final p = await repo((r) async => ok({'businessName': 'Jean', 'level': 'N1'}), log)
        .fetchProviderProfile('p 1/2');
    expect(log.single.method, 'GET');
    expect(log.single.url.toString(), 'https://api.test/api/v1/providers/p%201%2F2');
    expect(log.single.headers.containsKey('authorization'), isFalse);
    expect(p.businessName, 'Jean');
  });

  test('EP-019: a malformed body becomes UNKNOWN', () {
    expect(
      repo((r) async => ok(['not', 'an', 'object']), []).fetchProviderProfile('p1'),
      throwsA(isA<ApiException>().having((e) => e.code, 'code', 'UNKNOWN')),
    );
  });

  test('EP-019: NOT_FOUND (404) keeps its status', () {
    expect(
      repo((r) async => http.Response(jsonEncode({'status': 404, 'code': 'NOT_FOUND'}), 404,
          headers: {'content-type': 'application/problem+json'}), []).fetchProviderProfile('p1'),
      throwsA(isA<ApiException>().having((e) => e.status, 'status', 404)),
    );
  });

  test('EP-020: GET /providers/{id}/reviews with limit and cursor', () async {
    final log = <http.Request>[];
    final page = await repo((r) async => ok({'items': [], 'nextCursor': 'c3'}), log)
        .fetchProviderReviews('p1', limit: 10, cursor: 'c2');
    expect(log.single.url.path, '/api/v1/providers/p1/reviews');
    expect(log.single.url.queryParameters, {'limit': '10', 'cursor': 'c2'});
    expect(page.nextCursor, 'c3');
  });

  test('EP-020: no cursor on the first page', () async {
    final log = <http.Request>[];
    await repo((r) async => ok({'items': []}), log).fetchProviderReviews('p1');
    expect(log.single.url.queryParameters, {'limit': '20'});
  });
}
