namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedPunchWalkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int ring in game == OracleGame.Seasons
            ? new[] { (int)RingId.Fist, (int)RingId.Experts, -1 }
            : new[] { (int)RingId.Fist, (int)RingId.Experts })
        foreach (bool directionHeld in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.None);
                if (ring == -1) memory.SetField("wInBoxingMatch", 1);
                else
                {
                    player.Inventory.GiveTreasure(TreasureId.RingBox, 1);
                    player.Inventory.GrantAppraisedRingForDebug(ring);
                    FailIf(!player.Inventory.SetRingBoxSlotFromList(0, ring) || !player.Inventory.EquipRingAt(0),
                        $"{game}: native punch fixture requires its appraised ring.");
                }
                Vector2 start = Enumerable.Range(3, 5)
                    .SelectMany(row => Enumerable.Range(2, 6).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => Enumerable.Range(0, 16).All(step =>
                        !player.World.Collides(point + Vector2.Up * step) &&
                        player.World.GetActiveTerrain(point + Vector2.Up * step).Terrain.Type == TerrainType.Normal));
                player.WarpTo(start);
                player.Face(Vector2I.Up);
                var app = new ApplicationValidationFixture(root);
                var native = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, ring, game: game);
                native.LoadSave(session.Rooms.SaveData);
                if (ring == -1) native.SetNativeByte(memory.FieldAddress("wInBoxingMatch"), 1);
                native.InitializeWalkingAnimation();
                native[0xcd00] = 1;
                int update = 0;
                void Step(bool up, bool press = false)
                {
                    string[] keys = press ? ["attack"] : [];
                    app.Step(1, up ? Vector2.Up : Vector2.Zero, held: keys, pressed: keys, batched: batched);
                    native.UpdateLinkItems(session.Entities.FrameCounter, (up ? 0x40 : 0) | (press ? 1 : 0));
                    update++;
                    bool nativeChild = native[0xd600] != 0 && native[0xd601] == ItemId.Punch;
                    FailIf(player.NativePunchChildActive != nativeChild,
                        $"{game} ring ${ring:x2}, held={directionHeld}, visit {update}: reserved punch child allocation differs.");
                    if (nativeChild)
                    {
                        var physical = TasObjectSlots.Capture(session, player, true).Slots["item"][0];
                        FailIf(physical.fields["collision_type"] is not int type || type != native[0xd624] ||
                            physical.fields["damage"] is not int damage || damage != native[0xd628] ||
                            physical.fields["related_obj1"] is not int pointer || pointer != native.Word(0xd616) ||
                            physical.fields["collision_radius_y"] is not int radiusY || radiusY != native[0xd626] ||
                            physical.fields["collision_radius_x"] is not int radiusX || radiusX != native[0xd627],
                            $"{game}: punch TAS collision state differs from ROM.");
                        foreach (int offset in new[] { 0,1,2,4,6,8,9,10,11,12,13,14,15,0x1a,0x24,0x26,0x27,0x28,0x29 })
                            FailIf(memory.ReadWramByte(0xd600 + offset) != native[0xd600 + offset],
                                $"{game} ring ${ring:x2}, held={directionHeld}, visit {update}: punch child ${0xd600+offset:x4} {memory.ReadWramByte(0xd600+offset):x2}/{native[0xd600+offset]:x2}.");
                    }
                    bool punch = native[0xd200] != 0 && native[0xd201] == TreasureId.Punch;
                    FailIf(player.IsUsingPunch != punch || player.PrecisePosition !=
                        new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                        memory.ReadWramByte(0xd030) != native[0xd030] || memory.ReadWramByte(0xd031) != native[0xd031] ||
                        player.LinkAnimationCounter != native[0xd020],
                        $"{game} ring ${ring:x2}, held={directionHeld}, visit {update}: punch {player.IsUsingPunch}/{punch}, position {player.PrecisePosition}/{native.Word(0xd00c)/256f},{native.Word(0xd00a)/256f}, walk {player.LinkAnimationCounter}/{native[0xd020]}.");
                }
                Step(false);
                for (int visit = 0; visit < 6; visit++) Step(true);
                Step(directionHeld, press:true);
                FailIf(!player.IsUsingPunch, $"{game}: the punch parent did not initialize.");
                var punchSlot = TasObjectSlots.Capture(session, player, true).Slots["special"][2];
                foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
                    ("state", 4), ("var3f", 0x3f) })
                    FailIf(!punchSlot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd200 + offset],
                        $"{game}: actual Punch parent {field}: {value}/{native[0xd200 + offset]}.");
                for (int visit = 0; visit < 24 && player.IsUsingPunch; visit++) Step(directionHeld);
                FailIf(player.IsUsingPunch, $"{game}: native punch did not retire on its terminal parameter.");
                Step(directionHeld);
            });
    }
}
