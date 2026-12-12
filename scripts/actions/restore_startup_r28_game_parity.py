"""Reapply the 1.0.2 PC/Android control flow on the fixed R28 preparation DLL.

Reuse the original metadata and local signatures. Relocate reconstructed bodies.
Offsets in the small in-place edits are relative to the first IL instruction.
"""
import argparse
import hashlib
import json
from pathlib import Path
import struct

from restore_startup_r28_prepare_team import (
    Body, align, SECTION, INDEX_AND_TEAM, BUTTON_COUNT, BUTTON_ITEM, TRANSFORM,
    CHILD, LABEL, SET_TEXT, TEAM_BUTTONS, CURRENT_TEAM, TEAM_NAME, PROP_CHOOSER,
    PLAYER_SAVE, DEFAULT_TEAM, TEAM_ID, TEAMS, TEAM_ITEM, SAVED_TEAM_ID,
    TEAM_COUNT, SEED_CHOOSER,
)

PARENT = "3deeec10401d6facca463987749614976175548864eee2378d475b9b9aae4412"
METHOD_TABLE = 0x1842BD0
# CIL opcodes used by the shared emitter.
THIS, ARG1, ARG2, ARG3 = 2, 3, 4, 5
L0, L1, L2, S0, S1, S2 = 6, 7, 8, 10, 11, 12
NULL, ZERO, ONE, DUP, POP, RET = 0x14, 0x16, 0x17, 0x25, 0x26, 0x2A
BR, FALSE, TRUE, EQ, GE, GT, LE, LT, NE = range(0x38, 0x41)
SET_ACTIVE, GAME_OBJECT, IMPLICIT, NOT_NULL = 0x0A000007, 0x0A000009, 0x0A00000B, 0x0A00000C
COMPONENT_TRANSFORM = 0x0A000001


class IL(Body):
    def static(self, field):
        return self.op(0x7E).token(0x04000000 | field)

    def address(self, field):
        return self.op(0x7C).token(0x04000000 | field)

    def invoke(self, token):
        return self.op(0x28).token(token)

    def number(self, value):
        self.op(0x22)
        self.code.extend(struct.pack("<f", value))
        return self

    def switch(self, *targets):
        self.op(0x45).token(len(targets))
        end = len(self.code) + 4 * len(targets)
        for name in targets:
            # The base for every switch entry is the end of the table.
            self.branches.append((len(self.code), name))
            self.token(0)
        tables = getattr(self, "tables", {})
        tables.update({pos: end for pos, _ in self.branches[-len(targets):]})
        self.tables = tables
        return self

    def bytes(self):
        result = bytearray(super().bytes())
        for pos, name in self.branches:
            if pos in getattr(self, "tables", {}):
                struct.pack_into("<i", result, pos, self.labels[name] - self.tables[pos])
        return bytes(result)


def load_board():
    # Android 135fc48..135ff40. All three modes instantiate entry zero.
    b = IL().static(0x15E).field(0x167).op(S0, L0)
    b.switch("adventure", "level", "level").branch(BR, "existing")
    b.label("adventure").op(THIS, THIS).field(0x1B5).field(0x628).store(0x1AF)
    b.branch(BR, "prefab")
    b.label("level").op(THIS).static(0x15E).field(0x168).store(0x1AF)
    b.label("prefab").op(THIS).field(0x1B9).op(ZERO).call(0x0A000122).op(S1)
    b.op(L1, NULL).invoke(NOT_NULL).branch(FALSE, "existing")
    b.op(THIS, L1).invoke(0x2B000025).store(0x1B4)
    b.label("existing").op(THIS).field(0x1B4).op(S2, L2, NULL).invoke(NOT_NULL).branch(FALSE, "done")
    b.op(L2, THIS).field(0x1B0).store(0x3B4)
    b.op(L2, L0).store(0x3B2)
    b.op(L2, THIS).field(0x1AF).store(0x3B3)
    b.op(L2, THIS).field(0x1B8).store(0x3D9)
    b.op(THIS).field(0x1B8).op(ONE).store(0x22F)
    b.op(THIS).field(0x1B8).op(L2).store(0x230)
    b.op(L2).call(COMPONENT_TRANSFORM).op(THIS).call(COMPONENT_TRANSFORM).call(0x0A000491)
    b.op(THIS).field(0x1B7).op(L2).method(0x6BA)
    b.op(THIS).field(0x1B4).field(0x3DC)
    b.op(THIS).field(0x1B6).field(PROP_CHOOSER).op(THIS).field(0x1B0).method(0xE8)
    return b.label("done").op(RET).bytes()


