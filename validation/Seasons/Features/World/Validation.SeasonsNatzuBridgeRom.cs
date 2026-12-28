namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsNatzuBridgeRom()
    {
        const byte room = 0x56, solved = 0x40;
        const int flags = 0xc756, switches = 0xcc32, slot = 0xd240, part = 0xd0c0;
        byte[] positions = [0x43, 0x44, 0x53, 0x54, 0x66];
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.Sword, 1);
                s.Inventory.EquipA(TreasureId.Sword);
                s.Inventory.EquipB(0);

                FrontendRom Enter(byte modifier, byte companion, bool completed = false)
                {
                    s.Save.SetRoomFlag(0, room, solved, completed);
                    if (companion != 0) s.Inventory.AssignAnimalCompanion(companion);
                    s.Memory.SetField("wSwitchState", 0x80);
                    s.LoadRoom(room, modifier);
                    var graphics = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
                    graphics.LoadHudGraphics(); // shared background palette for the switch
                    graphics[0xcc4c] = graphics[0xcc4b] = room;
                    graphics[0xcc4e] = modifier;
                    graphics[0xcd2a] = 0xff;
                    graphics[0xc610] = companion;
                    graphics[flags] = completed ? (byte)0x50 : (byte)0x10;
                    graphics[switches] = 0x80;
                    graphics.Call(0x381a, 0); // loadTilesetData
                    graphics.Call(0x3737, 0); // loadTilesetGraphics
                    graphics.Call(0x3836, 0); // loadTilesetAndRoomLayout
                    FailIf(s.Memory.ReadField("wSwitchState") != 0 || graphics[switches] != 0 ||
                        s.Entities.InteractionSlots.Resolve(2) is not OverworldSwitchBridge ||
                        s.Entities.InteractionSlots.Resolve(3) is not SeasonsWoodenTunnelRoomEntity,
                        $"Seasons $0:$56 modifier {modifier}: expected reset switches and $6b:$11 before $98:$00.");
                    foreach (byte p in positions)
                        FailIf(s.Room.GetPackedStorageMetatile(p) != graphics[0xcf00 + p],
                            $"Natzu modifier {modifier} flag ${graphics[flags]:x2} tile ${p:x2}: ${s.Room.GetPackedStorageMetatile(p):x2}/${graphics[0xcf00+p]:x2}.");
                    return graphics;
                }

                BraceletRom Parse(FrontendRom graphics, byte modifier)
                {
                    var start = PackedPosition(0x56);
                    s.Link.WarpTo(start);
                    s.Link.Face(Vector2I.Down);
                    var native = new BraceletRom(s.Room, start, ObjectDirection.Down, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                    native.LoadSave(s.Save);
                    native.SetNativeByte(flags, graphics[flags]);
                    native.SetNativeByte(0xc610, graphics[0xc610]);
                    foreach (byte p in positions) native[0xcf00+p] = graphics[0xcf00+p];
                    native.InitializeWalkingAnimation();
                    native.SetNativeByte(0xcc4c, room);
                    native.SetNativeByte(0xcc4e, modifier);
                    native[0xcd00] = 1;
                    native.LoadTileMappings(Enumerable.Range(0xd000, 0x800).Select(p => graphics.BankByte(3, p)).ToArray());
                    native.ParseObjectAddress(0x6734); // $11:6734 group0Map56ObjectData
                    FailIf(native[slot+1] != 0x6b || native[slot+2] != 0x11 || native[0xd341] != 0x98,
                        "Seasons $0:$56 ROM object order differs.");
                    native.ClearSounds();
                    return native;
                }

                var full = Parse(Enter(0, 0), 0);
                var reservations = new List<EnemyAiSlotReservation>();
                try
                {
                    for (int i = 0; i < ObjectSlotPool.Capacity; i++)
                    {
                        var reserved = new EnemyAiSlotReservation();
                        reservations.Add(reserved);
                        s.Entities.PartSlots.Bind(reserved, i);
                        full[part + i * 256] = 1;
                    }
                    full.AdvanceInteractions(1);
                    app.Step(1, Vector2.Zero);
                }
                finally
                {
                    foreach (var reserved in reservations) { s.Entities.PartSlots.Release(reserved); reserved.Node.Free(); }
                    for (int i = 0; i < ObjectSlotPool.Capacity; i++) full[part + i * 256] = 0;
                }
                full.AdvanceInteractions(2);
                app.Step(1, Vector2.Zero);
                FailIf(full[part] != 0 || full[slot+4] != 1 || s.Memory.ReadWramByte(slot+4) != 1 ||
                    s.Entities.PartSlots.Resolve(0) != null, "Natzu switch retried a full PART pool.");
                // any nonzero switch bit starts the script even after a lost allocation.
                full.SetNativeByte(switches, 0x80);
                s.Memory.SetField("wSwitchState", 0x80);
                full.AdvanceInteractions(3);
                app.Step(1, Vector2.Zero);
                FailIf(full[slot+4] != 2 || s.Memory.ReadWramByte(slot+4) != 2 ||
                    !s.Save.HasRoomFlag(0, room, solved) || full.ReadNativeByte(flags) != s.Save.GetRoomFlags(0, room),
                    "Natzu $6b:$11 missed a nonzero switch byte after allocation failure.");

                // cancel the staged script and use the enemy-free prairie variant for the sword comparison.
                var tiles = Enter(0, 0);
                var rom = Parse(tiles, 0);
                var seed = s.Random.CaptureState() with { Rng1 = 0x5e, Rng2 = 0x27 };
                s.Random.RestoreState(seed);
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                FailIf(s.Collision.Collides(s.Link.Position), "Natzu sword approach at $56 is blocked.");
                var sounds = s.Sound.AttachPlayRequestAudit();
                int updates = 0, halves = 0;
                void Step(int count, bool attack = false, bool walk = false) => app.Step(count, walk ? Vector2.Right : Vector2.Zero,
                    held: attack ? ["attack"] : [], pressed: attack ? ["attack"] : [], batched: batched, afterUpdate: () =>
                    {
                        rom[0xffa3] = 0;
                        rom.UpdateLinkItems(s.FrameCounter, attack ? 1 : walk ? 0x10 : 0, interactions: true, parts: true);
                        string at = $"Natzu $6b:$11 update {++updates}, batch={batched}";
                        FailIf(s.Link.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                            $"{at}: Link movement or control release differs.");
                        foreach (int address in new[] { switches, 0xcc02, 0xcca4, 0xccab, slot, slot+4, slot+6 })
                            FailIf(s.Memory.ReadWramByte(address) != rom.ReadNativeByte(address),
                                $"{at}: ${address:x4} ${s.Memory.ReadWramByte(address):x2}/${rom.ReadNativeByte(address):x2}.");
                        var button = s.Entities.PartSlots.Resolve(0) as DungeonSwitchRoomEntity;
                        FailIf((button != null) != (rom[part] != 0) || button != null &&
                            (button.PackedPosition != 0x66 || button.SwitchMask != 1 || rom[part+1] != 5 ||
                             rom[part+2] != 1 || rom[part+11] != 0x68 || rom[part+13] != 0x68 ||
                             SomariaPrivate<bool>(button, "_initialized") != (rom[part+4] != 0)) ||
                            s.Save.GetRoomFlags(0, room) != rom.ReadNativeByte(flags) ||
                            !sounds.Requests.SequenceEqual(rom.Sounds),
                            $"{at}: PART $05:$01, flag $40 or sound order differs [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                        halves += CompareFloodgateGraphics(rom, s.Room, rom[0xffa3], updates);
                        rom.AdvanceChangedTiles();
                        foreach (byte p in positions)
                            FailIf(s.Room.GetPackedStorageMetatile(p) != rom[0xcf00+p] ||
                                s.Room.GetTerrainInfo(PackedPosition(p)).Collision != rom[0xce00+p],
                                $"{at}: layout or collision differs at ${p:x2}.");
                    });
                Step(3);
                Step(1, true);
                Step(116);
                Step(19, walk: true);
                FailIf(halves != 4 || !s.Save.HasRoomFlag(0, room, solved) || s.Entities.InteractionSlots.Resolve(2) != null ||
                    sounds.Requests.Count(cue => cue == 0x70) != 2 || sounds.Requests.Count(cue => cue == 0x4d) != 1,
                    $"Natzu sword must build four half tiles then complete once, got {halves} half tiles.");
                foreach (byte p in positions)
                    CheckSeasonsTilePixels(s.Room, tiles, p, p == 0x66 ? 0xb0 : p < 0x50 ? 0x2d : 0x2e);

                foreach (var (modifier, animal, completed) in new (byte, byte, bool)[]
                    { (0, 0, true), (1, 0x0b, false), (2, 0x0c, false), (2, 0x0c, true), (3, 0x0d, false) })
                {
                    var layout = Enter(modifier, animal, completed);
                    var native = Parse(layout, modifier);
                    for (int visit = 0; visit < 2; visit++)
                    {
                        native.AdvanceParts();
                        native.AdvanceInteractions(s.FrameCounter);
                        app.Step(1, Vector2.Zero);
                        bool active = !completed && animal != 0x0c;
                        FailIf((native[slot] != 0) != active || (native[part] != 0) != active ||
                            (s.Entities.InteractionSlots.Resolve(2) is OverworldSwitchBridge) != active ||
                            (s.Entities.PartSlots.Resolve(0) is DungeonSwitchRoomEntity) != active,
                            $"Natzu modifier {modifier} solved={completed} visit {visit}: wrong switch lifetime.");
                    }
                }
            }
            finally { root.Free(); }
        }
    }
}
