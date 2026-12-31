#!/usr/bin/env python3
"""Replay a console-verification GBI input log against a clean Oracle ROM."""
import argparse
import ctypes as C
from contextlib import nullcontext
import gzip
import hashlib
import json
import os
import re
import sys
import tempfile
import zipfile
from pathlib import Path

from native_slot_state import POOLS as OBJECT_POOLS, decode_native_fields
from slot_transport import SlotDeltaEncoder
from timeline import NativeCapturePlan
from native_game_state import native_gameplay, native_prologue_dialogue, native_dialogue_position, native_rng, native_graphics_residency, native_room_dialogue
from native_ui_state import native_hud, native_text_content

WIDTH, HEIGHT = 160, 144
FRAME_SAMPLES = 35112
# TiKevin83's console verification replay uses the same fixed GBI timestamp conversion.
SAMPLES_PER_GBI_TICK = 512
GBI_OFFSET = 124
# Game Boy Player uses the AGB compatibility boot code, not the CGB
# console boot code. Gambatte masks byte $fd when checking either CRC.
GAME_BOY_PLAYER_BOOT_SIZE, GAME_BOY_PLAYER_BOOT_CRC = 0x900, 0x4D680E67
CGB_MODE, GBA_MODE, READ_ONLY_SAVE, NO_BIOS = 1, 2, 16, 32
WRAM_REGION, WRAM_BYTES = 2, 0x8000
VRAM_REGION, VRAM_BYTES = 0, 0x4000
BG_PALETTE_REGION, CGB_BG_COLORS = 6, 32
# Physical WRAM offsets in bank 2: $de80 source, $df80 faded, $df00
# hardware upload buffer (with the original's GBA color lookup if enabled).
BG_BASE_WRAM, BG_FADE_WRAM, BG_BUFFER_WRAM = 0x2E80, 0x2F80, 0x2F00
INTRO_STAGE, INTRO_STATE, LCDC = 0xC2E6, 0xC2E7, 0xFF40
KEYS_HELD, KEYS_PRESSED, FRAME_COUNTER = 0xC481, 0xC482, 0xCC00
# Pinned clean-US symbols: introThreadStart, first instruction of the repeated
# b2_fileSelectScreen call after fileSelectThreadStart clears scratch RAM, and
# mainThreadStart@mainThread. These are entry PCs, not display interrupts.
UPDATE_MARKERS = {
    "ages": {0x2D07: "intro", 0x1A1F: "file_select", 0x33A7: "gameplay"},
    "seasons": {0x2C4E: "intro", 0x19E5: "file_select", 0x324E: "gameplay"},
}
# Calls to resumeThreadNextFrame after runIntro or b2_fileSelectScreen returns.
# These are timing probes, not input or game-clock updates.
RETURN_MARKERS = {
    "ages": {0x2D15: "intro", 0x1A29: "file_select"},
    "seasons": {0x2C5C: "intro", 0x19EF: "file_select"},
}
FILE_MODE, FILE_SUBMODE, FILE_CURSOR = 0xCBB3, 0xCBB4, 0xCBBC
INTRO_FRAME, CAPCOM_TIMER = 0xCBB7, 0xCBB3
FADE_MODE, FADE_OFFSET, GAMEBOY_TYPE = 0xC4AB, 0xC2FF, 0xFF96
MAX_MOVIE_BYTES = 32 * 1024 * 1024
# Logical WRAM gates, from include/wram.s of the pinned disassembly.
# Only these named globals are used for bounded motion diagnostics.
LINK_MOTION_ADDRESSES = {
    "requested_angle": (0xcc2b, 0xcc47), "disabled": (0xcc8a, 0xcca4),
    "scroll": (0xcd00, 0xcd00), "suppression": (0xcc95, 0xccaf),
    "forced_state": (0xcc4f, 0xcc6a), "immobilized": (0xcc61, 0xcc7c),
    "in_air": (0xcc5c, 0xcc77), "swimming": (0xcc5d, 0xcc78),
    "text": (0xcba0, 0xcba0), "palette": (0xc4ab, 0xc4ab),
    "instrument": (0xcc8d, 0xcca7), "object_index": (0xcc2c, 0xcc48),
    "menu_disabled": (0xcc02, 0xcc02), "grab": (0xcc5a, 0xcc75),
    "slippery": (0xcc9e, 0xccb8), "turn": (0xcc60, 0xcc7b),
    "push": (0xcc66, 0xcc81), "death": (0xcdd5, 0xcc34),
    "active_tile_position": (0xcc99, 0xccb3), "active_tile_index": (0xcc9a, 0xccb4),
    "active_tile_type": (0xcc9c, 0xccb6), "screen_transition_delay": (0xcd15, 0xcd15),
}
ROM_HASHES = {
    "ages": {"0b56b78a9e45452e98c33edd111234931f1e034dc097f6f23082eb8db6055474": "cartridge"},
    "seasons": {
        "862a51368fb30539279d336b3fe193b43876d2cb15c87a36f5da517804ab3971": "cartridge",
        "db45c29f56ab7f15d5b41a46dcb4c91976b9ba4707343ef154d5349e7d5d865b": "normalized-build",
    },
}


