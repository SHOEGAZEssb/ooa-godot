namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CompareLateMakuForcedPoseMotionRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        {
            ReinitializeGameplayForValidation();
            _saveData.SetMakuTreeState(0x0e);
            _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved);
            _saveData.SetRoomFlag(1,0x48,0x01);
            for (int essence = 0; essence < 8; essence++) _inventory.GiveTreasure(TreasureId.Essence,essence);
            LoadValidationRoom(0,0x38);
            _player.WarpTo(new(80,104)); _player.Face(Vector2I.Up);
            _player.ClearNativeItemParents(); _inventory.EquipA(0); _inventory.EquipB(0);
            var native = new BraceletRom(_currentRoom,_player.PrecisePosition,0,0xff);
            native.LoadSave(_saveData);
            native[0xcd00] = 1; native[0xcbca] = 0;
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(_rooms.AssetRoot).Root(0,0x38));
            // Actual destination state zero and the real source Maku
            // $87:$00 -> $06 entry, including its setLinkForceState08 and
            // disableinput script, rather than a synthetic pose request.
            _player.ClearNativeLinkRegistersForRoomLoad();
            _player.RequestNativeLinkInitialization();
            native[0xd004] = 0;
            int forceState = _runtimeState.FieldAddress("wLinkForceState"), disabled = _runtimeState.FieldAddress("wDisabledObjects");
            for (int visit = 0; visit < 40; visit++)
            {
                Application.StepLogicalUpdates(1, Vector2.Zero,batched:batched,afterUpdate:() =>
                    native.UpdateLinkItems(_entities.FrameCounter,0,interactions:true));
                var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["special"][0].fields;
                FailIf(_runtimeState.ReadWramByte(forceState) != native.ReadNativeByte(forceState) ||
                    _runtimeState.ReadWramByte(disabled) != native.ReadNativeByte(disabled),
                    $"Late Maku actual actor request/disableinput differs at visit {visit}.");
                foreach (var (name,offset) in new (string,int)[] { ("state",4),("substate",5),("angle",9),("speed",0x10),("var33",0x33),("visible_flags",0x1a),("collision_type",0x24) })
                    FailIf(!fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                        $"Late Maku actual actor visit {visit}: Link {name} differs: {value}/{native[0xd000+offset]:x2}.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateMakuTreeConversationSlotsRom()
    {
        CompareLateMakuForcedPoseMotionRom();
        foreach (bool batched in BothRomHostSchedules)
        foreach (int state in new[] { 2, 4, 7 })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetMakuTreeState(state);
            _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved);
            _saveData.SetRoomFlag(0, 0x38, OracleSaveData.RoomFlag80, false);
            LoadValidationRoom(0, 0x38);
            _player.WarpTo(new(80, 96));
            _player.Face(Vector2I.Up);
            var native = SharedNativeEnemyReference(_rooms, _player, EnemyId.MaskedMoblin);
            native[0xcd00] = 1;
            native[0xcbca] = 0;
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(_rooms.AssetRoot).Root(0, 0x38));
            foreach (var actor in _entities.EntityAdapters<IRoomEntity>().Where(a=>a is MakuLinkStatueRoomEntity or MakuPortalDecorationRoomEntity))
            {
                int slot = _entities.InteractionSlots.RequireIndex(actor), at = 0xd040+slot*256;
                var fields=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slot].fields;
                foreach(var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                    FailIf(!fields.TryGetValue(name,out var value)||Convert.ToInt32(value)!=native[at+offset],
                        $"Maku placed statue/portal helper {name} differs from actual room parser.");
            }
            for (int visit = 0; visit < 6; visit++)
            {
                Application.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                    native.AdvanceInteractions(_entities.FrameCounter));
                var tree = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                    .Single(actor => actor.Npc.Record.Id == AgesInteractionId.MakuTree);
                var flower = _entities.EntityAdapters<MakuFlowerRoomEntity>().Single();
                int treeSlot = 0xd040 + _entities.InteractionSlot(tree.Node) * 0x100;
                int flowerSlot = 0xd040 + _entities.InteractionSlot(flower.Node) * 0x100;
                string scenario = $"Maku state ${state:x2}, visit {visit + 1}, batch={batched}";
                Check(tree, treeSlot);
                Check(flower, flowerSlot);
                FailIf(tree.Npc.NativeState!.Word(0x56) != native.Word(treeSlot + 0x16) ||
                    flower.Npc.NativeState!.Word(0x58) != native.Word(flowerSlot + 0x18),
                    $"{scenario}: related-object slot pointers differ.");

                void Check(NativeNpcRoomEntity actor, int address)
                {
                    foreach (int offset in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0x0a, 0x0b, 0x0c, 0x0d, 0x3b })
                        FailIf(actor.ReadByte(0x40 + offset) != native[address + offset],
                            $"{scenario}: slot ${address:x4} offset ${offset:x2} clone {actor.ReadByte(0x40 + offset):x2} ROM {native[address + offset]:x2}.");
                    if (actor.Npc.Record.Id == AgesInteractionId.MakuTree && (native[address+0x1a] & 0x80) != 0)
                    {
                        var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][(address-0xd040)/256].fields;
                        FailIf(!fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette) != native[address+0x1c],
                            $"{scenario}: Maku tree actual palette {palette}/{native[address+0x1c]}.");
                    }
                    FailIf(actor.Npc.NativeDrawFlags != native[address + 0x1a] ||
                        actor.Npc.CurrentAnimationCounter != native[address + 0x20] ||
                        actor.Npc.CurrentAnimationParameter != native[address + 0x21],
                        $"{scenario}: slot ${address:x4} presentation/cursor {actor.Npc.NativeDrawFlags:x2}/{actor.Npc.CurrentAnimationCounter:x2}/{actor.Npc.CurrentAnimationParameter:x2} vs {native[address+0x1a]:x2}/{native[address+0x20]:x2}/{native[address+0x21]:x2}.");
                }
            }
        }
    }
}
