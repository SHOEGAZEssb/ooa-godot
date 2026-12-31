using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNayruGhostRiseRom()
    {
        CheckGhostFormFlicker();
        CheckGhostRumble();
        CheckGhostChargeTail();
        foreach (bool reveal in new[] { false, true })
        foreach (int hold in new[] { 5, 160 })
        foreach (bool batched in new[] { false, true })
        foreach (Vector2 initial in new[] { new Vector2(80.25f,40.5f), new(128.25f,0.5f) })
        {
            ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
            var owner=_roomEvents.Get<NayruIntroEvent>();
            var ghost=owner.ActorRegistry.Spawn("GhostVeran","GhostVeran",initial);
            F1Set(owner,"_nayruStage",NayruStage.Script);
            F1Set(owner,"_nayruGhostRevealFlickerRemaining",reveal ? owner.GhostRevealUpdates : 0);
            F1Set(owner,"_ghostRisePosition",OracleObjectPosition.FromPixels(initial));
            var remaining=typeof(NayruIntroEvent).GetField("_ghostRiseCounter",BindingFlags.Instance|BindingFlags.NonPublic);
            remaining?.SetValue(owner,reveal ? -1 : 0x5a);
            var database=new NayruIntroEventDatabase(); var commands=new List<CutsceneCommand>();
            foreach(string handler in reveal ? new[]{"WaitForGhostAppearance","GhostInitialRise"} : new[]{"GhostInitialRise"})
            {
                var original=database.Commands.OfType<CutsceneNativeBlockingCommand>().Single(command=>command.Handler==handler);
                commands.Add(original with { Source=original.Source with { CommandIndex=commands.Count } });
            }
            var source=commands[^1].Source;
            commands.Add(new CutsceneWaitCommand(source with { CommandIndex=commands.Count,Opcode="wait" },0xff));
            commands.Add(new CutsceneEndCommand(source with { CommandIndex=commands.Count,Opcode="scriptend" }));
            owner.CommandRunner.Start(commands);
            _player.WarpTo(new(40,112)); _player.BeginCutsceneControl(owner:owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1); _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,40,112);
            native.InitializeLinkGameplay(); native[0xcc8a]=1; native[0xcc6e]=1;
            int at=0xd040+_entities.InteractionSlot(ghost)*256;
            native[at]=1; native[at+1]=0x3e; native.AdvanceInteractions();
            FailIf(native[at+6]!=owner.GhostRevealUpdates || native[at+6]!=0x78,
                "Ghost reveal must import the actual native state-zero counter1, not a synthetic $38 seed.");
            int revealCounter=native[at+6];
            native.Word(at+10,(int)(initial.Y*256)); native.Word(at+12,(int)(initial.X*256));
            native[at+5]=(byte)(reveal ? 0 : 1); native[at+6]=(byte)(reveal ? revealCounter : 0x5a);
            native[at+0x1a]=(byte)(reveal ? 0x83 : 0x80);
            ghost.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(native[at+0x1a]));
            native[at+9]=0; native[at+0x10]=0x0a;
            _sound.ClearPlayRequestAudit(); int visits=0,moves=0;
            void Seed() { for(int i=0;i<4;i++) { byte value=(byte)(0xa5+i); native[0xcec0+i]=value; _runtimeState.SetWramByte(0xcec0+i,value); } }
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                int y=native.Word(at+10); native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions(); visits++;
                if(y!=native.Word(at+10)) moves++;
                bool wrongCounter=native[at+5]==0
                    ? SomariaPrivate<int>(owner,"_nayruGhostRevealFlickerRemaining")!=native[at+6]
                    : remaining is not null && (int)remaining.GetValue(owner)! != (native[at+5]==1 ? native[at+6] : 0);
                FailIf(owner.GhostRisePosition!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f) || wrongCounter ||
                    !ghost.ScriptVisible || ghost.ZIndex!=ObjectDrawPriority.FromVisible(native[at+0x1a]) ||
                    Enumerable.Range(0,4).Any(i=>_runtimeState.ReadWramByte(0xcec0+i)!=native[0xcec0+i]),
                    $"Ghost reveal/rise reveal={reveal},hold{hold},visit{visits}: native always-update counter/word position/publication differs (state{native[at+5]},counter${native[at+6]:x2},moves{moves}).");
                Seed();
            });
            Seed(); Step(4);
            _dialogue.ShowMessage("Ghost native reveal/rise continues during text.",_player.Position.Y); native[0xcba0]=1;
            Step(hold); _dialogue.Close(); native[0xcba0]=0;
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,3); native[0xcc8a]=3; Step(3);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1); native[0xcc8a]=1;
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,8); native[0xcd00]=8; Step(3);
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,1); native[0xcd00]=1;
            for(int limit=0;native[at+5]!=2 && limit<revealCounter+0x5a;limit++) Step(1);
            Step(3);
            FailIf(moves!=89 || owner.CommandRunner.CurrentCommand is not CutsceneWaitCommand ||
                _sound.PlayRequestsFor(SoundId.MusRoomOfRites)!=(reveal ? 1 : 0) ||
                native.Sounds.Count(sound=>sound==SoundId.MusRoomOfRites)!=(reveal ? 1 : 0),
                "Ghost must finish its native reveal cue and89 quarter-pixel rise updates, including completion during held text, before script continuation.");
            owner.Cancel(); _entities.Clear();
        }
    }
    private void CheckGhostFormFlicker()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        var ghost = owner.ActorRegistry.Spawn("GhostVeran","GhostVeran",new Vector2(89.25f,88.5f));
        owner.ActorRegistry.SetAnimation("GhostVeran",0);
        ghost.SetScriptVisible(true);
        ghost.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x80));
        F1Set(owner,"_nayruStage",NayruStage.Script);
        F1Set(owner,"_ghostRiseCounter",0);
        var database = new NayruIntroEventDatabase();
        var spawn = database.Commands.OfType<CutsceneNativeYieldCommand>().Single(command=>command.Handler=="SpawnHumanVeran");
        var flicker = database.Commands.OfType<CutsceneNativeBlockingCommand>().Single(command=>
            command.Actor?.Value=="GhostVeran" && command.Handler=="Flicker" && command.Payload.Length==0);
        owner.CommandRunner.Start([spawn with {Source=spawn.Source with {CommandIndex=0}},
            flicker with {Source=flicker.Source with {CommandIndex=1}},
            new CutsceneWaitCommand(flicker.Source with {CommandIndex=2,Opcode="wait"},0xff),
            new CutsceneEndCommand(flicker.Source with {CommandIndex=3,Opcode="scriptend"})]);
        _player.WarpTo(new(40,112)); _player.BeginCutsceneControl(owner:owner);
        _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1);
        _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
        var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,40,112);
        native.InitializeLinkGameplay(); native[0xcc8a]=1; native[0xcc6e]=1;
        int at = 0xd040 + _entities.InteractionSlot(ghost)*256;
        native[at]=1; native[at+1]=0x3e; native.AdvanceInteractions();
        native[at+5]=2;
        native.Word(at+10,(int)(ghost.Position.Y*256)); native.Word(at+12,(int)(ghost.Position.X*256));
        native[at+0x1a]=0x80; native[0xcfd1]=1;
        int visits=0;
        StepGameplayUpdates(flicker.Frames+2,Vector2.Zero,afterUpdate:() =>
        {
            native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions();
            visits++;
            int humanSlot=Enumerable.Range(0,16).Select(index=>0xd040+index*256)
                .Single(address=>native[address]!=0 && native[address+1]==0xbb);
            var human=owner.ActorRegistry["HumanVeran"];
            int physicalIndex = _entities.InteractionSlot(human);
            var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][physicalIndex];
            // This declared native fixture isolates Ghost and Human from
            // the seven existing gathering actors; the full TAS compares
            // actual physical pages. Both real births use getFreeInteractionSlot.
            FailIf(!physical.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[humanSlot],
                $"Human Veran visit {visits}: actual allocated enabled {enabled}/{native[humanSlot]}.");
            if (human.Visible)
                FailIf(!physical.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=native[humanSlot+0x1c],
                    $"Human Veran visit {visits}: actual palette {palette}/{native[humanSlot+0x1c]} differs.");
            FailIf(ghost.CurrentAnimationCounter!=native[at+0x20] || ghost.NativeDrawFlags!=native[at+0x1a] ||
                human.CurrentAnimationCounter!=native[humanSlot+0x20] || human.NativeDrawFlags!=native[humanSlot+0x1a] ||
                human.Position!=new Vector2(native.Word(humanSlot+12)/256f,native.Word(humanSlot+10)/256f),
                $"Ghost form visit {visits}: animation/visibility must freeze on the native var39 transition and the human slot must copy high coordinates and complementary visibility.");
        });
        owner.Cancel(); _entities.Clear();
    }

    private void CheckGhostRumble()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        var ghost = owner.ActorRegistry.Spawn("GhostVeran","GhostVeran",new Vector2(121.5f,88.25f));
        owner.ActorRegistry.SetAnimation("GhostVeran",0);
        ghost.SetScriptVisible(true);
        ghost.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x80));
        F1Set(owner,"_nayruStage",NayruStage.Script);
        F1Set(owner,"_ghostRiseCounter",0);
        var begin = new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeYieldCommand>()
            .Single(command=>command.Handler=="BeginGhostRumble");
        owner.CommandRunner.Start([begin with {Source=begin.Source with {CommandIndex=0}},
            new CutsceneWaitCommand(begin.Source with {CommandIndex=1,Opcode="wait"},0xff),
            new CutsceneEndCommand(begin.Source with {CommandIndex=2,Opcode="scriptend"})]);
        _player.WarpTo(new(40,112)); _player.BeginCutsceneControl(owner:owner);
        _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1);
        _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
        var seed = _random.CaptureState();
        var native = new SomariaRom(_saveData,seed,_currentRoom,0,40,112);
        native.InitializeLinkGameplay(); native[0xcc8a]=1; native[0xcc6e]=1;
        int at = 0xd040 + _entities.InteractionSlot(ghost)*256;
        native[at]=1; native[at+1]=0x3e; native.AdvanceInteractions();
        native[at+5]=6; native[at+6]=0xff; native[at+0x3d]=(byte)ghost.Position.X;
        native.Word(at+10,(int)(ghost.Position.Y*256)); native.Word(at+12,(int)(ghost.Position.X*256));
        native[at+0x1a]=0x80; native[0xcfd0]=0x12;
        _sound.ClearPlayRequestAudit();
        int visits=0;
        StepGameplayUpdates(33,Vector2.Zero,afterUpdate:() =>
        {
            native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions();
            visits++;
            var random = _random.CaptureState();
            FailIf(ghost.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f) ||
                random.Rng1!=native[0xff94] || random.Rng2!=native[0xff95] ||
                random.Calls-seed.Calls!=native.RandomCalls || native.RandomCalls!=visits ||
                _sound.PlayRequestsFor(SoundId.SndRumble2)!=native.Sounds.Count(sound=>sound==SoundId.SndRumble2),
                $"Ghost rumble visit {visits}: the first native rumble visit and each following update must consume exactly one RNG value and retain the coordinate low byte.");
        });
        owner.Cancel(); _entities.Clear();
    }

    private void CheckGhostChargeTail()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        var ghost = owner.ActorRegistry.Spawn("GhostVeran","GhostVeran",new Vector2(122.953125f,21.60546875f));
        owner.ActorRegistry.SetAnimation("GhostVeran",0);
        ghost.SetScriptVisible(true);
        ghost.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x80));
        F1Set(owner,"_nayruStage",NayruStage.Script);
        F1Set(owner,"_ghostRiseCounter",0);
        var database = new NayruIntroEventDatabase();
        var begin = database.Commands.OfType<CutsceneNativeYieldCommand>()
            .Single(command=>command.Handler=="FinishGhostCharge");
        owner.CommandRunner.Start([new CutsceneWaitCommand(begin.Source with {CommandIndex=0,Opcode="wait"},0xff),
            new CutsceneEndCommand(begin.Source with {CommandIndex=1,Opcode="scriptend"})]);
        _player.WarpTo(new(40,112)); _player.BeginCutsceneControl(owner:owner);
        _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1);
        _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
        var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,40,112);
        native.InitializeLinkGameplay(); native[0xcc8a]=1; native[0xcc6e]=1;
        int at = 0xd040 + _entities.InteractionSlot(ghost)*256;
        native[at]=1; native[at+1]=0x3e; native.AdvanceInteractions();
        native[at+5]=6; native[at+6]=60; native[0xcfd0]=0x14;
        native.Word(at+10,(int)(ghost.Position.Y*256)); native.Word(at+12,(int)(ghost.Position.X*256));
        native[at+0x1a]=0x80;
        // The source helper is loaded into the native script buffer. Seed
        // its actual scriptend byte and the preceding wait's live counter.
        var rom = ValidationRom.LoadCleanUs().Span;
        byte sourceEnd = rom[0x15*0x4000+0x59f2-0x4000];
        FailIf(sourceEnd!=0,"Ghost charge tail no longer terminates at the expected source scriptend.");
        native[0xc300]=sourceEnd; native.Word(at+0x18,0xc300);
        ((ICutsceneCommandHost)owner).RunNativeHandler(begin.Handler);
        var tail = SomariaPrivate<ActorOwnedCutsceneScript>(owner,"_ghostChargeTail");
        FailIf(tail.Counter1!=native[at+6],"Charge signal and native wait60 must carry on a single visit.");
        int visits=0;
        StepGameplayUpdates(61,Vector2.Zero,afterUpdate:() =>
        {
            native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions(); visits++;
            FailIf(tail.Counter1!=native[at+6] || ghost.NativeDrawFlags!=native[at+0x1a] ||
                native[at]!=0x81 || !ghost.Active || tail.Active!=(native[at+5]==6),
                $"Ghost charge tail visit {visits}: native counter/scriptend must hide without deleting the slot.");
        });
        owner.Cancel(); _entities.Clear();
    }

}