def team_list(opened):
    # 13dcdf0 / 13dcfa8. teamListButton child 1 is the current name.
    # The individual teamButton labels live on child 2, populated by SetTeams.
    b = IL()
    if not opened:
        b.op(THIS).field(0x88F).call(TRANSFORM).op(ONE).call(CHILD).call(LABEL)
        b.op(THIS).address(CURRENT_TEAM).field(TEAM_NAME).call(SET_TEXT)
    b.op(ZERO, S0).branch(BR, "test")
    b.label("body").op(THIS).field(TEAM_BUTTONS).op(L0).call(BUTTON_ITEM)
    b.op(ONE if opened else ZERO).call(SET_ACTIVE)
    b.op(L0, ONE, 0x58, S0)
    b.label("test").op(L0, THIS).field(TEAM_BUTTONS).call(BUTTON_COUNT).branch(LT, "body")
    return b.op(THIS, ONE if opened else ZERO).store(0x890).op(RET).bytes()


def can_plant():
    # Android 13869d8..1386c00, jump table at 706d70. Pool support is
    # independent of same-layer occupancy and the carrier's own CanBear.
    b = IL()
    for state in (0, 5):
        b.op(THIS).field(0x383).op(ZERO + state).branch(EQ, "no")
    b.op(THIS).field(0x383).op(ZERO + 3).branch(NE, "slots")
    b.op(ARG1).method(0x37A).branch(FALSE, "needs_base")
    for field in (0x388, 0x38C):
        b.op(THIS).field(field).op(NULL).invoke(NOT_NULL).branch(TRUE, "no")
    b.branch(BR, "slots")
    b.label("needs_base").op(THIS).field(0x388).op(NULL).invoke(NOT_NULL).branch(FALSE, "raft")
    b.op(THIS).field(0x388).field(0x4B0).op(0x1F, 16).branch(NE, "no").branch(BR, "slots")
    b.label("raft").op(THIS).field(0x38C).op(NULL).invoke(NOT_NULL).branch(FALSE, "no")
    layers = ((0x388, 0x38C), (0x38A, 0x38F), (0x389, 0x38D), (0x38B, 0x390), (None, 0x38E))
    b.label("slots").op(ARG1).field(0x4DA).switch(*range(len(layers))).branch(BR, "bear")
    for i, pair in enumerate(layers):
        b.label(i)
        for field in pair:
            if field is not None:
                b.op(THIS).field(field).op(NULL).invoke(NOT_NULL).branch(TRUE, "no")
        b.branch(BR, "bear")
    b.label("bear").op(THIS).field(0x38C).invoke(IMPLICIT).branch(FALSE, "base")
    b.op(THIS).field(0x38C).op(ARG1).field(0x4DA).op(0x72).token(0x700337AA)  # "plant"
    b.method(0x311).branch(FALSE, "no")
    b.label("base").op(THIS).field(0x388).invoke(IMPLICIT).branch(FALSE, "yes")
    b.op(THIS).field(0x388).op(ARG1).field(0x4DA).method(0x35A).op(RET)
    return b.label("yes").op(ONE, RET).label("no").op(ZERO, RET).bytes()


def card_data(original):
    # Original scalar copy ends before assigning skill. 138b384..138b474
    # sets both arrays first and clears stale entries on lower-order cards.
    b = IL().op(*original[:0xA8])
    b.op(ARG1, THIS).field(0x413).method(0x4D0).op(S0)
    for slot in range(3):
        b.op(L0, ZERO + slot).branch(LE, ("clear", slot))
        for src, dst in ((0x65A, 0x41F), (0x65B, 0x420)):
            b.op(THIS).field(dst).op(ZERO + slot, ARG1).field(src).op(ZERO + slot, 0x9A, 0xA2)
        b.branch(BR, ("end", slot)).label(("clear", slot))
        for dst in (0x41F, 0x420):
            b.op(THIS).field(dst).op(ZERO + slot, 0x7E).token(0x0A000013).op(0xA2)
        b.label(("end", slot))
    return b.op(THIS, ARG2).store(0x414).op(RET).bytes()


