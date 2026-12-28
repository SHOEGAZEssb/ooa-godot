namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSwordWalkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var (directionHeld, grabSword) in new[] { (true, false), (false, false), (true, true) })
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
                void StepRom(int buttons) => rom.UpdateLinkItems(session.Entities.FrameCounter, buttons, interactions: grabSword);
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
                GroundTreasurePickup? pickup = null;
                int child = 0;
                if (grabSword)
                {
                    pickup = session.Entities.TrySpawnScriptTreasure(TreasureId.Sword, 3, player, "treasure.s:@grabMode3")
                        ?? throw new InvalidOperationException("No interaction slot for the spin-slash sword.");
                    child = 0xd040 + 0x100 * session.Entities.InteractionSlot(pickup);
                    rom[child] = 1;
                    rom[child + 1] = 0x60;
                    rom[child + 2] = TreasureId.Sword;
                    rom[child + 3] = 3;
                    rom[child + 0x0b] = (byte)player.Position.Y;
                    rom[child + 0x0d] = (byte)player.Position.X;
                }
                var input = directionHeld ? Vector2.Up : Vector2.Zero;
                for (int step = 0; step < 3; step++)
                {
                    app.Step(1, input, held: step == 0 ? ["item"] : [],
                        pressed: step == 0 ? ["item"] : [], batched: batched);
                    StepRom((directionHeld ? up : 0) | (step == 0 ? pressB : 0));
                    CheckAnimation();
                    if (pickup is not null)
                    {
                        FailIf((int)pickup.State != rom[child + 4] || player.World.DialogueOpen,
                            $"{game}: a silent sword reward must remain an object, not a textbox, on visit {step + 1}.");
                        foreach (string field in new[] { "wLinkForceState", "wDisabledObjects" })
                            FailIf(memory.ReadField(field) != rom.ReadNativeByte(memory.FieldAddress(field)),
                                $"{game}: spin-slash sword {field} differs on visit {step + 1}.");
                        FailIf(rom[child + 4] != (step == 0 ? 1 : 3) ||
                            rom[child + 5] != (step == 2 ? 1 : 0),
                            $"{game}: the ROM fixture must initialize, collect, then take control on sequential visits.");
                    }
                    FailIf(!player.IsAttacking || rom[0xd200] == 0 || player.PrecisePosition != beforeSword ||
                        player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                        $"{game}: sword must retain its parent and stationary coordinates.");
                }
            });
    }
    [Godot.IgnoreMember]
    private void ValidateSharedSwordRestartContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                Vector2 start = Enumerable.Range(2, 5)
                    .SelectMany(row => Enumerable.Range(2, 5).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => !player.World.Collides(point) &&
                        player.World.GetActiveTerrain(point).Terrain.Type == TerrainType.Normal);
                player.WarpTo(start);
                player.Face(Vector2I.Up);
                var app = new ApplicationValidationFixture(root);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;
                rom.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                const int weapon = 0xd600, state = 4, contact = 0x2a, buttonB = 2;
                void Step(bool held, bool pressed = false)
                {
                    app.Step(1, Vector2.Zero, held ? ["item"] : [], pressed ? ["item"] : [], batched);
                    rom.UpdateLinkItems(session.Entities.FrameCounter, held ? buttonB : 0);
                    FailIf((byte)player.PendingSwordContact != rom[weapon + contact],
                        $"{game}: sword child contact {(byte)player.PendingSwordContact:x2}/{rom[weapon + contact]:x2}.");
                }
                Step(false);
                Step(true, pressed: true);
                FailIf(player.SwordState != SwordActionState.Swing || rom[weapon + state] != 1,
                    $"{game}: the fixture must start both sword children before staging contact.");
                // stage the collision signal that a hit publishes on the child.
                player.QueueSwordEnemyContact();
                rom[weapon + contact] = 1;
                for (int visit = 0; visit < 3; visit++) Step(false);
                FailIf(!player.SwordCanRestart || player.PendingSwordContact == SwordContactFlags.None,
                    $"{game}: verify the original child still owns the hit before restart.");
                Step(true, pressed: true);
                FailIf(rom[weapon + contact] != 0, $"{game}: the native restarted swing did not clear the outgoing child's hit.");
                for (int visit = 0; visit < 20; visit++) Step(true);
                FailIf(player.SwordState != SwordActionState.Held || rom[weapon + state] != 2,
                    $"{game}: a clean restarted swing must enter held rather than cancel on the outgoing hit.");
            });
    }

}
