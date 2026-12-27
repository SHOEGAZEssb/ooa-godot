# Reviewed CI coverage floors

The binary gzip files are immutable known-field masks, not game state
captures. Their headers reference the input plan, ROM/movie fingerprints,
BIOS fingerprint, clocks and field schema. Each logical update stores one
little-endian bitset per physical slot in the declared pool/address order.
Bit 0 means occupancy is compared, the remaining bits correspond to the
declared live fields. The files contain no original ROM values.

| Game | Supported CI LCD prefix | Native updates | Unknown slot observations at review | Source |
| --- | ---: | ---: | ---: | --- |
| Ages | 283,174 | 269,495 | 1,793,121 | [Trusted baseline capture](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52162326197), before Veran Warp corruption |
| Seasons | 7,402 | 7,191 | 85,709 | [Trusted matching-prefix rerun](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52163281928) |

The longer Seasons diagnostic at the original 170,000 LCD horizon has a
known first gameplay mismatch at native update index 7,191, later HUD and
object-slot differences, and input admission failure at index 65,180.
The initial CI gate stops before the first difference; it does not certify
later gameplay. Extend the horizon only after correcting and verifying
that route. A future source change that improves available field coverage
may raise the floor after reviewing a complete, zero-compared-mismatch
capture. Do not remove bits or shorten a floor simply to make CI pass.
