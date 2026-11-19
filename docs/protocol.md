# Audio protocol v1

One UDP datagram contains exactly 992 bytes. Receiver port: **40100/UDP**.
IPv4 unicast is used. Audio has no acknowledgement or retransmission. The optional
ASC1 presence extension below shares the socket without changing AS01 audio.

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
and already-played packets. The reorder queue is bounded to 64 packets (320 ms),
then trimmed toward the selected target. This leaves room for Android's blocking-write
bursts even at a small prebuffer target. Gaps produce silence; starvation
re-primes the buffer. Large sequence gaps skip forward instead of building seconds
of silence. The output clock keeps running with silence while the network queue
prebuffers or recovers from starvation. This avoids draining AudioTrack while
waiting for packets. This is coarse clock drift correction, not asynchronous
resampling; the wire format is unchanged.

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

## ASC1 authenticated presence

Exactly 160 bytes; request and reply use UDP 40100. Replies return to the request's
source IP/port. The service responds only to a valid HMAC; presence packets do not
claim the audio sender, reset the jitter buffer, or count as rejected audio.

| Offset | Length | Field |
|---|---|---|
| 0 | 4 | ASCII `ASC1` |
| 4 | 1 | 1=request, 2=reply |
| 5 | 16 | Cryptographically random request challenge, echoed verbatim |
| 21 | 16 | Stable receiver UUID in RFC4122/network byte order |
| 37 | 1 | UTF-8 name length, 0–64 bytes |
| 38 | 64 | UTF-8 name, zero padded; truncate on code point boundary |
| 102 | 1 | 1=playback thread ready; 0=not ready |
| 103 | 1 | Audio protocol version, currently 1 (AS01) |
| 104 | 2 | Audio port, unsigned big endian, currently 40100 |
| 106 | 22 | Reserved, zero |
| 128 | 32 | HMAC-SHA256 of bytes 0–127 |

In requests bytes 21–127 must all be zero. The control key is
`HMAC-SHA256(raw 16-byte pairing key, ASCII "AudioSink/control/v1")`.
The final packet HMAC uses that derived key. Compare tags and challenges in constant
time. Windows accepts only a reply to its current random challenge from the queried
UDP peer, with the stored receiver UUID. Never interpret an audio datagram as presence.

The UUID persists in Android's private `pairing` preferences under `device-id`.
Clearing app data changes identity and requires pairing again. This proves possession
of the pairing key, not manufacturer identity. It does not reserve the receiver for
one Windows controller or prevent two key-holders competing to send audio.

Generate the independent fixtures with `python scripts/generate-control-vectors.py`.
Both Java and .NET tests verify the same request/reply bytes. The fixture key is public.
