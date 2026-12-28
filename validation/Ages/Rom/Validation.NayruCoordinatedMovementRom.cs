
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNayruCoordinatedMovementRom()
    {
        // source movement operands from Nayru/Ralph/Impa scripts and the
        // ghost var38 table. Counter values are independent of imported
        // synthetic host durations; each original positive counter gives N-1.
        var cases = new[] { (10,"Nayru",10,16,32,2), (30,"Impa",40,8,32,2), (32,"Impa",40,0,16,1),
            (46,"Impa",20,22,72,3), (80,"GhostVeran",20,11,80,1), (86,"GhostVeran",10,16,41,1),
            (56,"GhostVeran",80,28,17,0), (59,"GhostVeran",80,11,37,0), (62,"GhostVeran",80,24,19,0),
            (65,"GhostVeran",80,2,25,0), (68,"GhostVeran",80,10,12,0), (71,"GhostVeran",80,20,17,0),
            (93,"Parallel",0,0,0,0), (54,"VeranReaction",0,0,0,0) };
        foreach (var (index, name, speed, angle, counter, delay) in cases)
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false); LoadNayruIntroValidationRoom();
            var owner = _roomEvents.Get<NayruIntroEvent>(); var host = (ICutsceneCommandHost)owner;
            host.RunNativeHandler("SetupNayruPossessionScene");
            // The native fixture starts after the singing scene, with no
            // floating-image slots. Remove unrelated pre-scene notes too.
            foreach (var note in _entities.EntityAdapters<FloatingMusicNoteRoomEntity>().ToArray())
                _entities.RetireEntity(note);
            var database = new NayruIntroEventDatabase();
            var original = database.Commands.OfType<CutsceneNativeBlockingCommand>().Single(command =>
                name == "Parallel" ? command.Handler == "ParallelObjectMovement" :
                name == "VeranReaction" ? command.Handler == "VeranReaction" :
                command.Actor?.Value == name && (command.Handler is "GhostFlight" or "ObjectMovement") &&
                command.Payload.StartsWith($"{speed},{angle},", StringComparison.Ordinal));
            bool doubleFlight = original.Handler == "GhostFlight";
            var motions = new List<(string Actor,int Speed,int Angle,int Counter,int Delay,int Start,int Applications)>();
            if (name == "Parallel")
            {
                motions.Add(("GhostVeran",120,0,34,1,0,1)); motions.Add(("Nayru",10,0,32,4,0,1));
                FailIf(original.Handler != "ParallelObjectMovement" || original.Frames != 36 ||
                    original.Payload != "GhostVeran;35;120,0,-1,1,1,1|Nayru;36;10,0,-1,1,1,4",
                    "Source concurrent Ghost/Nayru move must retain its independent counters and four-update Nayru lead-in.");
            }
            else if (name == "VeranReaction")
                motions.Add(("Ralph",60,16,22,1,2,1));
            else
            {
                // Source Nayru greeting has separate setspeed and movedown
                // dispatches, so the first positive counter movement is visit 3.
                motions.Add((name,speed,angle,counter,delay,0,doubleFlight ? 2 : 1));
                string[] fields = original.Payload.Split(',');
                FailIf(original.Actor?.Value != name || original.Frames != (doubleFlight ? counter * 2 + 1 : counter + delay) ||
                    fields[0] != speed.ToString() || fields[1] != angle.ToString() || fields[3] != (doubleFlight ? "2" : "1") || fields[4] != "1" || fields[5] != delay.ToString(),
                    $"Source movement operands/counter changed at initial Nayru command{index}.");
            }
            var native = new Dictionary<string,ObjectMotionRom>();
            foreach (var motion in motions)
            {
                if (!owner.ActorRegistry.ContainsKey(motion.Actor)) owner.ActorRegistry.Spawn(motion.Actor,motion.Actor);
                Vector2 initial = new(254.25f, 2.5f); owner.ActorRegistry[motion.Actor].Position = initial;
                if (motion.Actor == "Impa")
                {
                    // The reconstructed cutscene fixture must bind the same
                    // retained Impa owner as the native follower handoff.
                    var impaOwner = _roomEvents.Get<ImpaIntroEvent>();
                    impaOwner.Actor = owner.ActorRegistry[motion.Actor];
                    impaOwner.SetCutsceneActorPosition(initial);
                }
                var rom = new ObjectMotionRom(); rom.Word(0xd14a,640); rom.Word(0xd14c,65088);
                rom[0xd149] = (byte)motion.Angle; rom[0xd150] = (byte)motion.Speed; native.Add(motion.Actor,rom);
            }
            F1Set(owner,"_nayruStage",NayruStage.Script);
            var command = original with { Source = original.Source with { CommandIndex = 0 } };
            owner.CommandRunner.Start([command,new CutsceneWaitCommand(command.Source with { CommandIndex=1,Opcode="wait" },0xff),
                new CutsceneEndCommand(command.Source with { CommandIndex=2,Opcode="scriptend" })]);
            _player.WarpTo(new(40,112)); _player.BeginCutsceneControl(owner:owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1); _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            // the special-object reaction sees the preceding ghost's $11
            // signal, independently of the interaction script's retreat.
            if (name == "VeranReaction") _runtimeState.SetWramByte(0xcfd0, 0x11);
            int update = 0, steps = 0; bool text = false;
            byte[] expected = new byte[4];
            void Seed() { for(int i=0;i<4;i++) { expected[i]=(byte)(0xa5+i); _runtimeState.SetWramByte(0xcec0+i,expected[i]); } }
            void Step(int count) => StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                bool moved = false;
                if (!text && update < original.Frames)
                {
                    foreach(var motion in motions)
                    {
                        int local = update-motion.Start;
                        if(doubleFlight) { if((local&1)==0) continue; local/=2; }
                        if(local < motion.Delay || local >= motion.Counter + motion.Delay - 1) continue;
                        var rom = native[motion.Actor];
                        for(int application=0;application<motion.Applications;application++) { rom.Call(ObjectMotionRom.ApplySpeed,slot:0x40); steps++; }
                        for(int i=0;i<4;i++) expected[i]=rom[0xcec0+i];
                        moved=true;
                    }
                    update++;
                }
                foreach(var motion in motions)
                {
                    var rom=native[motion.Actor];
                    Vector2 expectedPosition = new(rom.Word(0xd14c)/256f,rom.Word(0xd14a)/256f);
                    FailIf(owner.ActorRegistry[motion.Actor].Position != expectedPosition,
                        $"Nayru command{index}/{motion.Actor} update{update}: position {owner.ActorRegistry[motion.Actor].Position}/ROM {expectedPosition}, command visit {owner.CommandRunner.CurrentCommandUpdates}.");
                }
                if(name!="VeranReaction" || moved)
                    FailIf(Enumerable.Range(0,4).Any(i=>_runtimeState.ReadWramByte(0xcec0+i)!=expected[i]),
                        $"Nayru command{index} update{update}: executed NPC movement must publish native scratch before later phases.");
                Seed();
            });
            Seed(); Step(4); text=true; _dialogue.ShowMessage("Coordinated NPC script text hold.",_player.Position.Y);
            int before=steps; Step(3); FailIf(steps!=before,"Coordinated NPC script movement must retain its counter during text.");
            text=false; _dialogue.Close(); Step(original.Frames-4+2);
            int required=motions.Sum(motion=>(motion.Counter-1)*motion.Applications);
            FailIf(steps!=required || owner.CommandRunner.CurrentCommand is not CutsceneWaitCommand,
                $"Nayru command{index}: source must execute every positive counter exactly once ({steps}/{required}).");
            owner.Cancel(); _entities.Clear();
        }
        ValidateNayruActorOwnedMovementRom();
    }

    [Godot.IgnoreMember]
    private void ValidateNayruActorOwnedMovementRom()
    {
        // These movements formerly lived in the scene's synthetic coordinator.
        // Keep the same independent ROM movement proof at the real script
        // owners, including the separated native setspeed/setangle visits.
        var db = new NayruIntroEventDatabase();
        var cases = new[]
        {
            (db.RalphPossessionCommands, "Ralph", 7, -1, 8, 40, 24, 16),
            (db.RalphPossessionCommands, "Ralph", 7, -1, 11, 40, 0, 24),
            (db.RalphPossessionCommands, "Ralph", 2, 3, 4, 5, 16, 129),
            (db.RalphPossessionCommands, "Ralph", 24, 25, 26, 5, 16, 129),
            (db.RalphPossessionCommands, "Ralph", 35, -1, 36, 40, 0, 48),
            (db.RalphPossessionCommands, "Ralph", 35, -1, 38, 40, 24, 49),
            (db.PossessionCommands, "Nayru", 5, 4, 6, 5, 16, 129),
            (db.PortalTravelCommands, "Nayru", 5, -1, 6, 40, 0, 17),
            (db.RalphAftermathCommands, "AftermathRalph", 4, 5, 6, 5, 8, 129),
            (db.RalphAftermathCommands, "AftermathRalph", 16, 15, 17, 5, 24, 65),
            (db.RalphAftermathCommands, "AftermathRalph", 18, 15, 19, 10, 24, 37),
            (db.RalphAftermathCommands, "AftermathRalph", 28, -1, 29, 80, 8, 25),
            (db.RalphAftermathCommands, "AftermathRalph", 35, -1, 36, 120, 16, 40)
        };
        foreach (var (program, name, speedAt, angleAt, motionAt, speed, angle, counter) in cases)
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
            LoadNayruIntroValidationRoom();
            var owner = _roomEvents.Get<NayruIntroEvent>();
            var host = (ICutsceneCommandHost)owner;
            host.RunNativeHandler("SetupNayruPossessionScene");
            if (!owner.ActorRegistry.ContainsKey(name)) owner.ActorRegistry.Spawn(name, name);
            var actor = owner.ActorRegistry[name];
            actor.Position = new(254.25f, 2.5f);
            var speedCommand = (CutsceneSetSpeedCommand)program[speedAt];
            FailIf(speedCommand.Actor != name || speedCommand.Speed != speed, $"{name} lost source speed at row {speedAt}.");
            var motion = program[motionAt];
            var selected = new List<CutsceneCommand> { speedCommand };
            if (angleAt >= 0)
            {
                var heading = (CutsceneSetAngleCommand)program[angleAt];
                FailIf(heading.Actor != name || heading.Angle != angle || motion is not CutsceneApplySpeedCommand move ||
                    move.Actor != name || move.Counter != counter, $"{name} lost source angle/applyspeed at row {motionAt}.");
                selected.Add(heading);
                // preserve the source order when setangle precedes setspeed.
                if (angleAt < speedAt) selected.Reverse();
            }
            else FailIf(motion is not CutsceneMoveCommand move || move.Actor != name || move.Angle != angle || move.Counter != counter,
                $"{name} lost source directional move at row {motionAt}.");
            int setupVisits = selected.Count;
            selected.Add(motion);
            selected.Add(new CutsceneEndCommand(motion.Source with { Opcode = "scriptend" }));
            var script = new ActorOwnedCutsceneScript(host, name,
                selected.Select((command, index) => command with { Source = command.Source with { CommandIndex = index } }).ToArray());
            script.Start(actor);
            var rom = new ObjectMotionRom();
            rom.Word(0xd14a, 640); rom.Word(0xd14c, 65088);
            rom[0xd149] = (byte)angle; rom[0xd150] = (byte)speed;
            void Visit(bool expectedMove)
            {
                for (int i = 0; i < 4; i++) _runtimeState.SetWramByte(0xcec0 + i, rom[0xcec0 + i] = (byte)(0xa5 + i));
                if (expectedMove) rom.Call(ObjectMotionRom.ApplySpeed, slot: 0x40);
                script.AdvanceFrame();
                FailIf(actor.Position != new Vector2(rom.Word(0xd14c) / 256f, rom.Word(0xd14a) / 256f) ||
                    Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != rom[0xcec0 + i]),
                    $"{name} imported movement row {motionAt}: native fixed coordinates/publication differ.");
            }
            for (int i = 0; i <= setupVisits; i++) Visit(false);
            FailIf(script.Counter2 != counter, $"{name} motion did not install its source counter.");
            for (int i = 1; i < counter; i++)
            {
                if (i == 4)
                {
                    int retained = script.Counter2;
                    _dialogue.ShowMessage("Native actor motion text hold.", _player.Position.Y);
                    for (int hold = 0; hold < 3; hold++) Visit(false);
                    FailIf(script.Counter2 != retained, $"{name} motion spent its counter during text.");
                    _dialogue.Close();
                }
                Visit(true);
            }
            Visit(false);
            FailIf(script.Counter2 != 0, $"{name} motion did not retire on counter zero.");
            script.Clear(); owner.Cancel(); _entities.Clear();
        }
        ValidateImpaAftermathMovementRom(db);
    }

    private void ValidateImpaAftermathMovementRom(NayruIntroEventDatabase db)
    {
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        owner.BeginNayruAftermath();
        F1Set(owner, "_nayruStage", NayruStage.Script);
        owner.CommandRunner.Start([new CutsceneWaitFramesCommand(db.Commands[0].Source, 2000)]);
        _player.BeginCutsceneControl(owner: owner);
        StepGameplayUpdates(1, Vector2.Zero);
        var body = _entities.EntityAdapters<ImpaAftermathRoomEntity>().Single();
        FailIf(db.ImpaAftermathCommands[30] is not CutsceneSetSpeedCommand { Speed: 40 } ||
            db.ImpaAftermathCommands[31] is not CutsceneMoveCommand { Angle: 8, Counter: 65 } ||
            db.ImpaAftermathCommands[33] is not CutsceneMoveCommand { Angle: 16, Counter: 33 },
            "Impa aftermath lost its source speed or two movement counters.");
        body.StartScriptAt(30);
        body.WriteByte(0x4a, 128); body.WriteByte(0x4b, 2);
        body.WriteByte(0x4c, 64); body.WriteByte(0x4d, 254);
        var rom = new ObjectMotionRom(); rom.Word(0xd14a, 640); rom.Word(0xd14c, 65088);
        rom[0xd150] = 40;
        void Visit(bool expectedMove)
        {
            for (int i = 0; i < 4; i++) _runtimeState.SetWramByte(0xcec0 + i, rom[0xcec0 + i] = (byte)(0x90 + i));
            if (expectedMove) rom.Call(ObjectMotionRom.ApplySpeed, slot: 0x40);
            body.UpdateFrame(new(_player, 0, false, null), Array.Empty<RoomEntitySpawn>());
            Vector2 expectedPosition = new(rom.Word(0xd14c) / 256f, rom.Word(0xd14a) / 256f);
            FailIf(body.Npc.NativeState!.Position != expectedPosition ||
                Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != rom[0xcec0 + i]),
                $"Impa aftermath row {body.Script!.CurrentCommandIndex}, counter {body.ReadByte(0x47)}: native position {body.Npc.NativeState.Position}/ROM {expectedPosition}, expected motion {expectedMove}.");
        }
        Visit(false); // setspeed
        foreach (var (index, angle, counter) in new[] { (31, 8, 65), (33, 16, 33) })
        {
            int waits = 0;
            while (body.Script!.CurrentCommandIndex != index && waits < 20) { Visit(false); waits++; }
            FailIf(body.Script!.CurrentCommandIndex != index || waits != (index == 31 ? 0 : 9),
                $"Impa did not reach movement row {index} after the native setup/wait visits ({waits}).");
            rom[0xd149] = (byte)angle;
            // wait8's zero visit can carry into the next move command,
            // installing counter2 without applying speed on that update.
            if (index == 31)
            {
                FailIf(body.ReadByte(0x47) != 0, "setspeed must yield before the first move installs its counter.");
                Visit(false);
            }
            FailIf(body.ReadByte(0x47) != counter, "Impa did not install the source movement counter.");
            for (int visit = 1; visit < counter; visit++) Visit(true);
            Visit(false);
        }
        owner.Cancel(); _entities.Clear();
    }
}
