part of '../local_launcher_update_repository.dart';

const _updatePayloadName = 'topiaforge-update-v1.json';
const _updateSignatureName = 'topiaforge-update-v1.json.sig';

final class _GitHubAsset {
  const _GitHubAsset({
    required this.name,
    required this.url,
    required this.size,
  });

  final String name;
  final Uri url;
  final int size;
}

final class _GitHubRelease {
  const _GitHubRelease({
    required this.tag,
    required this.version,
    required this.draft,
    required this.prerelease,
    required this.assets,
  });

  final String tag;
  final String version;
  final bool draft;
  final bool prerelease;
  final Map<String, _GitHubAsset> assets;

  _GitHubAsset asset(String name) =>
      assets[name] ??
      (throw FormatException('GitHub release is missing $name.'));
}

List<_GitHubRelease> _decodeReleaseList(List<int> bytes) {
  final decoded = jsonDecode(utf8.decode(bytes, allowMalformed: false));
  if (decoded is! List || decoded.length > 20) {
    throw const FormatException('GitHub releases response is invalid.');
  }
  final releases = <_GitHubRelease>[];
  for (final value in decoded) {
    if (value is! Map<String, Object?>) {
      throw const FormatException('GitHub release record is invalid.');
    }
    final release = _decodeGitHubRelease(value);
    if (release != null) releases.add(release);
  }
  return releases;
}

_GitHubRelease? _decodeGitHubRelease(Map<String, Object?> json) {
  final assetsJson = json['assets'];
  if (assetsJson is! List || assetsJson.length > 100) {
    throw const FormatException('GitHub release record is invalid.');
  }
  // GitHub also lists manual bundles. One update asset is enough to require
  // both, so a partially published update still fails verification.
  if (!assetsJson.any(
    (asset) =>
        asset is Map<String, Object?> &&
        (asset['name'] == _updatePayloadName ||
            asset['name'] == _updateSignatureName),
  )) {
    return null;
  }

  final tag = json['tag_name'];
  final htmlUrl = json['html_url'];
  if (tag is! String ||
      tag.length > 128 ||
      !tag.startsWith('v') ||
      htmlUrl is! String ||
      !_matchesGitHubReleaseUrl(Uri.tryParse(htmlUrl), tag)) {
    throw const FormatException('GitHub release record is invalid.');
  }
  final assets = <String, _GitHubAsset>{};
  for (final asset in assetsJson) {
    if (asset is! Map<String, Object?>) {
      throw const FormatException('GitHub release asset is invalid.');
    }
    final name = asset['name'];
    final urlValue = asset['browser_download_url'];
    final url = urlValue is String ? Uri.tryParse(urlValue) : null;
    final size = asset['size'];
    if (name is! String ||
        name.isEmpty ||
        name.length > 256 ||
        url == null ||
        !_matchesGitHubReleaseUrl(url, tag, assetName: name) ||
        size is! int ||
        size <= 0) {
      throw const FormatException('GitHub release asset is invalid.');
    }
    if (assets.containsKey(name)) {
      throw const FormatException('GitHub release has duplicate assets.');
    }
    assets[name] = _GitHubAsset(name: name, url: url, size: size);
  }
  return _GitHubRelease(
    tag: tag,
    version: tag.substring(1),
    draft: json['draft'] == true,
    prerelease: json['prerelease'] == true,
    assets: Map.unmodifiable(assets),
  );
}

bool _matchesGitHubReleaseUrl(Uri? url, String tag, {String? assetName}) {
  if (url == null ||
      url.scheme != 'https' ||
      url.authority != 'github.com' ||
      url.hasQuery ||
      url.hasFragment) {
    return false;
  }
  final path = url.pathSegments;
  return path.length == (assetName == null ? 5 : 6) &&
      path[0].toLowerCase() == 'furroxide' &&
      path[1].toLowerCase() == 'topiaforge' &&
      path[2] == 'releases' &&
      path[3] == (assetName == null ? 'tag' : 'download') &&
      path[4] == tag &&
      (assetName == null || path[5] == assetName);
}

String _randomHex(int byteCount) {
  final random = Random.secure();
  return [
    for (var index = 0; index < byteCount; index++)
      random.nextInt(256).toRadixString(16).padLeft(2, '0'),
  ].join();
}

final class _UpdateJournalSeed {
  const _UpdateJournalSeed();

  void write(LauncherUpdateTransactionPlan plan) {
    File(plan.journalFile).writeAsStringSync(
      '${jsonEncode({'formatVersion': 1, 'transactionId': plan.transactionId, 'phase': 'planned', 'launchedPid': 0, 'error': ''})}\n',
      flush: true,
    );
  }
}
