namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsLinkedSecretGiversRom()
    {
        const int id = 0xdb;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (bool batched in BothRomHostSchedules)
            foreach (var (group, room, subid, index) in new[] { (0, 0x5b, 0, 5), (1, 0xb5, 1, 6), (1, 0xa3, 2, 9) })
            foreach (bool linked in new[] { false, true })
            foreach (bool eligible in new[] { false, true })
            {
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.Save.SetGlobalFlag(0x2d, eligible);
                s.Save.SetRoomFlag(0, 0x81, 0x80, eligible);
                SetFamilyEssences(s.Save, (byte)(eligible ? 2 : 1));
                s.LoadRoom(room, 0, group: group);
                var cloneSlots = s.Entities.InteractionSlots;
                var source = cloneSlots.OccupiedSlots().Single(slot =>
                    slot.Entity is NativeNpcRoomEntity npc && npc.Npc.Record.Id == id && npc.Npc.Record.SubId == subid);
                var initial = ((NativeNpcRoomEntity)source.Entity).Npc.Position;
                var start = Enumerable.Range(0, s.Room.WidthInTiles * s.Room.HeightInTiles)
                    .Select(i => new Vector2((i % s.Room.WidthInTiles) * 16 + 8, (i / s.Room.WidthInTiles) * 16 + 8))
                    .Where(p => !s.Link.World.Collides(p) && s.Link.World.GetActiveTerrain(p).Terrain.Hazard == HazardType.None)
                    .OrderByDescending(p => p.DistanceSquaredTo(initial)).First();
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                var rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcc01, linked ? (byte)1 : (byte)0);
                rom.SetNativeByte(0xcc49, (byte)group);
                rom.SetNativeByte(0xcc4c, (byte)room);
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                // Native object parsing includes unsupported neighbouring
                // interactions too. Locate this source by id/subid on each
                // side; the full TAS trace independently gates physical order.
                int nativeSlot = Enumerable.Range(2, 14).Single(slot =>
                    rom[0xd000 + slot * 256 + 0x40] != 0 &&
                    rom[0xd000 + slot * 256 + 0x41] == id &&
                    rom[0xd000 + slot * 256 + 0x42] == subid);
                int page = 0xd000 + nativeSlot * 256;
                string at = $"Seasons $db:${subid:x2} {group}:{room:x2}, linked={linked}, gate={eligible}, batch={batched}";
                FailIf(rom[page + 0x44] != 0 || ((NativeNpcRoomEntity)source.Entity).ReadByte(0x44) != 0 ||
                    initial != new Vector2(rom[page + 0x4d], rom[page + 0x4b]),
                    $"{at} allocation must precede the eligibility check in state zero.");
                int update = 0;
                int hollyPage = subid == 2 ? Enumerable.Range(2, 14).Single(slot => rom[0xd000 + slot * 256 + 0x41] == 0x70) * 256 + 0xd000 : 0;
                app.Step(6, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    rom.AdvanceInteractions(s.FrameCounter);
                    update++;
                    if (subid == 2 && update == 1)
                    {
                        var holly = cloneSlots.OccupiedSlots().Select(slot => slot.Entity).OfType<NativeNpcRoomEntity>().Single(actor => actor.Npc.Record.Id == 0x70);
                        FailIf(holly.Npc.NativeDrawFlags != rom[hollyPage + 0x5a], $"{at}: Holly must publish native objectSetVisiblec2 on state zero.");
                    }
                    bool live = rom[page + 0x40] != 0;
                    var actor = cloneSlots.Resolve(source.Index) as NativeNpcRoomEntity;
                    FailIf((actor is { Finished: false } && actor.Npc.Record.Id == id) != live ||
                        live != (linked && eligible), $"{at} update {update}: native slot admission differs.");
                    if (!live) return;
                    foreach (int offset in new[] { 0x44, 0x4b, 0x4d, 0x70, 0x72, 0x73, 0x7e })
                        FailIf(actor!.ReadByte(offset) != rom[page + offset],
                            $"{at} update {update}: byte ${offset:x2} {actor.ReadByte(offset):x2}/{rom[page + offset]:x2}.");
                    FailIf(actor!.Npc.NativeDrawFlags != rom[page + 0x5a] || actor.ReadByte(0x7e) != index || !actor.Npc.Visible,
                        $"{at} native secret index or visible initialization differs.");
                });
            }
        }
        finally { root.Free(); }
    }
}
