"""Restore the native board-plane mouse coordinate in a staged R28 project."""

import argparse
import hashlib
import json
from pathlib import Path

from prepare_startup_r28_plugin import CANDIDATE


# Fat method body 0x060001C2 (MouseManager.Update), IL_0000 through IL_0023.
PREFIX_OFFSET = 0x1DF20
ORIGINAL_PREFIX = bytes.fromhex(
    "28 04 00 00 0a fe 0e 00 00 fe 0c 00 00 39 ee ff ff ff "
    "fe 0c 00 00 28 23 00 00 0a 6f 1c 00 00 0a fe 0e 01 00"
)
RESTORED_PREFIX = bytes.fromhex(
    "28 04 00 00 0a 0a 06 39 f4 ff ff ff "
    "06 28 23 00 00 0a 6f 1c 00 00 0a 0b "
    "12 01 22 00 00 00 00 7d 9d 00 00 0a"
)
# The compact local opcodes make room for: ldloca.s V_1; ldc.r4 0;
# stfld UnityEngine.Vector3::z (existing MemberRef 0x0A00009D).
# IL_0024 and all subsequent instructions stay at their existing offsets.


def mouse_plane_candidate(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != CANDIDATE:
        raise ValueError("R28 parent DLL hash mismatch")
    end = PREFIX_OFFSET + len(ORIGINAL_PREFIX)
    if parent[PREFIX_OFFSET:end] != ORIGINAL_PREFIX:
        raise ValueError("MouseManager.Update prefix mismatch")
    return parent[:PREFIX_OFFSET] + RESTORED_PREFIX + parent[end:]


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = mouse_plane_candidate(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-mouse-plane.json").write_text(
        json.dumps(
            dict(
                parent_sha256=CANDIDATE,
                candidate_sha256=digest,
                method="MouseManager.Update",
                token="0x060001C2",
                native_store="0x180321906",
                change="Set the ScreenToWorldPoint result z to +0 before storing mouseWorldPosition",
            ),
            indent=2,
        ) + "\n",
        encoding="utf-8",
    )
    print(digest)


if __name__ == "__main__":
    main()
