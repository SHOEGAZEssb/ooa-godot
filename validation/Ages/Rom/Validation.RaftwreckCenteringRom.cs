
namespace Oracles;

public sealed partial class ValidationRoot
{
    private NativeEventScriptNpcRoomEntity VisitRaftwreckControllerForValidation()
    {
        var actor = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
            .Single(candidate => candidate.Npc.Record.Id == AgesInteractionId.RaftwreckCutscene);
        actor.UpdateFrame(new(_player, _entities.FrameCounter, false, null), []);
        return actor;
    }

    [Godot.IgnoreMember]
    private void ValidateRaftwreckPlacedEntryRom()
    {
        foreach (bool completed in new[] { false, true })
        foreach (bool mounted in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            if (mounted) StageRidingRaftForValidation(new(80,118), ObjectDirection.Up);
            _saveData.SetRoomFlag(1, 0xa8, 0x40, completed);
            LoadValidationRoom(1, 0xa8);
            var owner = _roomEvents.Get<RaftwreckEvent>();
            var controller = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                .Single(actor => actor.Npc.Record.Id == AgesInteractionId.RaftwreckCutscene);
            int slot = _entities.InteractionSlot(controller.Npc), at = 0xd040 + slot * 256;
            FailIf(slot != 2 || owner.HasState || !controller.NativeInitializationPending || controller.Npc.Visible,
                "The original unconditional $9b placement must reserve hidden $d240 even with completion flag set.");
            var native = new BraceletRom(_currentRoom, _player.PrecisePosition, 0, 0xff);
            native.LoadSave(_saveData);
            native[0xcc2d] = 1; native[0xcc30] = 0xa8;
            native[0xcc2c] = mounted ? (byte)0xd1 : (byte)0xd0;
            native[0xd10d] = 80;
            native.ParseObjectAddress(0x6197); // group1Mapa8ObjectData: obj_Interaction $9b,$00
            foreach (int i in new[] { 0,1,2,4,5,6,9,10,11,12,13,16,26 })
                FailIf(_runtimeState.ReadWramByte(at+i) != native[at+i],
                    $"Raftwreck placement byte {i:x2}: runtime {_runtimeState.ReadWramByte(at+i):x2}/ROM {native[at+i]:x2}.");
            _runtimeState.SetWramByte(0xcd00, 8); native[0xcd00] = 8;
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native.AdvanceInteractions(_entities.FrameCounter);
            foreach (int i in new[] { 0,1,2,4,5,6,9,10,11,12,13,16,26 })
                FailIf(_runtimeState.ReadWramByte(at+i) != native[at+i],
                    $"Native state-zero byte {i:x2}, mounted={mounted}, completed={completed}: runtime {_runtimeState.ReadWramByte(at+i):x2}/ROM {native[at+i]:x2}.");
            foreach (int address in new[] { 0xcc4f,0xcc8a,0xcc02,0xcfd0 })
                FailIf(_runtimeState.ReadWramByte(address) != native[address],
                    $"Native state-zero global byte {address:x4} differs.");
            FailIf(owner.HasState == completed || _player.NativeState08Active,
                "State-zero must reject completed room or queue state08 without consuming it during scroll.");
            owner.Cancel();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateRaftwreckCenteringRom()
    {
        foreach(int x in new[]{0,64,80,96,208,255})
        foreach(bool mounted in new[]{false,true})
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();
            if(mounted)StageRidingRaftForValidation(new(x,118),3);
            LoadValidationRoom(1,0xa8);_inventory.SetScriptedEquippedItems(0,0);
            var owner=_roomEvents.Get<RaftwreckEvent>();var raft=_entities.Entities<RaftRoomEntity>().SingleOrDefault();
            if(raft is not null)((INativeSpecialObjectRoomEntity)raft).NativeSpecialObjectPosition = new Vector2(x+0.25f,118.5f);
            _player.WarpTo(new(x+0.75f,113.25f));VisitRaftwreckControllerForValidation();
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);_runtimeState.SetWramByte(0xcd00,0);
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,3,x,113);
            const int at=0xd240;int copy=mounted?0xd100:0xd000;
            native[0xcc2c]=(byte)(copy>>8);native.Word(copy+10,mounted?0x7680:0x7140);native.Word(copy+12,x*256+(mounted?0x40:0xc0));
            native[at]=1;native[at+1]=0x9b;native.AdvanceInteractions();native[0xcd00]=0;
            int updates=0,moves=0;bool observing=false;byte[] observed=new byte[4];
            void Observe()
            {
                if(!observing||_runtimeState.ReadWramByte(0xcec3)==0xa8)return;
                for(int i=0;i<4;i++)observed[i]=_runtimeState.ReadWramByte(0xcec0+i);
                observing=false;
            }
            void Seed(){observing=false;for(int i=0;i<4;i++){byte value=(byte)(0xa5+i);native[0xcec0+i]=value;_runtimeState.SetWramByte(0xcec0+i,value);}observing=true;}
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                int previous=native.Word(at+12);native.AdvanceInteractions(_entities.FrameCounter);updates++;
                bool moved=previous!=native.Word(at+12);if(moved)moves++;
                Vector2 copied=mounted?raft!.PrecisePosition:_player.PrecisePosition;
                FailIf(owner.PrecisePosition!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                    native[at+5]<2&&owner.CenterCounter!=native[at+6]||
                    SomariaPrivate<bool>(owner,"_initializing")!=(native[at+5]==0)||
                    copied!=new Vector2(native.Word(copy+12)/256f,native.Word(copy+10)/256f)||
                    moved&&(observing||Enumerable.Range(0,4).Any(i=>observed[i]!=native[0xcec0+i]))||!moved&&!observing,
                    $"Raftwreck x${x:x2}/mounted{mounted} update{updates}: native centering/readiness/high-copy/counter/publication differs (center={owner.CenterCounter}/{native[at+6]}, substate={native[at+5]}, position={owner.PrecisePosition}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, copy={copied}/{native.Word(copy+12)/256f},{native.Word(copy+10)/256f}, publication={!observing}).");
                Seed();
            });
            _runtimeState.Changed+=Observe;
            try
            {
            if(x is 0 or 208 or 255)
            {
                // explicit substate1 boundary for wrapped-byte probes. Run
                // the original readiness initializer, then omit the unrelated
                // post-object boundary clamp before comparing actual updates.
                _runtimeState.SetWramByte(0xcd00,1);native[0xcd00]=1;
                VisitRaftwreckControllerForValidation();
                native.AdvanceInteractions();
            }
            else
            {
                Seed();Step(2); // ready-clear substate0 still copies high bytes.
                _runtimeState.SetWramByte(0xcd00,1);native[0xcd00]=1;Step(1);
            }
            _runtimeState.SetWramByte(0xcd00,0);native[0xcd00]=0;
            Seed();
            int expected=((Math.Abs(x-0x50))*2)&255;
            if(expected>0)
            {
                Step(1);
                _dialogue.ShowMessage("Ordinary raftwreck hold.",_player.Position.Y);native[0xcba0]=1;Step(2);_dialogue.Close();native[0xcba0]=0;
                _runtimeState.SetWramByte(0xcc8a,3);native[0xcc8a]=3;Step(2);_runtimeState.SetWramByte(0xcc8a,1);native[0xcc8a]=1;
                if(x is not (0 or 208 or 255))
                {
                    _runtimeState.SetWramByte(0xcd00,8);native[0xcd00]=8;Step(2);_runtimeState.SetWramByte(0xcd00,0);native[0xcd00]=0;
                }
                Step(expected-1);
            }
            FailIf(moves!=expected||owner.CenterCounter!=0||native[at+5]!=1,
                "Raftwreck counter1 is a byte, and its final centering move occurs on decrement to zero.");
            Step(1); // install script only; no wait command yet.
            FailIf(SomariaPrivate<CutsceneCommandRunner>(owner,"_runner").Counter!=0||native[at+6]!=0||native[at+5]!=2,
                "Raftwreck must install its script without executing the initial wait8 on this update.");
            Step(1);
            FailIf(SomariaPrivate<CutsceneCommandRunner>(owner,"_runner").Counter!=8||native[at+6]!=8,
                "Raftwreck's original wait8 starts on the update after script installation.");
            }
            finally{_runtimeState.Changed-=Observe;}
            owner.Cancel();
            _runtimeState.SetWramByte(0xcc8a,0); // release the fixture's later explicit mask write.
            if(raft is not null)
            {
                // cancellation retains the live ride; explicitly dismantle
                // the validation vehicle before clearing its entity owner.
                _player.EndRaftRide(_player.PrecisePosition,raft.Direction);
                CompanionRuntimeState.Clear(_runtimeState,0x13);
            }
            _entities.Clear();StepGameplayUpdates(2,Vector2.Zero,batched:batched);
            FailIf(owner.HasState||_player.CutsceneControlled||_saveData.HasRoomFlag(1,0xa8,0x40),
                "Cancelling centering must release ownership without marking the wreck complete.");
        }
    }
}
