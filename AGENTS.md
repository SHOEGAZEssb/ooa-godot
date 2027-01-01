# Oracles Godot port

Build one Godot 4.8/.NET engine that matches each supported clean US ROM
of *Oracle of Ages* and *Oracle of Seasons* 1:1.

Start with `git status --short`. Preserve unrelated changes. Search with `rg`,
edit with `apply_patch` and do one-off cleanup directly. Read only the relevant
[guides](docs/README.md#task-map) and [code entry points](docs/README.md#code-entry-points).

## Find the rule before coding

1. Before gameplay changes, read [project principles](docs/project-principles.md)
   and apply the [integration checks](docs/shared-system-integration.md).
   Prefer clean ROM execution over `external/oracles-disasm`, then typed imports,
   then port tests. Verify the route before expanding scope.
2. **Check both games.** Search importers, factories, hosts and callers for the
   same operation. Share it wherever the originals agree, even if only one game
   places the actor. Trace each game's own data through construction, spawned
   children and effects.
3. **Let imported data select behavior.** Fix missing bindings first. Extend
   the importer for missing tables, dispatch or conditions. A new room using
   existing mechanics should need only data and scripts. Production reads
   generated assets only. Never hand-edit `assets/oracle/`.
4. **Use the [shared interpreter](docs/command-runner.md) for source scripts.**
   Import waits, branches and spawns. Define common operations and yield timing
   once per opcode across converters and hosts. Hosts bind actors and operands.
   Keep native mechanics with their owners.

## Keep ownership clear

- Give each state one owner. Trace who writes, consumes and clears each signal.
  Preserve every side effect. A heart grant can update flags and counters even
  at full health. Only explicit saves write live state to disk.
- Preserve byte and fixed-point arithmetic, exact 60 Hz counter boundaries,
  gate precedence, slot order and global RNG draws. Check
  [scroll eligibility](docs/rooms-and-entities.md#room-lifetime-and-transitions)
  separately for initialization and normal updates.
- Follow [source organization](docs/runtime-architecture.md#source-organization).
  Keep mechanics independent of application wiring. Keep fixtures and traces
  in validation.
- Handle expected refusals explicitly. Never hide unexpected failures or silently
  skip unsupported data. Retain hexadecimal source IDs in diagnostics and comments.
- Never use magic numbers. Reuse typed IDs, states, masks and thresholds.
  Include units in names. Name shared storage by slot and interpret it per
  occupant.
- Document public contracts once with concise C# XML. Use lowercase `//`
  comments for non-obvious timing, ownership or exceptions.

## Prove the changed behavior

**What could still be wrong if the test passes?** Add a [focused headless
regression](docs/validation.md#regression-design) that would catch it.

- Compare changed behavior against the game's ROM. For
  [shared changes](docs/validation.md#shared-system-regressions) and follow-up
  fixes, **repeat the comparison against both ROMs** with representative callers.
  Where no placement exists, use a labeled fixture without adding game content.
- Stage prerequisites, then exercise the changed path with real input and
  gameplay updates. Never feed port results back into the reference. Compare
  the exact updates when state changes, effects appear and control returns.
  Check the following update for deferred work. Verify actual pixels or sound
  when those change.
- Cover relevant alternatives such as refusal, competing gates, full pools,
  cancellation and re-entry. For scroll changes, keep outgoing actors present
  and check the first scroll and first normal updates.
- Report what ran, what was staged and what remains unverified. Distinguish
  confirmed mismatches from missing coverage.

## Checks before handoff

Review your diff, run `git diff --check` and finish with `git status --short`.
Apply all rows that match your changes.

| Change | Required checks |
| --- | --- |
| Docs only, including `AGENTS.md` | Check links. Skip builds, gameplay tests and TAS replays even with unrelated source edits. |
| Import code or inputs | Run `& .\tools\import_oracles.ps1`. |
| Intentional changes to the imported archive | Verify the differences against both ROMs before updating the pinned SHA-256 and file count in [OfflineCompiler.cs](tools/OracleImporter/OfflineCompiler.cs). |
| Parser, stage boundaries, schema or determinism | Also run `& .\tools\verify_oracle_import.ps1`. Use `-RequireParallel` to verify parallel vs serial execution. |
| Game source | Rebuild both assemblies with zero warnings and errors. Run the focused regression and [full suite](docs/validation.md#run-validations) below, then run both TAS replays. |
| Performance | [Measure fresh runs before and after](docs/validation.md#performance-measurements) with unchanged coverage. |

```powershell
dotnet build -t:Rebuild -p:Optimize=true
& .\tools\validate_parallel.ps1 -ValidateOnly ValidateMethodName
& .\tools\validate_parallel.ps1
```

Reuse the optimized build until source changes. Require all 8 workers and the
full registered scenario count to pass. Report failures or incomplete runs.
Change worker count or disable optimization only on explicit request.

After the full suite, run the [headless TAS regression](tools/tas_replay/README.md#github-actions-regression-gate)
for **both Ages and Seasons** on the same optimized build. Run
[`ci_replay.py`](tools/tas_replay/ci_replay.py) with the pinned ROMs, full
`--updates` counts and reviewed `--baseline` masks from the
[TAS workflow](.github/workflows/tas-replay.yml). Require both games to pass
with zero compared mismatches and no loss of baseline coverage. Report each
game's result and update count, including any blocked or incomplete run.

## Documentation

Reserve guides for durable contracts and the README for scope, setup and
navigation. Record status only in the [coverage ledgers](docs/README.md#documentation-boundary).
Use headings and tables only. Update rows, counts and verification together.
Keep audits untracked in `local-audits/` via `.git/info/exclude`. Never link
them from tracked docs or add implementation diaries.