def read_movie(path):
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            members = [i for i in archive.infolist() if not i.is_dir() and i.filename.lower().endswith(".txt")]
            if len(members) != 1 or members[0].file_size > MAX_MOVIE_BYTES:
                raise ValueError("movie ZIP must contain one bounded .txt input log")
            content = archive.read(members[0])
    else:
        if path.stat().st_size > MAX_MOVIE_BYTES:
            raise ValueError("movie input log is too large")
        content = path.read_bytes()
    events = []
    previous = -1
    for line, value in enumerate(content.decode("ascii").splitlines(), 1):
        if not value.strip():
            continue
        if not re.fullmatch(r"[0-9a-fA-F]{8}\s+[0-9a-fA-F]{4}", value.strip()):
            raise ValueError(f"{path.name}:{line}: expected a GBI timestamp and button mask")
        timestamp, buttons = (int(field, 16) for field in value.split())
        sample = timestamp * SAMPLES_PER_GBI_TICK - GBI_OFFSET
        if sample < 0 or sample <= previous or buttons > 0xFF:
            raise ValueError(f"{path.name}:{line}: unsupported timestamp ordering or non-GB buttons")
        previous = sample
        events.append((sample, buttons))
    if not events:
        raise ValueError("empty GBI input log")
    return events, hashlib.sha256(content).hexdigest()


def load_game_boy_player_boot_rom(load_bios, handle, path):
    if load_bios(handle, os.fsencode(path), GAME_BOY_PLAYER_BOOT_SIZE, GAME_BOY_PLAYER_BOOT_CRC):
        raise ValueError(
            "GBI movies require the 2304-byte AGB compatibility boot ROM for Gambatte "
            "(masked CRC32 4d680e67); an ordinary CGB boot ROM will not sync"
        )


