"""Read an original cinematic background tile plane without capturing its actors."""
from dataclasses import dataclass
import struct
import zlib


@dataclass(frozen=True)
class StageBackground:
    """The source CGB tile map, tile graphics, and current background colors."""
    lcdc: int
    scx: int
    scy: int
    vram: bytes
    palettes: bytes

    @classmethod
    def from_native(cls, native):
        registers = native.state_sections("hram", "vram", "bgp")
        io = registers["hram"]
        if len(io) < 0x144 or len(registers["vram"]) != 0x4000 or len(registers["bgp"]) != 64:
            raise ValueError("Incomplete native CGB background data.")
        return cls(io[0x140], io[0x143], io[0x142], registers["vram"], registers["bgp"])

    def indices(self, x, y, width, height):
        """Compose palette indices from the native tile plane, including flips and banks."""
        map_start = 0x1c00 if self.lcdc & 8 else 0x1800
        data = bytearray(width * height)
        for row in range(height):
            yy = (y + row) & 255
            for col in range(width):
                xx = (x + col) & 255
                cell = map_start + (yy >> 3) * 32 + (xx >> 3)
                tile, flags = self.vram[cell], self.vram[cell + 0x2000]
                origin = tile * 16 if self.lcdc & 16 else 0x1000 + ((tile ^ 128) - 128) * 16
                address = origin + (0x2000 if flags & 8 else 0)
                offset = (yy & 7) ^ (7 if flags & 64 else 0)
                low, high = self.vram[address + offset * 2:address + offset * 2 + 2]
                shift = xx & 7 if flags & 32 else 7 - (xx & 7)
                color = ((high >> shift) & 1) * 2 + ((low >> shift) & 1)
                data[row * width + col] = (flags & 7) * 4 + color
        return bytes(data)

    def render(self, x, y, width, height):
        """Compose a viewport from the native tile plane in the capture core's RGB565."""
        colors = [struct.pack("<H", ((value & 31) << 11) | (((value >> 5) & 31) << 6) | ((value >> 10) & 31))
                  for value, in struct.iter_unpack("<H", self.palettes)]
        return b"".join(colors[index] for index in self.indices(x, y, width, height))

    def verify_view(self, native):
        """Check the background against the PPU output outside of OAM footprints."""
        if self.lcdc & 0x20:
            raise ValueError("This capture requires a window-free background.")
        return compare_view(native, self.render(self.scx, self.scy, native.WIDTH, native.HEIGHT), self.lcdc)


def compare_view(native, pixels, lcdc):
    if native.pixel_format != 2:
        raise ValueError("This capture requires RGB565.")
    width, height = native.WIDTH, native.HEIGHT
    masked = bytearray(width * height)
    source = native.state_sections("hram")["hram"]
    for y, x, _, _ in struct.iter_unpack("4B", source[:160]):
        top, left = y - 16, x - 8
        for row in range(max(0, top), min(height, top + (16 if lcdc & 4 else 8))):
            for col in range(max(0, left), min(width, left + 8)):
                masked[row * width + col] = 1
    compared = matched = 0
    for index, (image, hardware) in enumerate(zip(struct.iter_unpack("<H", pixels),
                                                 struct.iter_unpack("<H", native.screen))):
        if not masked[index]:
            compared += 1
            matched += image == hardware
    return matched, compared



def authored_tile(pattern, flags):
    """Expand one source tile to CGB palette indices."""
    result = []
    for y in range(8):
        row = 7 - y if flags & 64 else y
        low, high = pattern[row * 2:row * 2 + 2]
        for x in range(8):
            shift = x if flags & 32 else 7 - x
            result.append((flags & 7) * 4 + (((high >> shift) & 1) << 1) + ((low >> shift) & 1))
    return bytes(result)