def plant_data(original):
    # 139a628: choose the first attack countdown from the prefab interval
    # before copying the upgraded interval. Preserve it for 0 < interval <= .5.
    b = IL().op(THIS).field(0x4CA).number(.5).branch(0x43, "zero")  # ble.un
    b.op(THIS).number(.5).store(0x4CB)
    b.label("zero").op(THIS).field(0x4CA).number(0).branch(NE, "init")
    b.op(THIS).number(0).store(0x4CB)
    b.label("init").op(THIS, ZERO).store(0x4C3)
    b.op(THIS).field(0x4F4).invoke(IMPLICIT).branch(FALSE, "parameters")
    b.op(THIS).field(0x4F4).field(0x3FE).op(S0)
    b.op(*original[0x1D:0x52])
    b.op(THIS, L0).field(0x420).store(0x4AE)
    b.op(*original[0x52:0xE2])
    b.op(THIS, L0).field(0x414).call(0x060004DD).store(0x4D1)
    # Self-contained ID switch and parameter-list writes for plants 2, 3 and 4.
    return b.label("parameters").op(*original[0x136:]).bytes()


def set_color():
    # Color.op_Multiply is absent from this module's MemberRefs.
    # Construct the four products in order, then write the complete value once.
    b = IL().op(THIS)
    for channel in (0x0A0000EE, 0x0A0000EF, 0x0A00021B, 0x0A00021C):
        b.op(THIS).address(0x612).op(0x7B).token(channel)
        b.op(0x0F, 1, 0x7B).token(channel).op(0x5A)
    return b.op(0x73).token(0x0A0000BE).store(0x612).op(RET).bytes()


def menu_data(original):
    # The mobile help text is the same as Android. Only return to a mode
    # if a player is loaded and the mode matches 0, 1 or 2.
    b = IL().op(*original[:0x22])
    b.op(THIS).field(0x84A).field(0x310).branch(FALSE, "done")
    b.op(THIS).field(0x84B).op(THIS).field(0x84A).method(0x6A3)
    b.op(THIS).method(0x647)  # SetGloveButtons
    b.static(0x15E).field(0x167).switch("normal", "rescue", "hard")
    b.label("done").op(RET)
    b.label("normal").op(THIS).method(0x63B).op(RET)
    b.label("rescue").op(THIS).method(0x63B).op(THIS).field(0x846).method(0x53A).op(RET)
    b.label("hard").op(THIS).method(0x63B).op(THIS).field(0x846).method(0x539)
    b.op(THIS).field(0x846).field(0x6BB).field(0x6B2).op(DUP)
    b.call(GAME_OBJECT).op(ONE).call(SET_ACTIVE)
    b.static(0x15E).field(0x168).static(0x15F).field(0x169).method(0x610)
    return b.op(RET).bytes()


def adventure(original):
    b = IL().op(*original[:0x18]).op(ZERO, S0).branch(BR, "test")
    b.label("button").op(THIS).field(0x846).field(0x6BC).op(L0).call(0x0A000256)
    b.static(0x15E).field(0x166).field(0x310).method(0x533)
    b.op(L0, ONE, 0x58, S0)
    b.label("test").op(L0, THIS).field(0x846).field(0x6BC).call(0x0A000255)
    return b.branch(LT, "button").op(RET).bytes()


def button_sound(default):
    b = IL()
    if default:
        b.static(0x2EC).op(ZERO).call(0x0A000084).invoke(IMPLICIT).branch(FALSE, "done")
    else:
        b.static(0x2EC).call(0x0A00022E).op(ARG1).branch(LE, "done")
    b.static(0x2EC).op(ZERO if default else ARG1).call(0x0A000084)
    b.invoke(0x0A000004).call(COMPONENT_TRANSFORM).call(0x0A000037)
    return b.method(0x138).invoke(0x0A000085).label("done").op(RET).bytes()


def mouse_update(original):
    # 1366a44..1366be0. Refresh the pointer first, then dispatch by ItemType.
    b = IL().invoke(0x0A000004).op(*original[0x0D:0x4C])
    b.op(THIS).field(0x22F).branch(FALSE, "zombie")
    b.op(THIS).field(0x230).field(0x3B6).branch(TRUE, "done")
    b.op(*original[0x82:0xC6])
    b.op(THIS).field(0x233).op(ONE, 0x59)
    b.switch("card", "zombie", "zombie", "skill", "shovel", "glove").branch(BR, "zombie")
    for name, methods in (("card", (0x1CD, 0x1C3)), ("skill", (0x1CE, 0x1C6)),
                          ("shovel", (0x1CF,)), ("glove", (0x1CD, 0x1C5, 0x1CF))):
        b.label(name).number(.25).op(THIS).field(0x230).method(0x137)
        if name in ("card", "skill"):
            # Match the existing release owner. On iOS the touch adapters
            # update these two previews with the active finger in LateUpdate.
            b.invoke(0x0A00030F).op(ZERO + 8).branch(NE, ("mouse", name))
            b.invoke(0x0A000326).branch(FALSE, ("mouse", name))
            if name == "card":
                b.op(THIS).field(0x23B).invoke(IMPLICIT).branch(FALSE, ("mouse", name))
                b.op(THIS).field(0x23B).field(0x404).branch(FALSE, ("mouse", name))
            b.branch(BR, "zombie").label(("mouse", name))
        for method in methods:
            b.op(THIS).method(method)
        b.branch(BR, "zombie")
    b.label("zombie").op(THIS).method(0x1D0).op(THIS).method(0x1D1)
    return b.label("done").op(RET).bytes()