class Gambatte:
    """Minimal binding to the Gambatte-Speedrun C interface."""

    InputGetter = C.CFUNCTYPE(C.c_uint, C.c_void_p)

    def __init__(self, library, rom, bios, markers=None):
        self.lib = C.CDLL(str(library.resolve()))
        pointer, integer, unsigned = C.c_void_p, C.c_int, C.c_uint
        self.create = self._bind("create", pointer)
        self.destroy = self._bind("destroy", None, pointer)
        self.load = self._bind("loadbuf", integer, pointer, C.c_char_p, unsigned, unsigned)
        self.load_bios = self._bind("loadbios", integer, pointer, C.c_char_p, unsigned, unsigned)
        self.set_input = self._bind("setinputgetter", None, pointer, self.InputGetter, pointer)
        self.memory_area = self._bind("getmemoryarea", integer, pointer, integer, C.POINTER(pointer), C.POINTER(integer))
        self.read_byte = self._bind("cpuread", C.c_ubyte, pointer, C.c_ushort)
        self.run = self._bind("runfor", integer, pointer, C.POINTER(unsigned), integer, C.POINTER(unsigned), C.POINTER(unsigned))
        self.handle = self.create()
        if not self.handle:
            raise RuntimeError("could not initialize Gambatte")
        self.buttons = 0
        self.poll_masks = set()
        self.input_callback = self.InputGetter(self._input)
        self.video = (unsigned * (WIDTH * HEIGHT))()
        # The core can return a few additional samples to reach an instruction boundary.
        self.audio = (unsigned * (FRAME_SAMPLES + 2064))()
        try:
            if bios is not None:
                load_game_boy_player_boot_rom(self.load_bios, self.handle, bios)
            flags = CGB_MODE | GBA_MODE | READ_ONLY_SAVE
            if bios is None:
                flags |= NO_BIOS
            if self.load(self.handle, rom, len(rom), flags):
                raise ValueError("Gambatte could not load the clean Oracle ROM")
            wram, length = pointer(), integer()
            if not self.memory_area(self.handle, WRAM_REGION, C.byref(wram), C.byref(length)) or length.value != WRAM_BYTES:
                raise RuntimeError("Gambatte did not expose the expected CGB work RAM")
            # Matches the published Oracle verification setup, not an in-game patch.
            C.memset(wram, 0, WRAM_BYTES)
            self.wram = C.cast(wram, C.POINTER(C.c_ubyte * WRAM_BYTES)).contents
            vram, length = pointer(), integer()
            if not self.memory_area(self.handle, VRAM_REGION, C.byref(vram), C.byref(length)) or length.value != VRAM_BYTES:
                raise RuntimeError("Gambatte did not expose both CGB video RAM banks")
            self.vram = C.cast(vram, C.POINTER(C.c_ubyte * VRAM_BYTES)).contents
            self.set_input(self.handle, self.input_callback, None)
            self.marker = None
            self.markers = None
            if markers:
                self.set_breakpoints = self._bind("setinterruptaddresses", None, pointer, C.POINTER(integer), integer)
                self.hit_breakpoint = self._bind("gethitinterruptaddress", integer, pointer)
                self.markers = (integer * len(markers))(*markers)
                self._enable_breakpoints()
                pal, length = pointer(), integer()
                if not self.memory_area(self.handle, BG_PALETTE_REGION, C.byref(pal), C.byref(length)) or length.value != CGB_BG_COLORS:
                    raise RuntimeError("Gambatte did not expose the expected CGB background palette")
                # This Gambatte region exposes 32 converted unsigned-long
                # PPU colors, not the underlying indexed BGR555 registers.
                self.background_palette = C.cast(pal, C.POINTER(C.c_ulong * CGB_BG_COLORS)).contents
        except BaseException:
            self.destroy(self.handle)
            raise

    def _bind(self, name, result, *args):
        method = getattr(self.lib, f"gambatte_{name}")
        method.argtypes, method.restype = args, result
        return method

    def _input(self, _):
        self.poll_masks.add(self.buttons)
        return self.buttons

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.destroy(self.handle)

    def read(self, address):
        return self.read_byte(self.handle, address)

    def read_game_wram(self, address):
        # Snapshot the named bank 0/1 variables, even if a graphics routine
        # left another bank selected in SVBK at this boundary.
        return self.wram[address - 0xC000]

    def _enable_breakpoints(self):
        self.set_breakpoints(self.handle, self.markers, len(self.markers))

    def step(self, limit):
        resume_marker = self.marker is not None
        self.marker = None
        if resume_marker:
            # The core stops before executing the marker instruction. Run a tiny
            # slice without breakpoints so we leave that PC exactly once.
            self.set_breakpoints(self.handle, None, 0)
            limit = 1
        actual = C.c_uint(limit)
        blit = self.run(self.handle, self.video, WIDTH, self.audio, C.byref(actual))
        if self.markers is not None:
            marker = self.hit_breakpoint(self.handle)
            self.marker = None if marker == -1 else marker
            if resume_marker:
                self._enable_breakpoints()
        valid_progress = 0 < actual.value <= len(self.audio) or (actual.value == 0 and self.marker is not None)
        if not valid_progress or blit > actual.value or blit < -1:
            raise RuntimeError(f"invalid core timing: requested {limit}, produced {actual.value}, blit {blit}")
        return actual.value, blit

    def bg_palette_source(self, offset):
        data = self.wram[offset:offset + CGB_BG_COLORS * 2]
        return [lo | (hi << 8) for lo, hi in zip(data[::2], data[1::2])]

    def bg_palette_rgb(self):
        return [color & 0xFFFFFF for color in self.background_palette]

    def rgb(self):
        raw = bytes(self.video)
        rgb = bytearray(WIDTH * HEIGHT * 3)
        r, g, b = (2, 1, 0) if sys.byteorder == "little" else (1, 2, 3)
        rgb[0::3], rgb[1::3], rgb[2::3] = raw[r::4], raw[g::4], raw[b::4]
        return rgb




