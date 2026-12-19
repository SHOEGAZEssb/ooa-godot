# Command runner

## When to use it

Use `CutsceneCommandRunner` when the original behavior is an
`interactionRunScript` stream, or when an imported controller stream faithfully
represents several coordinated source scripts. Keep native cutscenes,
special-object state machines, palette threads, and transition engines in
specialized controllers.

The owner is still an ordinary entity, linked interaction, or room event. See
[NPCs and events](npcs-and-events.md) before choosing the runner.

Start with `tools/OracleImporter/NativeScriptCompiler.cs` and
`src/Features/Scripting/` for the schema, runner, hosts, and lane scheduler.

## Generated commands

Generated rows retain a stable script ID, assembly label, command index, source
line, normalized opcode, optional actor, typed arguments, and payload. The
generated command vocabulary is the contract for source aliases, operand
shapes, command record type, allowed results, actor members, and required host
capability names for diagnostics. These names do not grant host support;
unsupported host operations fail with the active command's source context.
Menu-only enable commands preserve the object-disable mask. Retain them
separately from commands that enable objects or release both Link and menus.

The importer rejects an undeclared or malformed command. Runtime loading checks
the schema again. Errors must identify the script, label, index, source line,
opcode, and bad operand or actor. Do not emit scene paths or transient node
names; actors use stable semantic IDs which the host binds to current runtime
objects.

Decoded command streams are cached by generated asset path after schema
validation. Records and nested jump-target lists are read-only and shared;
instruction positions, counters, call stacks, actor bindings, and other live
execution state belong to each runner. Generated assets remain fixed for the
process lifetime, as with the underlying generated-table cache.

Multi-program tables use script-local command indices and branch targets.
The catalog groups their normalized records by script; macro expansion and
label relocation belong to the importer.

The shared NPC importer follows reachable calls, aliases, anonymous labels,
jump tables and fallthrough before expanding talk macros. An explicit native
jump retains its execution-location yield; a synthetic jump connecting a
fallthrough across the emitted program boundary continues in the same update.
Content bindings may prune a branch only when native initialization proves its
condition for every admitted variant.

Cutscene scripts share assembly reading, operand normalization,
and table validation. Standard operations use the common normalizer with
explicit symbol, animation, text-position, and native bindings. Unsupported
operands and unresolved branches fail at their instruction locations. Scalar
shape validation is compiled from the same Godot-independent source in the
importer and runtime. Native metadata contains native operands and placement;
script operands belong in the command stream, with source-sequence expectations
in validation rather than duplicate runtime specifications.
Named memory bindings retain their original scalar operands, including object
pointer bytes. An ordinary memory write stays a command; native callbacks
represent the source's native calls and dispatch handoffs.

Preserve the script's execution location when normalizing jumps. In Ages,
`scriptCmd_jump` yields after relocating a target within the copied
`wBigBuffer` script, while its ordinary ROM jump continues dispatch. These
use distinct typed branch commands even when their destination is identical.
Object-byte and memory-address jump tables call `scriptFunc_jump` directly.
Preserve that helper's carry behavior separately from `scriptCmd_jump`.
Conditional text-option branches call its carry-setting wrapper and continue.
Item-obtained tests retain their query scratch write and yield on both outcomes
when relocating within the copied buffer. A failed memory-bit branch also
yields; a successful bit branch continues through its carry-setting wrapper.
Keep these dispatch boundaries explicit in imported commands.

## Fixed-update semantics

Every command returns an explicit source-equivalent result:

| Result | Behavior |
| --- | --- |
| `Continue` | Dispatch the next command in the same update |
| `Yield` | Save the next command and stop until the next update |
| `Block` | Keep updating the current command |
| `End` | Finish and deactivate the stream |

Determine this from the source command handler and carry behavior, not from the
command's English meaning. Similar flag writes or waits may have different
boundaries. Preserve separately:

- whether a counter dispatches on its zero update or the following update;
- script waits versus preloaded native counters;
- taken and missed branch boundaries;
- `callscript` and `retscript` yields;
- textbox open, close, and post-close boundaries;
- movement completion and restoration of actor pose;
- whether a sound, music, item, or state operation continues or yields.

The runner advances at original 60 Hz updates. Tweening and rendered delta are
never authoritative for command movement or timing.

Setting an actor's text ID only replaces its retained ID and text; it continues
dispatch without opening a textbox. `showloadedtext` later presents that retained
text and yields. Preserve this distinction when initialization and a queued
A-button selection meet in the same eligible update.

A transfer into a shared script retains the native call boundary. For example,
`rungenericnpc` stores the text ID and transfers control on one call. The
following call sets up the actor's button hitbox. A native caller that invokes
the interpreter twice per object update must preserve both calls.

The host supplies the execution gate from authoritative dialogue and Link-death
state. A blocked script does not decrement either counter. This does not freeze
the actor's native tail: always-update objects may still animate or move during
dialogue or harp. Object eligibility and native ordering remain with the owning
gameplay scheduler and source-specific controller.

