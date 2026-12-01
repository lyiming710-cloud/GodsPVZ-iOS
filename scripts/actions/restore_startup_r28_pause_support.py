"""Restore Starfruit support and original defaults for the linked almanac."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "c6b6758db6cfec6375a149bc55e203f75983e378eae5df4f178f6118ef7c2657"
# PC passes (49, 4, 60, 9) to InitializeNewPlantSave both at 0x1803A114E
# and at 0x1803A0ADD. Replace the fourth argument without moving any branches.
CALL_SITES = {
    "OptionsMenu_UIController.Start": (0x83FF8 + 12 + 430, "fe 0c 15 00"),
    "OptionsMenu_UIController.LoadSupportCard": (0x84464 + 12 + 97, "fe 0c 06 00"),
}
SKILL_COUNT_METHOD = 0x64780
SKILL_COUNT_OLD_SIZE = 175
# The PC functions use a word store covering Plant.attackable (b5) and
# Plant.blockable (b6). In CIL these are independent Boolean fields.
SKILL_STATE_BODIES = {
    "SkillManager.End148": (0x684CC, 15, "02 16 7d c3 04 00 04 02 16 7d c4 04 00 04 2a"),
    "SkillManager.End149": (0x68D40, 15, "02 16 7d c3 04 00 04 02 16 7d c4 04 00 04 2a"),
    "SkillManager.Awake150": (0x68D5C, 29,
        "02 22 0a d7 a3 3c 7d cb 04 00 04 02 17 7d c3 04 00 04 02 17 7d c4 04 00 04 2a"),
    "SkillManager.End150": (0x697CC, 15, "02 16 7d c3 04 00 04 02 16 7d c4 04 00 04 2a"),
}
# The original 0x180394035 word store initializes both mooksCheck and
# eliteCheck before setting bossCheck at 0x18039403E.
ZOMBIE_FILTER_METHOD = 0x78DE4
ZOMBIE_FILTER_OLD_SIZE = 59


def replace_body(candidate, offset, capacity, code):
    struct.pack_into("<I", candidate, offset + 4, len(code))
    start = offset + 12
    candidate[start:start + capacity] = code.ljust(capacity, b"\0")


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 pause support input DLL")
    candidate = bytearray(parent)
    for method, (offset, original) in CALL_SITES.items():
        if parent[offset:offset + 9] != bytes.fromhex(original + " 28 3f 02 00 06"):
            raise ValueError(f"Unexpected support initializer in {method}")
        candidate[offset:offset + 4] = bytes.fromhex("1f 09 00 00")
    # The PC overloads at 0x180375CD0 and 0x180375E00 use the same
    # stars/skill-ID table. The first reads this.order instead of an argument.
    code = bytes.fromhex("02 02 7b 61 06 00 04 28 cd 04 00 06 2a")
    replace_body(candidate, SKILL_COUNT_METHOD, SKILL_COUNT_OLD_SIZE, code)
    for offset, capacity, body in SKILL_STATE_BODIES.values():
        replace_body(candidate, offset, capacity, bytes.fromhex(body))
    code = bytes.fromhex(
        "02 73 7c 02 00 0a 7d 5d 07 00 04 "   # zombieWindowList = new List
        "02 17 7d 64 07 00 04 "                # mooksCheck = true
        "02 17 7d 65 07 00 04 "                # eliteCheck = true
        "02 17 7d 66 07 00 04 "                # bossCheck = true
        "02 28 14 00 00 0a 2a"                 # MonoBehaviour constructor
    )
    replace_body(candidate, ZOMBIE_FILTER_METHOD, ZOMBIE_FILTER_OLD_SIZE, code)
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
    (args.evidence / "r28-pause-support.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "methods": [*CALL_SITES, "PlantSave.GetSkillNum_Unlocked()", *SKILL_STATE_BODIES, "Almanac_ZombieHome..ctor()"],
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
