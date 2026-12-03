"""Restore Grid.CanPlanting's original same-layer device occupancy test."""

import argparse
import hashlib
import json
from pathlib import Path
import struct

PARENT = "0343bbdc53047ef1f333d917cf60ebd319fed3ee179d115ea81539b9da7f25e6"
METHOD_RVA_CELL = 0x1845520  # MethodDef 0x06000296
METHOD_FILE_OFFSET = 0x31E54
SECTION_HEADER = 0x1C8
FILE_ALIGNMENT = 0x200

PLANT_OCCUPY_STATE = 0x040004DA
DEVICE_SLOTS = (
    0x0400038C,  # Grid.device_bottom
    0x0400038F,  # Grid.device_sheath
    0x0400038D,  # Grid.device_common
    0x04000390,  # Grid.device_top
)
UNITY_OBJECT_TRUTH = 0x0A00000B


def restore_grid_device_occupancy(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected Adventure candidate for the planting occupancy repair")

    header = parent[METHOD_FILE_OFFSET:METHOD_FILE_OFFSET + 12]
    code_size, = struct.unpack_from("<I", header, 4)
    body = parent[METHOD_FILE_OFFSET + 12:METHOD_FILE_OFFSET + 12 + code_size]

    # The original body reaches IL_010A after its existing terrain and plant
    # checks. Restore the subsequent device check shown at PC VA
    # 0x180329EC6–0x180329F53 without moving any existing branch target.
    return_if_empty = []
    for token in DEVICE_SLOTS:
        return_if_empty.append(
            b"\x02\x7b" + struct.pack("<I", token)     # ldarg.0; ldfld
            + b"\x28" + struct.pack("<I", UNITY_OBJECT_TRUTH)
            + b"\x16\xfe\x01\x2a"                    # ldc.i4.0; ceq; ret
        )
    original_success = body[-2:]
    jump_offset = len(original_success)
    jump_table = bytearray()
    for block in return_if_empty:
        jump_table.extend(struct.pack("<i", jump_offset))
        jump_offset += len(block)
    guard = (b"\x03\x7b" + struct.pack("<I", PLANT_OCCUPY_STATE)
        + b"\x45" + struct.pack("<I", len(DEVICE_SLOTS)) + jump_table
        + original_success + b"".join(return_if_empty))
    code = body[:-2] + guard

    section_rva, _, section_start = struct.unpack_from("<3I", parent, SECTION_HEADER + 12)
    new_rva = section_rva + len(parent) - section_start
    result = bytearray(parent)
    result.extend(header[:4] + struct.pack("<I", len(code)) + header[8:] + code)
    section_size = len(result) - section_start
    raw_size = (section_size + FILE_ALIGNMENT - 1) & -FILE_ALIGNMENT
    result.extend(bytes(raw_size - section_size))
    struct.pack_into("<I", result, METHOD_RVA_CELL, new_rva)
    struct.pack_into("<I", result, SECTION_HEADER + 8, section_size)
    struct.pack_into("<I", result, SECTION_HEADER + 16, raw_size)
    return bytes(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore_grid_device_occupancy(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-grid-device-occupancy.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": "0x06000296 Grid.CanPlanting",
        "original_pc_device_occupancy_span": ["0x180329EC6", "0x180329F53"],
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
