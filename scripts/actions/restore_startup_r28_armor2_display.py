"""Fix the R28 secondary armor almanac labels and numeric fields."""

import argparse
import hashlib
import json
from pathlib import Path


PARENT = "2f90e5b5a297555bb697ea227a12a69447a57da874ce151148b02c150519a09f"
METHOD = "0x060005A1 Almanac_ZombieDetailPage.LoadArmor2Info"
METHOD_FILE_OFFSET = 0x77204
# Keep the long ldloca instructions (FE 0D + uint16) and redirect only
# their local indices to the values written by ZA_GetArmor2Hp/Toughness/Def.
DISPLAY_LOCALS = (
    (0x77300, 24, 8),
    (0x7734F, 25, 9),
    (0x77399, 26, 10),
)
# Like the subtract/zero branches at PC 0x180392303 and 0x180392477,
# test each adjusted armor type for zero. Testing the earlier "no armor"
# flag here skips the names and descriptions of types 1, 2 and 3.
ARMOR_CASES = (
    (31, 1, 2), (59, 1, 3), (87, 1, 5),
    (504, 18, 19), (532, 18, 20), (560, 18, 21),
)


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Expected the exact R28 device IPA input")
    candidate = bytearray(parent)
    for offset, damaged_local, computed_local in DISPLAY_LOCALS:
        if parent[offset:offset + 4] != bytes((0xFE, 0x0D, damaged_local, 0)):
            raise ValueError(f"Unexpected almanac local load at {offset:#x}")
        candidate[offset + 2] = computed_local
    for il_offset, damaged_local, adjusted_type in ARMOR_CASES:
        offset = METHOD_FILE_OFFSET + il_offset
        if parent[offset:offset + 5] != bytes((0xFE, 0x0C, damaged_local, 0, 0x3A)):
            raise ValueError(f"Unexpected almanac armor case at {offset:#x}")
        candidate[offset + 2] = adjusted_type
        candidate[offset + 4] = 0x39  # brfalse
    return bytes(candidate)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-armor2-display.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": METHOD,
        "repaired_armor_case_branches": len(ARMOR_CASES),
        "local_loads": [
            {"offset": hex(offset), "before": damaged, "after": computed}
            for offset, damaged, computed in DISPLAY_LOCALS
        ],
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)


if __name__ == "__main__":
    main()
