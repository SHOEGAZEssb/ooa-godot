"""Lossless known-field coverage, independent of the actual ROM values."""
import gzip
import json
import struct

from slot_state import COVERAGE_FIELDS, COVERAGE_ALL, POOLS, SLOT_COUNT

ADDRESSES = tuple(address for addresses in POOLS.values() for address in addresses)
ROW32 = struct.Struct("<" + "I" * SLOT_COUNT)
ROW64 = struct.Struct("<" + "Q" * SLOT_COUNT)
if not 0 < len(COVERAGE_FIELDS) <= 64:
    raise ValueError("coverage field count exceeds the supported physical mask")
SCHEMA = 1 if len(COVERAGE_FIELDS) <= 32 else 2
ROW = ROW32 if SCHEMA == 1 else ROW64
IDENTITY_KEYS = ("game", "frames", "updates", "rom_sha256", "movie_sha256", "boot")


def identity(reference, bios_sha256, plan_sha256):
    return {"schema": SCHEMA, "fields": list(COVERAGE_FIELDS), "addresses": list(ADDRESSES),
            "reference": {key: reference[key] for key in IDENTITY_KEYS},
            "bios_sha256": bios_sha256, "plan_sha256": plan_sha256}


class CoverageWriter:
    """One bit per comparable field per physical slot on every native update."""

    def __init__(self, path, reference, bios_sha256, plan_sha256):
        self.path = path
        self.header = identity(reference, bios_sha256, plan_sha256)
        self.index = 0
        self._pending = bytearray()
        self._previous_masks = None
        self._previous_raw = None
        self._previous_immutable = None

    def __enter__(self):
        self.stream = gzip.open(self.path, "wb", compresslevel=1)
        self.stream.write(json.dumps(self.header, separators=(",", ":"), sort_keys=True).encode("ascii") + b"\n")
        return self

    def write(self, index, masks):
        if index != self.index:
            raise ValueError(f"coverage: expected update {self.index}, received {index}")
        # A summary can retain the same immutable tuple on an unchanged
        # update. Never skip packing based on equality of different objects:
        # struct.pack also checks every value's type and range.
        if type(masks) is tuple and masks is self._previous_masks:
            if self._previous_immutable is None:
                # Validate immutability lazily, only on the first repeated
                # object. A mutable __index__ value must be packed again.
                self._previous_immutable = all(type(value) is int for value in masks)
            raw = self._previous_raw if self._previous_immutable else ROW.pack(*masks)
        else:
            raw = ROW.pack(*masks)
            self._previous_masks = masks if type(masks) is tuple else None
            self._previous_raw = raw
            self._previous_immutable = None
        self._pending.extend(raw)
        if len(self._pending) >= 64 * 1024:
            self.stream.write(self._pending)
            self._pending.clear()
        self.index += 1

    def __exit__(self, *_):
        try:
            if self._pending:
                self.stream.write(self._pending)
        finally:
            self.stream.close()


def read_header(stream):
    header = json.loads(stream.readline(8192))
    if (not isinstance(header, dict) or header.get("schema") != SCHEMA or header.get("fields") != list(COVERAGE_FIELDS)
            or header.get("addresses") != list(ADDRESSES)):
        raise ValueError("coverage schema or physical slot order mismatch")
    return header