def follow_prefab():
    b = IL()
    for prefab in (0x23C, 0x23E):
        b.op(THIS).field(prefab).op(NULL).invoke(NOT_NULL).branch(FALSE, prefab)
        b.op(THIS).field(prefab).call(COMPONENT_TRANSFORM)
        for component in (0x0A00001D, 0x0A00008B, 0x0A00009D):
            b.op(THIS).address(0x23A).op(0x7B).token(component)
            if component == 0x0A00008B:
                b.number(-.45).op(0x58)
        b.op(0x73).token(0x0A00009C).call(0x0A000038).label(prefab)
    return b.op(RET).bytes()


def follow_skill():
    # 1366fb8. Only plant 4 skill 1 clamps the point, not the raw mouse field.
    b = IL().op(THIS).field(0x244).op(S0, THIS).field(0x23A).op(S2)
    b.op(L0).field(0x4B1).op(ZERO + 4).branch(NE, "show")
    b.op(L0).field(0x4D1).field(0x68E).op(ONE).branch(NE, "show")
    b.op(L0).field(0x4AF).op(ONE).method(0x5BD).op(L2).method(0xDD).op(S2)
    b.label("show").op(THIS).field(0x240).op(NULL).invoke(NOT_NULL).branch(FALSE, "done")
    b.op(THIS).field(0x240).call(TRANSFORM).op(L2).call(0x0A000038)
    return b.label("done").op(RET).bytes()


def seed_bank():
    # 13e1c90 reads the chooser list at +20 and the isChosen flag at +104.
    # Pass Card_Choose itself to Initialize, including price, CD and skill.
    b = IL().op(ARG1).field(0x3DC).op(0x13, 6, ZERO, S2).branch(BR, "test")
    b.label("body").op(THIS).field(0x8B8).op(L2).call(0x0A00029B)
    b.field(0x448).branch(FALSE, "next")
    b.static(0x2FB).invoke(0x2B000016).op(0x13, 7)
    b.op(0x11, 6).field(0xE9).op(0x11, 7).call(0x0A0002A9)
    b.op(0x11, 7, ARG1).store(0x3FB)
    b.op(0x11, 7, THIS).field(0x8B8).op(L2).call(0x0A00029B).method(0x2DD)
    b.op(0x11, 7, ONE).store(0x404)
    b.label("next").op(L2, ONE, 0x58, S2)
    b.label("test").op(L2, THIS).field(0x8B8).call(0x0A0002AA).branch(LT, "body")
    return b.op(0x11, 6).method(0xE7).op(RET).bytes()


def get_grid():
    # 138a2e8..138a390. The map's width comes from GetMapX (the first row).
    b = IL().op(ARG2, ZERO).branch(LT, "out")
    b.op(ARG2, THIS).field(0x3B5).method(0x28A).branch(GE, "out")
    b.op(ARG1, ZERO).branch(LT, "out")
    b.op(ARG1, THIS).field(0x3B5).method(0x289).branch(GE, "out")
    b.op(THIS).field(0x3B5).field(0x37D).op(ARG2).call(0x0A000065)
    b.field(0x381).op(ARG1).call(0x0A000078).op(RET)
    return b.label("out").op(NULL, RET).bytes()


# A pinned parent allows offsets to be relative to the immutable input. Leave
# all original method slots and metadata intact except the selected RVAs and
# the length-preserving edits. The existing DeviceHome finally stays in place.

def clone_range():
    # PC 1802ff019 / Android 1354ef8: shallow copy exactly these eight
    # fields, NOT device (+30) or ID (+58). newobj already ran the ctor.
    b = IL().op(0x73).token(0x060000E0)
    for field in (0xDD, 0xDE, 0xDF, 0xE0, 0xE2, 0xE3, 0xE4, 0xE5):
        b.op(DUP, THIS).field(field).store(field)
    return b.op(RET).bytes()


