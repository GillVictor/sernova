import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:http/http.dart' as http;

import 'api_exception.dart';

/// Returns the current access token, or null when signed out.
/// This client only attaches whatever token it is given; sign-in and rotation
/// live in the session (features/auth).
typedef AccessTokenProvider = FutureOr<String?> Function();

/// Called after a 401 on a request that carried a token. Returns true when the
/// access token was renewed (the request is then sent once more).
typedef UnauthorizedHandler = Future<bool> Function();

/// A file sent as `multipart/form-data` (EP-024): one binary part plus text fields.
class FileUpload {
  const FileUpload({
    required this.field,
    required this.filename,
    required this.bytes,
    this.fields = const {},
  });
  final String field;
  final String filename;
  final Uint8List bytes;
  final Map<String, String> fields;
}

/// Minimal JSON client for /api/v1.
class ApiClient {
  ApiClient({
    required Uri baseUrl,
    http.Client? httpClient,
    this.timeout = const Duration(seconds: 15),
    bool allowInsecure = false,
    this.accessToken,
    this.onUnauthorized,
  })  : _baseUrl = _normalize(baseUrl),
        _http = httpClient ?? http.Client() {
    if (_baseUrl.scheme != 'https' && !allowInsecure) {
      throw const ConfigException();
    }
  }

  final Uri _baseUrl;
  final http.Client _http;
  final Duration timeout;
  final AccessTokenProvider? accessToken;
  final UnauthorizedHandler? onUnauthorized;

  static Uri _normalize(Uri u) {
    final path = u.path.endsWith('/') ? u.path.substring(0, u.path.length - 1) : u.path;
    return u.replace(path: path);
  }

  Future<Object?> getJson(String path, {Map<String, String> query = const {}}) => _send('GET', path, query: query);

  /// [headers] carries e.g. `Idempotency-Key` (EP-051) or `If-Match`.
  Future<Object?> postJson(String path, {Object? body, Map<String, String> headers = const {}}) => _send('POST', path, body: body, headers: headers);

  Future<Object?> patchJson(String path, {Object? body}) => _send('PATCH', path, body: body);

  Future<Object?> putJson(String path, {Object? body}) => _send('PUT', path, body: body);

  Future<Object?> delete(String path) => _send('DELETE', path);

  /// Multipart upload (EP-024). Same token and 401 handling as the JSON calls;
  /// the answer is JSON. The time limit is longer than for a JSON call.
  Future<Object?> postMultipart(String path, FileUpload upload) => _send('POST', path, upload: upload);

  /// Sends the request; on a 401 for a request that carried a token, asks
  /// [onUnauthorized] to renew it and tries once more. Routes under `/auth/`
  /// are never retried (a wrong password is a 401 too, and a renewal must not
  /// trigger another renewal).
  Future<Object?> _send(
    String method,
    String path, {
    Map<String, String> query = const {},
    Object? body,
    FileUpload? upload,
    Map<String, String> headers = const {},
  }) async {
    final hadToken = ((await accessToken?.call()) ?? '').isNotEmpty;
    try {
      return await _sendOnce(method, path, query: query, body: body, upload: upload, headers: headers);
    } on ApiException catch (e) {
      final renew = onUnauthorized;
      if (e.status != 401 || !hadToken || renew == null || path.startsWith('/auth/')) rethrow;
      if (!await renew()) rethrow;
      return _sendOnce(method, path, query: query, body: body, upload: upload, headers: headers);
    }
  }

  Future<Object?> _sendOnce(
    String method,
    String path, {
    Map<String, String> query = const {},
    Object? body,
    FileUpload? upload,
    Map<String, String> headers = const {},
  }) async {
    final uri = _baseUrl.replace(
      path: '${_baseUrl.path}$path',
      queryParameters: query.isEmpty ? null : query,
    );
    // A multipart request can be sent only once: it is rebuilt on each attempt.
    final http.BaseRequest req;
    if (upload != null) {
      req = http.MultipartRequest(method, uri)
        ..fields.addAll(upload.fields)
        ..files.add(http.MultipartFile.fromBytes(
          upload.field,
          upload.bytes,
          filename: upload.filename,
        ));
    } else {
      final json = http.Request(method, uri);
      if (body != null) {
        json.headers['Content-Type'] = 'application/json; charset=utf-8';
        json.body = jsonEncode(body);
      }
      req = json;
    }
    req.headers.addAll(headers);
    req.headers['Accept'] = 'application/json';
    req.headers['Accept-Language'] = 'fr';
    final token = await accessToken?.call();
    if (token != null && token.isNotEmpty) {
      req.headers['Authorization'] = 'Bearer $token';
    }

    final http.Response res;
    try {
      res = await _http.send(req).then(http.Response.fromStream).timeout(upload == null ? timeout : timeout * 4);
    } on TimeoutException {
      throw const NetworkException();
    } on http.ClientException {
      throw const NetworkException();
    } catch (_) {
      // SocketException etc. (dart:io is avoided to stay web-safe).
      throw const NetworkException();
    }

    if (res.statusCode >= 400) throw _toApiException(res);
    if (res.bodyBytes.isEmpty) return null; // 204
    try {
      return jsonDecode(utf8.decode(res.bodyBytes));
    } on FormatException {
      throw ApiException(status: res.statusCode, code: 'UNKNOWN');
    }
  }

  ApiException _toApiException(http.Response res) {
    String code = 'UNKNOWN';
    String? traceId;
    var fieldErrors = <FieldError>[];
    try {
      final body = jsonDecode(utf8.decode(res.bodyBytes));
      if (body is Map<String, dynamic>) {
        final c = body['code'];
        if (c is String && c.isNotEmpty) code = c;
        final t = body['traceId'];
        if (t is String) traceId = t;
        final errs = body['errors'];
        if (errs is List) {
          fieldErrors = [
            for (final e in errs)
              if (e is Map<String, dynamic> && e['field'] is String && e['code'] is String)
                FieldError(field: e['field'] as String, code: e['code'] as String),
          ];
        }
      }
    } catch (_) {
      // Not problem+json: keep UNKNOWN.
    }
    return ApiException(
      status: res.statusCode,
      code: code,
      fieldErrors: fieldErrors,
      retryAfterSeconds: int.tryParse(res.headers['retry-after'] ?? ''),
      traceId: traceId,
    );
  }

  void close() => _http.close();
}
