# Security policy

## Supported versions

Only the latest v0.4 prerelease is maintained. Earlier alpha builds are historical
prototypes. Neither app is a hardened internet-facing audio service.

## Report a vulnerability

Do not post pairing keys, decrypted audio or exploitable details in a public issue.
Use **Security → Report a vulnerability** on GitHub when private reporting is
available. If it is unavailable, use the contact page linked from
[JDT Engineering](https://jdtengineering.nl) to arrange a private reporting channel
before sending sensitive details. There is no guaranteed response time or bounty.

## Intended boundary

Use a trusted private LAN. Do not port-forward TCP or UDP 40100 to the internet.
The pairing key authorizes a sender; keep it private and replace it if exposed.
Replacing a key requires updating the saved Windows pairing. Windows stores saved
keys with current-user DPAPI; Android stores its key privately and excludes backup.

v0.4 audio uses AES-GCM and mutual challenge authentication over TCP. UDP presence
is authenticated; legacy UDP audio remains for compatibility/tools. This provides
neither forward secrecy nor a certificate infrastructure. Read the full
[protocol security limits](docs/protocol.md#security-limits), including legacy replay
limits. A key holder can send audio; this is not multi-user access control.

The Windows app runs elevated to manage its temporary audio endpoints. Install
only trusted builds and keep Windows updated. Driver packages are separately
licensed prerequisites and are never bundled. Windows releases are unsigned and
Android APKs use a local debug signing key for sideloading. The GitHub source/CI
artifacts do not contain that private signing key. Check release SHA-256 sums;
hashes confirm file integrity, not publisher identity.
