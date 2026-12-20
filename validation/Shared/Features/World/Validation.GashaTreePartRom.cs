namespace Oracles;

public sealed partial class ValidationRoot
{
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
