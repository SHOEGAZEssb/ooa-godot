
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMooshShadowRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            // Ages fixture on cleared ground, starting after companionFinalizeMounting.
            PrepareMountedCompanionRom(0x0d, ObjectDirection.Up);
            _runtimeState.SetWramByte(0xd11a, 0xc1);
            _runtimeState.SetWramByte(0xd110, 0x28);
            CheckMooshShadow(new ApplicationValidationFixture(this), _rooms, _entities, _player, new(72, 64), batched);
        }

        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            // fly north over the pits and land on the Dragon Key. Riding blocks the grant even at zero Z.
            var s = root._seasonsGameplay!;
            Vector2 start = new(0x38, 0x50);
            s.Save.WriteWramByte(0xc646, 0x10);
            s.Inventory.AssignAnimalCompanion(0x0d);
            s.Link.WarpTo(start);
            CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, 0x0d, start, ObjectDirection.Up);
            s.Memory.SetWramByte(0xd11a, 0xc1);
            s.Memory.SetWramByte(0xd110, 0x28);
            s.LoadRoom(0x1a, 0, group: 0);
            CheckMooshShadow(new ApplicationValidationFixture(root), s.Rooms, s.Entities, s.Link, start, batched,
                DragonKeyRoomRom(s, start, ObjectDirection.Up));
        });
    }

    private static void CheckMooshShadow(ApplicationValidationFixture app, RoomSession rooms, RoomEntityManager entities,
        Player link, Vector2 start, bool batched, BraceletRom? keyRoom = null)
    {
        var game = rooms.RuntimeState.Game;
        bool ages = game == OracleGame.Ages;
        var rom = keyRoom ?? new BraceletRom(rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
        if (ages) rom.LoadSave(rooms.SaveData);
        rom[0xcc2c] = 0xd1;
        rom[0xcd00] = 1;
        rom[0xd001] = 9;
        rom[0xd100] = 3; rom[0xd101] = 0x0d; rom[0xd104] = 5; rom[0xd109] = 0xff;
        rom[0xd10b] = (byte)start.Y; rom[0xd10d] = (byte)start.X;
        rom[0xd110] = 0x28; rom[0xd11a] = 0xc1; rom[0xd13c] = 0xff;
        var moosh = entities.Entities<MooshCompanionRoomEntity>().Single();
        var shadow = moosh.GetChildren().OfType<ObjectTerrainShadow>().Single();
        var graphic = TerrainShadow.Load(rooms.AssetRoot);
        int frame = rooms.SaveData.ReadField("wPlaytimeCounter");
        bool checkedPixels = false, skipped = false, fluttered = false, crossedPit = false;
        void Step(int count, bool tap = false, bool north = false)
        {
            string[] keys = tap ? ["attack"] : [];
            app.Step(count, north ? Vector2.Up : Vector2.Zero, keys, keys, batched, () =>
            {
                rom.UpdateLinkItems(++frame, (tap ? 1 : 0) | (north ? 0x40 : 0), interactions: !ages);
                string context = $"{game} mounted Moosh batch={batched} frame {frame}";
                int z = unchecked((short)rom.Word(0xd10e));
                bool queued = rom.QueuesTerrainShadow(0xd100);
                FailIf(entities.FrameCounter != (frame & 0xff) || moosh.Position != new Vector2(rom[0xd10d], rom[0xd10b]) ||
                    moosh.ZFixed != z || moosh.TerrainShadowDrawn != queued ||
                    (rooms.RuntimeState.ReadWramByte(0xd11a) & 0xc0) != (rom[0xd11a] & 0xc0),
                    $"{context} shadow {moosh.TerrainShadowDrawn}/{queued}, Y {moosh.Position.Y}/{rom[0xd10b]}, Z {moosh.ZFixed}/{z}, visible ${rom[0xd11a]:x2}, counter {entities.FrameCounter}.");
                if (queued)
                {
                    FailIf(shadow.ZAsRelative || shadow.ZIndex >= moosh.ZIndex ||
                        moosh.Position + shadow.Position != new Vector2(rom[0xc4c1], rom[0xc4c0] - 16),
                        $"{context} shadow must stay below Moosh at the ROM ground position.");
                    if (!checkedPixels)
                    {
                        var graphics = new LinkCollisionRom(game: game);
                        graphics.Call(ages ? 0x0626 : 0x0602, bank: 0, accumulator: 0x83);
                        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
                        CompareOamPixels(game, graphics, graphic.Texture, graphic.Offset, context, rom.Word(0xc4c2), 0, 0);
                        checkedPixels = true;
                    }
                }
                else skipped |= z < 0;
                fluttered |= z < 0 && rom[0xd13a] != 0 && moosh.FlapCount == rom[0xd13a];
                if (ages) return;
                crossedPit |= z < 0 && rom[0xd10b] == 0x38;
                var key = entities.Entities<GroundTreasurePickup>().Single();
                FailIf(key.Position != new Vector2(0x38, 0x28) || !key.Visible || key.Held || rom[0xd45a] != 0xc2 ||
                    key.ZIndex >= link.ZIndex || key.ZIndex >= moosh.ZIndex || rooms.SaveData.HasTreasure(0x44),
                    $"{context} Dragon Key must remain behind Link and Moosh, Z {key.ZIndex}/{link.ZIndex}/{moosh.ZIndex}.");
            });
        }
        Step(3);
        Step(1, tap: true);
        Step(1);
        Step(21, north: !ages);
        Step(1, tap: true, north: !ages);
        Step(18, north: !ages);
        Step(32);
        FailIf(!ages && (!crossedPit || moosh.Position != new Vector2(0x38, 0x28)),
            $"Seasons 0:1a expected Moosh on the key after crossing the pits, got {moosh.Position}.");
        FailIf(!checkedPixels || !skipped || !fluttered || moosh.ZFixed != 0 || moosh.TerrainShadowDrawn,
            $"{game} Moosh must flutter, alternate shadow frames and land without a shadow.");
    }

    [Godot.IgnoreMember]
    private void ValidateTerrainShadows()
    {
        // data/terrainEffects.s: shadowAnimation = $01,$13,$04,$20,$08.
        TerrainShadowDefinition graphic = TerrainShadow.Load(AgesGameContent.AssetRoot);
        FailIf(graphic.Texture.GetWidth() != 8 || graphic.Texture.GetHeight() != 16 ||
            graphic.Offset != new Vector2(-4, 3),
            "Terrain shadow must use the source single 8x16 cell at (-4,+3), tile $20.");
        foreach (int page in new[] { 0xc0, 0xc1, 0xd7, 0xdc, 0xdf })
        foreach (int frame in new[] { 0, 1, 254, 255, 256 })
        foreach (int z in new[] { -129, -128, -1, 0, 1, 127, 128, 255 })
        {
            bool expected = (byte)z >= 0x80 && (frame % 2 != page % 2);
            FailIf(TerrainShadow.ShouldDraw(z, true, 0, 0x96, frame, page) != expected,
                "Shadow must test zh bit 7 and global frame XOR native page, without float height tests.");
            FailIf(TerrainShadow.ShouldDraw(z, false, 0, 0, frame, page) ||
                TerrainShadow.ShouldDraw(z, true, 0x20, 0, frame, page) ||
                TerrainShadow.ShouldDraw(z, true, 0, 0x97, frame, page) ||
                TerrainShadow.ShouldDraw(null, true, 0, 0, frame, page),
                "Shadow lost visible bit 7/6, TILESETFLAG_SIDESCROLL, or B >= $97 suppression.");
        }

        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0xa8);
            _entities.Clear();
            _player.ApplicationUpdateOwned = true;
            _player.WarpTo(new(40, 80));
            FillValidationRoom(0xa0, width: 15, height: 11);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                var drops = new[]
                {
                    _entities.Spawn<ItemDropEffect>(new ItemDropSpawn(0x02, new(104, 80))),
                    _entities.Spawn<ItemDropEffect>(new ItemDropSpawn(0x02, new(136, 80)))
                };
                FailIf(drops.Any(drop => drop.TerrainShadowDrawn),
                    "Uninitialized PART$01 must not draw a shadow.");
                _entities.RebindCutsceneBackground(_entities.ActiveRoom);
                bool sawAir = false, sawGround = false;
                for (int update = 0; update < 70; update += batched ? 2 : 1)
                {
                    StepGameplayUpdates(batched ? 2 : 1, Vector2.Zero, batched: batched);
                    for (int slot = 0; slot < 2; slot++)
                    {
                        ItemDropEffect drop = drops[slot];
                        bool airborne = drop.ZFixed < 0;
                        sawAir |= airborne;
                        sawGround |= drop.State == DropState.Grounded;
                        bool expected = airborne && ((_entities.FrameCounter + slot) % 2 == 1);
                        FailIf(drop.TerrainShadowDrawn != expected,
                            $"PART$01 page ${0xc0 + slot:x2}, update {update}: wrong shadow phase/landing gate.");
                        ObjectTerrainShadow node = drop.GetChildren().OfType<ObjectTerrainShadow>().Single();
                        FailIf(node.ZAsRelative || node.ZIndex >= ObjectDrawPriority.FixedLowPriorityZIndex ||
                            drop.Position != new Vector2(slot == 0 ? 104 : 136, 80),
                            "Shadow must render below object sprites without changing ground coordinates.");
                    }
                }
                FailIf(!sawAir || !sawGround, "Drop shadow fixture must exercise the bounce and landing.");
                drops[0].ClearHealthAndCollision();
                drops[1].ClearHealthAndCollision();
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                FailIf(_entities.Entities<ItemDropEffect>().Count != 0,
                    "Collected drops must release their shadows and native slots before repeat.");
            }

            var fairy = _entities.Spawn<ItemDropEffect>(new ItemDropSpawn(0x00, new(120, 80)));
            StepGameplayUpdates(12, Vector2.Zero, batched: batched);
            FailIf(fairy.ZFixed >= 0 || fairy.State != DropState.Grounded,
                "Fairy must remain airborne in state 2 for its shadow check.");
            fairy.AttachToItem(() => new ItemDropCarrier(1, fairy.Position, -6));
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(fairy.State != DropState.Attached || fairy.TerrainShadowDrawn ||
                ((ITerrainShadowSource)fairy).TerrainShadowZHigh is not null,
                "PART$01 state3 visible80 must suppress shadows even on an airborne carrier.");

            var bomb = _entities.Spawn<BombEffect>(new BombSpawn(
                _player, new BombDatabase(AgesGameContent.AssetRoot).Data, 4, _ => { }));
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            bomb.SetHeldOffset(_player, new(0, -14));
            for (int update = 0; update < 4; update++)
            {
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                // first dynamic item is $d7: opposite to PART page $c0.
                FailIf(bomb.ZFixed != -14 * 256 ||
                    bomb.TerrainShadowDrawn != (_entities.FrameCounter % 2 == 0),
                    "Held ITEM$03 must cast its ground shadow in page $d7's phase.");
            }
            bomb.Throw(_player, new(0, -14), Vector2I.Zero, 0, 0);
            bool landed = false, exploded = false;
            for (int update = 0; update < 400 && !exploded; update++)
            {
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                if (bomb.State == BombState.Grounded)
                {
                    landed = true;
                    FailIf(bomb.TerrainShadowDrawn, "A landed bomb must stop casting an airborne shadow.");
                }
                if (bomb.State == BombState.Exploding)
                {
                    exploded = true;
                    FailIf(((ITerrainShadowSource)bomb).TerrainShadowZHigh is not null || bomb.TerrainShadowDrawn,
                        "Bomb explosion visible80 must clear terrain effects.");
                }
            }
            FailIf(!landed || !exploded, "Bomb shadow fixture must cover landing and explosion.");

            LoadValidationRoom(6, 0x29);
            _entities.Clear();
            _player.WarpTo(new(8, 8));
            var sideFairy = _entities.Spawn<ItemDropEffect>(new ItemDropSpawn(0x00, new(120, 80)));
            for (int update = 0; update < 16; update++)
            {
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                FailIf(sideFairy.TerrainShadowDrawn, "Side-scrolling fairy must not cast terrain shadows.");
            }
        }
        ReinitializeGameplayForValidation();
    }
}
