# Package icons

The icons of the five first-party packages that players meet by name: Zombies, Sandbox, Worlds, Gravity Gun and
Opposite Day. Each is drawn by a painter in `lib/src/` and rendered to `mods/<package>/assets/icon.png`, which the
package's manifest names as `"icon": "assets/icon.png"`. The framework packages have no icon and show the hosts'
monogram tile.

## Regenerate

From this folder, with the Flutter version the repository pins in `.fvmrc`:

```sh
flutter pub get --offline
flutter test tool/render_icons_test.dart
```

That writes the five PNG files. To also write a contact sheet, add
`--dart-define=PACKAGE_ICONS_SHEET=<path to a .png>`. The sheet shows every icon at 512, 96 and 40 pixels on the kit's
paper surface, the HUD backdrop and the dark panel. The small sizes are decoded straight to size, as a host's
`cacheWidth` does, and every copy is clipped to a rounded square with a 22 % radius.

A plain `flutter test` writes nothing. It renders each icon in memory and checks it against the package icon rules,
and it fails when a committed PNG no longer matches its painter, so a changed painter cannot ship stale art.

The rules come from the header alone: the PNG signature, an `IHDR` chunk of length 13 as the first chunk, a square of
128 to 512 pixels, and at most 262,144 bytes. `checkIconContract` in `lib/src/png.dart` applies them. These icons are
512 pixels, fully opaque, and 19,654 to 56,481 bytes.

## One family

The shared rules live in [`lib/src/kit.dart`](lib/src/kit.dart).

- **Palette.** Only the kit's colours, the values of `TopiaForgePalette` in
  [`TopiaForgePalette.cs`](../../src/TopiaForge.Mods.UnityUi/Core/TopiaForgePalette.cs), plus the kit's paper-scheme
  shadow, black at 20 %. Each form shades to a token of its own instead of to grey.
- **Light from the upper right.** The kit's hard shadows fall down and to the left, (-3, 4) on screen for small
  controls, with no blur. Every subject here casts the same hard shadow, (-12, 16) on the 512 grid, and every
  highlight sits on an upper-right edge.
- **One line.** Object edges are 14 pixels of ink at 512, close to the kit's 3-point strong border when an icon is
  drawn at 96 points. Marks inside an object are 8 pixels.
- **Corners.** 26 for large forms, the kit's card radius, and 10 for small parts, its chip radius.
- **One order.** `sticker` paints every subject the same way: cast shadow, base colour, shaded side, details, lit
  rim, and the ink outline last.
- **The frame.** The tile colour fills the whole square. Hosts clip it to a rounded square, so the subjects stay clear
  of the corners and only backdrop touches them.

| Token | Value | Where |
| --- | --- | --- |
| `surface` | `#FFFCF6` | robot face, block, gun body, arrow |
| `surfaceTint`, `border` | `#FFE0BE`, `#E4B373` | shaded cream, robot body, crate, small world |
| `paper` | `#F5F1E8` | the path in Worlds |
| `launch`, `launchDark` | `#FF7A11`, `#CC620E` | Sandbox tile, antenna ball, chest core, flag, gun band and grip |
| `accent`, `accentDark`, `accentDeep` | `#20F6FE`, `#168E96`, `#0F6A70` | Worlds tile, teal block, beam, lens, planet shade |
| `good`, `hudGood` | `#148D63`, `#2FBF8F` | Zombies tile, the infection, the planet |
| `magenta`, `magentaDark` | `#FF6B9D`, `#B9446C` | Opposite Day tile, ball |
| `hudTint` | `#3A465C` | Gravity Gun tile |
| `ink` | `#2D3748` | every line |

## The icons

**Zombies.** The project's own robot, the one in
[`pixel_robot.dart`](../../packages/launcher_ui/lib/src/pixel_robot.dart), infected. It keeps that robot's wide head,
square eyes, orange antenna ball, orange chest core and arm seams, so the figure is TopiaForge's. The infection shows
through causes, with no gore: one eye glows green, a crack runs from the crown to the other eye and leaves it dim and
drooping, the antenna is bent, and the slack jaw has lost a tooth. Two heads with green eyes wait behind it as the next
wave. The tile is green because the mod's own survival theme is.

**Sandbox.** Props being placed on a building board. A cream block stands on the board, a teal block hangs above it
where the spawn menu put it, and a ball rests beside them. The footprint shadow on the cream block shows that the teal
block has not landed yet. The board's grid is the creator tools' snapping grid. The tile is the kit's launch orange.

**Worlds.** A small world to explore, with a smaller one beyond it. A path winds up the planet from its shaded side to
a flag on its lit shoulder: free play has no rules, only somewhere to go. The planet's shaded side turns teal, taking
the colour of the sky around it.

**Gravity Gun.** An emitter holding a crate in its beam. It is a tool rather than a firearm and has no claws: a cream
body with the kit's orange band and fin, two coils, a teal bell, and the lens where the beam starts. The crate is
caught mid-turn, with two splinters riding the beam behind it, and the faint rings are the field around what it holds.
The slate tile lets the beam read as light.

**Opposite Day.** An instruction that turns back on itself. The faint arrow is what the robot was told: straight up.
The solid arrow is what it does: it sets off the same way, turns over and comes back down. It is the plainest of the
five on purpose, because the mod is a single rule rather than a game.

Nothing here copies Robotopia's art, logo or characters.

## Known limits

- On the kit's dark panel, `#2D3748`, the Gravity Gun tile's edge is faint; the gun, beam and crate still read. Every
  other kit colour would match a sibling's tile, and the hosts that show icons use the light paper scheme.
- CI does not build this folder. Its Dart and Flutter jobs name their packages, and none of them is this one. The
  painters only run when someone redraws an icon, and that person runs `flutter test` here, which fails on stale art.
  What players receive is the PNG files, so a CI check belongs on those bytes rather than on the painters.