def native_object_slots(wram, *, compact=False, previous=None):
    """Snapshot every physical slot; compact empty slots retain their exact raw bytes."""
    # The core is stopped at this update entry. Copy its physical bank-one
    # object bytes once; ctypes slicing otherwise allocates a Python list of
    # 64 integers for every slot. No view of mutable WRAM escapes the capture.
    snapshot = memoryview(wram).cast("B")[0x1000:0x2000].tobytes()
    if len(snapshot) != 0x1000:
        raise RuntimeError("incomplete Gambatte object-slot WRAM")
    pools = {}
    for pool, addresses in OBJECT_POOLS.items():
        slots = pools[pool] = []
        for index, address in enumerate(addresses):
            offset = address - 0xD000
            raw = snapshot[offset:offset + 0x40]
            raw_hex = raw.hex()
            # Native live fields are a pure decode of these same 64 bytes.
            # Reuse an identical observation before constructing dictionaries.
            if previous is not None and previous[pool][index]["raw"] == raw_hex:
                slots.append(previous[pool][index])
                continue
            fields = {} if compact and raw[0] == 0 else decode_native_fields(raw, address)
            slots.append(dict(address=address, occupied=raw[0] != 0, fields=fields, raw=raw_hex))
    return pools


class NativeSlotSnapshot:
    """Compare every physical byte, copying only changed immutable pool lists."""

    def __init__(self):
        self.raw = None
        self.slots = None

    def capture(self, wram):
        raw = memoryview(wram).cast("B")[0x1000:0x2000].tobytes()
        if len(raw) != 0x1000:
            raise RuntimeError("incomplete Gambatte object-slot WRAM")
        prior = self.raw
        if prior is None:
            slots = {pool: [None] * len(addresses) for pool, addresses in OBJECT_POOLS.items()}
            copied = set(slots)
        elif prior == raw:
            return self.slots
        else:
            slots = self.slots.copy()
            copied = set()
        for page in range(0, 0x1000, 0x100):
            if prior is not None and prior[page:page + 0x100] == raw[page:page + 0x100]:
                continue
            for offset in range(page, page + 0x100, 0x40):
                entry = raw[offset:offset + 0x40]
                if prior is not None and entry == prior[offset:offset + 0x40]:
                    continue
                address = 0xd000 + offset
                pool, index = NATIVE_LOCATIONS[address]
                if pool not in copied:
                    slots[pool] = slots[pool].copy()
                    copied.add(pool)
                slots[pool][index] = dict(address=address, occupied=entry[0] != 0,
                    fields=decode_native_fields(entry, address) if entry[0] else {}, raw=entry.hex())
        self.raw, self.slots = raw, slots
        return slots


NATIVE_LOCATIONS = {address: (pool, index)
                    for pool, addresses in OBJECT_POOLS.items()
                    for index, address in enumerate(addresses)}


