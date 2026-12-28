"""Lossless transport for consecutive full physical-slot observations.

An unchanged slot is inherited from the immediately preceding update, not
inferred from input or game state. Both null (unavailable) and full snapshots
reset the base. Raw bytes, owners and every live field are preserved.
"""
from native_slot_state import POOLS

LOCATIONS = {address: (pool, offset)
             for pool, addresses in POOLS.items()
             for offset, address in enumerate(addresses)}


def exact(left, right):
    if left is right:
        return True
    if type(left) is not type(right):
        return False
    if isinstance(left, dict):
        return left.keys() == right.keys() and all(exact(value, right[key]) for key, value in left.items())
    if isinstance(left, list):
        return len(left) == len(right) and all(exact(a, b) for a, b in zip(left, right))
    return left == right


class SlotDeltaEncoder:
    """Encode already-observed slots; a new observation is supplied every row."""
    def __init__(self):
        self.previous = None
        self.index = -1

    def encode(self, slots, index):
        previous = self.previous
        previous_index = self.index
        self.previous, self.index = slots, index
        if slots is None or previous is None or index != previous_index + 1:
            return slots
        changed = [record for pool, records in slots.items()
                   if records is not previous[pool]
                   for record, prior in zip(records, previous[pool], strict=True)
                   if not exact(record, prior)]
        return {"delta_from": previous_index, "changed": changed}


class SlotDeltaDecoder:
    """Decode full or delta observations without mutating earlier rows."""
    def __init__(self):
        self.previous = None
        self.index = -1

    def decode(self, slots, index):
        previous, previous_index = self.previous, self.index
        if isinstance(slots, dict) and "delta_from" in slots:
            if (set(slots) != {"delta_from", "changed"} or previous is None
                    or type(slots["delta_from"]) is not int
                    or slots["delta_from"] != previous_index or index != previous_index + 1
                    or not isinstance(slots["changed"], list)):
                raise ValueError(f"invalid object slot delta base at update {index}")
            result = previous
            copied = set()
            addresses = set()
            for record in slots["changed"]:
                if not isinstance(record, dict):
                    raise ValueError(f"invalid object slot delta record at update {index}")
                address = record.get("address")
                if type(address) is not int or address not in LOCATIONS or address in addresses:
                    raise ValueError(f"invalid or duplicate object slot delta address at update {index}")
                addresses.add(address)
                pool, offset = LOCATIONS[address]
                if not copied:
                    result = previous.copy()
                if pool not in copied:
                    if not isinstance(previous.get(pool), list) or len(previous[pool]) != len(POOLS[pool]):
                        raise ValueError(f"invalid object slot delta base pool at update {index}")
                    result[pool] = previous[pool].copy()
                    copied.add(pool)
                result[pool][offset] = record
            slots = result
        self.previous, self.index = slots, index
        return slots
