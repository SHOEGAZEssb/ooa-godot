
namespace Oracles;

public sealed partial class ValidationRoot
{
    private sealed class ObjectByteFixtureHost(NativeInteractionState state) : CutsceneCommandHost
    {
        public override bool DialogueOpen => false;
        public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Self";
        public override void WriteObjectByte(string actor, int address, int value) => state[address] = value;
        public override void ScriptEnded() { }
    }

    private sealed class SoundDispatchFixtureHost : CutsceneCommandHost
    {
        public override bool DialogueOpen => false;
        public List<int> Sounds { get; } = [];
        public int Signal { get; private set; }
        public override void PlaySound(int sound) => Sounds.Add(sound);
        public override void RunNativeHandler(string handler)
        {
            if (handler != "Toggle") throw new InvalidOperationException(handler);
            Signal ^= 1;
        }
        public override void ScriptEnded() { }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedScriptSoundDispatch(OracleGame game)
    {
        bool ages = game == OracleGame.Ages;
        var native = new LinkCollisionRom(bankedStack: true, game: game);
        const int at = 0xd240, script = 0xc300, tone = 0x4c, secondTone = 0x4d;
        int queueTail = ages ? 0xffb5 : 0xffb3;
        native[queueTail] = 0xa0;
        native[at] = 1;
        native.Word(at + 0x18, script);
        native[ages ? 0xffae : 0xffac] = 0x40;
        native[ages ? 0xffaf : 0xffad] = 0xd2;
        int playSound = ages ? 0x0c98 : 0x0c74;
        // $e1 asm15 returns carry set, $a8 xor clears it, $e3 playsound clears it.
        byte[] program = [0xe1, (byte)(playSound & 255), (byte)(playSound >> 8), tone,
            0xd7, 3, 0xa8, 0xd7, 2, 0xe3, secondTone, 0xd7, 2, 0];
        for (int i = 0; i < program.Length; i++) native[script + i] = program[i];
        var state = new NativeInteractionState(new OracleRuntimeState(game), 2);
        state[0x40] = 1;
        var host = new SoundDispatchFixtureHost();
        var runner = new CutsceneCommandRunner(host, state);
        CutsceneCommandSource Source(int index, string op) => new("sound-fixture", "sound-fixture", index, 1, op);
        runner.Start([
            new CutscenePlaySoundContinueCommand(Source(0, "playsoundcontinue"), tone),
            new CutsceneWaitCommand(Source(1, "wait"), 3),
            new CutsceneNativeYieldCommand(Source(2, "nativeyield"), "Toggle"),
            new CutsceneWaitCommand(Source(3, "wait"), 2),
            new CutscenePlaySoundCommand(Source(4, "playsound"), secondTone),
            new CutsceneWaitCommand(Source(5, "wait"), 2),
            new CutsceneEndCommand(Source(6, "scriptend"))]);
        for (int visit = 1; visit <= 10; visit++)
        {
            native.Call(ages ? 0x2552 : 0x250c, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
            runner.AdvanceFrame();
            FailIf(state[0x46] != native[at + 6] || host.Signal != native[0xcfc0] ||
                host.Sounds.Count != (native[queueTail] & 0x0f) ||
                host.Sounds.Where((sound, index) => sound != native[0xc0a0 + index]).Any() ||
                runner.Active == ((native[0xc201] & 0x10) != 0),
                $"{game} script sound dispatch visit {visit}: counter1, XOR signal or retirement differs.");
            if (!runner.Active) break;
        }
        FailIf(runner.Active || !host.Sounds.SequenceEqual([tone, secondTone]),
            $"{game} inline and ordinary sound commands lost their native order.");
    }

    [Godot.IgnoreMember]
    private void ValidateSharedScriptObjectByteRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            ValidateSharedScriptSoundDispatch(game);
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (byte initial in new byte[] { 0xff, 0x00 })
        {
            bool ages = game == OracleGame.Ages;
            var native = new LinkCollisionRom(bankedStack: true, game: game);
            const int at = 0xd240, script = 0xc300;
            native[at] = 1;
            native[at+0x18]=(byte)(script&255);native[at+0x19]=(byte)(script>>8);
            native[ages ? 0xffae : 0xffac] = 0x40;
            native[ages ? 0xffaf : 0xffad] = 0xd2;
            // Original $8e, $94, $cc opcodes. The equal branch writes $55;
            // the non-equal path writes $aa. Both are followed by scriptend.
            byte[] program = [0x8e,0x78,initial, 0x94,0x78,1, 0xcc,0x78,0,0x0f,0xc3,
                0x8e,0x79,0xaa,0, 0x8e,0x79,0x55,0];
            for (int i=0;i<program.Length;i++) native[script+i]=program[i];

            var state = new NativeInteractionState(new OracleRuntimeState(game), 2);
            state[0x40] = 1;
            var runner = new CutsceneCommandRunner(new ObjectByteFixtureHost(state), state);
            CutsceneCommandSource Source(int index,string opcode) =>
                new("byte-fixture", "byte-fixture", index, 1, opcode);
            runner.Start([
                new CutsceneWriteObjectByteCommand(Source(0,"writeobjectbyte"), "Self", 0x78, initial),
                new CutsceneAddObjectByteCommand(Source(1,"addobjectbyte"), "Self",0x78,1),
                new CutsceneObjectByteBranchCommand(Source(2,"jumpifobjectbyteeq"), "Self",0x78,0,5),
                new CutsceneWriteObjectByteCommand(Source(3,"writeobjectbyte"),"Self",0x79,0xaa),
                new CutsceneEndCommand(Source(4,"scriptend")),
                new CutsceneWriteObjectByteCommand(Source(5,"writeobjectbyte"),"Self",0x79,0x55),
                new CutsceneEndCommand(Source(6,"scriptend"))]);
            for (int visit=1;visit<=3;visit++)
            {
                native.Call(ages ? 0x2552 : 0x250c, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
                runner.AdvanceFrame();
                FailIf(state[0x78] != native[at+0x38] || state[0x79] != native[at+0x39] ||
                    runner.Active == ((native[0xc201] & 0x10) != 0),
                    $"{game} object-byte script {initial:x2}, visit {visit}: add/branch/yield differs, port {state[0x78]:x2}/{state[0x79]:x2}/{runner.Active}, ROM {native[at+0x38]:x2}/{native[at+0x39]:x2}/F{native[0xc201]:x2}.");
            }
            FailIf(runner.Active || state[0x79] != (initial==0xff?0x55:0xaa),
                $"{game}: native wrapping object byte branch must select the correct target.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedRoomDarkeningSpeedRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var memory = session.Rooms.RuntimeState;
                int mode = memory.FieldAddress("wPaletteThread_mode");
                int parameter = memory.FieldAddress("wPaletteThread_parameter");
                const int offset = 0xc2ff; // wThreadStateBuffer + $1f, wPaletteThread_fadeOffset in both ROMs.
                int speedField = memory.FieldAddress("wPaletteThread_speed");
                foreach (int speed in ages ? new[]{1,2,4} : new[]{1})
                {
                    var native = new LinkCollisionRom(bankedStack: true, game: game);
                    native[mode] = 5; native[parameter] = 0xf0; native[offset] = 0; native[speedField] = (byte)speed;
                    session.Transitions.BeginNativeRoomDarkening(-16,speed);
                    for (int tick=1;tick<=20;tick++)
                    {
                        native.Call(ages?0x579e:0x55fc,bank:1);
                        session.Transitions.AdvanceNativeWhiteFade();
                        FailIf(session.Transitions.NativePaletteThreadMode!=native[mode] ||
                            native[mode]!=0 && room.TemporaryBackgroundPaletteOffset!=(sbyte)native[offset],
                            $"{game} room darkening speed{speed}, tick{tick}: palette thread/offset differ.");
                        if (native[mode]==0) break;
                    }
                    native[mode]=6;native[parameter]=0;native[offset]=0xf0;native[speedField]=(byte)speed;
                    session.Transitions.BeginNativeRoomBrightening(speed);
                    for (int tick=1;tick<=20;tick++)
                    {
                        native.Call(ages?0x57be:0x5612,bank:1);
                        session.Transitions.AdvanceNativeWhiteFade();
                        FailIf(session.Transitions.NativePaletteThreadMode!=native[mode] ||
                            native[mode]!=0 && room.TemporaryBackgroundPaletteOffset!=(sbyte)native[offset],
                            $"{game} room brightening speed{speed}, tick{tick}: palette thread/offset differ.");
                        if (native[mode]==0) break;
                    }
                    FailIf(session.Transitions.NativePaletteFadeActive,"The native room palette thread must terminate.");
                }
            });
    }
    [Godot.IgnoreMember]
    private void ValidateSharedPaletteMixRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                int mode = session.Rooms.RuntimeState.FieldAddress("wPaletteThread_mode");
                const int offset = 0xc2ff;
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                native[mode] = 8; native[offset] = 32;
                var palette = new Color[6, 4];
                session.Transitions.BeginNativeBackgroundPaletteMix(palette);
                for (int visit = 1; visit <= 32; visit++)
                {
                    native.Call(game == OracleGame.Ages ? 0x580f : 0x5657, bank: 1);
                    session.Transitions.AdvanceNativeWhiteFade();
                    FailIf(session.Transitions.NativePaletteThreadMode != native[mode] ||
                        session.Transitions.NativePaletteMixCounter != native[offset],
                        $"{game} native palette mode 8 differs at visit {visit}.");
                }
                FailIf(session.Transitions.NativePaletteFadeActive || room.TemporaryBackgroundPaletteBlend != 0,
                    $"{game} mode 8 must stop when its byte countdown reaches zero.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedCutscenePaletteTransferRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var memory = session.Rooms.RuntimeState;
                int mode = memory.FieldAddress("wPaletteThread_mode");
                int speed = memory.FieldAddress("wPaletteThread_speed");
                const int offset = 0xc2ff;
                var native = new BraceletRom(session.Rooms.CurrentRoom, Vector2.Zero, 0, 0xff, game: game);
                native.SetNativeByte(mode, 2); native.SetNativeByte(speed, 1); native.SetNativeByte(offset, 32);
                var owner = new NativePaletteTransitionOwner(session.Transitions);
                owner.WhiteFade(false, advanceDuringGraphicsTransfer: true);
                for (int visit = 1; visit <= 33; visit++)
                {
                    native.AdvancePaletteThread();
                    // A suspended object-graphics pass visits the same native
                    // VBlank palette thread, without another gameplay visit.
                    if (visit is 2 or 4 or 7) session.Transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
                    else owner.Advance();
                    FailIf(session.Transitions.NativePaletteThreadMode != native.ReadNativeByte(mode) ||
                        session.Transitions.NativePaletteFadeOffset != native.ReadNativeByte(offset),
                        $"{game}: native white fade mode/offset differs at VBlank {visit}.");
                }
                FailIf(session.Transitions.NativePaletteFadeActive, $"{game}: native white fade did not end.");
            });
    }

}