class UpdateTrace:
    def __init__(self, writer, markers, return_markers=None, *, game=None, object_slots=False, compact_slots=False, capture_plan=None):
        self.writer = writer
        self.markers = markers
        self.count = 0
        self.latest_sample = None
        self.return_markers = return_markers or {}
        self.observed_returns = set(self.return_markers.values())
        self.in_flight = None
        self.return_samples = {}
        self.phase_counts = dict.fromkeys(markers.values(), 0)
        self.game = game
        self.object_slots = object_slots
        self.slot_encoder = SlotDeltaEncoder() if compact_slots else None
        self.slot_snapshot = NativeSlotSnapshot() if compact_slots else None
        self.capture_plan = capture_plan

    def visit(self, core, samples):
        returned = self.return_markers.get(core.marker)
        if returned is not None:
            if self.in_flight != returned:
                raise RuntimeError(f"native {returned} update returned without an entry")
            self.in_flight = None
            self.return_samples[returned] = samples
            return
        phase = self.markers[core.marker]
        if self.in_flight == phase:
            raise RuntimeError(f"native {phase} update did not return before the next entry")
        # A phase transition can explicitly stop the outgoing thread.
        self.in_flight = phase if phase in self.observed_returns else None
        held, pressed = core.read(KEYS_HELD), core.read(KEYS_PRESSED)
        if self.latest_sample is not None and samples <= self.latest_sample:
            raise RuntimeError("non-increasing native update timestamps")
        if self.count == 0 and (phase != "intro" or core.read(INTRO_STAGE) != 0
                               or core.read(INTRO_STATE) != 0 or held or pressed):
            raise RuntimeError("expected a neutral first native intro update")
        row = dict(update=self.count, samples=samples, phase=phase, held=held, pressed=pressed,
                   intro_stage=core.read(INTRO_STAGE), intro_state=core.read(INTRO_STATE),
                   intro_counter=core.read(INTRO_FRAME),
                   capcom_timer=core.read(CAPCOM_TIMER) | (core.read(CAPCOM_TIMER + 1) << 8),
                   fade_mode=core.read(FADE_MODE), fade_offset=core.read(FADE_OFFSET),
                   lcdc=core.read(LCDC), native_counter=core.read(FRAME_COUNTER))
        if phase == "file_select":
            row.update(menu_mode=core.read(FILE_MODE), menu_submode=core.read(FILE_SUBMODE),
                       menu_cursor=core.read(FILE_CURSOR))
        if self.game is not None:
            row["prologue_dialogue_open"] = native_prologue_dialogue(core.read_game_wram, phase)
            row["prologue_dialogue_position"] = native_dialogue_position(core.read_game_wram, row["prologue_dialogue_open"])
            row["gameplay"] = native_gameplay(core.read_game_wram, self.game, phase)
            row["hud"] = native_hud(core.read_game_wram, core.wram, self.game, phase)
            row["text_content"] = native_text_content(core.read_game_wram, core.wram, core.vram,
                phase == "gameplay" and native_room_dialogue(core.read_game_wram))
            if row["gameplay"] is not None:
                row["graphics_residency"] = native_graphics_residency(core.read_game_wram, self.game)
        row["rng"] = native_rng(core.read)
        if self.object_slots and self.game is not None and phase == "gameplay":
            game_index = int(self.game == "seasons")
            row["link_motion"] = {name: core.read_game_wram(addresses[game_index])
                                  for name, addresses in LINK_MOTION_ADDRESSES.items()}
        if self.object_slots:
            slots = self.slot_snapshot.capture(core.wram) if self.slot_snapshot else native_object_slots(core.wram)
            row["object_slots"] = self.slot_encoder.encode(slots, self.count) if self.slot_encoder else slots
        self.writer.write(json.dumps(row, separators=(",", ":")) + "\n")
        if self.capture_plan is not None:
            self.capture_plan.update(row)
        self.count += 1
        self.phase_counts[phase] += 1
        self.latest_sample = samples


