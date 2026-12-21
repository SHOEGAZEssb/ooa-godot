namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedSwordWalkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var directionHeld in new[] { true, false })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                Vector2 start = Enumerable.Range(2, 6)
                    .SelectMany(row => Enumerable.Range(2, 6).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => Enumerable.Range(0, 7).All(step =>
                        !player.World.Collides(point + Vector2.Up * step) &&
                        player.World.GetActiveTerrain(point + Vector2.Up * step).Terrain.Type == TerrainType.Normal));
                player.WarpTo(start);
                player.Face(Vector2I.Up);
                var app = new ApplicationValidationFixture(root);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;
                rom.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                const int animationMode = 0xd030, graphic = 0xd031, counter = 0xd020;
                const int up = 0x40, pressB = 2;
                void StepRom(int buttons) => rom.UpdateLinkItems(session.Entities.FrameCounter, buttons);
                void CheckAnimation() =>
                    FailIf(memory.ReadWramByte(animationMode) != rom[animationMode] ||
                        memory.ReadWramByte(graphic) != rom[graphic] || player.LinkAnimationCounter != rom[counter],
                        $"{game}: sword lock cursor mode/graphic/counter {memory.ReadWramByte(animationMode):x2}/{memory.ReadWramByte(graphic):x2}/{player.LinkAnimationCounter} vs ROM {rom[animationMode]:x2}/{rom[graphic]:x2}/{rom[counter]}.");

                app.Step(1, Vector2.Zero, batched: batched);
                StepRom(0);
                CheckAnimation();
                // Three walk updates place Link in the second walk graphic.
                for (int step = 0; step < 3; step++)
                {
                    app.Step(1, Vector2.Up, batched: batched);
                    StepRom(up);
                    CheckAnimation();
                }
                Vector2 beforeSword = player.PrecisePosition;
                FailIf(beforeSword.Y >= start.Y, $"{game}: the fixture must walk before starting a sword swing.");
                var input = directionHeld ? Vector2.Up : Vector2.Zero;
                for (int step = 0; step < 3; step++)
                {
                    app.Step(1, input, held: step == 0 ? ["item"] : [],
                        pressed: step == 0 ? ["item"] : [], batched: batched);
                    StepRom((directionHeld ? up : 0) | (step == 0 ? pressB : 0));
                    CheckAnimation();
                    FailIf(!player.IsAttacking || rom[0xd200] == 0 || player.PrecisePosition != beforeSword ||
                        player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                        $"{game}: sword must retain its parent and stationary coordinates.");
                }
            });
    }
}
