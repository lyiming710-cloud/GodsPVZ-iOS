"""Restore source-backed menu behavior on the qualified R28 desktop DLL."""

import argparse
import hashlib
import json
from pathlib import Path


PARENT = "7cdb6e44f2e7f9237f3f537246a4aa1eedb198f4647ca936daf7ef881cf9abc7"

# Restored TestLocked uses (challengeType - 1) and (challengeType - 2)
# as zero tests. Original PC compare and jump instructions start at 0x180374CA6.
# PreviewData uses the incoming float, saved by original PC at 0x1803A14C0.
# OpenDeviceHome and OpenDevice_BOM both call DeviceHome.Open(0) after
# SetActive returns. Let that existing call select the device after the
# detail component's Awake has initialized its prefab list.
MENU_EDITS = (
    (0x6AA76, "fe 0c 01 00 3a", "fe 0c 02 00 39"),
    (0x6AA92, "fe 0c 01 00 3a", "fe 0c 06 00 39"),
    (0x85000, "fe 0d 09 00", "0f 01 00 00"),
    (0x10A5AFD, "02 28 62 05 00 06", "00 00 00 00 00 00"),
)

# SavesUIController.LoadData tail-calls its private LoadPlayerSaves at
# original PC 0x1803A96FA. Preserve that same-type call in managed CIL.
LOAD_DATA_OFFSET = 0x88905
LOAD_DATA_BODY = (
    "ee 02 03 7d ab 08 00 04 03 39 2d 00 00 00 "
    "03 7b 10 03 00 04 39 22 00 00 00 02 7b ad 08 00 04 39 17 00 00 00 "
    "02 7b ad 08 00 04 03 7b 10 03 00 04 7b 27 06 00 04 17 6f 4b 00 00 0a 2a"
)
REFRESHED_LOAD_DATA_CIL = (
    "02 03 7d ab 08 00 04 "
    "02 7b ad 08 00 04 03 7b 10 03 00 04 7b 27 06 00 04 17 6f 4b 00 00 0a "
    "02 28 a7 06 00 06 2a"
)


def restore_menu_methods(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 menu input DLL")
    candidate = bytearray(parent)
    code = bytes.fromhex(REFRESHED_LOAD_DATA_CIL)
    refreshed = (bytes([len(code) << 2 | 2]) + code).ljust(len(bytes.fromhex(LOAD_DATA_BODY)), b"\x00")
    refresh = (LOAD_DATA_OFFSET, LOAD_DATA_BODY, refreshed.hex())
    for offset, old_hex, new_hex in (*MENU_EDITS, refresh):
        old = bytes.fromhex(old_hex)
        new = bytes.fromhex(new_hex)
        if len(old) != len(new) or parent[offset:offset + len(old)] != old:
            raise ValueError(f"Unexpected R28 menu method data at {offset:#x}")
        candidate[offset:offset + len(old)] = new
    return bytes(candidate)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore_menu_methods(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-menu-methods.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "methods": {
            "0x06000533": "Restore original rescue and hard mode unlock branches",
            "0x0600055D": "Use existing Open(0) for first device selection after Awake",
            "0x060006A3": "Refresh original save list after loading profile",
            "0x0600065D": "Format incoming plant preview value",
        },
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
