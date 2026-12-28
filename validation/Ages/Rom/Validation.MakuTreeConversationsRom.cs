namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateMakuTreeConversationSlotsRom()
    {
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
                    FailIf(actor.Npc.NativeDrawFlags != native[address + 0x1a] ||
                        actor.Npc.CurrentAnimationCounter != native[address + 0x20] ||
                        actor.Npc.CurrentAnimationParameter != native[address + 0x21],
                        $"{scenario}: slot ${address:x4} presentation/cursor {actor.Npc.NativeDrawFlags:x2}/{actor.Npc.CurrentAnimationCounter:x2}/{actor.Npc.CurrentAnimationParameter:x2} vs {native[address+0x1a]:x2}/{native[address+0x20]:x2}/{native[address+0x21]:x2}.");
                }
            }
        }
    }
}