Native script gates accept the high bit of `wTextIsActive`: a retained ready
textbox (`$80`) or owner-requested closing (`$ff`) allows script commands even
while the panel remains open. Apply this gate in both the host and runner;
a second generic "dialogue is open" check must not override it. Object-category
eligibility remains separate, so this does not unfreeze initialized ordinary
NPCs that the native object dispatcher still skips.

`settileat` ($e7) reads a packed position and tile index from the script.
`settilehere` ($e8) reads only the tile index and uses the script owner's
current packed position. Both commands use the same queued write.
An accepted write updates layout and collision immediately, notifies the
room once and queues the graphics update. A full queue leaves the room
unchanged. Both outcomes continue dispatch in the same update.

For `getrandombits` ($93), the runner draws once from the room RNG, applies the
immediate mask, and writes the result through the actor's byte binding. The
command yields even when the result is zero. The next eligible interpreter
call can consume that byte.

When a native script operation writes counter1, the host can preload the
runner's native counter. It decrements only on eligible script updates and
resumes dispatch on its zero update. In both games, `giveitem` ($de) consumes
its operands and yields even when all interaction slots are occupied. On
success it copies Link's high X, Y and Z bytes to a new $60 interaction and
sets the giver's counter1 to three. The child's selected-game treasure data
controls pickup, inventory, room flags and presentation. A script that needs
to wait for text uses its own subsequent commands.

Native handlers that also decrement or replace counter1 use the runner's shared
counter1 view. It aliases a started source wait and otherwise gates script
dispatch independently of movement counter2. Preserve both the script's earlier
decrement and the native tail's later decrement, including byte wrap from zero.
Do not substitute a sound request or a second timer for that shared counter.

## Hosts and actor bindings

A command host translates stable actor IDs into runtime actors and implements
only the operations owned by its event or entity. Hosts are default-deny: an
unsupported capability fails with current command source context instead of
doing nothing.

Textbox positions must be forwarded explicitly. A host without positioned-text
support rejects a supplied position instead of silently using automatic layout.
Single-actor script hosts share actor binding and queued A-button state. Entity
or event owners consume queued presses in their eligible interaction slot when
script and native work share that slot; conversation-only hosts can retain an
immediate talk boundary. A script's movement-counter view reports counter2 only
for started motion, independently of ordinary counter1 waits. Native tails use
that view after script execution instead of mirroring movement activity or
inspecting command positions.

Selecting an A-sensitive object and consuming its pressed-A byte are separate
source operations. Selection extends Link's existing invincibility to at least
four updates. A successful `checkabutton` later writes invincibility `$80` and
clears knockback through the Player owner; a blocked command does neither.
Apply those writes at consumption, including when a press waited through a
script counter, rather than repeating the selection grace.

Cardinal move commands write the actor's native angle and select its animation.
Facing helpers read that same angle; a separate facing cache can select the
wrong animation after movement completes. Animation-only native helpers must
retain the angle when the source does not write it.

Validate all required actors before execution. The host owns actor-specific
position, animation, visibility, collision, deletion, dialogue, inventory,
input, and native-handler operations. Common forwarding may be shared, but
source-specific state changes remain explicit.

Always clear a runner when its owner is cancelled, its room invalidates actor
bindings, or a native completion path takes ownership. Input leases and actor
registrations must be released on every terminal path.

## Parallel scripts and native work

Use one command with several actors only when one source operation genuinely
owns them together. Use `CutsceneCommandLaneScheduler` when original object
slots own independent scripts. Each lane retains its own instruction pointer,
stack, counters, and registers, and lanes update in original object order.
Lanes may bind their own host and script-table entry. A lane's native pre-update
runs immediately before its script, preserving interleaved object work such as
gravity and shared-state observations.

Keep explicit slot loops when the native source creates a later slot during the
same pass or interleaves native work after each script. The simple lane scheduler
does not model those boundaries; converting such loops requires an independently
verified scheduling contract.

Keep source-native work in named native handlers: palette progression, room
loading, actor/part creation, portals, fixed-point physics, follower buffers,
treasure presentation, or other object-code state. The script owns the native
handler's command boundary and parameters. Avoid untyped generic callbacks.

## Adding a command or stream

1. Trace the macro, byte representation, handler, operands, counter behavior,
   and carry/yield result.
2. Extend the shared assembly model or fail with source context; never skip the
   opcode.
3. Add or reuse one typed command record and vocabulary entry.
4. Implement strict import and catalog parsing for every operand.
5. Add the exact runner behavior and only the host capability it requires.
6. Preserve actor bindings, native handoffs, and independent lane order.
7. Regenerate assets and prove deterministic import output.
8. Validate command trace order, first/final update boundaries, branches,
   cancellation, actor effects, and resulting room/save/audio state.

Command traces are attached and stored by the validation assembly. Production
events do not retain audit-only counters or history.
