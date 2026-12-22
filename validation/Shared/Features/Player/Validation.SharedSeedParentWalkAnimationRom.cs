namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedSeedParentWalkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var item in game == OracleGame.Ages ? new[] { TreasureId.SeedSatchel }
            : new[] { TreasureId.SeedSatchel, TreasureId.Slingshot })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(item, 1);
                player.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
                player.Inventory.SelectSatchelSeeds(0);
                if (item == TreasureId.Slingshot) player.Inventory.SelectSlingshotSeeds(0);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(item);
                var start = Enumerable.Range(2, 6)
                    .SelectMany(row => Enumerable.Range(2, 6).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => Enumerable.Range(0, 8).All(step =>
                        !player.World.Collides(point + Vector2.Up * step) &&
                        player.World.GetActiveTerrain(point + Vector2.Up * step).Terrain.Type == TerrainType.Normal));
                player.WarpTo(start);
                player.Face(Vector2I.Up);

                var app = new ApplicationValidationFixture(root);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;
                void Step(Vector2 input, bool fire = false)
                {
                    app.Step(1, input, held: fire ? ["item"] : [], pressed: fire ? ["item"] : [], batched: batched);
                    int direction = input == Vector2.Up ? 0x40 : input == Vector2.Down ? 0x80 : 0;
                    rom.UpdateLinkItems(session.Entities.FrameCounter, direction | (fire ? 2 : 0));
                    FailIf(memory.ReadWramByte(0xd030) != rom[0xd030] ||
                        memory.ReadWramByte(0xd031) != rom[0xd031] || player.LinkAnimationCounter != rom[0xd020],
                        $"{game} item ${item:x2}: underlying walk cursor {memory.ReadWramByte(0xd030):x2}/{memory.ReadWramByte(0xd031):x2}/{player.LinkAnimationCounter} vs ROM {rom[0xd030]:x2}/{rom[0xd031]:x2}/{rom[0xd020]}.");
                    FailIf(player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f) ||
                        CarriedObjectMotion.DirectionIndex(player.FacingVector) != rom[0xd008],
                        $"{game} item ${item:x2}: full position or facing differs during the item lock.");
                }

                Step(Vector2.Zero);
                for (int step = 0; step < 3; step++) Step(Vector2.Up);
                var stoppedAt = player.PrecisePosition;
                Step(Vector2.Up, fire: true);
                bool ParentActive() => Enumerable.Range(0xd2, 4)
                    .Any(page => rom[page << 8] != 0 && rom[(page << 8) | 1] == item);
                FailIf(stoppedAt.Y >= start.Y || !ParentActive() || rom.ReadNativeByte(memory.FieldAddress("wLinkImmobilized")) == 0,
                    $"{game} item ${item:x2}: the native item must lock Link after he starts walking.");
                for (int tick = 0; tick < 35 && ParentActive(); tick++)
                {
                    Step(tick == 2 ? Vector2.Zero : Vector2.Down);
                    FailIf(ParentActive() && player.PrecisePosition != stoppedAt,
                        $"{game} item ${item:x2}: locked movement leaked through.");
                }
                FailIf(ParentActive() || player.PrecisePosition.Y <= stoppedAt.Y,
                    $"{game} item ${item:x2}: Link must move again when the native parent clears.");
            });
    }
}
