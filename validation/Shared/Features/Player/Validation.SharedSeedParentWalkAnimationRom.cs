namespace Oracles;

public sealed partial class ValidationRoot
{
    private enum SeedSwordSequence { None, SatchelFirst, SwordFirst, Simultaneous }
    [Godot.IgnoreMember]
    private void ValidateSharedSeedParentWalkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var item in game == OracleGame.Ages ? new[] { TreasureId.SeedSatchel }
            : new[] { TreasureId.SeedSatchel, TreasureId.Slingshot, TreasureId.RodOfSeasons })
            CompareItemParentWalkAnimation(game, item, SeedSwordSequence.None);
    }

    [Godot.IgnoreMember]
    private void ValidateSharedSeedAndSwordOverlapRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var sequence in new[] { SeedSwordSequence.SatchelFirst, SeedSwordSequence.SwordFirst, SeedSwordSequence.Simultaneous })
            CompareItemParentWalkAnimation(game, TreasureId.SeedSatchel, sequence);
    }

    private void CompareItemParentWalkAnimation(OracleGame game, int item, SeedSwordSequence sequence) =>
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                bool swordOverlap = sequence != SeedSwordSequence.None;
                var memory = session.Rooms.RuntimeState;
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(item, item == TreasureId.RodOfSeasons ? 7 : 1);
                player.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
                player.Inventory.SelectSatchelSeeds(0);
                if (item == TreasureId.Slingshot) player.Inventory.SelectSlingshotSeeds(0);
                player.Inventory.EquipA(swordOverlap ? item : TreasureId.None);
                if (swordOverlap) player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipB(swordOverlap ? TreasureId.Sword : item);
                var start = Enumerable.Range(2, 6)
                    .SelectMany(row => Enumerable.Range(2, 6).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => Enumerable.Range(0, 8).All(step =>
                        !player.World.Collides(point + Vector2.Up * step) &&
                        player.World.GetActiveTerrain(point + Vector2.Up * step).Terrain.Type == TerrainType.Normal));
                player.WarpTo(start);
                player.Face(Vector2I.Up);

                session.Entities.ObjectGraphics.ClearResidentHeaders();
                int headers = memory.FieldAddress("wLoadedObjectGfx");
                byte seedHeader = ItemGraphicsHeaders.For(session.Rooms.AssetRoot).Get(ItemId.EmberSeed);
                var app = new ApplicationValidationFixture(root);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;
                if (swordOverlap) rom.SetNativeByte(game == OracleGame.Ages ? 0xcc1b : 0xcc1a, 0x1a);
                void Step(Vector2 input, int buttons = 0, bool pressed = false)
                {
                    string[] actions = buttons switch { 1 => ["attack"], 2 => ["item"], 3 => ["attack", "item"], _ => [] };
                    app.StepLogicalUpdates(1, input, held: actions, pressed: pressed ? actions : [], batched: batched);
                    int direction = input == Vector2.Up ? 0x40 : input == Vector2.Down ? 0x80
                        : input == Vector2.Right ? 0x10 : input == Vector2.Left ? 0x20 : 0;
                    rom.UpdateLinkItems(session.Entities.FrameCounter, direction | buttons);
                    if (item is TreasureId.SeedSatchel or TreasureId.Slingshot)
                    {
                        var captured = TasObjectSlots.Capture(session, player, true).Slots["special"];
                        for (int slot = 2; slot < 6; slot++)
                        {
                            int at = 0xd000 + slot * 256;
                            if (rom[at] == 0 || rom[at + 1] != item) continue;
                            foreach (var (field, offset) in new (string, int)[] {
                                ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4) })
                                FailIf(!captured[slot].fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[at+offset],
                                    $"{game}: seed parent slot {slot} {field}={value}/{rom[at+offset]}.");
                        }
                    }
                    if (session.Entities.Entities<EmberSeedEffect>().Any(seed => seed.State != EmberState.Initializing))
                        FailIf(!Enumerable.Range(0,8).Any(slot => memory.ReadWramByte(headers + slot * 2) == seedHeader),
                            $"{game}: native seed item state zero must admit its common graphics header.");
                    FailIf(memory.ReadWramByte(0xd030) != rom[0xd030] ||
                        memory.ReadWramByte(0xd031) != rom[0xd031] || player.LinkAnimationCounter != rom[0xd020],
                        $"{game} item ${item:x2}: underlying walk cursor {memory.ReadWramByte(0xd030):x2}/{memory.ReadWramByte(0xd031):x2}/{player.LinkAnimationCounter} vs ROM {rom[0xd030]:x2}/{rom[0xd031]:x2}/{rom[0xd020]}.");
                    FailIf(player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f) ||
                        OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector) != rom[0xd008],
                        $"{game} item ${item:x2}: full position or facing differs during the item lock.");
                }

                Step(Vector2.Zero);
                for (int step = 0; step < 3; step++) Step(Vector2.Up);
                var stoppedAt = player.PrecisePosition;
                bool ParentActive() => Enumerable.Range(0xd2, 4)
                    .Any(page => rom[page << 8] != 0 && rom[(page << 8) | 1] == item);
                if (sequence is SeedSwordSequence.SwordFirst or SeedSwordSequence.Simultaneous)
                {
                    if (sequence == SeedSwordSequence.SwordFirst)
                        Step(Vector2.Right, 2, pressed: true);
                    Step(Vector2.Right, sequence == SeedSwordSequence.Simultaneous ? 3 : 1, pressed: true);
                    var seed = session.Entities.Entities<EmberSeedEffect>().SingleOrDefault();
                    const int child = 0xd700;
                    var nativePosition = new Vector2(rom.Word(child + 12) / 256f, rom.Word(child + 10) / 256f);
                    FailIf(!ParentActive() || rom[0xd201] != ItemId.Sword || !player.IsAttacking ||
                        !player.IsUsingSeedSatchel || seed == null || rom[child + 1] != ItemId.EmberSeed ||
                        seed.PrecisePosition != nativePosition || seed.NativeAngle != rom[child + 9] ||
                        player.Inventory.EmberSeeds != rom[memory.FieldAddress("wNumEmberSeeds")],
                        $"{game}/{sequence}: the sword's earlier parent visit must admit the same satchel child pose, slot and seed count as the original.");
                    return;
                }
                Step(Vector2.Up, swordOverlap ? 1 : 2, pressed: true);
                FailIf(stoppedAt.Y >= start.Y || !ParentActive() || rom.ReadNativeByte(memory.FieldAddress("wLinkImmobilized")) == 0,
                    $"{game} item ${item:x2}: the native item must lock Link after he starts walking.");
                if (swordOverlap)
                {
                    Step(Vector2.Right, 2, pressed: true);
                    FailIf(!ParentActive() || rom[0xd201] != ItemId.Sword || !player.IsAttacking ||
                        !player.IsUsingSeedSatchel || player.PrecisePosition != stoppedAt ||
                        player.FacingVector != Vector2I.Right,
                        $"{game}: sword state 0 must turn Link while both parent slots keep him stationary.");
                    for (int tick = 0; tick < 30 && player.PrecisePosition == stoppedAt; tick++)
                        Step(Vector2.Left, 2);
                    FailIf(ParentActive() || player.PrecisePosition.X >= stoppedAt.X || player.FacingVector != Vector2I.Right,
                        $"{game}: Link must move left after the swing while retaining the sword's right-facing lock.");
                    return;
                }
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
