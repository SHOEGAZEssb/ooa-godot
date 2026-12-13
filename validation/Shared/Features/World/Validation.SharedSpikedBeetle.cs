namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedSpikedBeetleRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CheckSpikedBeetle(root, game, batched));
    }

    private static void CheckSpikedBeetle(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x43);
        else root._seasonsGameplay!.LoadRoom(0x58, season: 1);
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var room = rooms.CurrentRoom;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
        var start = SharedKeeseCombatOrigin(link);
        link.WarpTo(start);
        link.Face(Vector2I.Right);
        link.Inventory.GiveTreasure(TreasureId.Shield, 1);
        link.Inventory.EquipA(TreasureId.Shield);
        link.Inventory.EquipB(0);
        int health = link.Inventory.HealthQuarters;

        // feed one fixed placement to both loaders on a clear approach. Each
        // selects its own enemy properties, animation stream and collision row.
        const int distance = 32;
        var point = start + Vector2.Right * distance;
        byte x = (byte)point.X, y = (byte)point.Y;
        string context = $"{game} ENEMY $14:$00, batched={batched}";
        var source = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
            EnemyId.SpikedBeetle, 0, 0, 1, y, x, room.GetPackedPosition(point), 0xff) { SourceOverride = context };
        var seed = entities.Random.CaptureState();
        var native = SharedNativeEnemyReference(rooms, link, EnemyId.SpikedBeetle);
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;
        native.ParseObjectStream([0xf7, 0, EnemyId.SpikedBeetle, 0, y, x, 0xff]);
        foreach (var actor in entities.PlaceRoomObject(source, room, EnemyPlacementContext.Unrestricted))
            entities.AddEntity(actor);
        var beetle = entities.Entities<SpikedBeetleCharacter>().Single();
        var target = entities.EntityAdapters<SpikedBeetleRoomEntity>().Single();
        FailIf(beetle.Record.AssetRoot != rooms.AssetRoot || !beetle.InitializationPending ||
            entities.Random.Calls != seed.Calls || entities.RoomEnemyCount != native[0xcdd1],
            $"{context}: selected pack, initialization timing or room count differs.");

        int tick = 0;
        app.Step(12, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            tick++;
            native.AdvanceEnemies(entities.FrameCounter);
            var expected = new Vector2(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f);
            var rng = entities.Random.CaptureState();
            FailIf(beetle.Position != expected || (int)beetle.State != native[0xd084] ||
                beetle.Counter1 != native[0xd086] || beetle.Counter2 != native[0xd087] ||
                beetle.Angle != native[0xd089] || beetle.Speed != native[0xd090] ||
                rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                $"{context} update {tick}: position {beetle.Position}/{expected}, state {(int)beetle.State}/{native[0xd084]}, " +
                $"timers {beetle.Counter1}/{native[0xd086]}, {beetle.Counter2}/{native[0xd087]}, " +
                $"angle {beetle.Angle}/{native[0xd089]}, speed {beetle.Speed}/{native[0xd090]}, " +
                $"RNG calls {rng.Calls - seed.Calls}/{native.RandomCalls}.");
            if (tick == 1)
                FailIf(beetle.Record.RadiusY != native[0xd0a6] || beetle.Record.RadiusX != native[0xd0a7] ||
                    target.DimitriCollisionMode != (native[0xd0a5] & 0x7f) ||
                    beetle.Record.RawDamage != native[0xd0a8] || beetle.Health != native[0xd0a9] ||
                    beetle.Record.Palette != (native[0xd09b] & 7) || !beetle.CurrentAnimationTexture.GetImage().GetUsedRect().HasArea(),
                    $"{context}: native combat properties, palette or visible animation differ.");
        });
        FailIf(beetle.State != SpikedBeetleState.Charging || beetle.Position.X >= point.X,
            $"{context}: expected a leftward charge before contact.");

        // use real shield input in the port. The native reference below starts
        // at the corresponding JUST_HIT boundary in enemyCode14.
        for (int i = 0; i < 32 && !beetle.FlipHitPending; i++)
        {
            app.Step(1, Vector2.Right, held: ["attack"], pressed: i == 0 ? ["attack"] : [], batched: batched);
            native.AdvanceEnemies(entities.FrameCounter);
        }
        FailIf(!beetle.FlipHitPending || beetle.FlippedCollision || link.Inventory.HealthQuarters != health,
            $"{context}: a shield must defer the flip without hurting Link.");
        const byte justHitByWoodenShield = 0x81;
        native[0xd0aa] = justHitByWoodenShield;
        app.Step(1, Vector2.Zero, batched: batched);
        native.AdvanceEnemies(entities.FrameCounter);
        FailIf(!beetle.FlippedCollision || beetle.FlipHitPending || beetle.State != SpikedBeetleState.Flipped ||
            (int)beetle.State != native[0xd084] || beetle.Counter1 != native[0xd086] ||
            target.DimitriCollisionMode != native[0xd0a5] ||
            beetle.AnimationIndex != 1 || !beetle.CurrentAnimationTexture.GetImage().GetUsedRect().HasArea(),
            $"{context}: flipped mode ${target.DimitriCollisionMode:x2}/${native[0xd0a5]:x2}, " +
            $"state {(int)beetle.State}/{native[0xd084]}, timer {beetle.Counter1}/{native[0xd086]}, animation {beetle.AnimationIndex}.");
    }
}
