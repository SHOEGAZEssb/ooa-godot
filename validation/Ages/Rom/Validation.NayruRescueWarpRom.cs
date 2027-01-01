
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNayruRescueWarpRom()
    {
        foreach(bool linked in new[]{false,true})
        foreach(bool batch in new[]{false,true})
        {
            ReinitializeGameplayForValidation();_saveData.SetLinkedGame(linked);_saveData.SetMakuTreeState(9);
            LoadValidationRoom(5,0xce);_inventory.EquipA(0);_inventory.EquipB(0);_entities.Clear();
            _player.WarpTo(Vector2.Zero,recordSafe:false);
            var owner=_roomEvents.Get<NayruRescueWarpEvent>();owner.Begin();
            var random=_random.CaptureState();
            var rom=new SomariaRom(_saveData,random,_currentRoom,0,0,0)
                {CompanionDispatchEnabled=true,HostileEnemiesEnabled=true,HostilePartsEnabled=true};
            rom.InitializeLinkGameplay();rom[0xcc01]=(byte)(linked?1:0);rom[0xc2ef]=0x0c;rom[0xcc03]=0;
            var camera=rom.CreateMenuView();
            int update=0,generation=0,hold=0,texts=0,nativePressed=0,nativeHeld=0,nativeAngle=0xff;
            var actualTexts=new List<int>();
            // mainScripts.nayruScript02, ralphSubid04Script, makuTree_subid03Script,
            // scriptHelp.cloakedTwinrova/twinrova, and treasureObjectData $27:$00.
            int[] expected=linked
                ? [0x2106,0x0953,0x2e0e,0x2107,0x2109,0x040b,0x2c02,0x2c03,0x2c04,0x2c05,0x2c06,0x2c07,0x2e10,0x2108,0x0957,0x0955,0x0956]
                : [0x2106,0x0953,0x2e0e,0x2107,0x2109,0x040b,0x2c00,0x2c01,0x2e0f,0x2108,0x0954,0x0955,0x0956];
            void Compare()
            {
                rom.AdvanceWarpPalette();
                // The main-thread clock increments before runGameLogic,
                // not when the object dispatcher executes. The linked
                // stateC turn gate reads this same visit's frame byte.
                int frame = _entities.FrameCounter;
                rom[0xcc00]=(byte)frame;
                // CUTSCENE_0c calls updateAllObjects directly, unlike the
                // ordinary cutscene01 post-object collision path. Running
                // that extra dispatcher corrupts hActiveObjectType before
                // the following cutscene's objectGetRelativeAngle call.
                rom.PostObjectCollisionsEnabled=rom[0xc2ef]!=0x0c;
                if(rom[0xc2ef]==0x0c)rom.AdvanceNayruRescueWarp();
                ++update;
                rom.UpdateGameplay(nativePressed,nativeHeld,nativeAngle,frame);nativePressed=0;
                // The focused object fixture omits bank1.func_4000, but
                // the retail cutscene's full object pass clamps retired Link.
                if (rom[0xd000] == 0) rom.AdvanceScreenBoundary();
                camera.UpdateScreenShake();
                FailIf(RandomDiffers(random, rom[0xff94], rom[0xff95], rom.RandomCalls),
                    $"Nayru rescue shared RNG differs update={update}: port={_random.CaptureState().Calls-random.Calls}, ROM={rom.RandomCalls}.");
                FailIf(_dialogue.IsOpen!=(rom[0xcba0]!=0),$"Nayru rescue textbox timing differs update={update}: port={_dialogue.IsOpen}, ROM={rom[0xcba0]}.");
                FailIf(owner.State!=rom[0xcc03] || _rooms.ActiveGroup!=rom[0xcc2d] || _rooms.CurrentRoom.Id!=rom[0xcc30] ||
                    _entities.RuntimeState.ReadWramByte(0xcfd0)!=rom[0xcfd0],
                    $"Nayru rescue warp update={update},linked={linked}: state {owner.State}/{rom[0xcc03]}, room {_rooms.ActiveGroup:x}:{_rooms.CurrentRoom.Id:x2}/{rom[0xcc2d]:x}:{rom[0xcc30]:x2}, signal {_entities.RuntimeState.ReadWramByte(0xcfd0)}/{rom[0xcfd0]}.");
                bool nativeLinkAllocated = rom[0xd000] != 0;
                if (nativeLinkAllocated)
                    FailIf(unchecked((byte)(int)_player.InvincibilityFrames) != rom[0xd02b],
                        $"Nayru rescue Link protection differs update={update}: port={_player.InvincibilityFrames}, ROM={rom[0xd02b]:x2}.");
                FailIf(_player.NativeObjectSlotAllocated != nativeLinkAllocated ||
                    (!nativeLinkAllocated && (_player.Visible ||
                    _player.PrecisePosition != new Vector2(rom.Word(0xd00c)/256f,rom.Word(0xd00a)/256f))),
                    $"Nayru rescue Link allocation/boundary clamp differs update={update}, state={owner.State}.");
                // The actual cutscene clears bank 1 and allocates D0 twice,
                // then its real Maku script requests and holds state08.
                // Compare the physical registers from source execution,
                // not an isolated force-state command with synthetic motion.
                if (nativeLinkAllocated && rom[0xd004] is 0 or 8)
                {
                    var fields = TasObjectSlots.CaptureSlot(_gameplaySession!,_player,true, "special", 0).fields;
                    foreach (var (field,offset) in new (string,int)[] { ("state",4),("substate",5),("angle",9),("speed",0x10),("var33",0x33) })
                        FailIf(!fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=rom[0xd000+offset],
                            $"Nayru rescue actual Link allocation/held state08 {field} at {update}, owner {owner.State}, linked {linked}, " +
                            $"dir {OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector)}/{rom[0xd008]}, force {_runtimeState.ReadField("wLinkForceState")}/{rom[_runtimeState.FieldAddress("wLinkForceState")]}, " +
                            $"state {_player.NativeDispatchState}:{_player.NativeDispatchSubstate(_player.NativeDispatchState ?? -1)}/{rom[0xd004]}:{rom[0xd005]}, " +
                            $"target {_runtimeState.ReadWramByte(0xcfd6)},{_runtimeState.ReadWramByte(0xcfd5)}/{rom[0xcfd6]},{rom[0xcfd5]}, frame {frame}/{rom[0xcc00]}, active type {rom[0xffae]:x2}: {value}/{rom[0xd000+offset]:x2}.");
                }
                var slots=_entities.InteractionSlots;
                foreach(var actor in _entities.EntityAdapters<NayruRescueActorRoomEntity>())
                {
                    int address=0xd040+slots.RequireIndex(actor)*256;
                    FailIf(actor.NativeVisible != ((rom[address + 0x1a] & 0x80) != 0),
                        $"Nayru rescue actor ${actor.Id:x2}:${actor.SubId:x2} update {update}: visibility {actor.NativeVisible}/{rom[address+0x1a]:x2}.");
                    if (actor is { Id: 0x3c, SubId: 5 } or { Id: 0x3d, SubId: 3 } or { Id: 0x8d, SubId: 0 })
                    {
                        var resident = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", slots.RequireIndex(actor));
                        FailIf(!resident.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != rom[address],
                            $"Nayru rescue actor {actor.Id:x2}:{actor.SubId:x2} actual enable byte differs.");
                        if (actor is {Id:0x3d,SubId:3} or {Id:0x8d,SubId:0})
                        {
                            FailIf(!resident.fields.TryGetValue("visible_flags",out var flags) || Convert.ToInt32(flags)!=rom[address+0x1a],
                                $"Rescue actor {actor.Id:x2} actual visible flags {flags}/{rom[address+0x1a]}.");
                            if (actor.State != 0 && actor.NativeVisible)
                                FailIf(!resident.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=rom[address+0x1c],
                                    $"Rescue actor {actor.Id:x2} actual render palette {palette}/{rom[address+0x1c]}.");
                        }
                    }
                    if(actor.RescueMonkey)
                        FailIf(actor.NativeMonkeyIndex != rom[address+3] ||
                            actor.NativeMonkeyCounter1 != rom[address+6] || actor.NativeMonkeyCounter2 != rom[address+7] ||
                            actor.NativeMonkeyPalette is int palette && palette != rom[address+0x1c],
                            $"Native monkey index {actor.NativeMonkeyIndex}/{rom[address+3]} update {update}: counters {actor.NativeMonkeyCounter1}/{rom[address+6]}, {actor.NativeMonkeyCounter2}/{rom[address+7]}, palette {actor.NativeMonkeyPalette}/{rom[address+0x1c]}.");
                    FailIf(rom[address+1]!=actor.Id || rom[address+2]!=actor.SubId || rom[address+4]!=actor.State || rom[address+5]!=actor.Substate ||
                        actor.PrecisePosition!=new Vector2(rom.Word(address+12)/256f,rom.Word(address+10)/256f) || actor.ZFixed!=unchecked((short)rom.Word(address+14)),
                        $"Nayru rescue actor ${actor.Id:x2}:${actor.SubId:x2} update={update} slot${slots.RequireIndex(actor):x2}: port {actor.State}/{actor.Substate}/{actor.PrecisePosition}/{actor.ZFixed}; ROM ${rom[address+1]:x2}:${rom[address+2]:x2} {rom[address+4]}/{rom[address+5]}/{rom.Word(address+12)/256f},{rom.Word(address+10)/256f}/{unchecked((short)rom.Word(address+14))}.");
                }
                foreach (var lightning in _entities.EntityAdapters<LightningRoomEntity>())
                {
                    int slot = _entities.PartSlots.RequireIndex(lightning), address = 0xd0c0 + slot * 256;
                    var physical = TasObjectSlots.CaptureSlot(_gameplaySession!,_player,true, "part", slot);
                    foreach (var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("var03",3) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[address+offset],
                            $"Nayru rescue source lightning {field} differs update {update}.");
                }
                FailIf(_player.PrecisePosition!=new Vector2(rom.Word(0xd00c)/256f,rom.Word(0xd00a)/256f),$"Nayru rescue Link differs update={update}: {_player.PrecisePosition}/{rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}, terrain={_terrain.GetTerrainInfo(_player.Position).Type}, native tile/type/collisions=${rom[0xcc9a]:x2}/${rom[0xcc9c]:x2}/{rom[0xcc33]}, state={rom[0xd004]}/{rom[0xd005]}.");
                if(generation!=rom.TextGeneration)
                {
                    int expectedId=texts<expected.Length?expected[texts]:(texts-expected.Length)%2==0?0x0955:0x0956;
                    FailIf(rom.Word(0xcba2)!=expectedId,$"Nayru rescue text {texts}: ROM=${rom.Word(0xcba2):x4}, expected=${expectedId:x4}.");
                    if(expectedId!=0x040b)FailIf(_dialogue.SourceTextId!=expectedId-0x0400,$"Nayru rescue port source text differs at message {texts}.");
                    generation=rom.TextGeneration;actualTexts.Add(rom.Word(0xcba2));texts++;hold=3;
                }
                if(hold>0&&--hold==0) {_dialogue.Close();rom[0xcba0]=0;}
            }
            for(int limit=0;limit<4200&&owner.HasState;limit+=2)StepGameplayUpdates(2,Vector2.Zero,batched:batch,afterUpdate:Compare);
            FailIf(owner.HasState || !_saveData.HasGlobalFlag(0x11) || !_saveData.HasTreasure(TreasureId.TuneOfAges) || _saveData.MakuTreeState!=10 || texts!=(linked?17:13),
                $"Nayru rescue reward/handoff incomplete: state={owner.State},text={string.Join(',',actualTexts.Select(id=>id.ToString("x4")))}.");
            FailIf((rom[0xc6d2]&2)==0 || (rom[0xc69e]&0x80)==0 || rom[0xc6e8]!=10 ||
                _saveData.MakuMapTextPresent!=0x56 || _entities.RuntimeState.ReadWramByte(AgesWramAddress.wDisabledObjects)!=0 ||
                _entities.RuntimeState.ReadWramByte(AgesWramAddress.wMenuDisabled)!=0,
                "Nayru rescue must publish SavedNayru$11, TuneOfAges$27, Maku state10/map$56 and release controls.");
            nativeHeld=0x40;nativeAngle=0;
            StepGameplayUpdates(26,Vector2.Up,["move_up"],batched:batch,afterUpdate:Compare);
            nativeHeld=0;nativeAngle=0xff;
            var maku=_entities.EntityAdapters<NayruRescueActorRoomEntity>().Single(actor=>actor.Id==0x87);
            FailIf(!maku.Actor.CanTalkTo(_player),"Rescued Maku dialogue must be reachable from Link's arrival through the room's collision geometry.");
            for(int repeat=0;repeat<2;repeat++)
            {
                rom[0xd071+_entities.InteractionSlot(maku.Node)*256]=1;nativePressed=nativeHeld=1;
                StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"],afterUpdate:Compare);nativeHeld=0;
                StepGameplayUpdates(80,Vector2.Zero,batched:batch,afterUpdate:Compare);
            }
            FailIf(texts!=expected.Length+4 || _saveData.MakuTreeState!=10,
                "Maku must repeat its two-message source advice without repeating the rescue reward.");
        }
        ReinitializeGameplayForValidation();LoadValidationRoom(5,0xce);
        _roomEvents.Get<NayruRescueWarpEvent>().Begin();StepGameplayUpdates(10,Vector2.Zero);
        LoadValidationRoom(1,0x36);StepGameplayUpdates(2,Vector2.Zero);
        FailIf(_roomEvents.Get<NayruRescueWarpEvent>().HasState || _player.CutsceneControlled || !_player.Visible ||
            _entities.RuntimeState.ReadWramByte(AgesWramAddress.wDisabledObjects)!=0 || _saveData.HasGlobalFlag(0x11),
            "Cancelled Nayru rescue must release its player/fade ownership without publishing completion.");
    }
}
