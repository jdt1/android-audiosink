"""Independent ASC1 fixtures; public test key, never a production pairing key."""
from pathlib import Path
import hashlib
import hmac
import uuid

key = bytes.fromhex("00112233445566778899aabbccddeeff")
control = hmac.digest(key, b"AudioSink/control/v1", hashlib.sha256)
root = Path(__file__).resolve().parents[1] / "tests" / "fixtures"
for kind in (1, 2):
    packet = bytearray(128)
    packet[:5] = b"ASC1" + bytes([kind])
    packet[5:21] = bytes(range(16))
    if kind == 2:
        packet[21:37] = uuid.UUID("11223344-5566-7788-99aa-bbccddeeff00").bytes
        name = b"Galaxy A32"
        packet[37] = len(name)
        packet[38:38 + len(name)] = name
        packet[102:104] = b"\1\1"
        packet[104:106] = (40100).to_bytes(2, "big")
    packet += hmac.digest(control, packet, hashlib.sha256)
    (root / f"control-{kind}.hex").write_text(packet.hex() + "\n", encoding="ascii")

# The TCP server issues a fresh challenge after its identity reply. The client
# must answer with a type-2 proof; echoing a recorded type-1 request is invalid.
for kind, filename in ((1, "reliable-challenge"), (2, "reliable-proof")):
    packet = bytearray(128)
    packet[:5] = b"ASC1" + bytes([kind])
    packet[5:21] = bytes(range(16, 32))
    if kind == 2:
        packet[21:37] = uuid.UUID("22334455-6677-8899-aabb-ccddeeff0011").bytes
        packet[37] = 7
        packet[38:45] = b"Windows"
        packet[102:104] = b"\1\1"
        packet[104:106] = (40100).to_bytes(2, "big")
    packet += hmac.digest(control, packet, hashlib.sha256)
    (root / f"{filename}.hex").write_text(packet.hex() + "\n", encoding="ascii")