def card_ctor():
    # PC 18034523a and Android 138b96c store -1 to BOTH consecutive enums.
    # PlantData and CardDeviceData already initialize their own fields.
    b = IL().op(THIS, 0x15).store(0x3FC).op(THIS, 0x15).store(0x3FD)
    b.op(THIS, 0x73).token(0x060002ED).store(0x3FE)
    b.op(THIS, 0x73).token(0x060002EF).store(0x400)
    return b.op(THIS).invoke(0x0A000014).op(RET).bytes()


def first_plant():
    # 18033ec70 / 137faec: clear then delegate, including the null guard
    # in Save.GetPlantSave. No save content is embedded or synthesized.
    b = IL().op(ARG1).field(0x639).call(0x0A000197)
    return b.op(ARG1, THIS, ZERO).method(0x23E).call(0x060004C2).op(RET).bytes()


def element_color(original):
    # 135c484..135c48c returns white immediately for exactly zero.
    # Negative values, or an absent zombie/element, continue to the plant.
    b = IL().op(*original[:0x27]).branch(FALSE, "plant")
    b.op(*original[0x29:0x32]).branch(FALSE, "plant")
    b.op(L1).field(0x147).number(0).branch(EQ, "white")
    b.op(*original[0x34:0x9F]).label("white").op(L0, RET)
    b.label("plant").op(*original[0xA1:0x132])
    # The compiled difference 0.3f - 0.2f is one ULP above literal 0.1f.
    return b.token(0x3DCCCCCE).op(*original[0x136:]).bytes()


def counter_position():
    # 13f4820..13f4a44. All four alignments have distinct pivots.
    # Keep a one-percent inset for the anchors only.
    b = IL().op(ARG1).switch(0, 1, 2, 3).op(RET)
    for corner, alignment in enumerate((257, 1025, 260, 1028)):
        x, y = corner >> 1, 1 - (corner & 1)
        b.label(corner).op(THIS).field(0xA1F).op(0x20).token(alignment).call(0x0A0002FA)
        for setter, inset in ((0x305, False), (0x384, True), (0x385, True), (0x386, False)):
            b.op(THIS).field(0xA20)
            for component in (x, y):
                b.number((.01, .99)[component] if inset else component)
            b.op(0x73).token(0x0A00051F).call(0x0A000000 | setter)
        b.op(RET)
    return b.bytes()


def select_team(restore_default):
    # PC 1803a7627 / 1803a7805, Android 13de1dc / 13debf4. Opening the
    # screen reads the saved ID. Only a matching manual selection writes it.
    b = IL().op(THIS)
    if restore_default:
        b.op(THIS).field(PLAYER_SAVE).field(DEFAULT_TEAM)
    else:
        b.op(ARG1)
    b.store(TEAM_ID).op(ZERO, S0).branch(BR, "test")
    b.label("item").op(THIS).field(PLAYER_SAVE).field(TEAMS).op(L0).call(TEAM_ITEM).op(S1)
    b.op(0x12, 1).field(SAVED_TEAM_ID).op(THIS).field(TEAM_ID).branch(NE, "next")
    b.op(THIS, L1).store(CURRENT_TEAM)
    if not restore_default:
        b.op(THIS).field(PLAYER_SAVE).op(THIS).field(TEAM_ID).store(DEFAULT_TEAM)
    b.label("next").op(L0, ONE, 0x58, S0)
    b.label("test").op(L0, THIS).field(PLAYER_SAVE).field(TEAMS).call(TEAM_COUNT).branch(LT, "item")
    b.op(THIS, THIS).field(CURRENT_TEAM).method(0x680)
    return b.op(THIS).field(SEED_CHOOSER).method(0x6B4).op(RET).bytes()


def preview_plant():
    # 1366e18..1366ee0 tests the Unity object (including destroyed previews).
    b = IL().op(THIS).field(0x23D).op(NULL).invoke(NOT_NULL).branch(FALSE, "done")
    b.op(THIS).field(0x23C).op(THIS).field(0x234).op(THIS).field(0x235).method(0x3B4)
    b.branch(FALSE, "hide")
    b.op(THIS).field(0x23D).call(GAME_OBJECT).op(ONE).call(SET_ACTIVE)
    b.op(THIS).field(0x230).field(0x3B4).op(THIS).field(0x234).op(THIS).field(0x235)
    b.method(0x15B).op(S0, THIS).field(0x23D).call(COMPONENT_TRANSFORM)
    for axis, offset in ((0x0A00001D, 57), (0x0A00008B, 44)):
        b.op(0x12, 0, 0x7B).token(axis).number(offset).op(0x58)
    b.number(0).op(0x73).token(0x0A00009C).call(0x0A000038).op(RET)
    b.label("hide").op(THIS).field(0x23D).call(GAME_OBJECT).op(ZERO).call(SET_ACTIVE)
    return b.label("done").op(RET).bytes()


