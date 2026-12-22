# TopiaForge changelog

## 0.2.0-rc.2 · Windows x64 demo

This update moves from Robotopia build 2640 to **2679**. See the [installation and upgrade guide](release/notes/v0.2.0-rc.2.md) before updating an RC1 installation.

### Players

- Launch the desktop app or run CLI commands from `TopiaForge.exe` at the ZIP root.
- Install prebuilt mods without installing the .NET SDK. The archive includes the runtime for package validation.
- Check which game modes a profile affects, protect the current save and choose a start location from Home.
- Start Zombies, Sandbox or Free Play from the main menu. A clean exit keeps healthy launch targets available.
- Use middle-click to throw with Gravity Gun. Zombies restores player health when a run ends and resets movement after enrage.
- Choose **Restart without mods** after hosting or joining a session. The launcher uses Safe Mode once and keeps the saved profile settings.
- See an error if the launcher cannot import or export a profile. Failed imports leave existing profiles unchanged.
- Recognize bundled packages by their icons. Navigation, dialogs and checksums remain legible across launcher themes.

### Mod authors

- Declare package icons and how a mod affects Robotopia's own modes.
- Scaffold menu-compatible worlds and gamemodes. The new defaults support scene replacement and additive arenas.
- Use the bundled compatibility declarations from any working directory. The launcher refreshes stale compatibility results after an upgrade.

### Versions

The launcher build is `0.2.0+2`. The CLI, launcher libraries, loader, SDK and bundled mods retain their `0.2.0` component versions. GameCompat, the Unity packages, BepInEx and the updater have independent versions.

## 0.2.0-rc.1 · Windows x64 demo

The [previous demo](https://github.com/Furroxide/TopiaForge/releases/tag/v0.2.0-rc.1-internal-demo) packaged the launcher, CLI and 13 mods for Robotopia build 2640. Its launcher executable was inside the `launcher` folder.
