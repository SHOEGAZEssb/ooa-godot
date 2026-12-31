namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedGashaNutRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int room = ages ? 0x7b : 0xc8, id = ages ? 3 : 15, parent = ages ? 0xd540 : 0xd240;
                var world = root._entities;
                var memory = world.RuntimeState;
                var link = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var save = root._rooms.SaveData;
                if (ages) save.SetRoomFlag(0, room, OracleSaveData.RoomFlag40);
                save.SetGashaSpotPlanted(id, true);
                save.SetGashaSpotKillCounter(id, 40);
                link.Inventory.GiveTreasure(TreasureId.Sword, 1);
                link.Inventory.EquipA(TreasureId.Sword);
                link.Inventory.EquipB(0);
                if (ages) root.LoadDebugRoom(0, room);
                else root._seasonsGameplay!.LoadRoom(room, 0, group: 0);
                Vector2 start = ages ? new(112, 54) : new(128, 74);
                link.WarpTo(start);
                link.Face(ages ? Vector2I.Up : Vector2I.Down);
                var rom = new BraceletRom(root._rooms.CurrentRoom, start,
                    ages ? ObjectDirection.Up : ObjectDirection.Down, 0xff, game: game);
                rom.LoadSave(save);
                rom.InitializeWalkingAnimation();
                rom.SetResidentObjectGraphics(1, ages ? 0x81 : 0x64);
                rom[0xcd00] = 1;
                rom.ParseObjectAddress(ages ? 0x5cbb : 0x6416);
                var nut = world.Entities<GashaSpotInteraction>().Single();
                FailIf(0xd040 + world.InteractionSlot(nut) * 256 != parent || rom[parent + 1] != 0xb6 ||
                    rom[parent + 2] != id, $"{game} $b6:${id:x2} placement in slot {world.InteractionSlot(nut)}, ROM ${rom[parent + 1]:x2}.");
                // isolate the tree after the Ages room's three NPCs have taken their slots.
                if (ages)
                    for (int slot = 2; slot <= 4; slot++)
                    {
                        if (world.InteractionSlots.Resolve(slot) is { } actor) world.RetireEntity(actor);
                        rom[0xd040 + slot * 256] = 0;
                    }

                const int hole = 7, part = 0xd0c0 + hole * 256;
                var reservations = new List<IRoomEntity>();
                for (int slot = 0; slot < 16; slot++)
                {
                    reservations.Add(world.AddEntity(new NativeCategoryProbe(NativeObjectPool.Part)));
                    rom[0xd0c0 + slot * 256] = rom[0xd0c4 + slot * 256] = 1;
                }
                void Free(int slot)
                {
                    world.RetireEntity(reservations[slot]);
                    rom[0xd0c0 + slot * 256] = rom[0xd0c4 + slot * 256] = 0;
                }
                int tick = 0;
                bool contact = false;
                void Step(int count, bool attack = false) => app.Step(count, Vector2.Zero,
                    attack ? ["attack"] : [], attack ? ["attack"] : [], batched, () =>
                    {
                        rom.UpdateLinkItems(++tick, attack ? 1 : 0, interactions: true, parts: true);
                        var tree = world.PartSlots.Resolve(hole) as GashaTreePart;
                        string at = $"{game} $b6:${id:x2} batch={batched} update {tick}";
                        contact |= (rom[0xd62a] & 8) != 0;
                        if (tree is not null)
                        {
                            var child = TasObjectSlots.Capture(root._gameplaySession!, link, true).Slots["part"][hole];
                            foreach (var (field, offset) in new (string, int)[]
                            { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("substate", 5) })
                                FailIf(!child.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[part + offset],
                                    $"{at}: native Gasha part {field} differs.");
                        }
                        FailIf((byte)link.PendingSwordContact != rom[0xd62a] ||
                            (tree != null) != (rom[part + 1] == 0x17) ||
                            tree != null && ((int)tree.Variant != rom[part + 2] || rom.Word(part + 0x16) != parent ||
                                tree.State != rom[part + 4] || tree.Substate != rom[part + 5] ||
                                SomariaPrivate<Vector2>(tree, "_radii") != new Vector2(rom[part + 0x27], rom[part + 0x26]) ||
                                SomariaPrivate<int>(tree, "_angle") != rom[part + 9] ||
                                SomariaPrivate<int>(tree, "_speedZ") != (short)rom.Word(part + 0x14)),
                            $"{at} PART $17 {tree?.State}.{tree?.Substate}/{rom[part + 4]}.{rom[part + 5]}, " +
                            $"sword {(byte)link.PendingSwordContact}/{rom[0xd62a]}, hit ${rom[part + 0x2a]:x2}.");
                        if (rom[parent] != 0)
                        {
                            var spot = TasObjectSlots.Capture(root._gameplaySession!, link, true).Slots["interaction"][(parent - 0xd040) / 256];
                            FailIf(!spot.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != rom[parent],
                                $"{at}: actual Gasha interaction enabled differs.");
                            if (nut.Visible)
                                FailIf(!spot.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=rom[parent+0x1c],
                                    $"{at}: Gasha rendered palette {palette}/{rom[parent+0x1c]} differs.");
                        }
                        foreach (int offset in new[] { 0, 1, 2, 3, 4, 9, 10, 11, 12, 13, 14, 15, 0x10, 0x14, 0x15, 0x1a, 0x26, 0x27, 0x2a, 0x37, 0x38 })
                            FailIf(memory.ReadWramByte(parent + offset) != rom[parent + offset],
                                $"{at} spot +${offset:x2} = ${memory.ReadWramByte(parent + offset):x2}/${rom[parent + offset]:x2}.");
                        FailIf((int)nut.State != rom[parent + 4] || nut.Visible != ((rom[parent + 0x1a] & 128) != 0) ||
                            nut.Position != new Vector2(rom[parent + 13], rom[parent + 11]) ||
                            root._scene.Dialogue.IsOpen != (rom[0xcba0] != 0) ||
                            memory.ReadField("wDisabledObjects") != rom[0xcc8a] || memory.ReadField("wMenuDisabled") != rom[0xcc02],
                            $"{at} nut {nut.State}/{rom[parent + 4]} at {nut.Position}/({rom[parent + 13]}, {rom[parent + 11]}) " +
                            $"locks {memory.ReadField("wDisabledObjects")}/{rom[0xcc8a]}, {memory.ReadField("wMenuDisabled")}/{rom[0xcc02]}.");
                    });

                // keep reservations frozen. State zero retries until a single slot opens.
                memory.SetField("wDisabledObjects", 0x0a);
                rom[0xcc8a] = 0x0a;
                Step(3);
                FailIf(nut.Visible || nut.State != InteractionState.Initializing || nut.Position != nut.Spot.Position ||
                    world.EntityAdapters<GashaTreePart>().Any(), $"{game} $b6 bypassed the full part pool.");
                Free(hole);
                Step(1);
                FailIf(world.PartSlots.Resolve(hole) is not GashaTreePart { State: 0 } || !nut.Visible,
                    $"{game} $b6 failed to retry or initialized the part early.");
                // decompress objectGfxHeaderTable[$81/$64] at tile zero for the first visible nut.
                var graphics = new LinkCollisionRom(game: game);
                graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
                graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x69 : 0x68, bank: 0,
                    objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x4e82 : 0x4a47, restoresBank: false);
                CompareObjectPixels(game, rom, graphics, SomariaPrivate<Texture2D>(nut, "_texture"),
                    SomariaPrivate<Vector2>(nut, "_textureOffset"), parent, $"{game} $b6 nut", 24);
                for (int slot = 0; slot < 16; slot++)
                    if (slot != hole) Free(slot);
                memory.SetField("wDisabledObjects", 0);
                rom[0xcc8a] = 0;
                Step(1);
                // a punch reaches the collision handler but fails the part's item mask.
                var tree = (GashaTreePart)world.PartSlots.Resolve(hole)!;
                Vector2 center = ages ? new(112, 32) : new(128, 96);
                rom.CheckDeclaredItemCollision(0x0b, 1, center, 0);
                tree.SetLinkSwordState(SwordActionState.Swing, 1, 0x0b);
                FailIf(!tree.ApplySwordHit(new(center - Vector2.One * 6, Vector2.One * 12), start, 1,
                    EnemyKnockbackStrength.Normal, []) || rom[part + 0x2a] != 0x8b, $"{game} missed the staged punch.");
                Step(2);
                FailIf(nut.State != InteractionState.NutReady, $"{game} punch released the nut.");
                link.ApplyInteractionInvincibility(30);
                rom[0xd02b] = 30;
                Step(1, true);
                Step(35);
                FailIf(!contact || nut.State != InteractionState.NutReady, $"{game} invulnerable slash must contact and leave the nut on the tree.");
                contact = false;
                Step(1, true);
                Step(35);
                FailIf(!contact || nut.State != InteractionState.AwaitingNutText || !root._scene.Dialogue.IsOpen ||
                    rom.Word(0xcba2) - 0x400 != 0x3501,
                    $"{game} slash contact={contact}, nut {nut.State}, dialogue={root._scene.Dialogue.IsOpen}, ROM text ${rom.Word(0xcba2):x4}.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedGashaTreePartRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                // declared PART $17:$00 fixture. Ages has no banana placement.
                // use an instant $60:$34 child and walk away so the entire bounce runs.
                var world = root._entities;
                var room = root._rooms.CurrentRoom;
                var link = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                world.Clear();
                for (int y = 24; y <= 104; y += 16)
                    for (int x = 56; x <= 88; x += 16)
                        room.SetPositionTileAndCollision(new(x, y), (byte)(game == OracleGame.Ages ? 0x3a : 4), 0, 0);
                link.Inventory.GiveTreasure(TreasureId.Sword, 1);
                link.Inventory.EquipA(TreasureId.Sword);
                link.Inventory.EquipB(0);
                link.WarpTo(new(72, 54));
                link.Face(Vector2I.Up);
                var rom = new BraceletRom(room, new(72, 54), ObjectDirection.Up, 0xff, game: game);
                rom.LoadSave(root._rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom.SetResidentObjectGraphics(1, 0x5f);
                rom[0xcd00] = 1;
                rom[0xd240] = 1;
                rom[0xd241] = 0x60;
                rom[0xd242] = 0x34;
                rom[0xd243] = 4;
                rom[0xd24b] = 28;
                rom[0xd24d] = 72;
                var fruit = world.SpawnGroundTreasure(new(room.Group, room.Id, 0, 28, 72,
                    "TREASURE_OBJECT_GASHA_SEED_04", "PART $17:$00 bounce fixture"));
                var tree = new GashaTreePart(world, 2);
                int tick = 0;
                bool bounced = false;
                void Step(int count, int keys = 0) => app.Step(count, keys == 0x80 ? Vector2.Down : Vector2.Zero,
                    keys == 1 ? ["attack"] : [], keys == 1 ? ["attack"] : [], batched, () =>
                    {
                        rom.UpdateLinkItems(++tick, keys, interactions: true, parts: true);
                        bounced |= rom[0xd0c5] == 2;
                        FailIf((world.PartSlots.Resolve(0) == tree) != (rom[0xd0c0] != 0) ||
                            rom[0xd0c0] != 0 && (tree.State != rom[0xd0c4] || tree.Substate != rom[0xd0c5] ||
                                SomariaPrivate<int>(tree, "_zFixed") != (short)rom.Word(0xd0ce) ||
                                SomariaPrivate<int>(tree, "_speedZ") != (short)rom.Word(0xd0d4)) ||
                            fruit.Position != new Vector2(rom[0xd24d], rom[0xd24b]) || fruit.ZFixed >> 8 != (sbyte)rom[0xd24f] ||
                            link.Position != new Vector2(rom[0xd00d], rom[0xd00b]),
                            $"{game} PART $17:$00 update {tick} state {tree.State}.{tree.Substate}/{rom[0xd0c4]}.{rom[0xd0c5]}, " +
                            $"fruit {fruit.Position} Z{fruit.ZFixed >> 8}/{rom[0xd24b]} Z{(sbyte)rom[0xd24f]}, Link {link.Position}/{rom[0xd00b]}.");
                    });
                Step(1);
                world.AddEntity(tree);
                rom[0xd0c0] = 1;
                rom[0xd0c1] = 0x17;
                rom.Word(0xd0d6, 0xd240);
                Step(2);
                // stage the collision pass with a punch, then a sword while Link is invulnerable.
                // both report contact but neither may release the fruit.
                foreach (int type in new[] { 0x0b, 0x04 })
                {
                    if (type == 4)
                    {
                        link.ApplyInteractionInvincibility(3);
                        rom[0xd02b] = 3;
                    }
                    rom.CheckDeclaredItemCollision(type, 1, new(72, 28), 0);
                    tree.SetLinkSwordState(SwordActionState.Swing, 1, type);
                    FailIf(!tree.ApplySwordHit(new(66, 22, 12, 12), link.Position, 1, EnemyKnockbackStrength.Normal, []) ||
                        rom[0xd0ea] != (0x80 | type), $"{game} PART $17 missed declared collision ${type:x2}.");
                    Step(4);
                    FailIf(tree.State != 1, $"{game} PART $17 dropped fruit on rejected collision ${type:x2}.");
                }
                Step(1, 1);
                Step(10);
                Step(40, 0x80);
                Step(15);
                FailIf(!bounced || !tree.Finished || fruit.State != PickupState.Waiting || fruit.ZFixed != 0,
                    $"{game} PART $17:$00 must retire on the last landing and leave the uncollected treasure.");
            });
    }
}
