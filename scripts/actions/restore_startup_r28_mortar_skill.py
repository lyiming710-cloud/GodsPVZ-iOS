"""Restore the original skill-13 firing callback for Potatomortar."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "00817cf9dbb2dc528ecce2eaa0ce64ff06fe8340a75e93e2c5739df5f0819001"
METHOD = 0x65E50
IL_SIZE = 898
# The exact linked constructor has no branches or EH. Each substitution
# saves three bytes while pushing the same int32 as the original ldc.i4.
SHORT_CONSTANTS = {
    0x41: 1, 0x5C: 4, 0x77: 10, 0x92: 16,
    0xAD: 19, 0x119: 10, 0x134: 1, 0x14F: 4,
}


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 SkillManager input DLL")
    start = METHOD + 12
    body = parent[start:start + IL_SIZE]
    if body[0x3C:0x57] != bytes.fromhex(
        "7e 9f 06 00 04 20 01 00 00 00 14 fe 06 ff 04 00 06 73 e9 04 00 06 6f 47 02 00 0a"
    ):
        raise ValueError("Unexpected existing Awake1 registration")

    # PC 0x18038553D-0x18038558C reads dictionary_Awake (static offset 0),
    # consumes the encoded Awake1 MethodInfo at 0x181BC75B8 and adds key 13.
    # Awake1 sets supperHit and calls PlantAttackStart. Skill.Function13
    # already implements the damage multiplier and is left in place.
    registration = body[0x3C:0x41] + b"\x1f\x0d" + body[0x46:0x57]
    rebuilt = bytearray()
    cursor = 0
    edits = {i: (5, bytes((0x1F, value))) for i, value in SHORT_CONSTANTS.items()}
    edits[0x8D] = (0, registration)
    for offset, (old_size, replacement) in sorted(edits.items()):
        if old_size and body[offset:offset + 5] != b"\x20" + struct.pack("<i", SHORT_CONSTANTS[offset]):
            raise ValueError(f"Unexpected constant at constructor IL_{offset:04X}")
        rebuilt.extend(body[cursor:offset])
        rebuilt.extend(replacement)
        cursor = offset + old_size
    rebuilt.extend(body[cursor:])
    if len(rebuilt) != IL_SIZE:
        raise ValueError("SkillManager constructor must retain its existing size")

    candidate = bytearray(parent)
    candidate[start:start + IL_SIZE] = rebuilt
    return bytes(candidate)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-mortar-skill.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": {"0x060004FD": "SkillManager..cctor"},
        "original_pc_awake_binding": "0x18038553D-0x18038558C",
        "skill_key": 13,
        "delegate": "0x060004FF SkillManager.Awake1",
        "repro_run": 46705623050,
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)

