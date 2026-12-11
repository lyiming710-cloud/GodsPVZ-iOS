"""Restore the original preparation controller's saved team and prop initialization."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "ef79b8d1bc7c8448e44c197275471acde7d8ae2abb2819f0191c641a55caf0cd"
SECTION = 0x1C8
INDEX_AND_TEAM = 0x110001CA

PLAYER_SAVE = 0x88E
TEAMS = 0x642
DEFAULT_TEAM = 0x641
CURRENT_TEAM = 0x88C
TEAM_ID = 0x88D
TEAM_BUTTONS = 0x891
TEAM_NAME = 0x648
SAVED_TEAM_ID = 0x649
SEED_CHOOSER = 0x886
PROP_CHOOSER = 0x88B
TEAM_COUNT = 0x0A00029A
TEAM_ITEM = 0x0A000235
BUTTON_COUNT = 0x0A000008
BUTTON_ITEM = 0x0A000006
TRANSFORM = 0x0A00002E
CHILD = 0x0A000002
IMAGE = 0x2B000054
LABEL = 0x2B000092
SET_SPRITE = 0x0A000041
SET_TEXT = 0x0A000062


class Body:
    def __init__(self):
        self.code = bytearray()
        self.labels = {}
        self.branches = []

    def op(self, *values):
        self.code.extend(values)
        return self

    def field(self, rid):
        return self.op(0x7B).token(0x04000000 | rid)

    def store(self, rid):
        return self.op(0x7D).token(0x04000000 | rid)

    def token(self, value):
        self.code.extend(struct.pack("<I", value))
        return self

    def method(self, rid):
        return self.op(0x28).token(0x06000000 | rid)

    def call(self, token):
        return self.op(0x6F).token(token)

    def label(self, name):
        self.labels[name] = len(self.code)
        return self

    def branch(self, opcode, name):
        self.op(opcode)
        self.branches.append((len(self.code), name))
        return self.token(0)

    def bytes(self):
        for offset, name in self.branches:
            struct.pack_into("<i", self.code, offset, self.labels[name] - offset - 4)
        return bytes(self.code)


def start():
    b = Body()
    b.op(0x02).field(PROP_CHOOSER).op(0x02).field(PLAYER_SAVE).method(0x169).field(0x1B0).method(0x692)
    b.op(0x02).method(0x68A).op(0x2A)
    return b.bytes()


def display_team():
    b = Body()
    b.op(0x02, 0x03).store(CURRENT_TEAM)
    b.op(0x02, 0x0F, 1).field(SAVED_TEAM_ID).store(TEAM_ID)
    b.op(0x02).field(SEED_CHOOSER).op(0x03).method(0x6B6)
    b.op(0x02).field(PROP_CHOOSER).op(0x03, 0x02).field(PLAYER_SAVE).method(0x693)
    b.op(0x16, 0x0A).branch(0x38, "test")

    # Each team button's second child contains the selection highlight.
    b.label("item").op(0x02).field(TEAM_BUTTONS).op(0x06).call(BUTTON_ITEM)
    b.call(TRANSFORM).op(0x17).call(CHILD).call(IMAGE)
    b.op(0x06, 0x0F, 1).field(SAVED_TEAM_ID).op(0x17, 0x59)
    b.branch(0x40, "unselected")
    b.op(0x02).field(0x893).branch(0x38, "sprite")
    b.label("unselected").op(0x02).field(0x892)
    b.label("sprite").call(SET_SPRITE)
    b.op(0x06, 0x17, 0x58, 0x0A)
    b.label("test").op(0x06, 0x02).field(TEAM_BUTTONS).call(BUTTON_COUNT).branch(0x3F, "item")
    b.op(0x02).method(0x68E).op(0x2A)
    return b.bytes()


def select_team():
    b = Body()
    b.op(0x02).field(PLAYER_SAVE).branch(0x39, "return")
    b.op(0x02).field(PLAYER_SAVE).field(TEAMS).branch(0x39, "return")
    b.op(0x16, 0x0A).branch(0x38, "test")
    b.label("item").op(0x02).field(PLAYER_SAVE).field(TEAMS).op(0x06).call(TEAM_ITEM).op(0x0B)
    b.op(0x12, 1).field(SAVED_TEAM_ID).op(0x03).branch(0x40, "next")
    b.op(0x02).field(PLAYER_SAVE).op(0x03).store(DEFAULT_TEAM)
    b.op(0x02, 0x07).method(0x680)
    b.op(0x02).field(SEED_CHOOSER).method(0x6B4).op(0x2A)
    b.label("next").op(0x06, 0x17, 0x58, 0x0A)
    b.label("test").op(0x06, 0x02).field(PLAYER_SAVE).field(TEAMS).call(TEAM_COUNT).branch(0x3F, "item")
    b.label("return").op(0x2A)
    return b.bytes()


def restore_default():
    b = Body()
    b.op(0x02, 0x17, 0x02).field(PLAYER_SAVE).field(DEFAULT_TEAM)
    b.op(0x28).token(0x0A0001CB).method(0x688).op(0x2A)
    return b.bytes()


def name_team_buttons():
    b = Body()
    b.op(0x16, 0x0A).branch(0x38, "test")
    # The third child is the original label for the team's saved name.
    b.label("item").op(0x02).field(TEAM_BUTTONS).op(0x06).call(BUTTON_ITEM)
    b.call(TRANSFORM).op(0x18).call(CHILD).call(LABEL)
    b.op(0x02).field(PLAYER_SAVE).field(TEAMS).op(0x06).call(TEAM_ITEM).op(0x0B)
    b.op(0x12, 1).field(TEAM_NAME).call(SET_TEXT)
    b.op(0x06, 0x17, 0x58, 0x0A)
    b.label("test").op(0x06, 0x02).field(PLAYER_SAVE).field(TEAMS).call(TEAM_COUNT).branch(0x3F, "item")
    b.op(0x02).method(0x689).op(0x2A)
    return b.bytes()


METHODS = (
    (0x1849360, "PrepareUIController.Start", 3, 0, start),
    (0x18493C0, "PrepareUIController.LoadTeam", 4, INDEX_AND_TEAM, display_team),
    (0x1849440, "PrepareUIController.SelectTeam", 2, INDEX_AND_TEAM, select_team),
    (0x1849450, "PrepareUIController.SetDefaultChooseList", 3, 0, restore_default),
    (0x1849460, "PrepareUIController.SetTeams", 3, INDEX_AND_TEAM, name_team_buttons),
)


def align(value, size):
    return (value + size - 1) & -size


def restore(parent):
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected input for the R28 preparation controller repair")

    virtual, _, raw = struct.unpack_from("<3I", parent, SECTION + 12)
    result = bytearray(parent)
    for row, _, max_stack, locals_token, make_body in METHODS:
        result.extend(bytes(align(len(result), 4) - len(result)))
        struct.pack_into("<I", result, row, virtual + len(result) - raw)
        code = make_body()
        result.extend(struct.pack("<HHII", 0x3013, max_stack, len(code), locals_token) + code)

    section_length = len(result) - raw
    aligned = align(section_length, 0x200)
    result.extend(bytes(aligned - section_length))
    struct.pack_into("<I", result, SECTION + 8, section_length)
    struct.pack_into("<I", result, SECTION + 16, aligned)
    struct.pack_into("<I", result, 0xD0, align(virtual + section_length, 0x2000))
    return bytes(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    path = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    data = restore(path.read_bytes())
    path.write_bytes(data)
    receipt = {
        "parent_sha256": PARENT,
        "candidate_sha256": hashlib.sha256(data).hexdigest(),
        "methods": [name for _, name, *_ in METHODS],
        "original_android_start": "0x013DC394",
        "original_android_load_team": "0x013DD2B0",
        "original_android_slot_count": "PropChooseSystem::CreatPropList reads Save.lenthOfPropBank at 0x013DC504",
    }
    (args.evidence / "r28-prepare-team.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(receipt["candidate_sha256"])
