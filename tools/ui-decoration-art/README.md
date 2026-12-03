# Survival decoration art

The Survival sample uses a diagonal edge band, a four-pixel panel frame and a small dot tile. The geometry in `geometry.py` produces the coverage for all three assets on one 64 × 64 Alpha8 texture. The frame's 16 × 16 center is fully transparent. The two repeating sprites have wrapping source gutters inside the clamped atlas.

| Theme image | Sprite address | Size |
| --- | --- | --- |
| `band.diagonal` | `band-diagonal` | 24 × 12 |
| `frame.panel` | `panel` | 24 × 24 |
| `background.dots` | `dots` | 16 × 16 |

The artwork and its atlas source use [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/). Use Unity Editor **6000.0.23f1** (revision **1c4764c07fb4**) with the Windows standalone target. The recipe creates a small project with built-in AssetBundle and image components. Run these commands in Git Bash from the orchestration repository with two unused scratch paths.

```bash
TF_DECORATION_TOOLS='C:/path/to/TopiaForge/tools/ui-decoration-art'
TF_DECORATION_PROJECT='D:/tf-uikit-build/decoration-project'
TF_DECORATION_OUTPUT='D:/tf-uikit-build/decoration-artifacts'
TF_DECORATION_EDITOR='/c/Program Files/Unity/Hub/Editor/6000.0.23f1/Editor/Unity.exe'

python -B "$TF_DECORATION_TOOLS/bake.py" prepare "$TF_DECORATION_PROJECT"
python -I scripts/heavy_lock.py run uikit-decoration-art -- \
  "$TF_DECORATION_EDITOR" -batchmode -nographics -noUpm -quit \
    -projectPath "$TF_DECORATION_PROJECT" -buildTarget Win64 \
    -executeMethod TopiaForge.UiDecorationFixtureBundleBuilder.Build \
    -logFile "$TF_DECORATION_PROJECT/Editor.log"
python -B "$TF_DECORATION_TOOLS/bake.py" collect "$TF_DECORATION_PROJECT" "$TF_DECORATION_OUTPUT"
(cd "$TF_DECORATION_OUTPUT" && sha256sum -c SHA256SUMS)
```

The builder reopens the bundle and reads its sprite sizes, texture coordinates, slice borders and shared texture format. The receipt records the exact bundle and source hashes, observed sprite metadata and notice hash. Its filename hashes the package-relative bundle path.

The collected `mods/` and `templates/` trees mirror the shipping paths. Copy the matching package files to refresh the bundle, receipt and notice in the Gallery, Zombies and UI template. The collected `source/Atlas.png` is the recipe's uncompressed PNG input.

Run `python -B -m unittest -v test_decorations` here to verify the source geometry and PNG bytes.
