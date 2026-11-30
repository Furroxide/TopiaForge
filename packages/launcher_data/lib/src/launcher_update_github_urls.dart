/// GitHub treats owner and repository names as case-insensitive. The rest of
/// the URL, including the release tag and asset name, stays exact.
String canonicalizeTopiaForgeUpdateUrl(String url) {
  const origin = 'https://github.com/';
  const repository = 'furroxide/TopiaForge/';
  final repositoryEnd = origin.length + repository.length;
  if (!url.startsWith(origin) || url.length < repositoryEnd) return url;
  if (url.substring(origin.length, repositoryEnd).toLowerCase() !=
      repository.toLowerCase()) {
    return url;
  }
  return '$origin$repository${url.substring(repositoryEnd)}';
}
