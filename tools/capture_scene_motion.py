"""Pack fixed-point actor motion and transparent native sprite artwork for shared scene beats."""
import struct

KEEP_ANIMATION = 0xff
UNKNOWN_OAM_ORDER = 0xff


def signed_step(a, b):
    return ((b - a + 0x8000) & 0xffff) - 0x8000


def pack_motion(samples):
    """Compress native position, pose, and OAM order into constant-velocity runs."""
    samples = [(*sample, UNKNOWN_OAM_ORDER) if len(sample) == 4 else sample for sample in samples]
    runs = []
    at = 0
    while at < len(samples):
        x, y, visible, pose, order = samples[at]
        end, dx, dy = at + 1, 0, 0
        if end < len(samples) and samples[end][2:] == (visible, pose, order):
            dx = signed_step(x, samples[end][0])
            dy = signed_step(y, samples[end][1])
            while end < len(samples) and end - at < 0xffff and samples[end] == (
                    (x + (end - at) * dx) & 0xffff, (y + (end - at) * dy) & 0xffff, visible, pose, order):
                end += 1
        runs.append(struct.pack("<HHHhhBBB", end - at, x, y, dx, dy, visible, pose, order))
        at = end
    return struct.pack("<H", len(runs)) + b"".join(runs)


def frame_at(data, offset):
    y, x = struct.unpack_from("<HH", data, offset + 10)
    # The source record interleaves y and x in little-endian 8.8.
    return x, y, bool(data[offset + 0x1a] & 0x80)


def sprite_pixels(sections, sprites, actor_x, actor_y, size):
    """Composite only an actor's native 8x16 CGB OAM entries."""
    palette_bytes, vram = sections["objp"], sections["vram"]
    rgba = bytearray(size * size * 4)
    for oam_y, oam_x, tile, attr in reversed(sprites):
        palette = (attr & 7) * 8
        address = ((attr >> 3) & 1) * 0x2000 + (tile & 0xfe) * 16
        left = oam_x - 8 - actor_x + size // 2
        top = oam_y - 32 - actor_y + size // 2
        for row in range(16):
            if not 0 <= top + row < size:
                continue
            source_y = 15 - row if attr & 0x40 else row
            low, high = vram[address + 2 * source_y:address + 2 * source_y + 2]
            for col in range(8):
                if not 0 <= left + col < size:
                    continue
                shift = col if attr & 0x20 else 7 - col
                index = ((high >> shift) & 1) * 2 + ((low >> shift) & 1)
                if index:
                    color = int.from_bytes(palette_bytes[palette + index * 2:palette + index * 2 + 2], "little")
                    offset = ((top + row) * size + left + col) * 4
                    rgba[offset:offset + 4] = bytes(((color & 31) << 3, ((color >> 5) & 31) << 3,
                                                     ((color >> 10) & 31) << 3, 255))
    return bytes(rgba)


def oam_order(oam, sprites):
    """Lower hardware OBJ indices win overlap in CGB mode."""
    return min((oam.index(sprite) for sprite in sprites), default=UNKNOWN_OAM_ORDER)


def move_clip(clip, samples=(), size=24):
    """Add geometry and an optional independent motion track to an authored clip."""
    return clip[:6] + bytes((size,)) + clip[6:] + pack_motion(samples)


def timed_clip(anchor, x, y, poses):
    if not 0 < len(poses) <= 128:
        raise ValueError(f"Invalid native pose count for {anchor:04x}: {len(poses)}")
    return (struct.pack("<HBBBB", anchor, x, y, 0, len(poses)) +
            bytes((1,) * len(poses)) + b"".join(poses))


def pack_actor_samples(anchor, x, y, size, samples):
    """Deduplicate poses while retaining an independent motion and OAM track."""
    images, path = [], []
    for px, py, picture, order in samples:
        pose = KEEP_ANIMATION
        if picture is not None:
            if picture not in images:
                images.append(picture)
            pose = images.index(picture)
        path.append((px, py, picture is not None, pose, order))
    clip = timed_clip(anchor, x, y, images or [bytes(size * size * 4)])
    return move_clip(clip, path, size=size)


def matching_object_oam(rom, ram, prior_ram, slot, oam, base_bank, camera=(0, 0)):
    """Find an actor's emitted OBJ entries using its native sprite template."""
    def emitted(state):
        if not state[slot + 0x1a] & 0x80:
            return []
        x = state[slot + 13] - camera[0]
        y = state[slot + 11] + 16 + state[slot + 15] - camera[1]
        flags, base, pointer = struct.unpack_from("<BBH", state, slot + 0x1c)
        offset = (base_bank + (pointer >> 14)) * 0x4000 + (pointer & 0x3fff)
        end = offset + 1 + 4 * rom[offset]
        out = []
        for sy, sx, tile, attr in struct.iter_unpack("<4B", rom[offset + 1:end]):
            yy, xx = (y + sy) & 255, (x + sx) & 255
            if 0 < yy < 0xa0 and xx < 0xa8:
                out.append((yy, xx, (tile + base) & 255, attr ^ flags))
        return out

    current = emitted(ram)
    previous = emitted(prior_ram) if prior_ram and prior_ram[slot:slot + 3] == ram[slot:slot + 3] else []
    # The OAM transfer can show the previous pose while the script has advanced.
    def score(items):
        matched = sum(item in oam for item in items)
        return matched, matched - len(items)

    return [entry for entry in max((current, previous), key=score) if entry in oam]


def viewport_coordinate(coordinate, camera, size):
    relative = ((coordinate >> 8) - camera) & 255
    return relative - 256 if relative + size // 2 >= 256 else relative


class StageCast:
    """Track native stage actors and their individually composed OAM."""
    def __init__(self, specs):
        self.specs = specs
        self.paths = [[] for _ in specs]
        self.images = [[] for _ in specs]
        self.previous = [(x << 8, y << 8) for _, x, y, _, _ in specs]

    def record(self, native, ram, art, slots, sections=None, *, delivered_roles=()):
        if sections is None:
            sections = native.state_sections("hram", "vram", "objp")
        oam = tuple(struct.iter_unpack("4B", sections["hram"][:160]))
        for role, (_, _, _, size, bound) in enumerate(self.specs):
            slot = slots.get(role)
            x, y = self.previous[role]
            visible, pose, order = False, KEEP_ANIMATION, UNKNOWN_OAM_ORDER
            if slot is not None:
                x, y, visible = frame_at(ram, slot)
                self.previous[role] = (x, y)
            # RAM may already describe the next update when OAM shows a flickering actor.
            if visible or (slot is not None and role in delivered_roles):
                px, py = viewport_coordinate(x, art.scx, size), viewport_coordinate(y, art.scy, size)
                base = ram[slot + 0x1d]
                sprites = [entry for entry in oam if 0 < entry[0] < 160 and base <= entry[2] < base + bound
                           and abs(entry[1] - px - 8) <= size // 2 and abs(entry[0] - py - 16) <= size // 2]
                pixels = sprite_pixels(sections, sprites, px, py - 16, size)
                visible = any(pixels[3::4])
                if visible:
                    if pixels not in self.images[role]:
                        self.images[role].append(pixels)
                    pose = self.images[role].index(pixels)
                    order = oam_order(oam, sprites)
            self.paths[role].append((x, y, visible, pose, order))

    def make_beat(self):
        actors = []
        for role, (anchor, x, y, size, _) in enumerate(self.specs):
            clip = timed_clip(anchor, x, min(y, 127), self.images[role] or [bytes(size * size * 4)])
            actors.append(move_clip(clip, self.paths[role], size=size))
        return len(self.paths[0]), *actors
