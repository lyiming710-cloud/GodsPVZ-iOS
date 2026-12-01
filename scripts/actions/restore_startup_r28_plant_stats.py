"""Restore the original rank lookup and refresh every loaded player profile."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "6fb6b55bcdf15beea45b4fc842f814b5f528802c451864879446c9b0e5a88467"
CLONE_DATA_START = 0x2BAE4 + 12
LOAD_SAVES_START = 0x2A438
LOAD_SAVES_SIZE = 231

# PC 0x18032DB0C-0x18032DB40 selects offsets 0, 20, 50, 90, 140.
# Reuse the existing subtraction results and branch destinations.
RANK_BRANCHES = (
    (0x42, "fe 0c 01 00 3a", "fe 0c 0d 00 39"),
    (0x5E, "fe 0c 01 00 3a", "fe 0c 10 00 39"),
    (0x7A, "fe 0c 01 00 3a", "fe 0c 0f 00 39"),
)

# Existing profile and list operands in the pinned managed image.
PLAYER_SAVE = "7b 10 03 00 04"
SAVE_LIST = "7b 11 03 00 04"
PROFILES = SAVE_LIST + " 7b 4e 06 00 04"
DEFAULT_NAME = SAVE_LIST + " 7b 4d 06 00 04"


def load_saves_body():
    """Keep the existing load branches and restore the PC foreach/finally."""
    code = bytearray()
    labels = {}
    branches = []

    def emit(cil):
        code.extend(bytes.fromhex(cil))

    def label(name):
        labels[name] = len(code)

    def branch(opcode, destination):
        code.extend((opcode, 0))
        branches.append((len(code) - 1, destination))

    emit("02 " + PLAYER_SAVE)
    branch(0x2C, "read")                 # brfalse.s
    emit("2a")
    label("read")
    emit("28 0e 02 00 06 02 7c 11 03 00 04 28 4e 00 00 2b")
    branch(0x2C, "new_bundle")
    emit("02 " + SAVE_LIST)
    branch(0x2D, "check_profiles")       # brtrue.s
    label("new_bundle")
    emit("02 73 c9 04 00 06 7d 11 03 00 04")
    branch(0x2B, "create_profile")       # br.s
    label("check_profiles")
    emit("02 " + PROFILES)
    branch(0x2D, "count")
    emit("02 " + SAVE_LIST + " 73 9e 01 00 0a 7d 4e 06 00 04")
    branch(0x2B, "create_profile")
    label("count")
    emit("02 " + PROFILES + " 6f 9c 01 00 0a")
    branch(0x2D, "refresh")
    label("create_profile")
    emit("02 28 4f 02 00 06 2a")

    # PC 0x18033FCE7-0x18033FD56: all loaded Save records,
    # Save::CompletenessTest(), and List<Save>.Enumerator disposal.
    # Slot 1 in the existing Window_I::CreatNewSave signature holds the
    # exact closed enumerator type. Its MemberRefs are reused as well.
    label("refresh")
    emit("02 " + PROFILES + " 6f db 04 00 0a 0b")   # GetEnumerator; stloc.1
    label("try")
    branch(0x2B, "next")
    label("current")
    emit("12 01 28 dc 04 00 0a 6f bf 04 00 06")     # get_Current; CompletenessTest
    label("next")
    emit("12 01 28 dd 04 00 0a")                     # MoveNext
    branch(0x2D, "current")
    branch(0xDE, "select")                          # leave.s
    label("finally")
    emit("12 01 28 c5 02 00 0a dc")                  # Dispose; endfinally

    label("select")
    emit("02 02 " + DEFAULT_NAME + " 25")            # this, name, dup
    branch(0x2D, "named")
    emit("26 28 44 02 00 06")                        # pop; LoadFirstSave
    branch(0x2B, "apply")
    label("named")
    emit("28 45 02 00 06")                          # LoadPlayerSave
    label("apply")
    emit("02 " + PLAYER_SAVE)
    branch(0x2C, "done")
    emit("02 28 43 02 00 06")                        # LoadBaseData
    label("done")
    emit("2a")

    for offset, destination in branches:
        struct.pack_into("<b", code, offset, labels[destination] - offset - 1)

    # Fat method header with a small, aligned exception table.
    header = struct.pack("<HHII", 0x301B, 3, len(code), 0x110007FB)
    padding = bytes((-len(code)) % 4)
    clause = struct.pack(
        "<HHBHBI",
        2, labels["try"], labels["finally"] - labels["try"],
        labels["finally"], labels["select"] - labels["finally"], 0,
    )
    return header + code + padding + bytes((1, 16, 0, 0)) + clause


def restore_plant_stats(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 plant-stat input DLL")
    candidate = bytearray(parent)
    for il_offset, before, after in RANK_BRANCHES:
        offset = CLONE_DATA_START + il_offset
        old = bytes.fromhex(before)
        if parent[offset:offset + len(old)] != old:
            raise ValueError(f"Unexpected CloneData branch at IL_{il_offset:04x}")
        candidate[offset:offset + len(old)] = bytes.fromhex(after)

    body = load_saves_body()
    capacity = 12 + LOAD_SAVES_SIZE
    if len(body) > capacity:
        raise ValueError("LoadPlayerSaves no longer fits its original slot")
    candidate[LOAD_SAVES_START:LOAD_SAVES_START + capacity] = body.ljust(capacity, b"\0")
    return bytes(candidate)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore_plant_stats(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-plant-stats.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "methods": {
            "0x06000256": "PlantData.CloneData: rank-dependent lookup",
            "0x06000247": "SavesManager.LoadPlayerSaves: completeness pass before selection",
        },
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
