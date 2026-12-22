part of '../game_saves.dart';

/// The launcher's small record of its copies of Robotopia's save, kept as
/// `index.json` beside them: each copy's time, SHA-256, profile and the mods
/// that change Robotopia's own modes; the modded launches whose exit is still
/// to be checked; and the last change such a launch made to the save.
final class _SaveIndex {
  _SaveIndex({
    List<_CopyEntry>? copies,
    List<_PendingLaunch>? pending,
    this.lastChange,
    this.copyFailedAt,
  }) : copies = copies ?? [],
       pending = pending ?? [];

  static const schemaVersion = 1;

  factory _SaveIndex.fromJson(Object? value) {
    final json = _members(value, 'The save copy index');
    final version = json['schemaVersion'];
    // Only a later version is a newer launcher's index, to leave alone.
    // Anything else that is not this version is malformed: set aside.
    if (version is num && version > schemaVersion) {
      throw const _NewerIndex();
    }
    if (version != schemaVersion) {
      throw const FormatException('The save copy index has no valid version.');
    }
    final copies = [
      for (final item in _list(json['copies'])) _CopyEntry.fromJson(item),
    ]..sort((a, b) => b.copiedAt.compareTo(a.copiedAt));
    return _SaveIndex(
      copies: copies,
      pending: [
        for (final item in _list(json['pending']))
          _PendingLaunch.fromJson(item),
      ],
      lastChange: json['lastChange'] == null
          ? null
          : _SaveChange.fromJson(json['lastChange']),
      copyFailedAt: json['copyFailedAtUtc'] == null
          ? null
          : _utcSecond(json['copyFailedAtUtc']),
    );
  }

  /// Newest first.
  final List<_CopyEntry> copies;

  /// Oldest first.
  final List<_PendingLaunch> pending;
  _SaveChange? lastChange;

  /// When the latest copy before a launch failed, until one succeeds.
  DateTime? copyFailedAt;

  Map<String, Object?> toJson() => {
    'schemaVersion': schemaVersion,
    'copies': [for (final copy in copies) copy.toJson()],
    'pending': [for (final launch in pending) launch.toJson()],
    if (lastChange != null) 'lastChange': lastChange!.toJson(),
    if (copyFailedAt != null)
      'copyFailedAtUtc': _formatUtcSecond(copyFailedAt!),
  };
}

/// An index written by a newer launcher: left exactly as it is.
final class _NewerIndex implements Exception {
  const _NewerIndex();

  @override
  String toString() =>
      'The save copy index was written by a newer TopiaForge. Update '
      'TopiaForge to copy your save again.';
}

/// One copy, by the name of its file in the launcher's folder.
final class _CopyEntry {
  _CopyEntry({
    required this.file,
    required this.copiedAt,
    required this.sha256,
    this.profileId,
    this.mods = const [],
    this.beforeRestore = false,
  });

  factory _CopyEntry.fromJson(Object? value) {
    final json = _members(value, 'A save copy');
    final file = json['file'];
    if (file is! String || !_copyFileName.hasMatch(file)) {
      throw const FormatException('A save copy names no copy file.');
    }
    return _CopyEntry(
      file: file,
      copiedAt: _utcSecond(json['copiedAtUtc']),
      sha256: _sha256(json['sha256']),
      profileId: _optionalText(json['profileId']),
      mods: _names(json['mods']),
      beforeRestore: json['reason'] == _beforeRestore,
    );
  }

  /// Only names the launcher gives its own copies, so an index can never
  /// point anywhere else.
  static final _copyFileName = RegExp(
    r'^save-\d{8}T\d{6}Z-[0-9a-f]{12}(?:-\d{1,3})?\.json\.gz$',
  );
  static const _beforeRestore = 'before-restore';

  final String file;
  final DateTime copiedAt;
  final String sha256;
  final String? profileId;
  final List<String> mods;
  final bool beforeRestore;

  GameSaveCopy toCopy() => GameSaveCopy(
    id: file,
    copiedAt: copiedAt,
    sha256: sha256,
    profileId: profileId,
    mods: mods,
    beforeRestore: beforeRestore,
  );

  Map<String, Object?> toJson() => {
    'file': file,
    'copiedAtUtc': _formatUtcSecond(copiedAt),
    'sha256': sha256,
    if (profileId != null) 'profileId': profileId,
    'mods': mods,
    'reason': beforeRestore ? _beforeRestore : 'launch',
  };
}

