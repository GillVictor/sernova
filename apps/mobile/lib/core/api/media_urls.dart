/// Links to files sent by the API (EP-114) are paths such as
/// `/api/v1/files/content/<token>`: they are read from the API's origin.
class MediaUrls {
  MediaUrls._();

  static Uri? _origin;

  /// Called once with the API base URL (`API_BASE_URL`).
  static void configure(Uri apiBase) {
    _origin = Uri(scheme: apiBase.scheme, host: apiBase.host, port: apiBase.hasPort ? apiBase.port : null);
  }

  /// An absolute link, or null for no photo. Absolute links stay as they are.
  static String? resolve(Object? url) {
    if (url is! String || url.isEmpty) return null;
    if (url.startsWith('http://') || url.startsWith('https://') || _origin == null) return url;
    return _origin!.resolve(url).toString();
  }
}
