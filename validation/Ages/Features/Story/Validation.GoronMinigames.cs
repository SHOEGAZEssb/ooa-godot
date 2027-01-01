
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void AdvanceGoronDialogue(int frames,int choice=0)
    {
        for(int i=0;i<frames;i++)
        {
            if(_dialogue.IsOpen)
            { if(_dialogue.ChoiceActive) _dialogue.SubmitChoiceForValidation(choice); else _dialogue.Close(); }
            StepGameplayUpdates(1,Vector2.Zero);
        }
    }
    [Godot.IgnoreMember]
    private void ValidateGoronBigBangAnimationLatchRom()
    {
        LoadValidationRoom(3,0x3e);StepGameplayUpdates(4,Vector2.Zero);
        var host=_roomEvents.Get<GoronCaveEvent>().Actors.Single();
        int slot = _entities.InteractionSlot(host.Actor), physicalAddress = 0xd040 + slot * 256;
        var flags = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
        flags[physicalAddress] = 1; flags[physicalAddress + 1] = AgesInteractionId.Goron; flags[physicalAddress + 2] = 0x0b; flags[physicalAddress + 4] = 1;
        foreach (var (helper, entry) in new[] { ("goron_bigBang_hideSelf", 0x68e3), ("goron_bigBang_unhideSelf", 0x68f0) })
        {
            flags.Call(entry, bank: 0x15, objectPage: physicalAddress >> 8, restoresBank: false);
            host.RunNativeHandler(helper);
            var fields = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", slot).fields;
            FailIf(fields["var3e"] is not int gate || gate != flags[physicalAddress + 0x3e], $"Big Bang {helper} native animation gate differs.");
        }
        _player.WarpTo(new(80.25f,64.5f));_player.Face(Vector2I.Down);
        _inventory.EquipA(0);_inventory.EquipB(0);
        host.SetInputEnabled(false);
        var rom=new BraceletRom(_currentRoom,_player.PrecisePosition,2,0xff);
        rom.LoadSave(_saveData);rom.InitializeWalkingAnimation();rom[0xd01a]=0xc1;rom[0xcd00]=1;rom[0xcc8a]=0x81;
        host.RunNativeHandler("setLinkToState08AndSetDirection, DIR_DOWN");rom.RequestState08();
        void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,afterUpdate:()=>
        {
            rom.UpdateLinkItems(_entities.FrameCounter,0);
            foreach(int at in new[]{0xd005,0xd020,0xd021,0xd022,0xd023,0xd030,0xd031})
                FailIf(_runtimeState.ReadWramByte(at)!=rom[at],$"Big Bang scripted state08 byte ${at:x4} differs.");
        });
        Step(2);
        foreach(byte mode in new byte[]{2,8})
        {
            int before=_runtimeState.ReadWramByte(0xd030);
            host.WriteMemory("wcc50",mode);rom[0xcc50]=mode;
            FailIf(_runtimeState.ReadWramByte(0xd030)!=before||_runtimeState.ReadField("wcc50")!=mode,
                "Big Bang result pose must be latched, not applied by the source script's write.");
            Step(1);
        }
        host.SetInputEnabled(true);rom[0xcc8a]=0;Step(1);
    }

    [Godot.IgnoreMember]
    private void ValidateGoronBigBang()
    {
        // bank3.objectSpeedTable has 40 words per speed. Halving PART $49's
        // $2d byte yields $16, an offset into SPEED_80, not SPEED_60.
        var half=OracleObjectSpeedTable.Shared.GetRaw(0x16,ObjectAngle.Up);
        var quarter=OracleObjectSpeedTable.Shared.GetRaw(0x0b,ObjectAngle.Up);
        FailIf(half.YFixed!=0x80||half.XFixed!=0||quarter.YFixed!=0||quarter.XFixed!=0x40,
            "PART $49 raw halved speeds did not preserve the source's unaligned sine-table reads.");
        LoadValidationRoom(3,0x3e); StepGameplayUpdates(4,Vector2.Zero);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        var host=cave.Actors.Single();
        TalkGoronFromFloor(host);
        FailIf(_saveData.HasRoomFlag(3,0x3e,0x40),"Big Bang attendant accepted absent Goronade.");
        _inventory.GiveTreasure(TreasureId.Goronade,0);
        _inventory.AddRupees(100);
        ApproachGoronFromFloor(host); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        AdvanceToBigBangCheckingPrize(host,1600);
        FailIf(host.BigBang?.Playing!=true||_inventory.HasTreasure(TreasureId.Goronade)||!_saveData.HasRoomFlag(3,0x3e,0x40)||_inventory.Rupees!=100,
            "Big Bang first game did not consume Goronade, save its trade, and waive the fee.");
        var game=host.BigBang!;
        int health=_inventory.HealthQuarters;
        var spawner=game.Parts.Single();
        var nativeSafeInputs = BigBangWinningInputs(spawner, out var nativeWaves, out var nativeFirstBomb);
        int waveSlot = _entities.PartSlots.RequireIndex(spawner);
        void CheckWave(int visit)
        {
            if (visit >= nativeWaves.Count) return; // the non-ROM validation path has no native evidence.
            var actual = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "part", waveSlot);
            int[] expected = nativeWaves[visit];
            if (expected[0] == 0)
            {
                FailIf(actual.occupied == true && actual.owner == nameof(GoronBombRoomEntity) && !spawner.Finished,
                    "The actual wave controller outlived its native slot.");
                return;
            }
            var fields = new[] {"enabled","id","subid","state","counter1","var30","var35"};
            for (int i = 0; i < fields.Length; i++)
                FailIf(!actual.fields.TryGetValue(fields[i],out var value) || Convert.ToInt32(value) != expected[i],
                    $"Big Bang wave controller actual {fields[i]} differs on visit {visit+1}.");
        }
        StepGameplayUpdates(1,Vector2.Zero);
        FailIf(spawner.State!=5||spawner.Counter!=60,"PART $49 spawner did not initialize its 60-update first wave.");
        CheckWave(0);
        StepGameplayUpdates(59,Vector2.Zero);
        CheckWave(59);
        FailIf(game.Parts.Count!=1||spawner.Counter!=1,"Big Bang spawned before the first 60-update boundary.");
        StepGameplayUpdates(1,Vector2.Zero);
        CheckWave(60);
        FailIf(game.Parts.Count!=2||spawner.Wave!=1||game.Parts[1].State!=1,
            "Big Bang wave did not initialize its later PART slot in the same update.");
        var firstBomb=game.Parts[1];
        if (nativeFirstBomb is not null)
        {
            int slot = _entities.PartSlots.RequireIndex(firstBomb);
            var captured = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "part", slot);
            FailIf(slot != nativeFirstBomb[0], "First Big Bang child must allocate the original physical part slot.");
            foreach (var (field, index) in new (string, int)[] { ("enabled",1), ("id",2), ("subid",3), ("visible_flags",4), ("oam_flags",5) })
                FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != nativeFirstBomb[index],
                    $"First Big Bang child allocation {field} differs from original.");
        }
        for(int i=61;i<1861&&game.Playing;i++)
        {
            if (_dialogue.IsOpen)
            { if (_dialogue.ChoiceActive) _dialogue.SubmitChoiceForValidation(1); else _dialogue.Close(); }
            StepGameplayUpdates(1,i<nativeSafeInputs.Count?nativeSafeInputs[i]:Vector2.Zero);
            CheckWave(i);
            if(firstBomb.Finished&&GodotObject.IsInstanceValid(firstBomb.Node)&&firstBomb.Node.IsQueuedForDeletion())
                firstBomb.Node.Free();
        }
        AdvanceGoronDialogue(400,1);
        FailIf(game.Playing||_inventory.HealthQuarters!=health||!_inventory.HasTreasure(TreasureId.OldMermaidKey)||cave.BlocksGameplay||
            _rooms.CurrentRoom.GetMetatile(new(0x18,0x18))!=0xef,
            $"Big Bang completion: playing={game.Playing}, health={_inventory.HealthQuarters}/{health}, key={_inventory.HasTreasure(TreasureId.OldMermaidKey)}, blocked={cave.BlocksGameplay}, tile={_rooms.CurrentRoom.GetMetatile(new(0x18,0x18)):x2}, command={host.CommandIndex}, counter={host.Counter}, invincibility={_player.InvincibilityFrames}, parts={game.Parts.Count}, status={_entities.RuntimeState.ReadWramByte(AgesWramAddress.wTmpcfc0)}.");
        ApproachGoronFromFloor(host); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        AdvanceGoronDialogue(100,1);
        FailIf(_inventory.Rupees!=100||cave.BlocksGameplay,"Declining a repeat Big Bang game charged money or locked input.");
        ApproachGoronFromFloor(host); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        AdvanceToBigBangCheckingPrize(host,1200);
        FailIf(!game.Playing||_inventory.Rupees!=90,"Repeat Big Bang game did not charge 10 rupees.");
        // follow a settled bomb through the real part/collision/script phases.
        GoronBombRoomEntity? grounded=null;
        for(int i=0;i<400&&grounded is null;i++)
        {
            StepGameplayUpdates(1,Vector2.Zero);
            grounded=game.Parts.FirstOrDefault(p=>p.State==3);
        }
        FailIf(grounded is null,"Big Bang never produced a grabbable bomb.");
        _player.WarpTo(grounded!.Node.Position);
        for(int i=0;i<30&&_player.InvincibilityFrames==0;i++) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(_player.InvincibilityFrames!=0x22||_inventory.HealthQuarters!=health||!game.Playing,
            "Big Bang collision did not preserve health and defer the loss script until the next object update.");
        AdvanceGoronDialogue(500,1);
        FailIf(game.Playing||cave.BlocksGameplay||_inventory.Rupees!=90,
            "Big Bang loss did not clear its bombs and release Link without another fee.");
    }
    private IReadOnlyList<Vector2> BigBangWinningInputs(GoronBombRoomEntity spawner, out List<int[]> waveSnapshots, out int[]? firstBombSnapshot)
    {
        // deterministic fixture setup, not a change to the game's RNG. The
        // previous idle route depended on unrelated earlier RNG draws. This
        // ordinary D-pad route was captured from the original PART $49 loop
        // with seed $02/$53; it wins without altering the room or Link health.
        const string route =
            ".............................................................LLLCCCCLLLLLLLLLLLLLCCCLLLLLLLLCFFCCFCD" +
            "DDDD...BBBBBBBBBBBBBBCCLLLFFFFFLLLLLLLLLLLLLLLLLFFFFFF.UUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUU" +
            "UUUUUUUUUUUUUUUUUUUUU.U.U.U.U.U.U.U.UDUUUDDDDD.DDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDD" +
            "DUUUUUUUUUUUUUUUUUUUUUUUUUAAAAAAAUUUUUUUUUUUAAAAAUUUUUUUUAARRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRRBR" +
            "BBBRRBBBBBDDBBBBBRRRRRRRRRRRRRRRBBRBBRBBBLCCLCCCLCCLCCLCCCCCCCLFFFUUUUUUUUUUUUUUUUFFFCUCUUU.U.U.U.U." +
            "U.U.U.U.U.U.U.U.U.U.UCUUCUULLLLLLLLLFFFCFLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLLCRBBRBBD.D.CLDRCCRBBBB" +
            "BRRBBRBBRRRRRRRRRRRRRRRRBBBBBBBDDDDDBBBBB.BDDDDRRRRRRRAAAA.....UU......UUCCCUCDDL...UUUUU...DDDDDDDD" +
            "DDDDDDDDDDDDDDDDDCCCCCCCCCCCCCCUUUUUUFFFFFFFFFFFLLLFFFFFFFFFFFFFLFFFFFFRRRBBBRRRRRRARRARA...B....A.A" +
            ".A.............D.DDDDDDDDDDDDDDAADDDDBBBBRRAAAAAAAALCCD...UUUAUUUAUCCDDDDDRRRRRRAUUUUUUU....AUUUUBUU" +
            "FUU....BBBBRRBBBBBBFFFFF.LLLBBBDD.D.BDDBFFFF...DCCCCCCLL....BB........RRRRR.........BBLBBBRBB.BBBLCB" +
            "LBBLBBBRBBLRRRRRRALLLLLLF.....A....CCCCCCDLLLLLLLFFRRRRCCCCDD......UUUADDDCCC...AAAA.DDDDDDCCCCCCLLL" +
            "CCCCCCCLLLLR......B.....B....B..UUUUUCCCCCCDDCCCC.CCC.CC.BC.BCB.CB.CBC.BC.BC.AAAAAAURRRRFRFFRFRFFUUR" +
            "FRFUFRFRFRFUFRFRFAAAAAUUUUUUUUUUUUUUUAUAUAUAUAUAUAUUUAUUUAUUUAUUUAUUUAU";
        Vector2[] directions = [Vector2.Zero,Vector2.Right,new(1,1),Vector2.Down,new(-1,1),
            Vector2.Left,new(-1,-1),Vector2.Up,new(1,-1)];
        var inputs = route.Select(c=>directions[".RBDCLFUA".IndexOf(c)]).ToArray();
        var seed = _random.CaptureState() with { Rng1=0x02, Rng2=0x53 };
        _random.RestoreState(seed);
        waveSnapshots = new();
        firstBombSnapshot = null;
        if (_skipRomValidation) return inputs;
        int address = 0xd0c0 + _entities.PartSlots.RequireIndex(spawner)*256;
        var start = _player.PrecisePosition;
        int frame = _entities.FrameCounter;
        var native = new SomariaRom(_saveData,seed,_currentRoom,
            OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector),(int)start.X,(int)start.Y)
            { HostilePartsEnabled = true };
        native.InitializeLinkGameplay();
        native.Word(0xd00a,(int)(start.Y*256)); native.Word(0xd00c,(int)(start.X*256));
        native[0xd009]=0xff; native[address]=1; native[address+1]=0x49; native[address+2]=0xff;
        int previous=0;
        for (int visit=0; visit<inputs.Length; visit++)
        {
            var direction=inputs[visit];
            int held=direction.X>0?0x10:direction.X<0?0x20:0;
            held|=direction.Y>0?0x80:direction.Y<0?0x40:0;
            int angle=held==0?0xff:OracleObjectMovement.Shared.RelativeAngle(Vector2.Zero,direction);
            native.UpdateGameplay(held&~previous,held,angle,frame+visit+1); previous=held;
            waveSnapshots.Add(new[] { (int)native[address], native[address+1], native[address+2], native[address+4],
                native[address+6], native[address+0x30], native[address+0x35] });
            if (visit == 60)
            {
                int slot = Enumerable.Range(0, 16).Single(index =>
                {
                    int part = 0xd0c0 + index * 256;
                    return native[part] != 0 && native[part + 1] == 0x49 && native[part + 2] != 0xff;
                });
                int part = 0xd0c0 + slot * 256;
                firstBombSnapshot = [slot, native[part], native[part + 1], native[part + 2], native[part+0x1a], native[part+0x1c]];
            }
            FailIf(native[0xd02b]!=0,$"Original Big Bang D-pad route hit a bomb on update {visit+1}.");
        }
        FailIf(native[0xcfc0]!=1,"Original Big Bang D-pad route did not finish every wave successfully.");
        return inputs;
    }

    private void AdvanceToBigBangCheckingPrize(GoronCaveScriptHost host,int limit)
    {
        GroundTreasurePickup? display=null;
        bool becameVisible=false, sawPuff=false;
        for(int i=0;i<limit&&host.BigBang?.Playing!=true;i++)
        {
            AdvanceGoronDialogue(1);
            var prize=_entities.Entities<GroundTreasurePickup>().SingleOrDefault(n=>!n.Finished&&
                n.Record.Source=="scriptHelper.s:goron_bigBang_spawnPrize");
            if(prize is null) continue;
            display=prize;
            sawPuff|=_entities.Entities<StationaryDebrisEffect>().Any(puff=>
                puff.InteractionId==InteractionId.Puff && puff.Position==new Vector2(0x50,0x38) && puff.ZHigh==-16);
            becameVisible|=prize.Visible;
            // scriptHelper.s goron_bigBang_spawnPrize: Y=$38, X=$50, Z=$f0.
            // treasure.s spawn mode 1 starts hidden, then publishes visiblec2.
            FailIf(prize.Position!=new Vector2(0x50,0x38)||prize.ZFixed!=-16*256||
                prize.ZIndex!=9||!GroundTreasureHasPixels(prize)||prize.Record.SpawnMode!=TreasureSpawnMode.Puff||
                prize.Visible!=(prize.State==PickupState.Waiting),
                "Room $3:$3e Big Bang prize lost its native puff lifecycle, position, Z or priority.");
        }
        FailIf(display is null||!becameVisible||!sawPuff||!display.Finished,
            "Room $3:$3e Big Bang did not display and retire its real treasure/puff before play.");

    }
    [Godot.IgnoreMember]
    private void ValidateGoronBigBangPrizeRom()
    {
        LoadValidationRoom(3,0x3e); StepGameplayUpdates(4,Vector2.Zero);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        var host=cave.Actors.Single();
        host.RunNativeHandler("goron_bigBang_spawnPrize");
        var prize=_entities.Entities<GroundTreasurePickup>().Single();
        FailIf(prize.Record.TreasureObject!="TREASURE_OBJECT_OLD_MERMAID_KEY_01"||
            prize.State!=PickupState.Initializing||prize.Visible||prize.ZFixed!=-16*256,
            "Big Bang must allocate the hidden native prize at its source height.");
        const int address=0xd240;
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,
            OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector),(int)_player.Position.X,(int)_player.Position.Y);
        native.InitializeLinkGameplay();
        native[address]=1; native[address+1]=0x60; native[address+2]=0x45; native[address+3]=1;
        native[address+0x0b]=0x38; native[address+0x0d]=0x50; native[address+0x0f]=0xf0;
        bool sawPuff=false;
        for(int i=0;i<32;i++)
        {
            StepGameplayUpdates(1,Vector2.Zero);
            native.AdvanceInteractions(_entities.FrameCounter);
            int nativePuffSlot=Enumerable.Range(2,14).FirstOrDefault(slot=>
                native[0xd040+slot*256]!=0&&native[0xd041+slot*256]==5);
            var puff=_entities.Entities<StationaryDebrisEffect>().SingleOrDefault(p=>
                !p.Finished&&p.InteractionId==InteractionId.Puff);
            sawPuff|=puff is not null;
            FailIf((int)prize.State!=native[address+4]||prize.SpawnSubstate!=native[address+5]||
                (prize.State==PickupState.Spawning&&prize.SpawnCounter!=native[address+6])||
                prize.Visible!=((native[address+0x1a]&0x80)!=0)||prize.ZFixed!=-16*256||
                (puff is null)!=(nativePuffSlot==0)||puff is not null&&puff.ZHigh!=(sbyte)native[0xd04f+nativePuffSlot*256],
                $"Big Bang prize and puff differ from original on update {i+1}.");
        }
        FailIf(!sawPuff||!prize.Visible||_inventory.HasTreasure(TreasureId.OldMermaidKey),
            "Big Bang prize must reveal without awarding its displayed treasure.");
        host.RunNativeHandler("goron_deleteTreasure");
        native[address+4]=4;
        StepGameplayUpdates(1,Vector2.Zero); native.AdvanceInteractions(_entities.FrameCounter);
        FailIf(!prize.Finished||native[address]!=0,"Big Bang state4 must retire the real treasure on its next native visit.");
    }

    [Godot.IgnoreMember]
    private void ValidateGoronBigBangPartLifetime()
    {
        var traces=new List<string>();
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(3,0x3e,0x40,true);
            _inventory.AddRupees(100);
            LoadValidationRoom(3,0x3e); StepGameplayUpdates(4,Vector2.Zero);
            var cave=_roomEvents.Get<GoronCaveEvent>();
            var host=cave.Actors.Single();
            ApproachGoronFromFloor(host); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
            AdvanceToBigBangCheckingPrize(host,1200);
            var game=host.BigBang!;
            FailIf(!game.Playing||_inventory.Rupees!=90,"Room $3:$3e lifetime regression did not start the paid game.");
            var observed=new HashSet<GoronBombRoomEntity>(game.Parts);
            var trace=new List<string>();
            int disposed=0;
            bool wasPlaying=true,clearedUnderWhite=false;
            void AfterUpdate()
            {
                foreach(var part in _entities.EntityAdapters<GoronBombRoomEntity>()) observed.Add(part);
                // synchronous validations share one host frame. Reproduce the
                // engine's end-of-frame destruction only after the manager has
                // retired and queued the naturally completed PART $49 actor.
                foreach(var part in observed)
                    if(part.Finished&&GodotObject.IsInstanceValid(part.Node)&&part.Node.IsQueuedForDeletion())
                    { part.Node.Free(); disposed++; }
                if(wasPlaying&&!game.Playing)
                {
                    // scripts.s goron_bigBang_loadNormalRoomLayout calls
                    // clearParts while white, after unhide/initLinkPosition.
                    clearedUnderWhite=_warpFade.Color.A==1;
                    FailIf(!clearedUnderWhite||!host.Actor.Visible||_player.Position!=new Vector2(0x50,0x48)||
                        observed.Any(p=>!p.Finished)||game.Parts.Count!=0,
                        "Room $3:$3e clearParts did not retire every live bomb under white at source Link position ($50,$48).");
                }
                wasPlaying=game.Playing;
                trace.Add($"{game.Playing}:{game.Parts.Count}:{host.CommandIndex}:{host.Counter}:{_warpFade.Color.A}:{_player.CutsceneControlled}:{disposed}");
                if(_dialogue.IsOpen)
                { if(_dialogue.ChoiceActive) _dialogue.SubmitChoiceForValidation(1); else _dialogue.Close(); }
            }
            void Advance(int updates)=>StepGameplayUpdates(updates,Vector2.Zero,batched:batched,afterUpdate:AfterUpdate);
            Advance(240);
            FailIf(disposed==0||!game.Playing,"Room $3:$3e did not dispose a naturally expired bomb before the loss.");
            GoronBombRoomEntity? grounded=null;
            for(int i=0;i<400&&grounded is null;i++)
            {
                Advance(1);
                grounded=_entities.EntityAdapters<GoronBombRoomEntity>().FirstOrDefault(p=>p.State==3&&!p.Finished);
            }
            FailIf(grounded is null,"Room $3:$3e did not produce a settled bomb after retiring its first wave.");
            int health=_inventory.HealthQuarters;
            _player.WarpTo(grounded!.Node.Position);
            for(int i=0;i<30&&_player.InvincibilityFrames==0;i++) Advance(1);
            FailIf(_player.InvincibilityFrames!=0x22||_inventory.HealthQuarters!=health||!game.Playing,
                "Room $3:$3e PART $49 contact did not defer the no-health-loss result until the next update.");
            Advance(1);
            FailIf(!cave.BlocksGameplay||!game.Playing,"Room $3:$3e loss did not acquire input before its collapsed animation and fade.");
            Advance(500);
            FailIf(!clearedUnderWhite||game.Playing||cave.BlocksGameplay||_player.CutsceneControlled||cave.PaletteBusy||
                _warpFade.Color.A!=0||_inventory.Rupees!=90||_inventory.HasTreasure(TreasureId.OldMermaidKey)||
                _rooms.CurrentRoom.GetMetatile(new(0x18,0x18))!=0xef||
                _rooms.CurrentRoom.GetMetatile(new(0x38,0x78))!=0xb5,
                "Room $3:$3e loss retained white/input/bombs, changed the fee/prize, or failed to restore the normal floor and exit.");
            Advance(8);
            traces.Add(string.Join("\n",trace));
            // the restored attendant must remain reachable through the room's
            // floor geometry. Start again, retire more bombs, then cancel.
            ApproachGoronFromFloor(host); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
            AdvanceToBigBangCheckingPrize(host,1200);
            FailIf(!game.Playing||_inventory.Rupees!=80,"Room $3:$3e could not start another paid game after the loss fade.");
            Advance(240);
            var remaining=game.Parts.ToArray();
            cave.Cancel();
            FailIf(game.Playing||game.Parts.Count!=0||remaining.Any(p=>!p.Finished)||_player.CutsceneControlled||
                cave.PaletteBusy||_warpFade.Color.A!=0||_rooms.CurrentRoom.GetMetatile(new(0x38,0x78))!=0xb5,
                "Room $3:$3e cancellation failed after bomb actors had been disposed.");
            wasPlaying=false;
            Advance(8);
        }
        FailIf(traces[0]!=traces[1],"Room $3:$3e bomb retirement/loss/fade differs between individual and batched application updates.");
    }
    [Godot.IgnoreMember]
    private void ValidateGoronBigBangExplosion()
    {
        // independent partAnimation5ba9f and partOamData5334a/53353/
        // 53856/53877/53898. PART $49 writes flags $0a (bank 1, palette 2)
        // and tile base $0c, then publishes objectSetVisible83.
        string spark="8,0,12,0;8,8,12,32";
        string[] oam=[spark,"8,0,12,7;8,8,12,39",spark,
            "2,250,12,0;2,2,12,32;2,6,12,0;2,14,12,32;10,250,12,0;10,2,12,32;10,6,12,0;10,14,12,32",
            "0,248,0,0;0,0,2,0;0,8,2,32;0,16,0,32;16,248,0,64;16,0,2,64;16,8,2,96;16,16,0,96",
            "0,248,14,0;0,0,14,32;0,8,14,0;0,16,14,32;16,248,14,0;16,0,14,32;16,8,14,0;16,16,14,32"];
        int[] durations=[4,4,3,7,8,8],parameters=[2,6,6,10,15,0];
        Vector2I[] sizes=[new(16,16),new(16,16),new(16,16),new(28,24),new(32,32),new(32,32)];
        Vector2[] offsets=[new(-8,-8),new(-8,-8),new(-8,-8),new(-14,-14),new(-16,-16),new(-16,-16)];
        var source=OracleGraphicsCache.LoadImage(AgesGameContent.AssetRoot + "gfx/spr_common_sprites.png");
        ulong HashPixels(string cells)
        {
            using var image=OracleOamCompositor.BuildPositionedOamTexture(source,cells,0x0c,2,null,true,0).Texture.GetImage();
            ulong hash=14695981039346656037UL;
            foreach(byte pixel in image.GetData()) { hash^=pixel; hash*=1099511628211UL; }
            return hash;
        }
        ulong[] hashes=oam.Select(HashPixels).ToArray();
        var traces=new List<string>();
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(3,0x3e,0x40,true); _inventory.AddRupees(100);
            LoadValidationRoom(3,0x3e); StepGameplayUpdates(4,Vector2.Zero);
            var host=_roomEvents.Get<GoronCaveEvent>().Actors.Single();
            ApproachGoronFromFloor(host); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
            AdvanceToBigBangCheckingPrize(host,1200);
            var observed=new HashSet<GoronBombRoomEntity>();
            var ages=new Dictionary<GoronBombRoomEntity,int>();
            var positions=new Dictionary<GoronBombRoomEntity,Vector2>();
            var trace=new List<string>();
            int completed=0;
            void CheckExplosions()
            {
                foreach(var part in _entities.EntityAdapters<GoronBombRoomEntity>()) observed.Add(part);
                foreach(var part in observed)
                {
                    if(part.State!=4) continue;
                    int age=ages.GetValueOrDefault(part);
                    if(part.Finished)
                    {
                        if(age==35) continue;
                        FailIf(age!=34,"Room $3:$3e PART $49 explosion did not delete on update 34 at parameter $ff.");
                        completed++; ages[part]=35;
                        if(GodotObject.IsInstanceValid(part.Node)&&part.Node.IsQueuedForDeletion()) part.Node.Free();
                        continue;
                    }
                    int frame=0,remaining=age;
                    while(frame<durations.Length&&remaining>=durations[frame]) remaining-=durations[frame++];
                    FailIf(frame>=durations.Length,"Room $3:$3e PART $49 explosion remained active after its 34 visible updates.");
                    var actor=(NpcCharacter)part.Node;
                    if(age==0) positions.Add(part,actor.Position);
                    FailIf(!actor.Visible||!actor.IsVisibleInTree()||actor.ZIndex!=8||actor.Record.SpriteName!="spr_common_sprites"||
                        actor.Record.TileBase!=0x0c||actor.Record.Palette!=2||actor.CurrentAnimationFrame!=frame||
                        actor.CurrentAnimationParameter!=parameters[frame]||actor.CurrentAnimationTextureSize!=sizes[frame]||
                        actor.CurrentAnimationOffset!=offsets[frame]||actor.CurrentAnimationPixelHash!=hashes[frame]||
                        actor.Position!=positions[part]||actor.ScriptDrawOffset!=Vector2.Zero,
                        $"Room $3:$3e PART $49 explosion update {age}, frame {frame}: visible={actor.Visible}/{actor.IsVisibleInTree()}, " +
                        $"sprite={actor.Record.SpriteName}, tile=${actor.Record.TileBase:x2}, palette={actor.Record.Palette}, priority={actor.ZIndex}, " +
                        $"animation={actor.CurrentAnimationFrame}/{actor.CurrentAnimationParameter}, size={actor.CurrentAnimationTextureSize}/{sizes[frame]}, " +
                        $"offset={actor.CurrentAnimationOffset}/{offsets[frame]}, hash={actor.CurrentAnimationPixelHash:x16}/{hashes[frame]:x16}, " +
                        $"position={actor.Position}/{positions[part]}, Z offset={actor.ScriptDrawOffset}; expected source OAM/palette/position and visible83.");
                    trace.Add($"{age}:{frame}:{actor.CurrentAnimationPixelHash}:{actor.Position}");
                    ages[part]=age+1;
                }
            }
            for(int updates=0;updates<400&&completed<2;updates+=4)
                StepGameplayUpdates(4,Vector2.Zero,batched:batched,afterUpdate:CheckExplosions);
            FailIf(completed<2,"Room $3:$3e did not render two complete natural bomb explosions through deletion.");
            traces.Add(string.Join("\n",trace));
        }
        FailIf(traces[0]!=traces[1],"Room $3:$3e explosion pixels/timing differ between individual and batched application updates.");
    }
    [Godot.IgnoreMember]
    private void ValidateGoronTargetCarts()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        _inventory.GiveTreasure(TreasureId.Shooter,0); _inventory.AddRupees(100);
        LoadValidationRoom(5,0xd8); StepGameplayUpdates(4,Vector2.Zero);
        // exercise the same debug-state entry boundary as the reported ride.
        RestoreDebugSavestate(CaptureDebugSavestate());
        StepGameplayUpdates(4,Vector2.Zero);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        var troy=cave.Actors.Single(a=>a.Actor.Record.Id==AgesInteractionId.Troy);
        FailIf(!troy.Actor.Active||troy.Actor.Position!=new Vector2(0xb8,0x98),
            "Postgame Troy $ca:$00 did not initialize at source YX $98,$b8.");
        int secretRequests=0;
        cave.OpenSecretMenu=(index,complete)=>
        { FailIf(index!=2,"Troy requested a secret other than TROY_SECRET $02."); secretRequests++; complete(true); return true; };
        ApproachGoronFromFloor(troy);
        StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        var troyTexts=new HashSet<string>();
        for(int i=0;i<500&&_runtimeState.ReadWramByte(0xcfd5)==0;i++)
        {
            if(_dialogue.IsOpen) troyTexts.Add(_dialogue.CurrentMessage);
            AdvanceGoronDialogue(1);
        }
        FailIf(_runtimeState.ReadWramByte(0xcfd5)!=1||secretRequests!=1||
            !_saveData.HasGlobalFlag(GlobalFlag.BeganTroySecret)||
            !troyTexts.Any(t=>t.Contains("dedicated"))||!troyTexts.Any(t=>t.Contains("Target Carts")),
            "Troy's postgame introduction did not accept the $02 secret, explain target carts, and arm his shared game byte.");
        AdvanceGoronDialogue(40);
        var left=cave.Actors.Single(a=>a.Actor.Record.Id==AgesInteractionId.Goron&&a.Actor.Record.Var03==0);
        var right=cave.Actors.Single(a=>a.Actor.Record.Id==AgesInteractionId.Goron&&a.Actor.Record.Var03==1);
        TalkGoronFromFloor(right);
        int b=_inventory.EquippedB,a=_inventory.EquippedA,seeds=_inventory.ScentSeeds;
        ApproachGoronFromFloor(left); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        ValidateTargetCartPrizeDisplay(left,batched:false);
        for(int i=0;i<1300&&!_saveData.HasRoomFlag(5,0xd8,0x80);i++) AdvanceGoronDialogue(1);
        AdvanceGoronDialogue(2);
        FailIf(!_saveData.HasRoomFlag(5,0xd8,0x80)||_inventory.Rupees!=90||_inventory.ScentSeeds!=0x99||
            _entities.EntityAdapters<TargetCartCrystalRoomEntity>().Count()!=5||_entities.Entities<MinecartInteractionRoomEntity>().Count!=1,
            $"Target carts setup: flag={_saveData.HasRoomFlag(5,0xd8,0x80)}, rupees={_inventory.Rupees}, seeds={_inventory.ScentSeeds:x2}, crystals={_entities.EntityAdapters<TargetCartCrystalRoomEntity>().Count()}, carts={_entities.Entities<MinecartInteractionRoomEntity>().Count}, command={left.CommandIndex}, counter={left.Counter}.");
        Vector2[] sourcePositions=[new(0x38,0x18),new(0x58,0x48),new(0x98,0x28),new(0xc8,0x48),new(0xb8,0x18)];
        FailIf(!_entities.EntityAdapters<TargetCartCrystalRoomEntity>().Select(c=>c.Node.Position).SequenceEqual(sourcePositions),
            "Target-cart configuration zero differs from its independent source positions.");
        StepGameplayUpdates(20,Vector2.Up,["move_up"],["move_up"]);
        var arrivingCart=_entities.Entities<MinecartRoomEntity>().SingleOrDefault();
        // targetCartCrystal.s configuration0, subids $05-$0b. Check the
        // actual mounted scroll before gameplay can repair a zero-position spawn.
        Vector2[] secondRoomPositions=[new(0x38,0x58),new(0x98,0x28),new(0xd8,0x28),
            new(0xd8,0x58),new(0xd8,0x98),new(0x90,0x98),new(0x58,0x98)];
        int scrollChecks=0, returnScrollChecks=0;
        for(int i=0;i<2600&&!_dialogue.IsOpen;i++)
        {
            bool wasScrolling = _transitions.ScrollActive;
            StepGameplayUpdates(1,Vector2.Zero);
            arrivingCart ??= _entities.Entities<MinecartRoomEntity>().SingleOrDefault();
            ValidateOnlyArrivingTargetCart(arrivingCart);
            if(!wasScrolling || !_transitions.ScrollActive) continue;
            var crystals=_entities.EntityAdapters<TargetCartCrystalRoomEntity>().ToArray();
            if(_rooms.CurrentRoom.Id==0xd8)
            {
                // INTERAC $66:$09 creates these after the ENEMY pass.
                if (returnScrollChecks == 0)
                    FailIf(crystals.Length != 5 || crystals.Any(c => !c.UpdatesDuringDialogue),
                        "Returning crystals must wait for the next ENEMY pass.");
                else FailIf(crystals.Length!=5||crystals.Any(c=>!c.Node.Visible||c.Node.Position!=sourcePositions[c.SubId]),
                    "Goron $66:$09 must restore the five unhit ENEMY $63 crystals during the return-scroll initialization.");
                returnScrollChecks++;
                continue;
            }
            if(_rooms.CurrentRoom.Id!=0xd9) continue;
            FailIf(crystals.Length!=7||crystals.Any(c=>!c.Node.Visible||
                c.Node.Position!=secondRoomPositions[c.SubId-5]),
                "ENEMY $63 in $5:d9 must load configuration positions during scroll preload and remain frozen throughout scrolling.");
            scrollChecks++;
        }
        FailIf(scrollChecks<2,"Target-cart regression did not observe the $5:d8 -> $5:d9 scroll.");
        FailIf(returnScrollChecks<2,"Target-cart regression did not observe the $5:d9 -> $5:d8 return scroll.");
        // the source route crosses $5:d9 and returns before the right-hand script scores it.
        FailIf(!_dialogue.IsOpen||_rooms.ActiveGroup!=5||_rooms.CurrentRoom.Id!=0xd8,
            $"Target-cart ride did not return to its scoring attendant: {_rooms.ActiveGroup}:{_rooms.CurrentRoom.Id:x2}, Link {_player.Position}.");
        FailIf(_runtimeState.ReadWramByte(0xccd5)!=1||_runtimeState.ReadWramByte(0xcfd5)!=1,
            "Target-cart attendant did not publish $ccd5=1 while Troy retained beganGameWithTroy $cfd5 across the ride.");
        left=cave.Actors.Single(h=>h.Actor.Record.Id==AgesInteractionId.Goron&&h.Actor.Record.Var03==0);
        for(int i=0;i<600&&!_dialogue.ChoiceActive;i++) AdvanceGoronDialogue(1);
        FailIf(_inventory.EquippedB!=b||_inventory.EquippedA!=a||_inventory.ScentSeeds!=seeds||_saveData.HasRoomFlag(5,0xd8,0x80)||
            _inventory.HasTreasure(TreasureId.RockBrisket)||!_dialogue.ChoiceActive,
            "Target-cart zero-hit result did not restore inventory, clear play state, and withhold Rock Brisket.");
        // scripts.s: B@selectedYes leaves input disabled and signals A; A's
        // enableallobjects must release that lock when the next game starts.
        FailIf(!_player.CutsceneControlled,"Target-cart retry prompt released input before a choice.");
        _dialogue.SubmitChoiceForValidation(0);
        ValidateTargetCartPrizeDisplay(left,batched:true);
        for(int i=0;i<1300&&!_saveData.HasRoomFlag(5,0xd8,0x80);i++) AdvanceGoronDialogue(1);
        StepGameplayUpdates(2,Vector2.Zero);
        FailIf(_player.CutsceneControlled||cave.BlocksGameplay||_inventory.Rupees!=80||
            _player.Position!=new Vector2(0x38,0x88),
            "Target-cart immediate retry retained the scoring attendant's input lock at $5:d8 platform ($38,$88).");
        var scent=SeedSatchelDatabase.For(AgesGameContent.AssetRoot).Scent;
        var shooter=SeedShooterRecord.Load(AgesGameContent.AssetRoot);
        var fired=new System.Collections.Generic.HashSet<int>();
        void ShootCrystals()
        {
            if(IsTransitioning) return;
            foreach(var crystal in _entities.EntityAdapters<TargetCartCrystalRoomEntity>().ToArray())
                if(crystal.Node.Position!=Vector2.Zero&&_entities.DynamicItemSlotAvailable&&fired.Add(crystal.SubId))
                    _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(
                        crystal.Node.Position+Vector2.Down*8-shooter.Offsets[0],Vector2I.Up,scent,4,SeedLaunchKind.Shooter));
        }
        ShootCrystals(); StepGameplayUpdates(8,Vector2.Zero);
        FailIf(_entities.RuntimeState.ReadWramByte(0xcfde)!=5||_entities.RuntimeState.ReadWramByte(0xcfdd)!=0x1f,
            "Scent projectiles did not destroy the first five crystals and publish their re-entry mask.");
        StepGameplayUpdates(20,Vector2.Up,["move_up"],["move_up"],batched:true);
        arrivingCart=_entities.Entities<MinecartRoomEntity>().SingleOrDefault();
        for(int i=0;i<2600&&!_dialogue.IsOpen;i++)
        {
            ShootCrystals(); StepGameplayUpdates(1,Vector2.Zero);
            arrivingCart ??= _entities.Entities<MinecartRoomEntity>().SingleOrDefault();
            ValidateOnlyArrivingTargetCart(arrivingCart);
        }
        FailIf(_entities.RuntimeState.ReadWramByte(0xcfde)!=12||fired.Count!=12,
            $"Target-cart return lost a crystal hit or respawned a destroyed first-room target: hits {_entities.RuntimeState.ReadWramByte(0xcfde)}, fired {fired.Count}, room {_rooms.CurrentRoom.Id:x2}, remaining {string.Join(',',_entities.EntityAdapters<TargetCartCrystalRoomEntity>().Select(c=>c.SubId))}.");
        AdvanceGoronDialogue(650,1);
        FailIf(!_inventory.HasTreasure(TreasureId.RockBrisket)||_inventory.EquippedB!=b||_inventory.EquippedA!=a||
            _inventory.ScentSeeds!=seeds||_saveData.HasRoomFlag(5,0xd8,0x80),
            "Twelve target hits did not award Rock Brisket and restore the pre-game inventory.");
        troy=cave.Actors.Single(h=>h.Actor.Record.Id==AgesInteractionId.Troy);
        ApproachGoronFromFloor(troy); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int i=0;i<250&&!_saveData.HasGlobalFlag(GlobalFlag.DoneTroySecret);i++) AdvanceGoronDialogue(1);
        FailIf(!_saveData.HasGlobalFlag(GlobalFlag.DoneTroySecret)||
            !_inventory.HasTreasure(TreasureId.Bombchus)||_runtimeState.ReadWramByte(0xccd5)!=0,
            "Troy did not consume the completed twelve-target run and grant BOMBCHUS $0d:$02.");
        AdvanceGoronDialogue(40);
        ApproachGoronFromFloor(troy); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int i=0;i<90&&!_dialogue.IsOpen;i++) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(!_dialogue.IsOpen||!_dialogue.CurrentMessage.Contains("secret")||secretRequests!=1,
            "Completed Troy secret did not display the return secret on repeat interaction.");
        _dialogue.Close(); AdvanceGoronDialogue(3);
        // the Bombchu grant equips slot A; the later cancellation restores
        // the equipment present when that later game started.
        a=_inventory.EquippedA;
        right=cave.Actors.Single(h=>h.Actor.Record.Id==AgesInteractionId.Goron&&h.Actor.Record.Var03==1); TalkGoronFromFloor(right);
        left=cave.Actors.Single(h=>h.Actor.Record.Id==AgesInteractionId.Goron&&h.Actor.Record.Var03==0);
        ApproachGoronFromFloor(left); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int i=0;i<1300&&!_saveData.HasRoomFlag(5,0xd8,0x80);i++) AdvanceGoronDialogue(1);
        FailIf(!_saveData.HasRoomFlag(5,0xd8,0x80),"Cancellation fixture never started target carts.");
        LoadValidationRoom(2,0xed);
        FailIf(_saveData.HasRoomFlag(5,0xd8,0x80)||_inventory.ScentSeeds!=seeds||
            _inventory.EquippedA!=a||_inventory.EquippedB!=b,
            $"Cancelling outside the target-cart course leaked its temporary inventory or active flag: flag={_saveData.HasRoomFlag(5,0xd8,0x80)}, seeds={_inventory.ScentSeeds:x2}/{seeds:x2}, A={_inventory.EquippedA:x2}/{a:x2}, B={_inventory.EquippedB:x2}/{b:x2}.");
        ValidateTargetCartCrystalPreload();
    }
    [Godot.IgnoreMember]
    private void ValidateOnlyArrivingTargetCart(MinecartRoomEntity? arrivingCart)
    {
        if(arrivingCart?.Riding != true) return;
        // minecart.s creates the stationary INTERAC $16 only at
        // @minecartStopped; BeginRide already removed its static record.
        var carts=_entities.Entities<MinecartRoomEntity>()
            .Concat(_entities.OutgoingEntities<MinecartRoomEntity>()).ToArray();
        FailIf(carts.Length!=1||!ReferenceEquals(carts[0],arrivingCart),
            $"Target-cart arrival spawned a duplicate before dismount at $5:{_rooms.CurrentRoom.Id:x2}: carts={carts.Length}, positions={string.Join(';',carts.Select(c=>c.Position))}.");
        FailIf(MinecartRuntimeState.StationaryInRoom(_runtimeState,0xd8).Any(),
            "$5:d8 retained a stationary cart in wStaticObjects while Link was riding.");
    }
    private void ValidateTargetCartPrizeDisplay(GoronCaveScriptHost host,bool batched)
    {
        // scripts.s $66:$09 A: TX_24ac, wait 30, spawnPrize, wait 90,
        // fadeout, then goron_deleteTreasure. The first game and immediate
        // retry must both publish ROCK_BRISKET_01 at (yh,xh)=($78,$78).
        GroundTreasurePickup[] Prizes()=>_entities.Entities<GroundTreasurePickup>().Where(n=>
            !n.Finished&&n.Record.Source=="scriptHelper.s:goron_targetCarts_spawnPrize").ToArray();
        for(int i=0;i<400&&!(_dialogue.IsOpen&&_dialogue.CurrentMessage.Contains("time is...this!",System.StringComparison.Ordinal));i++)
            AdvanceGoronDialogue(1);
        FailIf(!_dialogue.IsOpen||!_dialogue.CurrentMessage.Contains("time is...this!",System.StringComparison.Ordinal)||Prizes().Length!=0,
            "$5:d8 target carts did not reach TX_24ac before displaying its prize.");
        _dialogue.Close(); StepGameplayUpdates(1,Vector2.Zero);
        FailIf(host.Counter!=30,"$5:d8 TX_24ac did not initialize its source wait 30.");
        StepGameplayUpdates(29,Vector2.Zero,batched:batched);
        FailIf(host.Counter!=1||Prizes().Length!=0,"$5:d8 displayed the target-cart prize before wait 30 expired.");
        int expectedSlot=_entities.InteractionSlots.FindFree();
        StepGameplayUpdates(1,Vector2.Zero);
        var prizes=Prizes();
        FailIf(prizes.Length!=1,"$5:d8 did not spawn exactly one INTERAC_TREASURE $60 display prize.");
        var prize=prizes.Single();
        // Source display is a real treasure with flags $10: graphic $4e,
        // spawn mode 1, grab mode 0, and a delayed puff child.
        var visual=host.Context.Treasures.GetObjectVisual(0x4e);
        // Postgame Troy retains D240, so the later prize slot can initialize
        // in its spawn update. The ordinary route reuses the earlier free slot.
        bool visited=expectedSlot>host.Slot;
        FailIf(prize.Record.Sprite!=visual.Sprite||prize.Record.TileBase!=visual.TileBase||
            prize.Record.Palette!=visual.Palette||prize.Record.Animation!=visual.Animation||
            prize.Record.SpawnMode!=TreasureSpawnMode.Puff||prize.Record.SpawnDelayFrames!=30||
            prize.State!=(visited?PickupState.Spawning:PickupState.Initializing)||prize.Visible,
            $"$5:d8 prize must honor allocation order and source graphics; slot={expectedSlot}, host={host.Slot}, state={prize.State}.");
        const int address=0xd240; // isolated native equivalent, with later free puff slots.
        FailIf(_entities.InteractionSlot(prize)!=expectedSlot,"Source target-cart prize must allocate the first free native interaction slot.");
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,
            OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector),(int)_player.Position.X,(int)_player.Position.Y);
        native.InitializeLinkGameplay();
        native[address]=1; native[address+1]=0x60; native[address+2]=0x5e; native[address+3]=1;
        native[address+0x0b]=native[address+0x0d]=0x78;
        if(visited) native.AdvanceInteractions(_entities.FrameCounter);
        bool sawPuff=false, becameVisible=false;
        void CheckDisplay()
        {
            native.AdvanceInteractions(_entities.FrameCounter);
            bool originalPuff=Enumerable.Range(2,14).Any(slot=>native[0xd040+slot*256]!=0&&native[0xd041+slot*256]==5);
            bool clonePuff=_entities.Entities<StationaryDebrisEffect>().Any(puff=>
                !puff.Finished&&puff.InteractionId==InteractionId.Puff&&puff.Position==new Vector2(0x78,0x78));
            sawPuff|=clonePuff; becameVisible|=prize.Visible;
            FailIf(prize.Finished||(int)prize.State!=native[address+4]||
                prize.SpawnSubstate!=native[address+5]||
                (prize.State==PickupState.Spawning&&prize.SpawnCounter!=native[address+6])||
                prize.Visible!=((native[address+0x1a]&0x80)!=0)||clonePuff!=originalPuff||
                prize.Position!=new Vector2(0x78,0x78)||prize.ZFixed!=0||prize.ZIndex!=9||
                !GroundTreasureHasPixels(prize)||_entities.RuntimeState.ReadWramByte(0xcfd6)!=0||_inventory.HasTreasure(TreasureId.RockBrisket),
                "$5:d8 prize state/puff/visibility/position or uncollected inventory differs from the original.");
        }
        FailIf(host.Counter!=90,"$5:d8 target-cart prize did not initialize its source wait 90.");
        StepGameplayUpdates(89,Vector2.Zero,batched:batched,afterUpdate:CheckDisplay);
        FailIf(host.Counter!=1||!sawPuff||!becameVisible,"$5:d8 target-cart wait or native puff reveal did not complete.");
        StepGameplayUpdates(1,Vector2.Zero,afterUpdate:CheckDisplay);
        FailIf(!_roomEvents.Get<GoronCaveEvent>().PaletteBusy,"$5:d8 prize wait 90 did not start fadeout on its zero update.");
        for(int i=0;i<100&&!prize.Finished;i++) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(!prize.Finished||Prizes().Length!=0||_inventory.HasTreasure(TreasureId.RockBrisket),
            "$5:d8 goron_deleteTreasure did not retire the actual display prize before configuring the ride.");

    }
    [Godot.IgnoreMember]
    private void ValidateTargetCartCrystalPreload()
    {
        // independent targetCartCrystal.s configuration1/2 and behaviourTable.
        Vector2[][] positions=[
            [new(0x48,0x18),new(0x68,0x58),new(0x88,0x18),new(0xd8,0x18),new(0xd8,0x58),new(0xd8,0x98),new(0x78,0x98)],
            [new(0x68,0x28),new(0x68,0x58),new(0xb8,0x18),new(0xd8,0x40),new(0xd8,0x80),new(0x90,0x98),new(0x50,0x98)]];
        int[][] behaviour=[[0,0,0,0,1,0,2],[0,0,2,1,1,2,2]];
        foreach(bool batched in new[]{false,true})
        for(int configuration=1;configuration<=2;configuration++)
        {
            LoadValidationRoom(5,0xd9);
            _entities.RuntimeState.SetWramByte(0xcfd4,(byte)configuration);
            var room=_rooms.CurrentRoom;
            _entities.BeginScreenTransition(5,room,Vector2.Up*room.Height);
            _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
            FailIf(_entities.TrySpawnDebugEnemy(AgesEnemyId.TargetCartCrystal,0,new Vector2(8,8),out _),
                "Debug spawning must remain disabled during scrolling even though native state-zero spawns are eligible.");
            var native = new BraceletRom(room, _player.PrecisePosition, ObjectDirection.Up, 0xff, game: OracleGame.Ages);
            native.LoadSave(_saveData);
            native[0xcc05] = 2;
            native.GeneratePlacementBuffer();
            native.ParseObjectAddress(0x758e); // group5Mapd9ObjectData
            // This existing fixture scrolls from the same declared crystal
            // room. The original marks its seven old slots outgoing before
            // allocating the incoming seven, so neither pool starts empty.
            SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(0x49d7, bank: 1);
            // parseObjectData clears wNumEnemies and the $cec0-$cedf
            // placement scratch before calling parseGivenObjectData.
            native[0xcdd1] = native[0xcfc0] = 0;
            for (int at = 0xcec0; at < 0xcee0; at++) native[at] = 0;
            native.GeneratePlacementBuffer();
            native[0xcc05] = 2;
            native.ParseObjectAddress(0x758e);
            var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"];
            var crystals=_entities.EntityAdapters<TargetCartCrystalRoomEntity>().ToArray();
            foreach (var crystal in crystals)
            {
                int index = _entities.EnemySlots.IndexOf(crystal);
                int address = 0xd080 + index * 256;
                FailIf(!physical[index].fields.TryGetValue("enabled", out var enabled) ||
                    Convert.ToInt32(enabled) != native[address] || native[address + 1] != 0x63 || native[address + 2] != crystal.SubId,
                    $"Target crystal {crystal.SubId:x2} slot {index}: enabled {enabled}/{native[address]}, native identity {native[address + 1]:x2}:{native[address + 2]:x2}.");
            }
            FailIf(crystals.Length!=7,"Room $5:d9 did not preload seven ENEMY $63 crystals.");
            void CheckPositions(int updates)
            {
                foreach(var crystal in crystals)
                {
                    int index=crystal.SubId-5;
                    Vector2 direction=behaviour[configuration-1][index] switch
                    { 1=>Vector2.Up,2=>Vector2.Left,_=>Vector2.Zero };
                    // SPEED_80: 31 half-pixel steps, reversal on update $20.
                    float distance=updates==32?15:updates*0.5f;
                    Vector2 expected=positions[configuration-1][index]+direction*distance;
                    FailIf(!crystal.Node.Visible||crystal.Node.Position!=expected,
                        $"ENEMY $63:${crystal.SubId:x2} configuration {configuration}, update {updates}, batched={batched}: expected {expected}, got {crystal.Node.Position}.");
                }
            }
            CheckPositions(0);
            if(batched) _entities.AdvanceEntityFrames(40.0/60,_player);
            else for(int i=0;i<40;i++) _entities.AdvanceEntityFrames(1.0/60,_player);
            CheckPositions(0);
            FailIf(crystals.Any(c=>((NpcCharacter)c.Node).TransitionDrawOffset!=Vector2.Up*room.Height),
                "ENEMY $63 preload lost its room-relative transition draw offset.");
            _entities.FinishScreenTransition();
            CheckPositions(0);
            FailIf(crystals.Any(c=>((NpcCharacter)c.Node).TransitionDrawOffset!=Vector2.Zero),
                "ENEMY $63 retained a draw offset after scrolling.");
            if(batched) _entities.AdvanceEntityFrames(31.0/60,_player);
            else for(int i=0;i<31;i++) _entities.AdvanceEntityFrames(1.0/60,_player);
            CheckPositions(31);
            _entities.AdvanceEntityFrames(1.0/60,_player);
            CheckPositions(32);
        }
    }
    [Godot.IgnoreMember]
    private void ValidateGoronTunnel()
    {
        _inventory.GiveTreasure(TreasureId.Essence,4);
        LoadValidationRoom(0,0x0a);
        var maku=_roomEvents.Get<RemoteMakuFifthEssenceEvent>();
        FailIf(maku.HasState || !_entities.EntityAdapters<RemoteMakuPlacedInteraction>().Single().NativeInitializationPending,
            "Fifth Essence must allocate the pending remote Maku controller in $0:0a.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(!maku.HasState,"Fifth Essence did not activate remote Maku on its first eligible native visit.");
        for(int i=0;i<1000&&!_roomEvents.Get<GoronCaveEvent>().HasState;i++) AdvanceGoronDialogue(1);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        FailIf(!cave.HasState||_runtimeState.ReadField("wDisabledObjects")!=0x81||
            _runtimeState.ReadField("wMenuDisabled")!=0x80||maku.BlocksGameplay,
            "Remote Maku did not hand input directly to tunnel Goron $66:$03.");
        var goron=cave.Actors.Single();
        FailIf(goron.Actor.Position!=new Vector2(0xa8,0x58),"Tunnel Goron did not begin at source YX $58,$a8.");
        AdvanceGoronDialogue(350);
        FailIf(goron.Actor.Active||_player.CutsceneControlled||!_saveData.HasRoomFlag(0,0x0a,0x40),
            "Tunnel announcement did not delete its actor, release Link, and preserve the remote-Maku room flag.");
        LoadValidationRoom(0,0x0a); StepGameplayUpdates(4,Vector2.Zero);
        FailIf(maku.HasState||cave.HasState,"Fifth-Essence tunnel cutscene repeated on re-entry.");
    }
}
