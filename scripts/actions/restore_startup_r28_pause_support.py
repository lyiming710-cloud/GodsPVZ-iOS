"""Use the original skill rank for the pause-menu Starfruit support card."""

import argparse
import hashlib
import json
from pathlib import Path


PARENT = "c6b6758db6cfec6375a149bc55e203f75983e378eae5df4f178f6118ef7c2657"
# PC passes (49, 4, 60, 9) to InitializeNewPlantSave both at 0x1803A114E
# and at 0x1803A0ADD. Replace the fourth argument without moving any branches.
CALL_SITES = {
    "OptionsMenu_UIController.Start": (0x83FF8 + 12 + 430, "fe 0c 15 00"),
    "OptionsMenu_UIController.LoadSupportCard": (0x84464 + 12 + 97, "fe 0c 06 00"),
}


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 pause support input DLL")
    candidate = bytearray(parent)
    for method, (offset, original) in CALL_SITES.items():
        if parent[offset:offset + 9] != bytes.fromhex(original + " 28 3f 02 00 06"):
            raise ValueError(f"Unexpected support initializer in {method}")
        candidate[offset:offset + 4] = bytes.fromhex("1f 09 00 00")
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
        "methods": list(CALL_SITES),
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
