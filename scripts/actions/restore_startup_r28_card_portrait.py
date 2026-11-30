"""Restore the original plant portrait assignment when creating battle cards."""

import argparse
import hashlib
import json
import struct
from pathlib import Path

from prepare_startup_r28_plugin import CANDIDATE


DESKTOP_PARENT = "a001a92d0efd50ce1f02d10bc58a0a83111157d69271cc0ebc98881f145f4477"

# MethodDef 0x060002DE and its old body in the R28 PE.
METHOD_RVA_OFFSET = 0x18459A0
OLD_RVA = 0x37CC0
OLD_BODY_OFFSET = 0x35EC0
BODY_HEADER_SIZE = 12

# The last section's zero-filled file padding has room for the longer body.
# The new virtual range remains inside the existing SizeOfImage.
SECTION_SIZE_OFFSET = 0x1D0
SECTION_VIRTUAL_SIZE = 24_712_847
SECTION_RVA = 0x11A000
NEW_RVA = 0x18AB690
NEW_BODY_OFFSET = 0x18A6890

# Same existing field and method operands as Card.Initialize_PreCard:
# cardFace.sprite = ResourceManager.card_Choose_PlantPortraits[plantData.plantID].
SET_PORTRAIT = bytes.fromhex(
    "02 7b 08 04 00 04 7e d7 02 00 04 02 7b fe 03 00 04 "
    "7b 0f 04 00 04 6f 40 00 00 0a 6f 41 00 00 0a"
)


def restore_card_portrait(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() not in (CANDIDATE, DESKTOP_PARENT):
        raise ValueError("Unexpected R28 input DLL")

    header = bytearray(parent[OLD_BODY_OFFSET:OLD_BODY_OFFSET + BODY_HEADER_SIZE])
    code_start = OLD_BODY_OFFSET + BODY_HEADER_SIZE
    code_size = struct.unpack_from("<I", header, 4)[0]
    code = parent[code_start:code_start + code_size]
    if code[:6] != bytes.fromhex("03 39 3d 00 00 00") or code[-1] != 0x2A:
        raise ValueError("Unexpected Initialize_PlantSave control flow")

    # Original PC enters the null-reference path for a missing PlantSave.
    # Dereference the save in the original field store, without the early return.
    code = code[6:-1] + SET_PORTRAIT + bytes([0x2A])
    struct.pack_into("<I", header, 4, len(code))
    body = header + code

    out = bytearray(parent)
    end = NEW_BODY_OFFSET + len(body)
    if (end > len(out) or any(out[NEW_BODY_OFFSET:end]) or
            struct.unpack_from("<I", out, METHOD_RVA_OFFSET)[0] != OLD_RVA or
            struct.unpack_from("<I", out, SECTION_SIZE_OFFSET)[0] != SECTION_VIRTUAL_SIZE):
        raise ValueError("Unexpected R28 method or section layout")
    out[NEW_BODY_OFFSET:end] = body
    struct.pack_into("<I", out, METHOD_RVA_OFFSET, NEW_RVA)
    struct.pack_into("<I", out, SECTION_SIZE_OFFSET, NEW_RVA - SECTION_RVA + len(body))
    return bytes(out)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    parent = dll.read_bytes()
    candidate = restore_card_portrait(parent)
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-battle-card-portrait.json").write_text(
        json.dumps(
            dict(
                parent_sha256=hashlib.sha256(parent).hexdigest(),
                candidate_sha256=digest,
                method="Card.Initialize_PlantSave",
                token="0x060002DE",
                original_pc_image_assignment="0x1803448D5",
                old_rva=hex(OLD_RVA),
                new_rva=hex(NEW_RVA),
            ),
            indent=2,
        ) + "\n",
        encoding="utf-8",
    )
    print(digest)


if __name__ == "__main__":
    main()
