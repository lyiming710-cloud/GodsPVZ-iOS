"""Restore the random wave's original spawn-position assignment."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "225874b3007382ad72280cbf9f185ce54084ce15d9eddf26eb6dc9ef8ae1454d"
START = 0x1AA94 + 0xC6
END = 0x1AA94 + 0x10B
OLD = bytes.fromhex(
    "02 7b09020004 fe0e0500 3800000000 fe0c0500 7bb4030004 "
    "fe0c0300 fe0c0200 285b010006 fe0e0600 fe0c0900 fe0c0c00 "
    "7dfa010004 fe0c0600 7b9d00000a 26 3800000000"
)
# enemy.position = GetRandomPosition(zombieSelect.id, chosenRow, enemy.gridX);
# The original selector supplies the (57, 28, 0) offset from the grid origin.
POSITION = bytes.fromhex("fe0c0900 02 0e02 7bff010004 fe0c0200 fe0c0300 28a9010006 7dfa010004")


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT or parent[START:END] != OLD:
        raise ValueError("Unexpected R28 random spawn position block")
    result = bytearray(parent)
    result[START:END] = POSITION.ljust(END - START, b"\x00")
    struct.pack_into("<H", result, 0x1AA94 + 2, 5)
    return bytes(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()

    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    data = restore(dll.read_bytes())
    digest = hashlib.sha256(data).hexdigest()
    dll.write_bytes(data)
    report = {
        "parent_sha256": PARENT,
        "candidate_sha256": digest,
        "method": "0x060001A6 EnemySelecter.AddEnemy",
        "android_add_enemy": "0x01363424 calls GetRandomPosition then stores three coordinates",
    }
    (args.evidence / "r28-random-wave-spawn.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(digest)
