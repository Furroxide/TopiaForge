"""Stage the non-distributable multiplayer acceptance project for the normal packer."""

import argparse
from hashlib import sha256
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory


def pack(cli: str, output: Path) -> None:
    package = Path(__file__).resolve().parent
    tests = package.parent
    repo = tests.parent
    gallery = repo / "mods" / "TopiaForge.UiGallery"
    canonical = gallery / "ui" / "themes" / "survival.json"
    canonical_bytes = canonical.read_bytes()
    fixture_files = (
        "ui/themes/survival.json",
        "ui/themes/decoration-preview.json",
        "ui/art/decorations.bundle",
        "ui/audio/wave-start.bundle",
        "ui/receipts/d4f80bb9419b1e738b14fa97360fea4535c8fe0d70739edd12719d5728b2f3e9.json",
        "ui/receipts/799f68b9f4df2d0f140d24a1af4cdef839e82053e57434084c7d29997beada26.json",
        "LICENSES/ui-cues-cc0.txt",
        "LICENSES/ui-decorations-cc0.txt",
    )

    # A sibling project preserves the SDK and source links used by the ordinary build.
    with TemporaryDirectory(prefix=".multiplayer-acceptance-", dir=tests) as scratch:
        stage = Path(scratch).resolve()
        if stage.parent != tests:
            raise ValueError("Acceptance staging must be inside the repository tests directory.")
        for path in sorted(package.glob("*.cs")):
            shutil.copy2(path, stage / path.name)
        for name in (
            "TopiaForge.MultiplayerAcceptanceMod.csproj",
            "LICENSE",
            "topiaforge.mod.json",
            "topiaforge.multiplayer.lock.json",
        ):
            shutil.copy2(package / name, stage / name)
        shutil.copytree(package / "ui", stage / "ui")
        shutil.copytree(package / "LICENSES", stage / "LICENSES")

        # R4-11 exception. The non-distributable probe receives exact package bytes only in its disposable stage.
        for name in fixture_files:
            original = (gallery / name).read_bytes()
            staged = stage / name
            if staged.exists():
                if staged.read_bytes() != original:
                    raise ValueError(f"The probe package disagrees with the Gallery fixture at {name}.")
                continue
            staged.parent.mkdir(parents=True, exist_ok=True)
            with staged.open("xb") as destination:
                destination.write(original)
            if staged.read_bytes() != original:
                raise ValueError(f"The staged Gallery fixture differs at {name}.")

        subprocess.run(
            [cli, "pack", "--project", str(stage), "--output", str(output.resolve())],
            cwd=repo,
            check=True,
        )
        print("Acceptance Survival definition SHA-256 " + sha256(canonical_bytes).hexdigest())


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--cli", default="topiaforge", help="Path to the current TopiaForge CLI executable.")
    args = parser.parse_args()
    pack(args.cli, args.output)


if __name__ == "__main__":
    main()
