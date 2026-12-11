"""Clear the reused almanac skill readout before loading a plant."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "b20982f15ffd7274ef50341a9834981ce55553e95569cdc1bb2dcda5673a771a"
METHOD = "0x0600058A Almanac_SkillSystem.LoadData"
METHOD_RVA_CELL = 0x1848460
METHOD_FILE_OFFSET = 0x7399C
SECTION_HEADER = 0x1C8
FILE_ALIGNMENT = 0x200
EMPTY_STRING = 0x70004533
SET_TEXT = 0x0A00004B
GET_GAME_OBJECT = 0x0A000009
SET_ACTIVE = 0x0A000007
TEXT_FIELDS = (
    0x04000726,  # title
    0x04000727,  # description
    0x04000728,  # duration
    0x0400072B,  # text_Charge
    0x0400072C,  # text_ChargeLayer
    0x0400072D,  # text_ChargeType
    0x0400072E,  # text_TriggerType
)
ICONS = (0x04000729, 0x0400072A)  # hourglass, ammo


def clear_readout() -> bytes:
    # Use the same TMP and GameObject calls as UpdateSkillTexts. The normal
    # unlocked selection fills the readout again within the same method.
    # A locked slot deliberately skips that selection and keeps it empty.
    text = [
        b"\x02\x7b" + struct.pack("<I", field)                 # ldarg.0; ldfld
        + b"\x72" + struct.pack("<I", EMPTY_STRING)            # ldstr ""
        + b"\x17\x6f" + struct.pack("<I", SET_TEXT)             # ldc.i4.1; callvirt
        for field in TEXT_FIELDS
    ]
    icons = [
        b"\x02\x7b" + struct.pack("<I", field)
        + b"\x6f" + struct.pack("<I", GET_GAME_OBJECT)
        + b"\x16\x6f" + struct.pack("<I", SET_ACTIVE)           # ldc.i4.0; callvirt
        for field in ICONS
    ]
    return b"".join(text + icons)


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Expected the exact R28 input with the secondary armor display repair")
    header = parent[METHOD_FILE_OFFSET:METHOD_FILE_OFFSET + 12]
    size, = struct.unpack_from("<I", header, 4)
    if size != 685 or header[:4] != b"\x13\x30\x05\x00":
        raise ValueError("Unexpected almanac method header")
    start = METHOD_FILE_OFFSET + len(header)
    body = clear_readout() + parent[start:start + size]

    # Prepend to a relocated copy. The old CIL's relative branches, local
    # signature, selector behavior and stack limit all remain intact.
    section_rva, _, section_start = struct.unpack_from("<3I", parent, SECTION_HEADER + 12)
    candidate = bytearray(parent)
    new_rva = section_rva + len(candidate) - section_start
    candidate.extend(header[:4] + struct.pack("<I", len(body)) + header[8:] + body)
    section_size = len(candidate) - section_start
    raw_size = (section_size + FILE_ALIGNMENT - 1) & -FILE_ALIGNMENT
    candidate.extend(bytes(raw_size - section_size))
    struct.pack_into("<I", candidate, METHOD_RVA_CELL, new_rva)
    struct.pack_into("<I", candidate, SECTION_HEADER + 8, section_size)
    struct.pack_into("<I", candidate, SECTION_HEADER + 16, raw_size)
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
    (args.evidence / "r28-almanac-skill-display.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": METHOD,
        "cleared_text_fields": len(TEXT_FIELDS),
        "disabled_status_icons": len(ICONS),
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)


if __name__ == "__main__":
    main()
