part of 'launcher_event.dart';

/// A completed optional icon batch, tied to the snapshot that requested it.
final class PackageIconsLoaded extends LauncherEvent {
  const PackageIconsLoaded({
    required this.generation,
    required this.installIdentity,
    required this.icons,
  });

  final int generation;
  final String installIdentity;
  final Map<String, PackageIconImage?> icons;
}