/// A launch whose mods change Robotopia's own modes, with the save's hash as
/// it started, until its exit is checked.
final class _PendingLaunch {
  _PendingLaunch({
    required this.requestId,
    required this.profileId,
    required this.mods,
    required this.saveSha256,
    required this.copyFile,
  });

  factory _PendingLaunch.fromJson(Object? value) {
    final json = _members(value, 'A pending launch');
    return _PendingLaunch(
      requestId: _text(json['requestId']),
      profileId: _text(json['profileId']),
      mods: _names(json['mods']),
      saveSha256: _sha256(json['saveSha256']),
      copyFile: _text(json['copyFile']),
    );
  }

  final String requestId;
  final String profileId;
  final List<String> mods;
  final String saveSha256;
  final String copyFile;

  Map<String, Object?> toJson() => {
    'requestId': requestId,
    'profileId': profileId,
    'mods': mods,
    'saveSha256': saveSha256,
    'copyFile': copyFile,
  };
}

/// The save last changed during a launch whose mods change Robotopia's own
/// modes. [saveSha256] is the save as that launch left it, or null when the
/// launch removed it.
final class _SaveChange {
  _SaveChange({
    required this.changedAt,
    required this.profileId,
    required this.mods,
    required this.saveSha256,
    required this.copyFile,
    this.dismissed = false,
  });

  factory _SaveChange.fromJson(Object? value) {
    final json = _members(value, 'The last save change');
    final dismissed = json['dismissed'] ?? false;
    if (dismissed is! bool) {
      throw const FormatException('The last save change is malformed.');
    }
    return _SaveChange(
      changedAt: _utcSecond(json['changedAtUtc']),
      profileId: _text(json['profileId']),
      mods: _names(json['mods']),
      saveSha256: json['saveSha256'] == null
          ? null
          : _sha256(json['saveSha256']),
      copyFile: _text(json['copyFile']),
      dismissed: dismissed,
    );
  }

  final DateTime changedAt;
  final String profileId;
  final List<String> mods;
  final String? saveSha256;
  final String copyFile;
  final bool dismissed;

  _SaveChange dismiss() => _SaveChange(
    changedAt: changedAt,
    profileId: profileId,
    mods: mods,
    saveSha256: saveSha256,
    copyFile: copyFile,
    dismissed: true,
  );

  Map<String, Object?> toJson() => {
    'changedAtUtc': _formatUtcSecond(changedAt),
    'profileId': profileId,
    'mods': mods,
    'saveSha256': saveSha256,
    'copyFile': copyFile,
    'dismissed': dismissed,
  };
}

Map<String, Object?> _members(Object? value, String label) {
  if (value is! Map || value.keys.any((key) => key is! String)) {
    throw FormatException('$label is malformed.');
  }
  return Map<String, Object?>.from(value);
}

List<Object?> _list(Object? value) {
  if (value == null) return const [];
  if (value is! List) {
    throw const FormatException('The save copy index is malformed.');
  }
  return value;
}

String _text(Object? value) {
  if (value is! String || value.isEmpty || value.length > 256) {
    throw const FormatException('The save copy index is malformed.');
  }
  return value;
}

String? _optionalText(Object? value) => value == null ? null : _text(value);

List<String> _names(Object? value) =>
    List.unmodifiable([for (final item in _list(value)) _text(item)]);

final _hexDigest = RegExp(r'^[0-9a-f]{64}$');

String _sha256(Object? value) {
  if (value is! String || !_hexDigest.hasMatch(value)) {
    throw const FormatException('The save copy index is malformed.');
  }
  return value;
}

final _utcSecondText = RegExp(r'^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$');

DateTime _utcSecond(Object? value) {
  if (value is! String || !_utcSecondText.hasMatch(value)) {
    throw const FormatException('The save copy index is malformed.');
  }
  final parsed = DateTime.parse(value);
  if (_formatUtcSecond(parsed) != value) {
    throw const FormatException('The save copy index is malformed.');
  }
  return parsed;
}

String _formatUtcSecond(DateTime value) {
  final utc = value.toUtc();
  String two(int number) => number.toString().padLeft(2, '0');
  return '${utc.year.toString().padLeft(4, '0')}-${two(utc.month)}-'
      '${two(utc.day)}T${two(utc.hour)}:${two(utc.minute)}:${two(utc.second)}Z';
}
