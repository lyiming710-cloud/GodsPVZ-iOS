"""Fix the three numeric fields on the R28 secondary armor almanac page."""

import argparse
import hashlib
import json
from pathlib import Path


PARENT = "2f90e5b5a297555bb697ea227a12a69447a57da874ce151148b02c150519a09f"
METHOD = "0x060005A1 Almanac_ZombieDetailPage.LoadArmor2Info"
# Keep the long ldloca instructions (FE 0D + uint16) and redirect only
# their local indices to the values written by ZA_GetArmor2Hp/Toughness/Def.
DISPLAY_LOCALS = (
    (0x77300, 24, 8),
    (0x7734F, 25, 9),
    (0x77399, 26, 10),
)


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Expected the exact R28 device IPA input")
    candidate = bytearray(parent)
    for offset, damaged_local, computed_local in DISPLAY_LOCALS:
        if parent[offset:offset + 4] != bytes((0xFE, 0x0D, damaged_local, 0)):
            raise ValueError(f"Unexpected almanac local load at {offset:#x}")
        candidate[offset + 2] = computed_local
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
        "local_loads": [
            {"offset": hex(offset), "before": damaged, "after": computed}
            for offset, damaged, computed in DISPLAY_LOCALS
        ],
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)


if __name__ == "__main__":
    main()
