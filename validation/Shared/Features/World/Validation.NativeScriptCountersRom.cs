namespace Oracles;

public sealed partial class ValidationRoot
{
    private static CutsceneCommand DecodeCounterFlag(int index, string bit, string address)
    {
        var schema = new GeneratedTableSchema("counter fixture", GeneratedTableKeySemantics.Ordered,
            ["script", "label", "index", "source-line", "opcode", "actor", "arg0", "arg1", "payload-base64"]);
        return CutsceneCommandCatalog.ParseCommand(new GeneratedTableRow("counter.tsv", index + 2, schema,
            ["counterFixture", "flag", index.ToString(), (index + 1).ToString(), "checkflagset", "", bit, address, ""]));
    }

    private sealed class CounterFixtureHost(NativeNpcRoomEntity owner, FrontendValidationRoot root)
        : NpcInteractionCommandHost(owner, root._rooms, root._entities, root._dialogue,
        [
            new CutsceneWaitCommand(new("counterFixture", "delay", 0, 1, "wait"), 4),
            new CutsceneGateContinueCommand(new("counterFixture", "contact", 1, 2, "gatecontinue"), "TouchGround"),
            DecodeCounterFlag(2, "00", "cd00"),
            DecodeCounterFlag(3, "0f", "cfcf"),
            new CutsceneSetSpeedCommand(new("counterFixture", "resume", 4, 5, "setspeed"), "Self", 0x50),
            new CutsceneEndCommand(new("counterFixture", "done", 5, 6, "scriptend"))
        ])
    {
        public override void ScriptEnded() { }
    }

    private sealed class ScrollContactFixtureHost(NativeNpcRoomEntity owner, FrontendValidationRoot root)
        : NpcInteractionCommandHost(owner, root._rooms, root._entities, root._dialogue,
        [
            new CutsceneGateContinueCommand(new("scrollContact", "gate", 0, 1, "gatecontinue"), "TouchGround"),
            new CutsceneSetSpeedCommand(new("scrollContact", "success", 1, 2, "setspeed"), "Self", 0x50),
            new CutsceneEndCommand(new("scrollContact", "done", 2, 3, "scriptend"))
        ])
    {
        public override void ScriptEnded() { }
    }

    private sealed class CollisionRadiusFixtureHost(NativeNpcRoomEntity owner, FrontendValidationRoot root)
        : NpcInteractionCommandHost(owner, root._rooms, root._entities, root._dialogue,
        [
            new CutsceneInitCollisionsCommand(new("collisionRadiusFixture", "init", 0, 1, "initcollisions"), "Self"),
            new CutsceneEndCommand(new("collisionRadiusFixture", "done", 1, 2, "scriptend"))
        ])
    {
        public override void ScriptEnded() { }
    }

    private sealed class TextIdFixtureHost(NativeNpcRoomEntity owner, FrontendValidationRoot root)
        : NpcInteractionCommandHost(owner, root._rooms, root._entities, root._dialogue,
        [
            new CutsceneSetTextIdCommand(new("textIdFixture", "set", 0, 1, "settextid"), "Self", 0x1234, ""),
            new CutsceneEndCommand(new("textIdFixture", "done", 1, 2, "scriptend"))
        ])
    {
        public override void ScriptEnded() { }
    }