def tile_plane(art, cache, top_map=None):
    """Share flipped, palette-indexed tiles across the source's stage updates."""
    if top_map is not None and (art.scy & 7 or top_map[1] & 7):
        raise ValueError("Only tile-aligned scanline cuts can be represented as a single native stage plane.")
    tiles = []
    for cell in range(1024):
        y = (((cell >> 5) * 8) - art.scy) & 255
        lcdc = top_map[0] if top_map is not None and y < top_map[1] else art.lcdc
        position = (0x1c00 if lcdc & 8 else 0x1800) + cell
        tile, flags = art.vram[position], art.vram[position + 0x2000]
        address = tile * 16 if lcdc & 16 else 0x1000 + ((tile ^ 128) - 128) * 16
        address += 0x2000 if flags & 8 else 0
        key = (art.vram[address:address + 16], flags & 0x67)
        if key not in cache:
            cache[key] = authored_tile(*key)
        tiles.append(cache[key])
    return tuple(tiles)


def raster_plane(tiles):
    """Assemble row-major indices from row-major tiles."""
    return b"".join(tile[row:row + 8] for offset in range(0, 1024, 32)
                    for row in range(0, 64, 8) for tile in tiles[offset:offset + 32])


def pack_backdrop(art, samples, tile_frames=()):
    if not samples or (tile_frames and len(tile_frames) != len(samples)) or (art is None and not tile_frames):
        raise ValueError("A backdrop needs an indexed plane and a complete cue track.")
    palettes = []
    steps = []
    base = tile_frames[0] if tile_frames else None
    planes = {base: 0}
    changes = []
    for age, (x, y, palette) in enumerate(samples):
        if palette not in palettes:
            palettes.append(palette)
        plane = tile_frames[age] if tile_frames else None
        if plane not in planes:
            planes[plane] = len(planes)
            changed = [(cell, current) for cell, (current, first) in enumerate(zip(plane, base))
                       if current != first]
            changes.append(struct.pack("<H", len(changed)) + b"".join(
                struct.pack("<H", cell) + tile for cell, tile in changed))
        cue = (x, y, palettes.index(palette), planes[plane])
        if steps and steps[-1][1:] == cue:
            runs, *rest = steps[-1]
            steps[-1] = (runs + 1, *rest)
        else:
            steps.append((1, *cue))
    if len(changes) > 512 or len(palettes) > (512 if changes else 128) or len(steps) > 4096:
        raise ValueError("A backdrop exceeds the stage format limits.")
    native = struct.pack("<HH", len(palettes), len(steps)) + b"".join(palettes)
    native += raster_plane(base) if base is not None else art.indices(0, 0, 256, 256)
    if changes:
        native += struct.pack("<H", len(changes)) + b"".join(changes)
        native += b"".join(struct.pack("<HBBHH", *step) for step in steps)
    else:
        native += b"".join(struct.pack("<HBBH", *step[:-1]) for step in steps)
    return struct.pack("<4sBHH", b"ORSB", 3 if changes else 2, 256, 256) + zlib.compress(native, 9)


class StageTrack:
    """Collect indexed source planes independently of their palettes and camera."""
    def __init__(self):
        self.samples = []
        self.frames = []
        self._cache = {}

    def record(self, art, top_map=None):
        self.samples.append((art.scx, art.scy, art.palettes))
        self.frames.append(tile_plane(art, self._cache, top_map))

    def verify_view(self, art, native):
        plane = raster_plane(self.frames[-1])
        colors = [struct.pack("<H", ((value & 31) << 11) | (((value >> 5) & 31) << 6) | ((value >> 10) & 31))
                  for value, in struct.iter_unpack("<H", art.palettes)]
        pixels = b"".join(colors[plane[((art.scy + y) & 255) * 256 + ((art.scx + x) & 255)]]
                          for y in range(native.HEIGHT) for x in range(native.WIDTH))
        return compare_view(native, pixels, art.lcdc)

    def backdrops(self):
        return None, self.samples, self.frames
