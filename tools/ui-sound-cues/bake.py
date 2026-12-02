"""Prepare and collect the pinned Unity Editor bake for the sample UI sounds."""

import argparse
import json
from pathlib import Path

from cues import ALERT_CHIME, CUES, HORN, MAX_PACKAGE_BYTES, MAX_PACK_SOUNDS, SWITCH_CLICK
from cues import digest, synthesize, verify_wave


HERE = Path(__file__).resolve().parent
EDITOR_VERSION = "6000.0.23f1"
EDITOR_REVISION = "1c4764c07fb4"
LICENSE = "CC0-1.0"
NOTICE = "LICENSES/ui-cues-cc0.txt"
BUILDER = "UiSoundFixtureBundleBuilder.cs"
FILE_IO = HERE.parent / "unity-ui-bundle/Assets/Editor/UiSmokeAssemblyFileIo.cs"
GALLERY = Path("mods/TopiaForge.UiGallery")
SURVIVAL_PACKAGES = (GALLERY, Path("mods/TopiaForge.Zombies"), Path("templates/mod/ui"))
BUNDLES = (
    ("ui/audio/wave-start.bundle", (HORN,), SURVIVAL_PACKAGES),
    ("ui/audio/gallery-cues.bundle", (SWITCH_CLICK, ALERT_CHIME), (GALLERY,)),
)


def bundle_name(path: str) -> str:
    return "tf-sound-" + digest(path.encode("utf-8"))[:24]


def receipt_name(path: str) -> str:
    return digest(path.encode("utf-8")) + ".json"


def write(path: Path, data: bytes) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)


def write_json(path: Path, value: object) -> None:
    write(path, (json.dumps(value, indent=2) + "\n").encode("utf-8"))


def stable_meta(key: str) -> bytes:
    guid = digest(("TopiaForge.UiSoundFixture/v1/" + key).encode("utf-8"))[:32]
    return f"fileFormatVersion: 2\nguid: {guid}\n".encode("utf-8")


def source_inputs() -> tuple[bytes, dict, dict[str, bytes]]:
    notice = (HERE / "ui-cues-cc0.txt").read_bytes()
    # Always write the canonical notice bytes, including after a CRLF checkout.
    notice = notice.replace(b"\r\n", b"\n")
    waves = {cue.name: synthesize(cue) for cue in CUES}
    observations = {
        cue.name: {"assetName": cue.name, **verify_wave(cue, waves[cue.name]),
                   "sourceSha256": digest(waves[cue.name]), "license": LICENSE,
                   "licenseSha256": digest(notice)}
        for cue in CUES
    }
    configuration = {"editorVersion": EDITOR_VERSION, "bundles": [
        {"bundleName": bundle_name(path), "receiptFile": receipt_name(path),
         "sounds": [observations[cue.name] for cue in cues]}
        for path, cues, _ in BUNDLES
    ]}
    return notice, configuration, waves


def prepare(project: Path) -> None:
    project.mkdir(parents=True, exist_ok=False)
    version = f"m_EditorVersion: {EDITOR_VERSION}\nm_EditorVersionWithRevision: {EDITOR_VERSION} ({EDITOR_REVISION})\n"
    write(project / "ProjectSettings/ProjectVersion.txt", version.encode("utf-8"))
    write_json(project / "Packages/manifest.json", {
        "dependencies": {
            "com.unity.modules.assetbundle": "1.0.0",
            "com.unity.modules.audio": "1.0.0",
            "com.unity.modules.jsonserialize": "1.0.0",
        }
    })
    notice, configuration, waves = source_inputs()
    write(project / NOTICE, notice)
    write_json(project / "UiSoundCues.json", configuration)
    for script in HERE / BUILDER, FILE_IO:
        path = f"Assets/Editor/{script.name}"
        write(project / path, script.read_bytes())
        write(project / (path + ".meta"), stable_meta(path))
    for name, data in waves.items():
        path = f"Assets/Cues/{name}.wav"
        write(project / path, data)
        write(project / (path + ".meta"), stable_meta(path))
    print(f"Prepared {len(waves)} PCM sources in {project}")


def verify_bundle(project: Path, expected: dict) -> tuple[Path, Path]:
    bundle = project / "Build/Bundles" / expected["bundleName"]
    receipt = project / "Build/Receipts" / expected["receiptFile"]
    bundle_bytes = bundle.read_bytes()
    if not bundle_bytes.startswith(b"UnityFS\0"):
        raise ValueError(f"{bundle} is not a built UnityFS file.")
    observation = json.loads(receipt.read_text(encoding="utf-8"))
    required = {
        "schema": 1, "bundleSha256": digest(bundle_bytes), "editorVersion": EDITOR_VERSION,
        "textures": [], "sprites": [], "fonts": [], "sounds": expected["sounds"],
    }
    if observation != required:
        raise ValueError(f"Bake receipt did not match {bundle.name}, its PCM sources and notice.")
    return bundle, receipt


def collect(project: Path, output: Path) -> None:
    notice, expected, waves = source_inputs()
    if (project / NOTICE).read_bytes() != notice:
        raise ValueError("The bake license notice differs from the source notice.")
    for name, data in waves.items():
        if (project / f"Assets/Cues/{name}.wav").read_bytes() != data:
            raise ValueError(f"The bake PCM source differs for {name}.")

    # Check all receipts and package budgets before creating any package files.
    inspected = [verify_bundle(project, item) for item in expected["bundles"]]
    package_bytes: dict[Path, int] = {}
    for (_, _, packages), item in zip(BUNDLES, expected["bundles"]):
        sounds = item["sounds"]
        if len(sounds) > MAX_PACK_SOUNDS:
            raise ValueError(f"Sound fixtures exceed the pack count for {item['bundleName']}.")
        size = sum(sound["decodedBytes"] for sound in sounds)
        for package in packages:
            package_bytes[package] = package_bytes.get(package, 0) + size
    for package, size in package_bytes.items():
        if size > MAX_PACKAGE_BYTES:
            raise ValueError(f"Sound fixtures exceed the package budget for {package}.")

    output.mkdir(parents=True, exist_ok=False)
    for (path, _, packages), (bundle, receipt) in zip(BUNDLES, inspected):
        for package in packages:
            write(output / package / NOTICE, notice)
            write(output / package / path, bundle.read_bytes())
            write(output / package / "ui/receipts" / receipt.name, receipt.read_bytes())
    for name, data in waves.items():
        write(output / f"pcm/{name}.wav", data)

    files = sorted(path for path in output.rglob("*") if path.is_file())
    checksums = "".join(f"{digest(path.read_bytes())}  {path.relative_to(output).as_posix()}\n" for path in files)
    write(output / "SHA256SUMS", checksums.encode("utf-8"))
    print(f"Verified and staged {len(files)} files in {output}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    subcommands = parser.add_subparsers(dest="action", required=True)
    subcommands.add_parser("prepare", help="write a fresh, minimal offline Unity project").add_argument("project", type=Path)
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
