part of '../launch_resolution.dart';

/// What happened to Robotopia's save before a launch whose packages change
/// Robotopia's own modes.
enum SaveCopyStatus {
  /// The launcher copied the save just before this launch.
  copied('copied'),

  /// The save matched the newest copy, so no new copy was needed.
  unchanged('unchanged'),

  /// There was no save to copy yet.
  noSave('no-save'),

  /// The player turned save copies off for this profile.
  off('off'),

  /// The launcher cannot find Robotopia's save on this platform.
  unsupported('unsupported'),

  /// The launcher tried and failed to copy the save.
  failed('failed');

  const SaveCopyStatus(this.wireName);

  /// The value as written in a save-copy record.
  final String wireName;

  /// Whether a copy of the save as it is now exists.
  bool get hasCopy => this == copied || this == unchanged;

  static SaveCopyStatus parse(Object? value) {
    for (final status in values) {
      if (status.wireName == value) return status;
    }
    throw const FormatException('Unknown save copy status.');
  }
}

/// The launcher tells the game it started what it did with Robotopia's save
/// before the launch (`save-copy-<request key>.json`, launcher to game).
/// Written only for a launch whose packages change Robotopia's own modes, and
/// before the process is created; the game takes it once at startup.
final class SaveCopyRecord {
  SaveCopyRecord({
    required String requestId,
    required this.status,
    DateTime? copiedAt,
  }) : requestId = _token(requestId),
       copiedAt = copiedAt == null ? null : _wholeSecondUtc(copiedAt) {
    if (status.hasCopy != (this.copiedAt != null)) {
      throw const FormatException(
        'A save copy time belongs to a copied or unchanged save only.',
      );
    }
  }

  static const schemaVersion = 1;

  factory SaveCopyRecord.fromJson(Object? value) {
    const required = {'requestId', 'schemaVersion', 'status'};
    final json = _object(value, {...required, 'copiedAtUtc'}, required);
    if (_integer(json['schemaVersion']) != schemaVersion) {
      throw const FormatException('Unsupported save copy version.');
    }
    return SaveCopyRecord(
      requestId: _token(json['requestId']),
      status: SaveCopyStatus.parse(json['status']),
      copiedAt: json.containsKey('copiedAtUtc')
          ? _parseUtcSecond(json['copiedAtUtc'])
          : null,
    );
  }

  final String requestId;
  final SaveCopyStatus status;

  /// When the copy of the current save was made, in UTC, to the second.
  final DateTime? copiedAt;

  Map<String, Object?> toJson() =>
      _sorted({
            if (copiedAt != null) 'copiedAtUtc': _formatUtcSecond(copiedAt!),
            'requestId': requestId,
            'schemaVersion': schemaVersion,
            'status': status.wireName,
          })!
          as Map<String, Object?>;
}

/// How the game asks to be started again.
enum RelaunchMode {
  /// Safe Mode: the main menu with no packages loaded.
  safe('safe');

  const RelaunchMode(this.wireName);

  final String wireName;

  static RelaunchMode parse(Object? value) {
    for (final mode in values) {
      if (mode.wireName == value) return mode;
    }
    throw const FormatException('Unknown relaunch mode.');
  }
}

/// The game asks the launcher that started it to start it again, as Restart
/// without mods does (`relaunch-request-<request key>.json`, game to
/// launcher). The game writes it, then quits as its own Quit button would.
/// Only the launcher that started [requestId] acts on it, once the process
/// has exited. [relaunchId] names this request, so a stale one is never
/// mistaken for a newer one.
final class RelaunchRequest {
  RelaunchRequest({
    required String requestId,
    required String relaunchId,
    this.mode = RelaunchMode.safe,
  }) : requestId = _token(requestId),
       relaunchId = _token(relaunchId);

  static const schemaVersion = 1;

  factory RelaunchRequest.fromJson(Object? value) {
    const members = {'mode', 'relaunchId', 'requestId', 'schemaVersion'};
    final json = _object(value, members, members);
    if (_integer(json['schemaVersion']) != schemaVersion) {
      throw const FormatException('Unsupported relaunch request version.');
    }
    return RelaunchRequest(
      requestId: _token(json['requestId']),
      relaunchId: _token(json['relaunchId']),
      mode: RelaunchMode.parse(json['mode']),
    );
  }

  final String requestId;
  final String relaunchId;
  final RelaunchMode mode;

  Map<String, Object?> toJson() =>
      _sorted({
            'mode': mode.wireName,
            'relaunchId': relaunchId,
            'requestId': requestId,
            'schemaVersion': schemaVersion,
          })!
          as Map<String, Object?>;
}

final _utcSecond = RegExp(r'^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$');

DateTime _wholeSecondUtc(DateTime value) {
  final utc = value.toUtc();
  return DateTime.utc(
    utc.year,
    utc.month,
    utc.day,
    utc.hour,
    utc.minute,
    utc.second,
  );
}

String _formatUtcSecond(DateTime value) {
  final utc = value.toUtc();
  String two(int number) => number.toString().padLeft(2, '0');
  return '${utc.year.toString().padLeft(4, '0')}-${two(utc.month)}-'
      '${two(utc.day)}T${two(utc.hour)}:${two(utc.minute)}:${two(utc.second)}Z';
}

DateTime _parseUtcSecond(Object? value) {
  if (value is! String || !_utcSecond.hasMatch(value)) {
    throw const FormatException('Expected a UTC time to the second.');
  }
  final parsed = DateTime.parse(value);
  // DateTime.parse rolls 2026-02-30 over to March; a real time reads back
  // exactly as written. Year 0000 has no .NET DateTime, so neither side
  // accepts it.
  if (parsed.year < 1 || _formatUtcSecond(parsed) != value) {
    throw const FormatException('Expected a UTC time to the second.');
  }
  return parsed;
}