def append_coverage_fields(source, target):
    """Explicit offline schema migration; preserve every existing physical bit.

    The caller supplies uncompressed streams. The strict gate still rejects
    a baseline with a different header, so this cannot silently relax CI.
    """
    header = json.loads(source.readline(8192))
    old_fields = header.get("fields") if isinstance(header, dict) else None
    if (not isinstance(old_fields, list) or not old_fields
            or len(old_fields) >= len(COVERAGE_FIELDS)
            or old_fields != list(COVERAGE_FIELDS[:len(old_fields)])
            or header.get("schema") != (1 if len(old_fields) <= 32 else 2)
            or header.get("addresses") != list(ADDRESSES)):
        raise ValueError("coverage migration requires a strictly appended field schema")
    count = header["reference"]["updates"]
    if type(count) is not int or count <= 0:
        raise ValueError("invalid coverage migration update count")
    previous_bits = (1 << len(old_fields)) - 1
    old_row = ROW32 if header["schema"] == 1 else ROW64
    old_format = "<I" if old_row is ROW32 else "<Q"
    header["fields"] = list(COVERAGE_FIELDS)
    header["schema"] = SCHEMA
    target.write(json.dumps(header, separators=(",", ":"), sort_keys=True).encode("ascii") + b"\n")
    for first in range(0, count, 256):
        length = min(count - first, 256) * old_row.size
        block = source.read(length)
        if len(block) != length:
            raise ValueError("truncated coverage migration rows")
        values = tuple(mask for (mask,) in struct.iter_unpack(old_format, block))
        if any(mask & ~previous_bits or mask and not mask & 1 for mask in values):
            raise ValueError("coverage migration row contains an invalid previous bit")
        # Schema 2 extends each independent address mask, not the physical
        # row order. All old numeric values survive, high new bits are zero.
        target.write(block if old_row is ROW else struct.pack("<" + "Q" * len(values), *values))
    if source.read(1):
        raise ValueError("coverage migration contains trailing rows")


def check_masks(candidate_path, baseline_path=None, *, reference, bios_sha256, plan_sha256):
    expected = identity(reference, bios_sha256, plan_sha256)
    count = reference["updates"]
    with gzip.open(candidate_path, "rb") as candidate:
        if read_header(candidate) != expected:
            raise ValueError("candidate coverage identity mismatch")
        if baseline_path is None:
            return check_rows(candidate, count)
        else:
            with gzip.open(baseline_path, "rb") as baseline:
                if read_header(baseline) != expected:
                    raise ValueError("baseline coverage identity mismatch")
                return check_rows(candidate, count, baseline)


def check_rows(candidate, count, baseline=None):
    known = occupancy = 0
    # equal consecutive raw masks have the same valid bit counts, while the
    # baseline and update-count checks still run for every row.
    previous_raw = None
    # Read bounded 64 KiB blocks rather than invoking gzip.read for each row.
    for first in range(0, count, 256):
        rows = min(count - first, 256)
        block = candidate.read(rows * ROW.size)
        required_block = baseline.read(rows * ROW.size) if baseline is not None else None
        for offset in range(0, rows * ROW.size, ROW.size):
            update = first + offset // ROW.size
            raw = block[offset:offset + ROW.size]
            if len(raw) != ROW.size:
                raise ValueError(f"candidate coverage truncated at update {update}")
            if raw != previous_raw:
                actual = ROW.unpack(raw)
                if any(mask & ~COVERAGE_ALL or mask and not mask & 1 for mask in actual):
                    raise ValueError(f"invalid candidate coverage bits at update {update}")
                row_known = sum(mask.bit_count() for mask in actual)
                row_occupancy = sum(mask & 1 for mask in actual)
                previous_raw = raw
            known += row_known
            occupancy += row_occupancy
            if baseline is None:
                continue
            required_raw = required_block[offset:offset + ROW.size]
            if len(required_raw) != ROW.size:
                raise ValueError(f"baseline coverage truncated at update {update}")
            if required_raw == raw:
                continue
            for address, expected, observed in zip(ADDRESSES, ROW.unpack(required_raw), actual):
                lost = expected & ~observed
                if lost:
                    fields = [name for index, name in enumerate(COVERAGE_FIELDS) if lost & (1 << index)]
                    raise ValueError(f"coverage regression at update {update}, slot 0x{address:04X}: {', '.join(fields)}")
    if candidate.read(1) or baseline is not None and baseline.read(1):
        raise ValueError("coverage contains trailing updates")
    if not known:
        raise ValueError("coverage contains no comparable slot fields")
    return occupancy, known - occupancy