def capture(core, events, frames, pixels, trace, inputs, group_address=None, updates=None, *, update_limit=None):
    if update_limit is not None and (update_limit <= 0 or updates is None or frames != 0):
        raise ValueError("a positive update limit requires logical tracing without an LCD limit")
    plan = getattr(updates, "capture_plan", None)
    cursor = count = event_index = 0
    native_frame = -1
    anchor_frame = None
    previous_sample = None
    last_painted_update_count = 0
    pre_roll_had_input = False
    max_overshoot = last_held = 0
    no_poll_frames = multiple_mask_frames = lcd_off_frames = 0
    while frames == 0 or count < frames:
        # Apply GBI changes on the emulator's sample clock. An event does not force a blit.
        if event_index == len(events):
            if update_limit is not None and updates.count != update_limit:
                raise RuntimeError(f"GBI input ended after {updates.count} of {update_limit} requested updates")
            if frames == 0:
                break
            raise RuntimeError(f"GBI input ended after {count} of {frames} requested frames")
        event_sample, buttons = events[event_index]
        if cursor >= event_sample:
            max_overshoot = max(max_overshoot, cursor - event_sample)
            core.buttons = buttons
            event_index += 1
            continue
        produced, blit = core.step(min(FRAME_SAMPLES, event_sample - cursor))
        start = cursor
        cursor += produced
        # A core call can return a paint and a later marker together, even
        # at the same sample due to instruction granularity. The paint was first.
        marker_pending = updates is not None and core.marker is not None
        # Observe all real paints before the first excluded update entry,
        # including a paint returned together with that marker. Never visit
        # (or execute) the excluded entry. Return markers do not count.
        cutoff = (marker_pending and update_limit is not None and updates.count == update_limit
                  and core.marker in updates.markers)
        if blit < 0:
            if cutoff:
                break
            if marker_pending:
                updates.visit(core, cursor)
            continue
        native_frame += 1
        samples = start + blit
        raw_held, raw_pressed = core.read(KEYS_HELD), core.read(KEYS_PRESSED)
        lcdc = core.read(LCDC)
        intro = core.read(INTRO_STAGE), core.read(INTRO_STATE)
        masks = sorted(core.poll_masks)
        core.poll_masks.clear()
        if anchor_frame is None:
            if intro != (1, 1) or not lcdc & 0x80:
                pre_roll_had_input |= bool(raw_held or raw_pressed or any(masks))
                if native_frame >= 600:
                    raise RuntimeError("no Capcom boot anchor in the first 601 native frames")
                if cutoff:
                    break
                if marker_pending:
                    updates.visit(core, cursor)
                continue
            if pre_roll_had_input:
                raise RuntimeError("nonzero input before Capcom boot anchor; cannot omit this pre-roll")
            anchor_frame = native_frame

        # A video frame is not itself a joypad poll. Record both streams so
        # multi-poll/LCD-off intervals remain visible without synthetic updates.
        # On an LCD-off interval the game can leave its last edge in WRAM.
        # Keep the held level but do not replay a stale edge as a fresh press.
        if masks:
            last_held = raw_held
        held, pressed = last_held, raw_pressed if masks else 0
        no_poll_frames += not masks
        multiple_mask_frames += len(masks) > 1
        lcd_off_frames += not lcdc & 0x80
        row = dict(frame=count, native_frame=native_frame, samples=samples,
                   sample_delta=None if previous_sample is None else samples - previous_sample,
                   held=held, pressed=pressed, raw_held=raw_held, raw_pressed=raw_pressed,
                   lcdc=lcdc, input_sampled=bool(masks), poll_masks=masks,
                   input_projection_loss=len(masks) > 1,
                   intro_stage=intro[0], intro_state=intro[1], native_counter=core.read(FRAME_COUNTER))
        if group_address is not None:
            row.update(group=core.read(group_address), room=core.read(group_address + 3),
                       game_state=core.read(0xC2EE),
                       link_x=core.read(0xD00D), link_y=core.read(0xD00B))
        if updates is not None:
            last_painted_update_count = updates.count
            row.update(update_count=updates.count, intro_counter=core.read(INTRO_FRAME),
                       fade_mode=core.read(FADE_MODE), fade_offset=core.read(FADE_OFFSET),
                       intro_in_flight=updates.in_flight == "intro",
                       last_intro_return_sample=updates.return_samples.get("intro"),
                       file_select_in_flight=updates.in_flight == "file_select",
                       last_file_select_return_sample=updates.return_samples.get("file_select"))
            if updates.phase_counts.get("file_select") and not updates.phase_counts.get("gameplay"):
                row.update(file_select_mode=core.read(FILE_MODE),
                           file_select_submode=core.read(FILE_SUBMODE),
                           file_select_cursor=core.read(FILE_CURSOR))
            # Useful for separating the logical fade producer from its
            # displayed result. Sampled with WRAM after the blit run, not a
            # claim about how the palette changed mid-scanline.
            if intro[0] == 1 and not updates.phase_counts.get("file_select"):
                row.update(bg_palette_rgb=core.bg_palette_rgb(),
                           bg_base_bgr555=core.bg_palette_source(BG_BASE_WRAM),
                           bg_fade_bgr555=core.bg_palette_source(BG_FADE_WRAM),
                           bg_upload_bgr555=core.bg_palette_source(BG_BUFFER_WRAM),
                           gameboy_type=core.read(GAMEBOY_TYPE))
        if previous_sample is not None and samples <= previous_sample:
            raise RuntimeError("non-increasing native video timestamps")
        previous_sample = samples
        if pixels is not None:
            pixels.write(core.rgb())
        trace.write(json.dumps(row, separators=(",", ":")) + "\n")
        if plan is not None:
            plan.picture(row)
        inputs.write(f"{held}\t{pressed}\n")
        count += 1
        if cutoff:
            break
        if marker_pending and (frames == 0 or count < frames):
            updates.visit(core, cursor)
    if count == 0:
        raise RuntimeError("no complete frames between the boot anchor and the end of the movie")
    result = {"frames": count, "whole_log": frames == 0 and update_limit is None, "native_anchor_frame": anchor_frame,
              "max_event_delay_samples": max_overshoot, "no_poll_frames": no_poll_frames,
              "multiple_mask_frames": multiple_mask_frames, "lcd_off_frames": lcd_off_frames}
    if updates is not None:
        if updates.count == 0:
            raise RuntimeError("no original update markers captured")
        result.update(updates=updates.count, update_phases=updates.phase_counts,
                      last_painted_update_count=last_painted_update_count)
        if plan is not None:
            plan.finish()
            if plan.count != updates.count:
                raise RuntimeError("native capture plan did not consume every logical update")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", choices=ROM_HASHES, required=True)
    parser.add_argument("--core", type=Path, required=True, help="Gambatte-Speedrun shared library")
    parser.add_argument("--rom", type=Path, required=True, help="locally supplied clean US Oracle ROM")
    parser.add_argument("--movie", type=Path, required=True, help="GBI .txt input log or its published ZIP")
    parser.add_argument("--out", type=Path, required=True)
    horizon = parser.add_mutually_exclusive_group(required=True)
    horizon.add_argument("--frames", type=int, help="0 captures through the end of the movie log")
    horizon.add_argument("--updates", type=int, help="positive native logical update count (state-only)")
    parser.add_argument("--trace-updates", action="store_true", help="record the native game clock independently of LCD paints")
    parser.add_argument("--state-only", action="store_true", help="record traces without encoding RGB")
    parser.add_argument("--capture-plan", type=Path, help="write the exact live logical/paint plan (state-only)")
    parser.add_argument("--object-slots", action="store_true",
                        help="include all physical bank-1 object slots and RNG in logical updates")
    boot = parser.add_mutually_exclusive_group(required=True)
    boot.add_argument("--bios", type=Path, help="locally supplied Game Boy Player (AGB compatibility) boot ROM")
    boot.add_argument("--experimental-no-bios", action="store_true", help="diagnostics only; not a console-verified reference")
    args = parser.parse_args()
    if args.state_only or args.object_slots:
        args.trace_updates = True
    if args.frames is not None and args.frames < 0:
        parser.error("--frames cannot be negative")
    if args.capture_plan is not None and not args.state_only:
        parser.error("--capture-plan requires --state-only")
    if args.updates is not None and (args.updates <= 0 or not args.state_only):
        parser.error("--updates requires a positive count and --state-only")
    try:
        rom = args.rom.read_bytes()
        digest = hashlib.sha256(rom).hexdigest()
        profile = ROM_HASHES[args.game].get(digest)
        if profile is None:
            raise ValueError(f"--rom is not a supported clean US {args.game} image")
        events, movie_digest = read_movie(args.movie)
        args.out.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix=".native-", dir=args.out) as path:
            tmp = Path(path)
            markers = UPDATE_MARKERS[args.game] if args.trace_updates else None
            update_name = "updates.jsonl.gz" if args.object_slots else "updates.jsonl"
            update_file = (gzip.open(tmp / update_name, "wt", encoding="ascii", compresslevel=1)
                           if args.object_slots else (tmp / update_name).open("w", encoding="ascii", newline="\n")) if markers else nullcontext()
            returns = RETURN_MARKERS[args.game] if markers else None
            breakpoint_addresses = (*markers, *returns) if markers else None
            pixel_file = nullcontext() if args.state_only else gzip.open(tmp / "native.rgb.gz", "wb", compresslevel=1)
            plan_file = (tmp / "capture-plan.tsv").open("w", encoding="ascii", newline="\n") if args.capture_plan else nullcontext()
            with (update_file as update_writer, plan_file as plan_writer,
                  Gambatte(args.core, rom, args.bios, breakpoint_addresses) as core,
                  pixel_file as pixels,
                  (tmp / "native.jsonl").open("w", encoding="ascii", newline="\n") as trace,
                  (tmp / "inputs.tsv").open("w", encoding="ascii", newline="\n") as inputs):
                result = capture(core, events, args.frames or 0, pixels, trace, inputs,
                                 group_address=0xCC2D if args.game == "ages" else 0xCC49,
                                 updates=UpdateTrace(update_writer, markers, returns, game=args.game,
                                                     object_slots=args.object_slots, compact_slots=args.state_only,
                                                     capture_plan=NativeCapturePlan(plan_writer) if plan_writer else None) if markers else None,
                                 update_limit=args.updates)
            result.update(game=args.game, boot="experimental-no-bios" if args.bios is None else "game-boy-player-agb-bios",
                          rom_profile=profile, rom_sha256=digest, movie_sha256=movie_digest,
                          core_sha256=hashlib.sha256(args.core.read_bytes()).hexdigest(),
                          samples_per_frame=FRAME_SAMPLES, sample_rate=2097152, movie_events=len(events))
            if args.object_slots:
                result["object_slots_schema"] = 3 if args.state_only else 1
            (tmp / "native.meta.json").write_text(json.dumps(result, indent=2) + "\n", encoding="ascii")
            names = ["native.jsonl", "inputs.tsv", "native.meta.json"]
            if not args.state_only:
                names.insert(0, "native.rgb.gz")
            if markers:
                names.insert(0, update_name)
            for name in names:
                (tmp / name).replace(args.out / name)
            if args.capture_plan is not None:
                (tmp / "capture-plan.tsv").replace(args.capture_plan)
        print(json.dumps(result))
    except (AttributeError, OSError, ValueError, RuntimeError, zipfile.BadZipFile) as exc:
        parser.exit(2, f"native replay: {exc}\n")


if __name__ == "__main__":
    main()
