# Public-readiness review

Date: 2026-11-20. Owner: `jdt1/android-audiosink`. Jim requested preparation for
public visibility and selected MIT. Visibility stays **private** until a separate
instruction to make it public. This review does not claim a hardened or generally
installable production release.

## Source and history

- Gitleaks 8.30.1 scanned all locally reachable Git history and a snapshot of
  tracked plus non-ignored source files. Its downloaded binary was checked against
  the upstream SHA-256 manifest. No findings remained after narrowly allowlisting
  the two intentionally public protocol-fixture keys.
- Both keys are documented test data, not app defaults. The configuration does
  not exempt source directories or broadly suppress generic API-key detection.
- All four historical screenshot blobs were visually reviewed. The early Android
  screenshot displays the known public fixture key; other screenshots hide keys
  or show empty pairing fields. Some historical images retain private-LAN/emulator
  addresses. No live pairing key was identified in the screenshots.
- No private signing key, APK, ZIP, installer, saved pairing file or local device
  dump is tracked in the reviewed history. Local build/test evidence stays ignored
  under `_local/`. Git author identity and the existing commit history will be
  visible if the repository becomes public; no history rewrite was performed.
- A scanner and visual review cannot prove absence of every secret. Re-run the
  history scan immediately before a future visibility change.

## Licensing and maintenance

- [MIT](../LICENSE) covers project code, documentation and the original Audio Sink
  application artwork. JDT corporate marks are explicitly excluded in
  [branding terms](../assets/BRANDING.md); third-party terms remain in
  [notices](../THIRD_PARTY_NOTICES.md).
- [Contributing](../CONTRIBUTING.md), [security reporting](../SECURITY.md), a bug
  form, pull-request template and dependency-update configuration are included.
- CI builds Windows and Android, runs protocol/unit/lint checks and scans Git
  history for secrets. Actions are pinned to reviewed commit SHAs.

## Prototype limits for public readers

The per-phone Windows output currently requires the compatible, separately
installed Steam Streaming Speakers driver. No driver or redistribution licence is
bundled. A clean-PC installer is unfinished. Building from source does not remove
that prerequisite. The earlier VAC Lite manual route is documented separately and
is not a replacement for the patchbay's multi-output behavior.

Windows is unsigned and Android uses a local debug signing key for sideloading.
CI-generated APKs can have a different debug signature; preserve the installed
release key or expect to uninstall/reset pairing when changing signatures.

The v0.4 audio path passed a ten-minute screen-off A32 test and installed-app
lifecycle checks; see [validation](validation.md). Human listening quality,
acoustic latency, hour-long stability, battery use, broad device compatibility
and ASIO/exclusive/protected audio are not qualified.

## When visibility is changed

Re-run the history/source audit, verify release assets/checksums and confirm that
the documented brand exceptions and driver limits remain accurate. Enable private
vulnerability reporting and review GitHub secret scanning/push protection and
dependency alerts as available for the public repository. Keep access changes and
publication distinct from this preparation commit.

References: [GitHub repository security guidance](https://docs.github.com/en/code-security/getting-started/quickstart-for-securing-your-repository),
[MIT licence](https://opensource.org/license/mit).