def final_damage_reduction():
    # PC 180351780-17A3 and Android 139A170-A1A0 pass the *argument*
    # through unchanged except for an idle, promoted sword starfruit.
    # TakeDamage has its own inlined copy. Do not apply this twice.
    b = IL()
    b.op(THIS).field(0x4B1).op(0x1F, 49).branch(NE, "unchanged")
    b.op(THIS).field(0x4D2).branch(TRUE, "unchanged")
    b.op(THIS).field(0x4B4).op(ZERO).branch(LE, "unchanged")
    b.op(ARG1).number(.7).op(0x5A, RET)
    return b.label("unchanged").op(ARG1, RET).bytes()


def replacements(parent):
    return {
        0x0D1: ("AttackRange.Clone", 3, 0, clone_range()),
        0x128: ("ElementManager.GetElementColor", 5, 0x110000F0, element_color(parent[0x148F8:0x14A4C])),
        0x240: ("SavesManager.InitializeNewPlantSaveList", 3, 0, first_plant()),
        0x2EB: ("Card..ctor", 2, 0, card_ctor()),
        0x171: ("BoardManager.LoadBoard", 3, 0x11000121, load_board()),
        0x1C2: ("MouseManager.Update", 4, 0x1100016A, mouse_update(parent[0x1DF20:0x1DFFF])),
        0x1C5: ("MouseManager.Update_PlantPrefabOnField", 4, 0x110000A4, preview_plant()),
        0x1CD: ("MouseManager.FollowMouse_PrefabOnHand", 4, 0, follow_prefab()),
        0x1CE: ("MouseManager.FollowMouse_SkillCrosshairs", 2, 0x11000175, follow_skill()),
        0x296: ("Grid.CanPlanting", 3, 0, can_plant()),
        0x2C4: ("Board.GetGrid", 2, 0, get_grid()),
        0x2EC: ("Card.PlantData.LoadData", 4, INDEX_AND_TEAM, card_data(parent[0x364CC:0x3657C])),
        # Android 1394a08 checks Unity's object lifetime before Update_Color.
        0x34D: ("Plant.FixedUpdate", 2, 0, IL().op(THIS).field(0x4F3).invoke(IMPLICIT)
                .op(*parent[0x3EB82:0x3EBF3]).bytes()),
        0x379: ("Plant.Hurt_FinalDamageReduction", 2, 0, final_damage_reduction()),
        0x37D: ("Plant.NumericalInitialize_FromCard", 4, 0x110002BD, plant_data(parent[0x43C2C:0x43DB6])),
        0x476: ("Zombie.SetColor", 6, 0, set_color()),
        0x63A: ("MainUIController.LoadData", 3, 0, menu_data(parent[0x83718:0x83779])),
        0x63B: ("MainUIController.AdventureButtonOnClick", 2, INDEX_AND_TEAM, adventure(parent[0x8377A:0x83793])),
        0x63D: ("MainUIController.ButtonBleep", 3, 0, button_sound(True)),
        0x63E: ("MainUIController.ButtonDownPlayClip", 3, 0, button_sound(False)),
        # The two callers own the selection. LoadTeam itself only refreshes the UI.
        0x680: ("PrepareUIController.LoadTeam", 4, INDEX_AND_TEAM, parent[0x18A7250:0x18A72D2]),
        0x688: ("PrepareUIController.SelectTeam", 2, INDEX_AND_TEAM, select_team(False)),
        0x689: ("PrepareUIController.SetDefaultChooseList", 2, INDEX_AND_TEAM, select_team(True)),
        0x68D: ("PrepareUIController.Unfold_TeamList", 2, INDEX_AND_TEAM, team_list(True)),
        0x68E: ("PrepareUIController.Fold_TeamList", 2, INDEX_AND_TEAM, team_list(False)),
        0x6BA: ("SeedChooserScreen.SeedBankInitialize", 3, 0x1100050F, seed_bank()),
        0x7D3: ("TMPro.Examples.TMP_UiFrameRateCounter.Set_FrameCounter_Position", 3, 0, counter_position()),
    }


