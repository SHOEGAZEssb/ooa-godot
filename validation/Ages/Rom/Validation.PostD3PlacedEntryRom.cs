namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePostD3PlacedEntryRom()
    {
        foreach (bool essence in new[] { false, true })
        foreach (bool completed in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            byte obtained = _saveData.ReadWramByte(AgesWramAddress.wEssencesObtained);
            _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained,
                (byte)(essence ? obtained | 4 : obtained & ~4));
            _saveData.SetRoomFlag(0, 0xba, 0x40, completed);
            LoadValidationRoom(0, 0xba);
            var owner = _roomEvents.Get<PostD3RemoteMakuEvent>();
            var actor = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                .Single(candidate => candidate.Npc.Record is { Id: 0x6b, SubId: 6 });
            int slot = _entities.InteractionSlot(actor.Npc), at = 0xd040 + slot * 256;
            FailIf(slot != 2 || owner.HasState || !actor.NativeInitializationPending,
                "The unconditional post-D3 placement must reserve the original hidden $d240 slot.");
            var native = new BraceletRom(_currentRoom, _player.PrecisePosition, 0, 0xff);
            native.LoadSave(_saveData);
            native[0xcc2d] = 0; native[0xcc30] = 0xba;
            native.ParseObjectAddress(0x5db9); // group0MapbaObjectData: obj_Interaction $6b,$06
            void Compare()
            {
                foreach (int i in new[] { 0, 1, 2, 4, 5, 6, 9, 10, 11, 12, 13, 16, 26 })
                    FailIf(_runtimeState.ReadWramByte(at + i) != native[at + i],
                        $"Post-D3 essence={essence}, completed={completed}, slot byte {i:x2} differs.");
            }
            Compare();
            void Visit()
            {
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                native.AdvanceInteractions(_entities.FrameCounter);
                Compare();
                foreach (int address in new[] { 0xcc02, 0xcc8a })
                    FailIf(_runtimeState.ReadWramByte(address) != native[address],
                        $"Post-D3 native input mask {address:x4} differs.");
            }
            Visit();
            bool admitted = essence && !completed;
            FailIf(owner.HasState != admitted || actor.Finished == admitted,
                "Post-D3 state-zero must admit only the unbeaten third-essence route.");
            if (admitted)
            {
                for (int visit = 0; visit < 90; visit++) Visit();
                FailIf(owner.Stage != PostD3RemoteMakuStage.InitialFlash,
                    "Post-D3 source counter must arm the flash on its 90th state-one visit.");
            }
            owner.Cancel();
        }
    }
}
