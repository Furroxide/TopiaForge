# UI sound fixtures

The UI Gallery uses three short cues from the integer PCM recipe in `cues.py`. The Survival sample uses the same horn. Each cue is mono, 48 kHz and 16-bit. The packaged audio and its source waveforms use [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/).

| Address | Category | Duration | Bundle |
| --- | --- | ---: | --- |
| `horn` | Notification | 575 ms | `ui/audio/wave-start.bundle` |
| `switch-click` | Feedback | 85 ms | `ui/audio/gallery-cues.bundle` |
| `alert-chime` | Alert | 560 ms | `ui/audio/gallery-cues.bundle` |

Use the installed Unity Editor **6000.0.23f1** (revision **1c4764c07fb4**) with the Windows standalone target. The recipe creates a small project with built-in audio and AssetBundle modules. It uses stable asset GUIDs and links only the declared clips. Run the following in Git Bash from the orchestration repository with two unused scratch paths.

```bash
TF_CUE_TOOLS='C:/path/to/TopiaForge/tools/ui-sound-cues'
TF_CUE_PROJECT='D:/tf-uikit-build/sound-project'
TF_CUE_OUTPUT='D:/tf-uikit-build/sound-artifacts'
TF_CUE_EDITOR='/c/Program Files/Unity/Hub/Editor/6000.0.23f1/Editor/Unity.exe'

python -B "$TF_CUE_TOOLS/bake.py" prepare "$TF_CUE_PROJECT"
python -I scripts/heavy_lock.py run uikit-sound-fixtures -- \
  "$TF_CUE_EDITOR" -batchmode -nographics -noUpm -quit \
    -projectPath "$TF_CUE_PROJECT" -buildTarget Win64 \
    -executeMethod TopiaForge.UiSoundFixtureBundleBuilder.Build \
    -logFile "$TF_CUE_PROJECT/Editor.log"
python -B "$TF_CUE_TOOLS/bake.py" collect "$TF_CUE_PROJECT" "$TF_CUE_OUTPUT"
(cd "$TF_CUE_OUTPUT" && sha256sum -c SHA256SUMS)
```

The builder reopens both Win64 bundles and verifies the exact asset addresses, read-back PCM, decoded sizes and source and license hashes. A receipt records the native sample count and sample rate as an exact duration, with decoded bytes counted at four bytes per channel sample. Its filename is the SHA-256 of the package-relative bundle path.

The collected `mods/` and `templates/` trees mirror the shipping paths. The Gallery, Zombies and the UI template each carry the same `wave-start.bundle`, receipt and notice. The Gallery carries `gallery-cues.bundle` and its receipt as well. `pcm/` contains the source waveforms for inspection and rebuilding. Copy the package files into the matching package roots when refreshing the fixtures.

Run `python -B -m unittest -v test_cues` from this directory to verify the source hashes and PCM limits.
