# Audio protocol v1

One UDP datagram contains exactly 992 bytes. Receiver port: **40100/UDP**.
IPv4 unicast is used. No discovery, handshake, acknowledgement or retransmission
is implemented in this prototype.

| Offset | Length | Field |
|---|---|---|
| 0 | 4 | ASCII `AS01` |
| 4 | 8 | Random sender session ID |
| 12 | 4 | Unsigned sequence number, big endian, starting at zero |
| 16 | 960 | AES-GCM encrypted PCM payload |
| 976 | 16 | AES-GCM authentication tag |

PCM: 240 interleaved stereo frames of signed 16-bit **little-endian** samples,
left then right, at 48000 frames/second. Each packet represents 5 ms.
There is no compression or sample-rate negotiation in v1.

The 32-hex-digit pairing key represents 16 random bytes (AES-128).
The GCM nonce is bytes 4–15: session ID followed by sequence. Bytes 0–15 are
authenticated additional data. A new sender object generates a fresh cryptographic
session ID; the sequence counter may never wrap. Reconnect before exhaustion.
Session IDs supplied to the codec constructor are for deterministic tests only.

The receiver authenticates packets before allowing a session or endpoint to take
ownership. It pins the sender IP/port and session until two seconds have elapsed
without packets from that session. It rejects malformed, unauthenticated, duplicate
and already-played packets. The reorder queue is bounded to the selected target
plus eight packets, then trimmed toward the target. Gaps produce silence; starvation
re-primes the buffer. Large sequence gaps skip forward instead of building seconds
of silence. This is coarse clock drift correction, not asynchronous resampling.

## Security limits

Audio encryption prevents passive LAN listeners from recovering content without
the key. Anyone with the key can send audio. No identity/certificate infrastructure,
forward secrecy, rate limiting or persistent replay ledger exists. Replays from an
older session may be accepted after session expiry or service restart. Treat this
as a paired trusted-LAN prototype; do not expose the UDP port publicly.

No pairing keys or audio payloads are written to logs. The test key
`000102030405060708090a0b0c0d0e0f` in fixtures is public test data, never an app default.
Regenerate it with `java scripts/GenerateProtocolVector.java` from the repo root.
The C# encoder and Java decoder both verify the same checked-in fixture.
