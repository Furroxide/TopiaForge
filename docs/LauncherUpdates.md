# Launcher updates

TopiaForge `0.1.0-rc.1` introduces signed whole-package updates so a later
candidate can validate an installed `rc.1` to `rc.2` upgrade. Updates are
explicitly confirmed, never silent, and never elevate privileges.

## Discovery and trust

The launcher reads only the public
`furroxide/TopiaForge` GitHub Releases API. Draft releases are ignored. Stable
channel users accept stable releases; beta users accept stable or prerelease
releases. Prerelease builds default to beta checks. Startup checks use a
persisted cooldown, and Settings provides a manual **Check now** action.
Releases with neither update metadata file are available for manual download.
Their tags and unrelated empty assets do not block signed update discovery.
Either exact metadata filename opts the release into strict update validation.

Every update release contains:

- `topiaforge-update-v1.json`, the exact UTF-8 signed payload; and
- `topiaforge-update-v1.json.sig`, an Ed25519 signature sidecar.

The payload identifies the product, SemVer, tag, channel, minimum updater
version, release URL, and the exact immutable platform set in release policy.
The current candidate targets Windows x64. The launcher offers a verified release when its
archives include the installed platform. Each archive record includes its GitHub URL, SHA-256, byte size,
entry count, expanded size, and install layout. The sidecar names its public key
by SHA-256-derived key ID.
The initial embedded key is `ed25519:26229e3d2b54e81c`.

Signature verification happens before JSON payload parsing. The verified
version, tag, channel, release URL, asset URL, and asset size must then agree
with GitHub. Only a strictly newer compatible SemVer is offered. A persisted
highest-seen version rejects a signed replay to an older candidate.
GitHub listing URLs allow owner and repository casing differences; signed
release and archive URLs use the canonical `furroxide/TopiaForge` spelling.

`manual-releases.json` remains stable-only, format 2, and `manualOnly: true`.
Prerelease discovery does not modify the Pages feed.

## Download and staging

The launcher streams the selected archive to a new bounded partial file. It
uses fixed HTTPS GitHub endpoints, bounded redirects, response and total
timeouts, a signed size limit, and incremental SHA-256 verification. Failures
remove the partial file and redact CDN query strings from user-visible errors.

Extraction rejects traversal, absolute and device paths, links outside the
archive root, nested links, special files, duplicate paths, case and Unicode
collisions, privileged modes, excessive entries, excessive individual files,
and excessive expansion. Only sanitized executable bits are preserved.
Windows and Linux require a complete portable root. macOS requires one
`TopiaForge.app` bundle with the embedded runtime payload. A layout the launcher
cannot safely replace falls back to the verified release page.

In current Windows archives, open `TopiaForge.exe` and keep the adjacent
`launcher` folder in place. The same executable forwards terminal commands
such as `topiaforge doctor` to the bundled CLI. The updater uses the internal
launcher and CLI directly.
For a manual upgrade, extract the ZIP to a fresh folder.

## Installation transaction

The packaged CLI acts as an external helper:

1. Wait for the launcher process to exit.
2. Journal a pre-mutation phase.
3. Rename the current complete installation to a same-volume backup.
4. Rename the staged complete installation into place.
5. Launch the new launcher with a one-time health nonce and marker path.
6. Commit only after the new launcher renders its first frame and writes the
   matching marker.

The journal is written atomically with a previous-copy fallback. Pre-mutation
states let recovery distinguish an operation that did not start from a rename
that completed before its next journal write. If startup fails, the helper
terminates the launched process when known, preserves the failed installation,
restores the backup, and relaunches the prior launcher. Startup recovery is
idempotent and does not launch a duplicate process.

The helper replaces only user-writable portable installs and app bundles. It
does not request administrator privileges. Package-manager, read-only, or
otherwise unsupported layouts remain manual.

## Check a release against the last one

Before publishing a Windows release, update the last published archive to it. Installed launchers
see a release only when it carries `topiaforge-update-v1.json` and `topiaforge-update-v1.json.sig`,
and `0.2.0-rc.2` was published without them. From `packages/launcher_data`:

```powershell
dart run tool/launcher_release_update_e2e.dart `
  --from-archive <published zip> --from-version 0.2.0-rc.2 `
  --to-archive <candidate zip> --payload <topiaforge-update-v1.json> `
  --signature <topiaforge-update-v1.json.sig>
```

The published package's own helper swaps the folders and the candidate's real launcher opens and
reports its first frame. A second run breaks the candidate and expects the published launcher back.
With `--signature`, the embedded update key must accept the release's signature. Without it, a key
made for the run signs the payload, which leaves only the real signature unchecked. The check never
contacts GitHub. The discovery and staging code is this checkout's, not the published launcher's, so
note any change to it since that release.

## Key custody

Only `release/update-keys.json` and the matching embedded public key are
committed. The private seed is stored as
`TOPIAFORGE_UPDATE_ED25519_PRIVATE_KEY_B64` in the protected GitHub `release`
environment. Release jobs never print the seed.

The owner must retain an encrypted recovery copy before temporary key material
is removed. Loss of every private-key copy prevents installed `rc.1` launchers
from trusting `rc.2`; a replacement key cannot silently recover that trust.
Compromise requires an incident response, release halt, and a recovery path
appropriate to the already-installed trust root.

## Historical 0.1.0 update rehearsal

These steps describe the earlier 0.1.0-rc.2 plan. For the current Windows demo, use the
[update instructions](../release/notes/v0.2.0-rc.3.md).
The [release policy](../release/release-policy.json) defines the current platform and signing rules.

The earlier plan called for the following checks before creating `0.1.0-rc.2`.

1. Reuse the existing Ed25519 update key; do not rotate it for this test.
2. Confirm release policy still forbids every unsigned/ad-hoc code-signing
   exception.
3. Require Authenticode signing and timestamping for Windows.
4. If macOS is added to that release, require Developer ID signing,
   notarization, and stapling before adding its archive to policy.
5. Bump every catalogued product/component/package version and the launcher
   build constant.
6. Build all archives from the exact protected release SHA.
7. Generate and independently verify the signed update payload and sidecar.
8. Install the immutable public `rc.1` archive on clean Windows and Linux
   hosts.
9. Use the in-app beta check, download, confirmation, helper swap, relaunch,
   and health handshake to reach `rc.2`.
10. Repeat with an injected startup failure and retain evidence that `rc.1`
    was restored with the failed `rc.2` package preserved.

The `rc.2` release is blocked if any platform uses the `rc.1` exception, the
signature is not accepted by an installed `rc.1`, the helper elevates, rollback
fails, or the final package differs from the signed inventory.