SET_TRUE = bytes((ONE, 0, 0, 0))
# Single-precision 0x3eaaaaab from Android .rodata +0x705954. The native
# damage text compares against max * this float, which can differ from max / 3.
TEXT_THRESHOLD = IL().number(1 / 3).op(0x5A).bytes()
EDITS = {
    0x071: ("System0.GetPlantSave_MaxLevel", 0x79D8, 0x5F, bytes((0x1F, 9, 0, 0))),
    0x36E: ("Plant.GetDamageBuff", 0x42CE0, 0xB1, bytes((0x0E, 4, 0, 0, ZERO))),
    0x36F: ("Plant.GetDamageElement", 0x42DF8, 0x30, SET_TRUE),
    0x426: ("Zombie.Update_Eat", 0x52A6C, 0x1F8, SET_TRUE),
    0x444: ("Zombie.GetDamageElement", 0x55664, 0x53, SET_TRUE),
    0x456: ("Zombie.Hurt_Armor1", 0x5665C, 0x1DC, TEXT_THRESHOLD),
    0x457: ("Zombie.Hurt_Armor2", 0x56910, 0x13D, TEXT_THRESHOLD),
    0x45A: ("Zombie.Hurt_Body", 0x56CFC, 0x130, TEXT_THRESHOLD),
    0x55D: ("Almanac_DeviceHome.Awake", 0x10A5A0C, 0xF1, IL().op(THIS).method(0x562).bytes()),
    0x58A: ("Almanac_SkillSystem.LoadData", 0x18A6C0C, 0x2A0, SET_TRUE),
}



# The native compiler inlined DeviceEvent's empty base chain. Managed code
# must call its immediate base. Loot ends with Object::.ctor (135f5b8).
EDITS[0x11B] = ("ClimbLadder..ctor", 0x13DD8, 1, IL().method(0x117).bytes())
EDITS[0x166] = ("Loot..ctor", 0x17448, 0x2D, IL().invoke(0x0A0000B6).bytes())

# Recovered direct calls on other objects must use virtual UI dispatch.
# Offsets are pinned to PARENT; token operands and branch lengths stay intact.
VIRTUAL_UI = {
    0x036: ("Device_boardEditor.Update", 0x43E0, (0xB,)),
    0x037: ("Device_boardEditor.Updata_Brightness", 0x4468, (0xB,)),
    0x64D: ("OptionsMenu_UIController.Start", 0x84004, (0xD4, 0xF1)),
    0x664: ("Plant_DetaiPage.Update_SkillProgress", 0x854A4, (0xBA, 0xE4, 0x211, 0x227, 0x24D, 0x27E, 0x294, 0x2AA, 0x300)),
    0x66C: ("Popup.Start", 0x86024, (0xF9, 0x117, 0x12C, 0x191, 0x1A6, 0x1BB, 0x200, 0x21E, 0x233)),
    0x708: ("Window_T.Start", 0x90958, (0x50, 0x86, 0xBC)),
    0x717: ("ChatController.AddToChatOutput", 0x91DD4, (0x18B, 0x1BA, 0x1E3, 0x1F7)),
    0x71B: ("EnvMapAnimator.Awake", 0x92108, (0xB,)),
    0x76C: ("TMPro.Examples.SimpleScript.Start", 0x96D94, (0x2C,)),
    0x77A: ("TMPro.Examples.TeleType.Awake", 0x979D4, (0x11,)),
    0x7C0: ("TMPro.Examples.TMP_TextSelector_A.Awake", 0x9B63C, (0x49,)),
    0x7D0: ("TMPro.Examples.TMP_UiFrameRateCounter.Awake", 0x9D550, (0xC7,)),
}

# key_Tutorial is bool[] in both native field tables. Read the unsigned
# one-byte element directly and use stelem.i1 for tutorial updates.
TUTORIAL_FLAGS = (
    (0x679, "Awake", 0x86754, 0x8A, 0xD3),
    (0x67B, "BoardPreview", 0x8687C, 0x20, 0x80),
    (0x686, "SeedChoose()", 0x86FB0, 0x2A, 0x8A),
    (0x687, "SeedChoose(int)", 0x870B0, 0x2A, 0x8A),
)


