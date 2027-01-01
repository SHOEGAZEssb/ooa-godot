# TAS coverage masks

[ages.mask.gz](ages.mask.gz) and [seasons.mask.gz](seasons.mask.gz) record
which fields CI must compare at each logical update and physical object slot.
The ROM supplies the expected values. The masks store which comparisons to require.

## What the gate checks

- The header identifies the ROM, movie, BIOS, input plan, update and frame
  counts, field order and slot addresses. An identity mismatch means the
  capture and baseline cannot be compared. Check the [replay setup](../README.md#setup).
- Bit 0 marks known occupancy. The remaining bits identify comparable live
  fields in [schema order](../native_slot_state.py). Empty slots contribute occupancy
  only. Unknown fields contribute no matches.
- [CI](../ci_gate.py) rejects any lost bit, even when total coverage increases.
  Standalone `run.py` can exit 2 for unknown occupancy. CI accepts that result
  only when the capture is complete, all compared values match and the
  [coverage check](../coverage_mask.py) passes.

## Reviewing a change

1. Run [both regressions](../README.md#github-actions-regression-gate) against
   the existing masks. Investigate any mismatch or lost coverage before
   proposing a change.
2. Review the exact new comparisons against ROM evidence. For a separate
   candidate, use `ci_replay.py --propose-baseline PATH` in place of
   `--baseline PATH` with a fresh output directory. A proposal skips the
   comparison against the committed mask.
3. Replace a mask only after reviewing a complete, trusted capture with zero
   mismatches and confirming that every previous bit is retained. Never
   lower coverage to make a failing run pass.

Use [coverage_audit.py](../coverage_audit.py) with `CAPTURE --out audit.json`
to investigate gaps. Its applicability percentage covers only observations
classified from source evidence. Unclassified fields remain unknown. The
audit does not change the gate.
