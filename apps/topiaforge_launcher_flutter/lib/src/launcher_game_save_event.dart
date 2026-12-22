part of 'launcher_event.dart';

/// Robotopia's save: the copies the launcher keeps of it, the per-profile
/// setting that takes them, and putting one back.
sealed class GameSaveEvent extends LauncherEvent {
  const GameSaveEvent();
}

/// Reads the copies again, as when the launcher starts or a game exits.
final class GameSavesRefreshed extends GameSaveEvent {
  const GameSavesRefreshed();
}

/// Turns "Copy my save before launch" on or off for the selected profile.
final class CopySaveBeforeLaunchChanged extends GameSaveEvent {
  const CopySaveBeforeLaunchChanged(this.enabled);

  final bool enabled;
}

/// Puts the copy [copyId] back as the save, once the player confirmed.
final class GameSaveRestoreConfirmed extends GameSaveEvent {
  const GameSaveRestoreConfirmed(this.copyId);

  final String copyId;
}

/// Hides the notice that the save last changed with mods.
final class GameSaveChangeDismissed extends GameSaveEvent {
  const GameSaveChangeDismissed();
}
