import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:servnova_mobile/core/api/api_client.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/provider/data/provider_repository.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';
import 'package:servnova_mobile/features/provider/presentation/profile_page.dart';
import 'package:servnova_mobile/features/provider/presentation/verification_request_controller.dart';

import '../../support/stub_catalog_repository.dart';
import '../../support/stub_space.dart';
import 'http_repositories_test.dart' show apiWith, json;

class StubFileSource implements FileSource {
  PickedFile? next;
  Object? error;
  int calls = 0;

  @override
  Future<PickedFile?> pick({bool imagesOnly = false}) async {
    calls++;
    if (error != null) throw error!;
    return next;
  }
}

PickedFile photo([String name = 'cni.jpg']) =>
    PickedFile(name: name, bytes: Uint8List.fromList([1, 2, 3, 4]));

http.Response problem(int status, String code) => http.Response(
      jsonEncode({'code': code}),
      status,
      headers: {'content-type': 'application/problem+json'},
    );

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('ApiClient.postMultipart (EP-024)', () {
    test('sends purpose + file as multipart with the bearer token', () async {
      final log = <http.Request>[];
      final api = ApiClient(
        baseUrl: Uri.parse('https://api.test/api/v1'),
        accessToken: () => 'tok',
        httpClient: MockClient((r) async {
          log.add(r);
          return json({'fileId': 'f1'}, 201);
        }),
      );
      final out = await api.postMultipart(
        '/files',
        FileUpload(
          field: 'file',
          filename: 'cni.jpg',
          bytes: Uint8List.fromList([65, 66, 67]),
          fields: const {'purpose': 'verification'},
        ),
      );
      expect(out, {'fileId': 'f1'});
      final r = log.single;
      expect(r.method, 'POST');
      expect(r.url.path, '/api/v1/files');
      expect(r.headers['Authorization'], 'Bearer tok');
      expect(r.headers['content-type'], startsWith('multipart/form-data; boundary='));
      expect(r.body, contains('name="purpose"'));
      expect(r.body, contains('verification'));
      expect(r.body, contains('name="file"; filename="cni.jpg"'));
      expect(r.body, contains('ABC'));
    });

    test('a 401 renews the token and sends the whole file again, once', () async {
      var token = 'old';
      final bodies = <String>[];
      final api = ApiClient(
        baseUrl: Uri.parse('https://api.test/api/v1'),
        accessToken: () => token,
        onUnauthorized: () async {
          token = 'new';
          return true;
        },
        httpClient: MockClient((r) async {
          bodies.add(r.body);
          if (r.headers['Authorization'] == 'Bearer old') return problem(401, 'TOKEN_EXPIRED');
          return json({'fileId': 'f2'}, 201);
        }),
      );
      final out = await api.postMultipart(
        '/files',
        FileUpload(field: 'file', filename: 'a.pdf', bytes: Uint8List.fromList([66, 66])),
      );
      expect(out, {'fileId': 'f2'});
      expect(bodies, hasLength(2));
      expect(bodies.last, contains('filename="a.pdf"'));
    });

    test('413 and 415 become ApiException with the contract code', () async {
      for (final (status, code) in [(413, 'FILE_TOO_LARGE'), (415, 'FILE_TYPE_NOT_ALLOWED')]) {
        final api = apiWith((r) async => problem(status, code), []);
        await expectLater(
          api.postMultipart(
            '/files',
            FileUpload(field: 'file', filename: 'x', bytes: Uint8List(1)),
          ),
          throwsA(isA<ApiException>()
              .having((e) => e.status, 'status', status)
              .having((e) => e.code, 'code', code)),
        );
      }
    });
  });

  group('HttpProviderRepository.requestVerification (EP-024 then EP-017)', () {
    test('uploads the file, then posts type + fileId', () async {
      final log = <http.Request>[];
      final repo = HttpProviderRepository(apiWith((r) async {
        if (r.url.path.endsWith('/files')) return json({'fileId': 'f9'}, 201);
        return json({'id': 'v1', 'type': 'Identite', 'status': 'EnAttente'}, 201);
      }, log));

      await repo.requestVerification(type: VerificationType.identity, file: photo());

      expect(log, hasLength(2));
      expect(log[0].url.path, '/api/v1/files');
      expect(log[0].body, contains('name="purpose"'));
      expect(log[1].method, 'POST');
      expect(log[1].url.path, '/api/v1/providers/me/verifications');
      expect(jsonDecode(log[1].body), {'type': 'Identite', 'fileId': 'f9'});
    });

    test('wire values of the types; the phone is never sent', () async {
      expect(VerificationType.identity.wire, 'Identite');
      expect(VerificationType.activity.wire, 'Activite');
      expect(VerificationType.other.wire, 'Autre');
      expect(VerificationType.phone.wire, isNull);
      final repo = HttpProviderRepository(apiWith((r) async => json({}), []));
      await expectLater(
        repo.requestVerification(type: VerificationType.phone, file: photo()),
        throwsA(isA<ArgumentError>()),
      );
    });

    test('an upload answer without fileId stops before EP-017 (UNKNOWN)', () async {
      final log = <http.Request>[];
      final repo = HttpProviderRepository(apiWith((r) async => json({'oops': 1}, 201), log));
      await expectLater(
        repo.requestVerification(type: VerificationType.identity, file: photo()),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'UNKNOWN')),
      );
      expect(log, hasLength(1));
    });

    test('FILE_NOT_OWNED and VERIFICATION_PENDING of EP-017 reach the caller', () async {
      for (final (status, code) in [(403, 'FILE_NOT_OWNED'), (409, 'VERIFICATION_PENDING')]) {
        final repo = HttpProviderRepository(apiWith((r) async {
          if (r.url.path.endsWith('/files')) return json({'fileId': 'f'}, 201);
          return problem(status, code);
        }, []));
        await expectLater(
          repo.requestVerification(type: VerificationType.identity, file: photo()),
          throwsA(isA<ApiException>().having((e) => e.code, 'code', code)),
        );
      }
    });
  });

  group('VerificationRequestController', () {
    test('pick keeps the chosen file; cancel keeps the previous one', () async {
      final src = StubFileSource()..next = photo();
      final c = VerificationRequestController(
        provider: StubSpace(),
        files: src,
        type: VerificationType.identity,
      );
      await c.pick();
      expect(c.file?.name, 'cni.jpg');
      src.next = null;
      await c.pick();
      expect(c.file?.name, 'cni.jpg');
    });

    test('a picker error is shown, not thrown', () async {
      final src = StubFileSource()..error = StateError('boom');
      final c = VerificationRequestController(
        provider: StubSpace(),
        files: src,
        type: VerificationType.identity,
      );
      await c.pick();
      expect(c.file, isNull);
      expect(c.failure?.code, 'UNKNOWN');
    });

    test('send without a file does nothing; with a file it calls the repository', () async {
      final s = StubSpace();
      final src = StubFileSource()..next = photo();
      final c = VerificationRequestController(
        provider: s,
        files: src,
        type: VerificationType.activity,
      );
      expect(await c.send(), isFalse);
      expect(c.missingFile, isTrue);
      expect(s.verificationRequests, isEmpty);

      await c.pick();
      expect(c.missingFile, isFalse);
      expect(await c.send(), isTrue);
      expect(s.verificationRequests.single.type, VerificationType.activity);
      expect(s.verificationRequests.single.file.name, 'cni.jpg');
      expect(c.busy, isFalse);
    });

    test('an empty file is refused locally (no call)', () async {
      final s = StubSpace();
      final src = StubFileSource()..next = PickedFile(name: 'v.pdf', bytes: Uint8List(0));
      final c = VerificationRequestController(
        provider: s,
        files: src,
        type: VerificationType.identity,
      );
      await c.pick();
      expect(await c.send(), isFalse);
      expect(c.emptyFile, isTrue);
      expect(s.verificationRequests, isEmpty);
    });

    test('a server refusal keeps the file so the user can retry', () async {
      final s = StubSpace()..verificationError = ApiException(status: 415, code: 'FILE_TYPE_NOT_ALLOWED');
      final src = StubFileSource()..next = photo();
      final c = VerificationRequestController(
        provider: s,
        files: src,
        type: VerificationType.identity,
      );
      await c.pick();
      expect(await c.send(), isFalse);
      expect(c.failure?.code, 'FILE_TYPE_NOT_ALLOWED');
      expect(c.file, isNotNull);
      s.verificationError = null;
      expect(await c.send(), isTrue);
      expect(c.failure, isNull);
    });
  });

  group('profile page', () {
    Future<void> pumpProfile(WidgetTester tester, StubSpace s, FileSource? files) async {
      tester.view.physicalSize = const Size(800, 3000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(MaterialApp(
        theme: AppTheme.light(),
        home: ProviderProfilePage(
          provider: s,
          account: s,
          catalog: StubCatalogRepository(),
          fileSource: files,
        ),
      ));
      await tester.pumpAndSettle();
    }

    testWidgets('no file source: no request button', (tester) async {
      await pumpProfile(tester, StubSpace(), null);
      expect(find.widgetWithText(TextButton, 'Non fournie'), findsNothing);
    });

    testWidgets('identity request: pick, send, the row becomes "En attente"', (tester) async {
      final s = StubSpace();
      final src = StubFileSource()..next = photo('piece.png');
      await pumpProfile(tester, s, src);

      await tester.tap(find.widgetWithText(TextButton, 'Non fournie').first);
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('verification-pick')), findsOneWidget);
      expect(find.byType(Tooltip), findsWidgets); // help tooltip

      await tester.tap(find.byKey(const Key('verification-pick')));
      await tester.pumpAndSettle();
      expect(find.text('piece.png'), findsOneWidget);

      await tester.tap(find.byKey(const Key('verification-send')));
      await tester.pumpAndSettle();

      expect(s.verificationRequests.single.type, VerificationType.identity);
      expect(find.byKey(const Key('verification-send')), findsNothing); // sheet closed
      expect(find.text('Demande envoyée.'), findsOneWidget);
    });

    testWidgets('a refused file shows the contract message and keeps the sheet open', (tester) async {
      final s = StubSpace()..verificationError = ApiException(status: 413, code: 'FILE_TOO_LARGE');
      final src = StubFileSource()..next = photo();
      await pumpProfile(tester, s, src);

      await tester.tap(find.widgetWithText(TextButton, 'Non fournie').first);
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('verification-pick')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('verification-send')));
      await tester.pumpAndSettle();

      expect(find.text(Strings.error('FILE_TOO_LARGE')), findsOneWidget);
      expect(find.byKey(const Key('verification-send')), findsOneWidget);
    });
  });
}
