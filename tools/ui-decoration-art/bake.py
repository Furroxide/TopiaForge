"""Prepare and collect the pinned Unity Editor bake for the sample decoration atlas."""

import argparse
import json
from pathlib import Path

from geometry import SIZE, SPRITES, atlas_png, digest


HERE = Path(__file__).resolve().parent
EDITOR_VERSION = "6000.0.23f1"
EDITOR_REVISION = "1c4764c07fb4"
BUNDLE_PATH = "ui/art/decorations.bundle"
BUNDLE_NAME = "tf-decorations-" + digest(BUNDLE_PATH.encode("utf-8"))[:24]
RECEIPT_NAME = digest(BUNDLE_PATH.encode("utf-8")) + ".json"
NOTICE = "LICENSES/ui-decorations-cc0.txt"
ATLAS_PATH = "Assets/Decoration/Atlas.png"
SCRIPTS = ("UiDecorationFixtureBundleBuilder.cs", "UiDecorationFixtureImporter.cs")
FILE_IO = HERE.parent / "unity-ui-bundle/Assets/Editor/UiSmokeAssemblyFileIo.cs"
PACKAGES = tuple(map(Path, ("mods/TopiaForge.UiGallery", "mods/TopiaForge.Zombies", "templates/mod/ui")))


def write(path: Path, data: bytes) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)


def write_json(path: Path, value: object) -> None:
    write(path, (json.dumps(value, indent=2) + "\n").encode("utf-8"))


def asset_meta(path: str) -> bytes:
    guid = digest(("TopiaForge.UiDecorationFixture/v1/" + path).encode("utf-8"))[:32]
    return f"fileFormatVersion: 2\nguid: {guid}\n".encode("utf-8")


def prepare(project: Path) -> None:
    project.mkdir(parents=True, exist_ok=False)
    version = f"m_EditorVersion: {EDITOR_VERSION}\nm_EditorVersionWithRevision: {EDITOR_VERSION} ({EDITOR_REVISION})\n"
    write(project / "ProjectSettings/ProjectVersion.txt", version.encode("utf-8"))
    write_json(project / "Packages/manifest.json", {
        "dependencies": {
            "com.unity.modules.assetbundle": "1.0.0",
            "com.unity.modules.imageconversion": "1.0.0",
            "com.unity.modules.jsonserialize": "1.0.0",
        }
    })
    notice = (HERE / "ui-decorations-cc0.txt").read_bytes().replace(b"\r\n", b"\n")
    atlas = atlas_png()
    write(project / NOTICE, notice)
    definitions = [
        {"assetName": sprite.name, "x": sprite.x, "y": sprite.y,
         "width": sprite.width, "height": sprite.height, "slice": sprite.slice}
        for sprite in SPRITES
    ]
    write_json(project / "UiDecorations.json", {
        "editorVersion": EDITOR_VERSION, "bundleName": BUNDLE_NAME, "receiptName": RECEIPT_NAME,
        "atlasSize": SIZE, "sourceSha256": digest(atlas), "licenseSha256": digest(notice),
        "sprites": definitions,
    })
    sources = {ATLAS_PATH: atlas}
    sources.update({f"Assets/Editor/{name}": (HERE / name).read_bytes() for name in SCRIPTS})
    sources[f"Assets/Editor/{FILE_IO.name}"] = FILE_IO.read_bytes()
    for sprite in definitions:
        path = f"Assets/Decoration/{sprite['assetName']}.uidecor"
        sources[path] = (json.dumps(sprite) + "\n").encode("utf-8")
    for path, data in sources.items():
        write(project / path, data)
        write(project / (path + ".meta"), asset_meta(path))
    print(f"Prepared one Alpha8 source atlas and {len(definitions)} sprite definitions in {project}")


def expected_receipt(bundle: bytes, atlas: bytes, notice: bytes) -> dict:
    return {
        "schema": 1, "bundleSha256": digest(bundle), "editorVersion": EDITOR_VERSION,
        "textures": [{"width": SIZE, "height": SIZE, "mipCount": 1, "format": "Alpha8"}],
        "sprites": [
            {"assetName": sprite.name, "width": sprite.width, "height": sprite.height, "texture": 0,
             "sourceSha256": digest(atlas), "license": "CC0-1.0", "licenseSha256": digest(notice),
             "slice": sprite.slice}
            for sprite in SPRITES
        ],
        "fonts": [],
    }


def collect(project: Path, output: Path) -> None:
    bundle = (project / "Build/Bundles" / BUNDLE_NAME).read_bytes()
    if not bundle.startswith(b"UnityFS\0"):
        raise ValueError("The expected output is not a UnityFS bundle.")
    atlas = atlas_png()
    if (project / ATLAS_PATH).read_bytes() != atlas:
        raise ValueError("The baked source atlas differs from the current recipe.")
    notice = (HERE / "ui-decorations-cc0.txt").read_bytes().replace(b"\r\n", b"\n")
    if (project / NOTICE).read_bytes() != notice:
        raise ValueError("The baked license notice differs from the source notice.")
    receipt = (project / "Build/Receipts" / RECEIPT_NAME).read_bytes()
    if json.loads(receipt) != expected_receipt(bundle, atlas, notice):
        raise ValueError("The receipt differs from the expected single Alpha8 atlas and native slice metadata.")

    output.mkdir(parents=True, exist_ok=False)
    for package in PACKAGES:
        write(output / package / NOTICE, notice)
        write(output / package / BUNDLE_PATH, bundle)
        write(output / package / "ui/receipts" / RECEIPT_NAME, receipt)
    write(output / "source/Atlas.png", atlas)
    files = sorted(path for path in output.rglob("*") if path.is_file())
    checksums = "".join(f"{digest(path.read_bytes())}  {path.relative_to(output).as_posix()}\n" for path in files)
    write(output / "SHA256SUMS", checksums.encode("utf-8"))
    print(f"Verified and staged {len(files)} files in {output}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    subcommands = parser.add_subparsers(dest="action", required=True)
    subcommands.add_parser("prepare", help="write a fresh offline Unity project").add_argument("project", type=Path)
    collect_args = subcommands.add_parser("collect", help="verify and stage a completed editor bake")
    collect_args.add_argument("project", type=Path)
    collect_args.add_argument("output", type=Path)
    arguments = parser.parse_args()
    if arguments.action == "prepare":
        prepare(arguments.project)
    else:
        collect(arguments.project, arguments.output)


if __name__ == "__main__":
    main()
