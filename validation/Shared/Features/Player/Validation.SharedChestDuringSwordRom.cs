namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedChestDuringSwordRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x65);
                else root._seasonsGameplay!.DebugTravel(4, 0x19);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                byte position = ages ? (byte)0x58 : (byte)0x57;
                var room = rooms.CurrentRoom;
                // use each game's real dungeon map chest after its subscribed reveal.
                FailIf(!rooms.TrySetTile(position, ChestDatabase.ClosedTile), $"{game}: no tile queue entry for the fixture chest.");
                var start = new Vector2((position & 0x0f) * 16 + 8.25f, (position >> 4) * 16 + 18.25f);
                player.WarpTo(start);
                player.Face(Vector2I.Up);

                var native = new BraceletRom(room, start, ObjectDirection.Up, player.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation();
                native[0xcd00] = 1;
                native.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), 4);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"), (byte)rooms.CurrentDungeonIndex);

                var app = new ApplicationValidationFixture(root);
                void Step(int keys, params string[] actions)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, held: actions, pressed: actions, batched: batched);
                    native.UpdateLinkItems(session.Entities.FrameCounter, keys);
                }
                Step(0);
                FailIf(!player.FacesTileWallForInteraction || (native[0xd033] & 0xc0) != 0xc0,
                    $"{game}: the fixture must face both collision probes of the actual chest.");
                Step(2, "item");
                FailIf(!player.IsAttacking || native[0xd200] == 0 || room.Layout[position] != ChestDatabase.ClosedTile,
                    $"{game}: the active B sword must precede the new A press.");
                session.Entities.ObjectGraphics.ClearResidentHeaders();
                int headers = memory.FieldAddress("wLoadedObjectGfx");
                for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                Step(1, "attack");

                FailIf(native[0xcf00 + position] != ChestDatabase.OpenedTile || native[0xd041] != 0x60 ||
                    native[0xd042] != 0x33 || native[0xd043] != 2,
                    $"{game}: native tile dispatch must allocate INTERAC_TREASURE for the real dungeon map.");
                FailIf(room.Layout[position] != ChestDatabase.OpenedTile ||
                    !rooms.SaveData.HasRoomFlag(4, room.Id, OracleSaveData.RoomFlagItem) ||
                    memory.ReadField("wcca2") != native.ReadNativeByte(memory.FieldAddress("wcca2")) ||
                    memory.ReadField("wDisabledObjects") != native.ReadNativeByte(memory.FieldAddress("wDisabledObjects")),
                    $"{game}: A must open the chest before the active sword parent updates.");
                native.AdvanceInteractions(session.Entities.FrameCounter);
                byte graphic = native[0xd042];
                byte header = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.Treasure, graphic);
                FailIf(native[0xd044] != 1 || memory.ReadWramByte(0xd041) != InteractionId.Treasure ||
                    memory.ReadWramByte(0xd042) != graphic || memory.ReadWramByte(0xd044) != 1 ||
                    !Enumerable.Range(0, 8).Any(slot => memory.ReadWramByte(headers + slot * 2) == header) ||
                    !Enumerable.Range(0, 8).Any(slot => native.ReadNativeByte(headers + slot * 2) == header),
                    $"{game}: reserved chest state zero must load the same native treasure graphics header.");
            });
    }
}
