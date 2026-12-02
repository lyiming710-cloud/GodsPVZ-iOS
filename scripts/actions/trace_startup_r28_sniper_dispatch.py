"""Trace the real target result inside the desktop sniper probe's Unity process."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


SOURCE_SHA256 = "0343bbdc53047ef1f333d917cf60ebd319fed3ee179d115ea81539b9da7f25e6"
METHOD_RVA_CELL = 0x1844950  # 0x060001D9, MouseManager.MouseDown_PlantSkillCrosshairs
METHOD_FILE_OFFSET = 0x10A3A00
SECTION_HEADER = 0x1C8  # .n29meta, the final section in this candidate
FILE_ALIGNMENT = 0x200


def instrument(source: bytes) -> bytes:
    if hashlib.sha256(source).hexdigest() != SOURCE_SHA256:
        raise ValueError("Unexpected input for the desktop sniper dispatch trace")

    header = source[METHOD_FILE_OFFSET:METHOD_FILE_OFFSET + 12]
    code_size = struct.unpack_from("<I", header, 4)[0]
    start = METHOD_FILE_OFFSET + len(header)
    code = bytearray(source[start:start + code_size])
    query_offset, resume_offset = 0x26, 0x2C
    query = code[query_offset:resume_offset]  # GetZombieUnderMouse(plantID); stloc.1

    # Keep existing branch targets. The trampoline records the original local
    # using the same Unity object truth test as the game's targeting branch.
    code[query_offset:resume_offset] = b"\x38" + struct.pack("<i", code_size - query_offset - 5) + b"\x00"
    code.extend(query)
    code.extend(bytes.fromhex("07 28 0b 00 00 0a 2d 07"))  # ldloc.1; op_Implicit; brtrue.s hit
    code.extend(b"\x20" + struct.pack("<i", 260118) + b"\x2b\x05")
    code.extend(b"\x20" + struct.pack("<i", 260119))
    code.extend(bytes.fromhex("8c 0e 00 00 01 28 10 00 00 0a"))  # box int32; Debug.Log(object)
    code.extend(b"\x38" + struct.pack("<i", resume_offset - len(code) - 5))

    section_rva, _, section_start = struct.unpack_from("<3I", source, SECTION_HEADER + 12)
    new_rva = section_rva + len(source) - section_start
    result = bytearray(source)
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
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    diagnostic = instrument(dll.read_bytes())
    digest = hashlib.sha256(diagnostic).hexdigest()
    dll.write_bytes(diagnostic)
    (args.evidence / "r28-sniper-dispatch-trace.json").write_text(json.dumps({
        "source_sha256": SOURCE_SHA256,
        "diagnostic_sha256": digest,
        "method": "0x060001D9 MouseManager.MouseDown_PlantSkillCrosshairs",
        "log_empty": 260118,
        "log_target": 260119,
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