    [Godot.IgnoreMember]
    private void ValidateNativeScriptScrollContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var memory = root._entities.RuntimeState;
                var link = root._scene.Player;
                link.WarpTo(new(80, 80));
                memory.SetField("wLinkInAir", 0);
                memory.SetField("wScrollMode", 8);
                var npc = new NpcCharacter { Position = new(80, 80) };
                try
                {
                    var actor = new NativeNpcRoomEntity(npc, memory, link, _ => "", _ => "");
                    actor.BindNativeInteractionSlot(15);
                    actor.WriteByte(0x66, 8); actor.WriteByte(0x67, 32);
                    var host = new ScrollContactFixtureHost(actor, root);
                    var rom = new LinkCollisionRom(bankedStack: true, game: game);
                    bool ages = game == OracleGame.Ages;
                    int active = ages ? 0xffaf : 0xffad;
                    rom[active - 1] = 0x40; rom[active] = 0xdf;
                    rom[ages ? 0xcc2c : 0xcc48] = 0xd0;
                    rom[0xd00d] = 80; rom[0xd026] = rom[0xd027] = 6;
                    rom[0xdf66] = 8; rom[0xdf67] = 32;
                    rom[0xdf4b] = rom[0xdf4d] = 80;
                    rom[0xcd00] = 8;
                    rom.Word(0xdf58, 0xc400);
                    rom[0xc400] = 0xd0; rom[0xc401] = 0x8b; rom[0xc402] = 0x50; rom[0xc403] = 0;
                    // Projected Link overlaps first, but the original logical
                    // Y byte is $fc. On the next visit the reverse is true.
                    foreach (int logicalY in new[] { 252, 80 })
                    {
                        link.SetScrollingTransitionPosition(new(80, logicalY), new(0, 172));
                        rom[0xd00b] = (byte)logicalY;
                        rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: 0xdf);
                        host.AdvanceObjectUpdate(link);
                        FailIf(actor.ReadByte(0x50) != rom[0xdf50] || actor.ReadByte(0x50) != (logicalY == 80 ? 0x50 : 0),
                            $"{game}: native $d0 script contact must use logical coordinates, not scroll projection.");
                    }
                    link.FinishScrollingTransition(new(80, 80));
                    memory.SetField("wScrollMode", 1);
                }
                finally { npc.Free(); }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateNativeScriptCountersRom()
    {
        foreach (var (bit, address) in new[] { ("100", "cd00"), ("00", "xyz"), ("08", "bfff"), ("08", "dfff") })
        {
            try { DecodeCounterFlag(2, bit, address); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("counterFixture:flag[2] line 3 (checkflagset)") &&
                ex.Message.Contains("counter.tsv:4") && ex.Message.Contains(bit == "100" ? bit : address))
            {
                continue;
            }
            throw new InvalidOperationException($"Expected a source diagnostic decoding checkflagset ${bit}, ${address}.");
        }

        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                // fixture for interactionRunScript after a helper loads counter2 and delay 1
                // loads counter1 in the same visit. No room placement is required.
                var memory = root._entities.RuntimeState;
                var link = root._scene.Player;
                link.WarpTo(new(72, 48));
                var npc = new NpcCharacter { Position = new(64, 48) };
                try
                {
                    var actor = new NativeNpcRoomEntity(npc, memory, link, _ => "", _ => "");
                    actor.BindNativeInteractionSlot(15);
                    var host = new CounterFixtureHost(actor, root);
                    host.AdvanceObjectUpdate(link);
                    var rom = new LinkCollisionRom(bankedStack: true, game: game);
                    bool ages = game == OracleGame.Ages;
                    int active = ages ? 0xffaf : 0xffad;
                    rom[active - 1] = 0x40;
                    rom[active] = 0xdf;
                    rom[ages ? 0xcc2c : 0xcc48] = 0xd0;
                    rom[0xd00b] = 48;
                    rom[0xd00d] = 72;
                    rom[0xd026] = rom[0xd027] = 6;
                    rom[0xdf66] = rom[0xdf67] = 6;
                    rom[0xdf4b] = 48;
                    rom[0xdf4d] = 64;
                    rom[0xdf46] = 4;
                    rom.Word(0xdf58, 0xc400);
                    rom[0xc400] = 0xd0;
                    rom[0xc401] = 0xd3;
                    rom[0xc402] = 0;
                    rom.Word(0xc403, 0xcd00);
                    rom[0xc405] = 0xd3;
                    rom[0xc406] = 0x0f;
                    rom.Word(0xc407, 0xcfcf);
                    rom[0xc409] = 0x8b;
                    rom[0xc40a] = 0x50;
                    rom[0xc40b] = 0;
                    memory.SetField("wScrollMode", rom[0xcd00] = 0);
                    // bit 15 must ignore the high bit at the base and other bits at base + 1.
                    memory.SetWramByte(0xcfcf, rom[0xcfcf] = 0x80);
                    memory.SetWramByte(0xcfd0, rom[0xcfd0] = 0x7f);
                    void Stage(int offset, byte value)
                    {
                        actor.WriteByte(offset, value);
                        rom[0xdf00 + offset] = value;
                    }
                    Stage(0x47, 3);
                    Stage(0x49, 8);
                    Stage(0x50, 0x28);
                    Stage(0x4f, 0xf9);
                    for (int visit = 1; visit <= 12; visit++)
                    {
                        // +7 misses, +6 reaches $d3. Both gates continue on the successful visit.
                        if (visit == 8) Stage(0x4f, 0xfa);
                        if (visit == 9) memory.SetField("wScrollMode", rom[0xcd00] = 1);
                        if (visit == 11) memory.SetWramByte(0xcfd0, rom[0xcfd0] = 0x80);
                        rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: 0xdf);
                        host.AdvanceObjectUpdate(link);
                        foreach (int offset in new[] { 0x46, 0x47, 0x4c, 0x4d, 0x50 })
                            FailIf(actor.ReadByte(offset) != rom[0xdf00 + offset],
                                $"{game} counter fixture visit {visit} $df{offset:x2} {actor.ReadByte(offset)} ROM {rom[0xdf00 + offset]}.");
                    }

                    // $9c writes both text bytes consumed by $9d. The source
                    // command, not provisional allocation data, publishes them.
                    actor.BindNativeInteractionSlot(15);
                    Stage(0x72, 0xad); Stage(0x73, 0xbe);
                    FailIf(npc.NativeState?.HasPublished(NativeInteractionObservation.TextId) == true, $"{game}: a fresh slot has not published script text.");
                    rom.Word(0xdf58, 0xc400);
                    rom[0xc400] = 0x9c; rom.Word(0xc401, 0x1234); rom[0xc403] = 0;
                    var textHost = new TextIdFixtureHost(actor, root);
                    rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: 0xdf);
                    textHost.AdvanceObjectUpdate(link);
                    FailIf(npc.NativeState?.HasPublished(NativeInteractionObservation.TextId) != true || npc.TextId != 0x1234 ||
                        actor.ReadByte(0x72) != rom[0xdf72] || actor.ReadByte(0x73) != rom[0xdf73],
                        $"{game}: $9c text ID differs from source.");
                    var originalBinding = npc.NativeState!;
                    // A zero written through the physical owner is known;
                    // a newly allocated slot's untouched zero is not.
                    FailIf(actor.WrittenNativeOamFlags is not null,
                        $"{game}: a fresh slot has not published OAM flags.");
                    actor.WriteByte(0x5c, 0);
                    npc.BindNativeState(originalBinding);
                    FailIf(!originalBinding.HasPublished(NativeInteractionObservation.TextId | NativeInteractionObservation.OamFlags) ||
                        actor.WrittenNativeOamFlags != 0,
                        $"{game}: rebinding the same physical allocation must retain text and OAM publication knowledge.");
                    // $eb has a real, game-specific overwrite gate. A
                    // fresh slot has not yet published its collision radius.
                    foreach (var (radiusY, radiusX) in new (byte, byte)[] { (0, 3), (4, 9) })
                    {
                        actor.BindNativeInteractionSlot(15);
                        FailIf(npc.NativeState?.PublishedFields != NativeInteractionObservation.None || actor.WrittenNativeOamFlags is not null,
                            $"{game}: a fresh physical allocation must not publish the prior script hitbox or button.");
                        Stage(0x66, radiusY); Stage(0x67, radiusX); Stage(0x71, 0x81);
                        rom.Word(0xdf58, 0xc400);
                        rom[0xc400] = 0xeb; rom[0xc401] = 0;
                        var collisionHost = new CollisionRadiusFixtureHost(actor, root);
                        rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: 0xdf);
                        collisionHost.AdvanceObjectUpdate(link);
                        FailIf(npc.NativeState?.HasPublished(NativeInteractionObservation.CollisionRadii | NativeInteractionObservation.Button) != true ||
                            actor.ReadByte(0x66) != rom[0xdf66] || actor.ReadByte(0x67) != rom[0xdf67] ||
                            actor.ReadByte(0x71) != rom[0xdf71] || rom[0xdf71] != 0,
                            $"{game}: $eb prior radii {radiusY},{radiusX}: actual source radii or A-button reset differs.");
                    }
                }
                finally { npc.Free(); }
            });
    }
}
