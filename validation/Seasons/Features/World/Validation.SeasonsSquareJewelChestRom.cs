namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSquareJewelChestRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        foreach (int room in new[] { 0xfa, 0xfb })
        foreach (bool linked in new[] { false, true })
        foreach (bool collected in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                const int group = 4, helper = 0xd240, chest = 0x57;
                var s = root._seasonsGameplay!;
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.Save.SetRoomFlag(group, room, OracleSaveData.RoomFlagItem, collected);
                s.LoadRoom(room, 0, group: group);
                var start = new Vector2(120, 104);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                var native = new BraceletRom(s.Room, start, ObjectDirection.Up, -1, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.InitializeWalkingAnimation();
                native.SetNativeByte(0xcc01, (byte)(linked ? 1 : 0));
                native.SetNativeByte(0xcc49, group);
                native.SetNativeByte(0xcc4c, (byte)room);
                native[0xcd00] = 1;
                native.ParseObjectAddress(room == 0xfa ? 0x6ca2 : 0x6ca8);
                var app = new ApplicationValidationFixture(root);
                string Context(int tick) => $"Seasons $4:{room:x2}, linked={linked}, collected={collected}, batched={batched}, visit {tick}";
                for (int tick = 0; tick <= 3; tick++)
                {
                    if (tick != 0)
                    {
                        app.Step(1, Vector2.Zero, batched: batched);
                        native.AdvanceInteractions(s.FrameCounter);
                        native.AdvanceChangedTiles();
                    }
                    bool live = native[helper] != 0;
                    FailIf((s.Entities.InteractionSlots.Resolve(2) is SeasonsJewelChestScript) != live,
                        $"{Context(tick)}: jewel helper allocation/lifetime differs.");
                    if (live)
                        foreach (int offset in new[] { 0, 1, 2, 4 })
                            FailIf(s.Memory.ReadWramByte(helper + offset) != native[helper + offset],
                                $"{Context(tick)}: helper byte {offset:x2} differs.");
                    for (int i = 0; i < 2; i++)
                        FailIf(s.Memory.ReadField("wChestContentsOverride", i) != native.ReadNativeByte(0xccbd + i),
                            $"{Context(tick)}: scripted chest override byte {i} differs.");
                    FailIf(s.Room.GetPackedStorageMetatile(chest) != native[0xcf00 + chest],
                        $"{Context(tick)}: native chest tile differs.");
                }
                FailIf(s.Entities.InteractionSlots.Resolve(2) is not null,
                    $"{Context(3)}: source script must have retired.");
            }
            finally { root.Free(); }
        }
    }
}
