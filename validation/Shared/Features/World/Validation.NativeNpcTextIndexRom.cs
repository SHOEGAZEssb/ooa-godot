namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNativeNpcTextIndexRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Seasons) CheckSeasonsTextIndexCallers(root, batched);

                // isolated interactionSetHighTextIndex fixture. Ages uses a separate NPC adapter.
                const int slot = 15, page = 0xdf, address = page << 8, useTextId = 0x70, low = 0x72, high = 0x73;
                var rom = new LinkCollisionRom(bankedStack: true, game: game);
                var npc = new NpcCharacter();
                try
                {
                    var actor = new NativeNpcRoomEntity(npc, root._entities.RuntimeState, root._scene.Player, _ => "", _ => "");
                    actor.BindNativeInteractionSlot(slot);
                    actor.WriteByte(low, rom[address + low] = 0x56);
                    foreach (int index in new[] { 0x1f, 0x80, 0x00 })
                    {
                        rom.Call(game == OracleGame.Ages ? 0x253b : 0x24f5, bank: 0, objectPage: page, accumulator: index);
                        actor.SetHighTextIndex(index);
                        foreach (int offset in new[] { useTextId, low, high })
                            FailIf(actor.ReadByte(offset) != rom[address + offset],
                                $"{game} text page ${index:x2} byte ${offset:x2} port ${actor.ReadByte(offset):x2} ROM ${rom[address + offset]:x2}.");
                    }
                }
                finally { npc.Free(); }
            });
    }

    private static void CheckSeasonsTextIndexCallers(FrontendValidationRoot root, bool batched)
    {
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        // stage each placement in isolation in the ROM and visit the real room in the port.
        Check(1, 0x72, 0x40, 9, 0x38, 0x28);
        Check(3, 0xa6, 0x46, 0, 0x28, 0x48);
        Check(3, 0xb4, SeasonsInteractionId.BlainoScript, 0, 0x50, 0x40);
        Check(5, 0xf2, SeasonsInteractionId.SeasonSpiritsScripts, 0x31, 0x70, 0x30);

        void Check(byte group, byte room, int id, int subId, int x, int y)
        {
            var rom = new DialogueRom(s.Save);
            rom[0xcc49] = group;
            rom[0xcc4c] = room;
            rom.AddNpc(1, id, subId, x, y);
            EnterSeasonsNpcRoom(s, group, room);
            var actor = s.Entities.EntityAdapters<NativeNpcRoomEntity>().Single(a => a.Npc.Record.Id == id);
            for (int visit = 1; visit <= 2; visit++)
            {
                rom.InitializeNpcInteractions();
                app.Step(1, Vector2.Zero, batched: batched);
                // The text-page check is on the state-zero object handler,
                // not on the room-loader/graphics admission visit preceding it.
                if (visit == 1)
                {
                    for (int wait = 0; actor.NativeInitializationPending && wait < 8; wait++)
                        app.Step(1, Vector2.Zero, batched: batched);
                }
                FailIf(actor.NativeInitializationPending || actor.Finished || rom[0xd140] == 0 || actor.ReadByte(0x70) != rom[0xd170] || actor.ReadByte(0x73) != rom[0xd173],
                    $"Seasons ${id:x2}:${subId:x2} visit {visit} useTextID/textID+1 " +
                    $"${actor.ReadByte(0x70):x2}/${actor.ReadByte(0x73):x2} ROM ${rom[0xd170]:x2}/${rom[0xd173]:x2}.");
            }
        }
    }
}