def fix_dispatch(result, methods):
    for rid, name, start, first, second in TUTORIAL_FLAGS:
        for pos in (first, second):
            offset = start + pos
            op = result[offset]
            if op not in (0xA3, 0xA4) or result[offset + 1:offset + 5] != struct.pack("<I", 0x01000040):
                raise ValueError("Unexpected tutorial flag access")
            result[offset:offset + 5] = bytes((0x91 if op == 0xA3 else 0x9C, 0, 0, 0, 0))
        methods[f"0x0600{rid:04X}"] = "PrepareUIController." + name

    for rid, (name, start, offsets) in VIRTUAL_UI.items():
        for pos in offsets:
            if result[start + pos] != 0x28:
                raise ValueError("Expected UI call in " + name)
            result[start + pos] = 0x6F
        methods[f"0x0600{rid:04X}"] = name

    # Android 13fac84 uses the four SwfUtils getters. Do not access its
    # private nested shader cache directly or change metadata visibility.
    base = 0x109A60C
    for init, read, getter in (
        (0x3E, 0x44, 0x8F4), (0xBA, 0xBF, 0x8F5),
        (0xF2, 0xF8, 0x8F6), (0x10E, 0x114, 0x8F7),
        (0x12F, 0x135, 0x8F6), (0x147, 0x14D, 0x8F7),
    ):
        if result[base + init:base + init + 5] != IL().method(0x8FA).bytes():
            raise ValueError("Unexpected shader cache initializer")
        result[base + init:base + init + 5] = bytes(5)
        result[base + read:base + read + 5] = IL().method(getter).bytes()
    methods["0x06000846"] = "FTRuntime.SwfClip.UpdatePropBlock"


def armor_flow(parent, start, post, remaining):
    # PC 180363bbe / 18036409e (ARM 13ac00c / 13ac498). A blocked
    # hit returns false before enumerating elements. The normal leave
    # from the try must skip that return and commit the remainder first.
    flags, stack, size, token = struct.unpack_from("<HHII", parent, start)
    code = bytearray(parent[start + 12:start + 12 + size])
    code[post - 0x6F] = 0x31  # ble.s -> return false
    code[post - 0x0F] += 2    # leave.s -> damage.damagePoint = remaining
    code[post:post] = IL().op(ZERO, RET, ARG1, remaining).store(0x123).bytes()
    # All inserted instructions follow the finally. Preserve its original
    # small exception clause, including the exclusive handler end.
    eh = align(start + 12 + size, 4)
    return (struct.pack("<HHII", flags, stack, len(code), token) + code
            + bytes(-len(code) % 4) + parent[eh:eh + 16])


def restore(parent):
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Expected the R28 preparation and collision candidate")
    result = bytearray(parent)
    virtual, _, raw = struct.unpack_from("<3I", parent, SECTION + 12)
    methods = {}
    for rid, (name, stack, locals_token, code) in replacements(parent).items():
        result.extend(bytes(align(len(result), 4) - len(result)))
        row = METHOD_TABLE + (rid - 1) * 16
        struct.pack_into("<I", result, row, virtual + len(result) - raw)
        result.extend(struct.pack("<HHII", 0x3013, stack, len(code), locals_token) + code)
        methods[f"0x0600{rid:04X}"] = name
    for rid, name, start, post, remaining in (
        (0x45C, "Hurt_Normal", 0x56F00, 0x8D, L0),
        (0x45E, "Hurt_Throughout", 0x57088, 0x8F, L1),
    ):
        result.extend(bytes(align(len(result), 4) - len(result)))
        row = METHOD_TABLE + (rid - 1) * 16
        struct.pack_into("<I", result, row, virtual + len(result) - raw)
        result.extend(armor_flow(parent, start, post, remaining))
        methods[f"0x0600{rid:04X}"] = "Zombie." + name
    for rid, (name, start, pos, patch) in EDITS.items():
        result[start + pos:start + pos + len(patch)] = patch
        methods[f"0x0600{rid:04X}"] = name
    fix_dispatch(result, methods)
    length = len(result) - raw
    result.extend(bytes(align(length, 0x200) - length))
    struct.pack_into("<I", result, SECTION + 8, length)
    struct.pack_into("<I", result, SECTION + 16, align(length, 0x200))
    struct.pack_into("<I", result, 0xD0, align(virtual + length, 0x2000))
    return bytes(result), methods


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    target = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    data, methods = restore(target.read_bytes())
    target.write_bytes(data)
    digest = hashlib.sha256(data).hexdigest()
    receipt = dict(parent_sha256=PARENT, candidate_sha256=digest, methods=methods)
    (args.evidence / "r28-game-parity.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(digest)
