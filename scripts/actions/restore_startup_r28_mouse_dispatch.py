"""Restore the per-frame mouse dispatcher used by the original PC player."""

import argparse
import hashlib
import json
from pathlib import Path


PARENT = "4db0d9afc5157817ac33e85adc07ffae45f320b62c4f3148237cd00ae3b5ea56"
METHOD = 0x1DF14
GATE = METHOD + 12 + 0xCD
LEFT_ONLY = bytes.fromhex("16 28 1f 00 00 0a 39 06 00 00 00")


def restore(parent: bytes) -> bytes:
    end = GATE + len(LEFT_ONLY)
    if hashlib.sha256(parent).hexdigest() != PARENT or parent[GATE:end] != LEFT_ONLY:
        raise ValueError("Unexpected R28 MouseManager.Update input DLL")
    # Original Update reaches the preview/live input handlers each frame.
    # The live handler already tests left and right separately.
    return parent[:GATE] + bytes(len(LEFT_ONLY)) + parent[end:]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-mouse-dispatch.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": {"0x060001C2": "MouseManager.Update"},
        "original_pc_dispatch": "0x180321E04-0x180321E68",
        "repro_run": 46716559737,
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)

