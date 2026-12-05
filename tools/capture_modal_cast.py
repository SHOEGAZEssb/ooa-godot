"""Pack only the native actors that update while the scene interpreter waits on text."""
import struct

from capture_scene_motion import KEEP_ANIMATION, pack_actor_samples


def capture_actor(cast, repeat=0):
    """Compress a measured hold or a verified native repeat without publishing unbounded text duration."""
    anchor, x, y, size, _ = cast.specs[0]
    path, images = cast.paths[0], cast.images[0]
    if not images:
        return None
    if repeat:
        start = next((age for age in range(len(path) - repeat * 3)
                      if all(path[i] == path[i - repeat] for i in range(age + repeat, len(path)))), None)
        if start is None:
            raise ValueError(f"Native actor {anchor:04x} did not repeat every {repeat} updates.")
        stop = start + repeat
    else:
        start = 0xffff
        stop = len(path)
        while stop > 1 and path[stop - 2] == path[-1]:
            stop -= 1
    print(f"Native modal actor ${anchor:04x}: {stop} updates, " +
          (f"repeats from {start}." if repeat else "holds the last pose."))
    samples = [(px, py, None if pose == KEEP_ANIMATION else images[pose], order)
               for px, py, visible, pose, order in path[:stop]]
    return stop, start, pack_actor_samples(anchor, x, min(y, 127), size, samples)


def pack_modal_cast(cast):
    """Pack the independently updating actor for each original textbox."""
    entries = [(line, item) for line, item in sorted(cast.items()) if item is not None]
    if not entries:
        return b""
    return b"ORMA" + bytes((len(entries),)) + b"".join(
        struct.pack("<HHH", line, duration, loop) + actor
        for line, (duration, loop, actor) in entries)
