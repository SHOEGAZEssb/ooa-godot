
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGoronScriptPublicationRom()
    {
        CheckGoronExclamationPublication();
        // scripts.s source command lines, with independently traced incoming
        // motion registers. scriptHelper.s:5259 has the final half-speed move.
        var cases = new[] { (5579, 0x50, 0x18, 0x11), (5586, 0x50, 8, 0x11),
            (5605, 0x14, 0x18, 0), (5782, 0x28, 0x10, 0), (5792, 0x28, 8, 0),
            (5821, 0x28, 0x18, 0), (5830, 0x28, 0, 0), (5995, 0x28, 0, 0x11),
            (6004, 0x28, 0, 0x11), (6010, 0x28, 8, 0x11), (6010, 0x28, 0x18, 0x11),
            (5259, 0x14, 0x18, 0x21) };
        foreach (var (line, speed, angle, frames) in cases)
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(5, 0xc3);
            var owner = _roomEvents.Get<GoronCaveEvent>();
            var host = owner.Actors.First(actor => actor.Actor.Record.SubId >= 3 && actor.Actor.Record.Id == 0x66);
            foreach (var other in owner.Actors.Where(actor => actor != host)) other.Cancel();
            F1Retain(_entities.EntityAdapters<IRoomEntity>().Single(entity => ReferenceEquals(entity.Node, host.Actor)));
            F1Set(host, "_initialized", true); F1Set(host, "_position", new Vector2(8.25f, 8.5f));
            F1Set(host, "_speed", speed); F1Set(host, "_angle", angle); host.Actor.SetStatePosition(new(8, 8));
            var command = host.Database.Commands.Single(command => command.Source.SourceLine == line &&
                (frames == 0 ? command is CutsceneNativeCommand { Handler: "objectApplySpeed" } : command is CutsceneNativeBlockingCommand));
            if (command is CutsceneNativeBlockingCommand blocking)
                FailIf(blocking.Frames != frames, $"Goron source line{line} counter changed.");
            host.StartCommands([command with { Source = command.Source with { CommandIndex = 0 } },
                new CutsceneWaitCommand(command.Source with { CommandIndex = 1, Opcode = "wait" }, 0xff),
                new CutsceneEndCommand(command.Source with { CommandIndex = 2, Opcode = "scriptend" })]);
            _player.WarpTo(new(40, 112)); _player.BeginCutsceneControl(owner: owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
            var native = new ObjectMotionRom(); const int at = ObjectMotionRom.Object + 0x40;
            native.Word(at + 10, 0x0880); native.Word(at + 12, 0x0840);
            native[at + 9] = (byte)angle; native[at + 0x10] = (byte)speed;
            int update = 0, movements = 0;
            void Seed() { for (int i = 0; i < 4; i++) { byte value = (byte)(0xa5 + i); native[0xcec0 + i] = value; _runtimeState.SetWramByte(0xcec0 + i, value); } }
            void Step(int count, bool text = false) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                if (!text)
                {
                    if (frames == 0 ? update == 0 : update > 0 && update < frames)
                    { native.Call(ObjectMotionRom.ApplySpeed, slot: 0x40); movements++; }
                    update++;
                }
                FailIf(SomariaPrivate<Vector2>(host, "_position") != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f) ||
                    Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != native[0xcec0 + i]),
                    $"Goron source line{line} visit{update}: native motion/counter/freeze/publication differs.");
                Seed();
            });
            Seed(); Step(1);
            _dialogue.ShowMessage("Goron movement hold.", _player.Position.Y); Step(3, true); _dialogue.Close();
            Step(frames == 0 ? 2 : frames + 2);
            FailIf(movements != (frames == 0 ? 1 : frames - 1), $"Goron line{line} did not exercise its native motion count.");
            owner.Cancel(); _entities.Clear();
        }
    }

    private void CheckGoronExclamationPublication()
    {
        ReinitializeGameplayForValidation();LoadValidationRoom(5,0xc3);
        var owner=_roomEvents.Get<GoronCaveEvent>();
        foreach(var host in owner.Actors)host.Cancel();
        _entities.Clear();
        var native=new LinkCollisionRom(bankedStack:true,game:OracleGame.Ages);
        const int parent=0xd340;
        native[0xffae]=0x40;native[0xffaf]=0xd3;
        native[parent+0x0b]=96;native[parent+0x0d]=72;
        // scriptHelp.createExclamationMark tail calls bank0 with BC=$f300.
        native.Call(0x27e0,bank:0,objectPage:0xd3,objectOffset:0x40,accumulator:40,angle:0xf3,speed:0);
        owner.CreateExclamation(new Vector2(72,96),40);
        var mark=_entities.EntityAdapters<ExclamationMarkRoomEntity>().Single();
        int index=_entities.InteractionSlots.RequireIndex(mark),at=0xd040+index*256;
        FailIf(native[at]!=1||native[at+1]!=0x9f,"Goron source helper must allocate shared exclamation interaction.");
        for(int visit=0;visit<=40;visit++)
        {
            _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
            native[0xffae]=0x40;native[0xffaf]=(byte)(at>>8);
            native.Call(0x4048,bank:0x0b,objectPage:at>>8,objectOffset:0x40);
            if(native[at]==0)
            {
                FailIf(!mark.Finished,"The native mark must retire at its actual zero counter.");
                break;
            }
            var fields=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][index].fields;
            foreach(var (field,offset) in new (string,int)[]{("enabled",0),("id",1),("state",4),("counter1",6),("visible_flags",0x1a),("oam_flags",0x1c),("anim_counter",0x20),("anim_parameter",0x21)})
                FailIf(!fields.TryGetValue(field,out var value)||Convert.ToInt32(value)!=native[at+offset],
                    $"Goron source exclamation visit{visit} {field} differs: {value}/{native[at+offset]}.");
        }
        owner.Cancel();_entities.Clear();
    }

    [Godot.IgnoreMember]
    private void ValidateGoronRockSpawnerBirthRom()
    {
        foreach (var position in new[] { new Vector2(72, 96), new Vector2(40, 112) })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(5, 0xc3);
            var owner = _roomEvents.Get<GoronCaveEvent>();
            foreach (var host in owner.Actors) host.Cancel();
            _entities.Clear();
            // The original helper copies the caller's coordinate high bytes.
            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
            const int parent = 0xd340;
            native[0xffae] = 0x40; // hActiveObjectType: INTERACTION caller
            native[parent + 0x0a] = 0x80; native[parent + 0x0b] = (byte)position.Y;
            native[parent + 0x0c] = 0x40; native[parent + 0x0d] = (byte)position.X;
            native.Call(0x65e4, bank: 0x15, objectPage: 0xd3, objectOffset: 0x40);
            owner.StartFallingRocks(position);
            var spawner = _entities.EntityAdapters<FallingRockRoomEntity>().Single();
            int address = 0xd040 + _entities.InteractionSlots.RequireIndex(spawner) * 0x100;
            FailIf(native[address] != 1 || native[address+1] != 0x92 ||
                native[address+2] != spawner.SubId || native[address+3] != spawner.Var03 ||
                native[address+4] != spawner.State || spawner.VisibleFlags != native[address+0x1a] ||
                spawner.PrecisePosition != new Vector2(native.Word(address+0x0c) / 256f,
                    native.Word(address+0x0a) / 256f) ||
                spawner.ZFixed != unchecked((short)native.Word(address+0x0e)),
                $"Goron spawner birth: caller {position}, clone {spawner.PrecisePosition}/{spawner.State}/{spawner.VisibleFlags}, " +
                $"ROM {address:x4} {native[address]:x2}/{native[address+1]:x2}:{native[address+2]:x2}, " +
                $"{native.Word(address+0x0c)/256f},{native.Word(address+0x0a)/256f}/{native[address+4]}/{native[address+0x1a]}.");
            owner.Cancel(); _entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGoronDebrisPublicationRom()
    {
        foreach (bool punching in new[] { false, true })
        foreach (bool stop in new[] { false, true })
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(5, 0xc3);
            var owner = _roomEvents.Get<GoronCaveEvent>();
            foreach (var host in owner.Actors) host.Cancel();
            // keep the real event owner enrolled, but isolate this declared
            // first-child/pattern0 boundary from its creation/RNG protocol.
            // The declared fractional native child is exercised through the
            // common falling-rock handler, not a second Goron effect implementation.
            _entities.Clear();
            var rock = new FallingRockRoomEntity(_entities, _entities.AgesFactory.Resources.FallingRocks,
                2, punching ? 1 : 0, new(72.25f, 64.5f), 0, 0);
            _entities.AddEntity(rock);
            int slot = _entities.InteractionSlots.RequireIndex(rock);
            _player.WarpTo(new(40, 112)); _player.BeginCutsceneControl(owner: owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1); _runtimeState.SetWramByte(0xcfde, 0);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 112) { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay(); native[0xcc8a] = 1; native[0xcfde] = 0;
            int at = 0xd040 + slot * 256;
            native[at] = 1; native[at + 1] = 0x92; native[at + 2] = 2; native[at + 3] = punching ? (byte)1 : (byte)0;
            native.Word(at + 10, 0x4080); native.Word(at + 12, 0x4840);
            FailIf(rock.VisibleFlags != native[at + 0x1a], "Newborn debris must retain cleared native visibility flags.");
            int update = 0, movements = 0; byte[] expected = new byte[4];
            void Seed() { for (int i = 0; i < 4; i++) { byte value = (byte)(0xa5 + i); native[0xcec0 + i] = value; _runtimeState.SetWramByte(0xcec0 + i, value); } }
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                int beforeY = native.Word(at + 10), beforeX = native.Word(at + 12);
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterInteractions: () =>
                { for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i]; }); update++;
                if (native[at] != 0 && (native.Word(at + 10) != beforeY || native.Word(at + 12) != beforeX)) movements++;
                if (!rock.Finished)
                {
                    var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
                    FailIf(!captured.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[at],
                        $"Goron debris native enabled byte differs at visit {update}.");
                }
                FailIf(!rock.Finished != (native[at] != 0) ||
                    Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != expected[i]) ||
                    !rock.Finished && (rock.PrecisePosition != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f) ||
                        rock.ZFixed != unchecked((short)native.Word(at + 14)) ||
                        rock.SpeedZ != unchecked((short)native.Word(at + 0x14))),
                    $"Goron debris $92:$02 visit{update}: native init/gravity/planar/publication/retirement differs.");
                Seed();
            });
            Seed(); Step(4);
            _dialogue.ShowMessage("Debris keeps moving during text.", _player.Position.Y); native[0xcba0] = 1;
            Step(3); _dialogue.Close(); native[0xcba0] = 0;
            if (stop) { _runtimeState.SetWramByte(0xcfde, 1); native[0xcfde] = 1; }
            for (int limit = 0; !rock.Finished && limit < 60; limit += 2) Step(2);
            Step(2);
            FailIf(!rock.Finished || movements < 5, "Debris must exercise airborne motion and source retirement.");
            owner.Cancel(); _entities.Clear();
        }
    }
}
