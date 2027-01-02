
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CheckSharedObjectSpawner(FrontendValidationRoot root, RoomSession rooms,
        RoomEntityManager entities, Player player, bool batched)
    {
        var app = new ApplicationValidationFixture(root);
        GameplayMenus menus = root._gameplayMenus!;
        DebugObjectSpawnerScreen screen = root._scene.DebugObjectSpawnerScreen;
        bool seasons = rooms.SaveData.Game == OracleGame.Seasons;
        // Detached catalog/preview checks use only the selected source pack.
        // Actual menu admission and spawning below still use both schedules.
        if (!batched) CheckSharedDebugObjectCatalog(rooms.AssetRoot, seasons);
        entities.Clear();
        int rng = entities.Random.Calls;
        app.Step(1,Vector2.Zero,held:["debug_object_spawner"],pressed:["debug_object_spawner"],batched:batched);
        FailIf(!menus.Spawner.IsActive || !screen.Visible || !menus.Pause.IsOwnedBy(menus.Spawner) ||
            !ReferenceEquals(root._debugObjectSpawner,menus.Spawner),
            "Both real file entries must dispatch F4 through the shared spawner and pause owner.");
        Vector2 position = player.PrecisePosition;
        app.Step(4,Vector2.Right,batched:batched);
        FailIf(player.PrecisePosition != position || entities.Random.Calls != rng,
            "Browsing F4 must freeze world motion and preserve gameplay RNG in a host batch.");
        if (seasons)
        {
            while (screen.Selection.Id != 2) screen.MoveObject(1);
            app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);
            string error = screen.GetNode<Label>("Status").Text;
            FailIf(!menus.Spawner.IsActive || !error.Contains("$02:$00",StringComparison.Ordinal) ||
                !error.Contains("ENEMY_GENERAL_ONOX",StringComparison.Ordinal) ||
                !error.Contains("data/enemyCodeTable.s",StringComparison.Ordinal) || entities.Random.Calls != rng ||
                entities.Entities<Node2D>().Count != 0,
                "Unimported Seasons enemies must report native source identity without allocating, consuming RNG or selecting Ages content.");
        }
        // type -> drops, then Object -> HEART. Exercise the real input owner.
        app.Step(1,Vector2.Zero,held:["move_right"],pressed:["move_right"],batched:batched);
        app.Step(1,Vector2.Zero,held:["move_down"],pressed:["move_down"],batched:batched);
        app.Step(1,Vector2.Zero,held:["move_right"],pressed:["move_right"],batched:batched);
        FailIf(!screen.IsDrop || screen.Selection.SubId != 1 || screen.GetNode<TextureRect>("Preview").Texture is null,
            "The common F4 drop picker must use native PART$01 visuals for both packs.");
        app.Step(4,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);
        var heart = entities.Entities<ItemDropEffect>().Single();
        FailIf(heart.SubId != 1 || heart.ElapsedFrames != 0 || entities.Random.Calls != rng,
            "A batched F4 spawn edge must create one deferred native PART$01 without initialization or RNG.");
        for (int slot = 1; slot < 16; slot++)
            app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);
        app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);
        FailIf(entities.Entities<ItemDropEffect>().Count != 16 || entities.Random.Calls != rng ||
            !screen.GetNode<Label>("Status").Text.Contains("$10 PART slots",StringComparison.Ordinal),
            "F4 must reject full native PART pools without spilling allocations or RNG.");
        entities.Clear();
        app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);
        heart = entities.Entities<ItemDropEffect>().Single();
        app.Step(1,Vector2.Zero,held:["attack","item"],pressed:["attack","item"],batched:batched);
        FailIf(menus.Spawner.IsActive || menus.Pause.IsLeased || heart.ElapsedFrames != 0 ||
            entities.Entities<ItemDropEffect>().Count != 1,
            "Closing F4 must consume simultaneous A/B without another spawn or object update.");
        app.Step(1,Vector2.Zero,batched:batched);
        FailIf(heart.ElapsedFrames != 1,"Native PART initialization must resume on the first eligible update after F4.");
        entities.Clear();
        for (int repeat = 0; repeat < 2; repeat++)
        {
            app.Step(1,Vector2.Zero,held:["debug_object_spawner"],pressed:["debug_object_spawner"],batched:batched);
            FailIf(!menus.Spawner.IsActive,"The shared F4 owner must reopen after spawning and closing.");
            app.Step(1,Vector2.Zero,held:["debug_object_spawner"],pressed:["debug_object_spawner"],batched:batched);
            FailIf(menus.Spawner.IsActive || menus.Pause.IsLeased,"The shared F4 owner must close repeatedly without leaking its lease.");
        }
    }

    private static void CheckSharedDebugObjectCatalog(string assetRoot, bool seasons)
    {
        var catalog = new DebugObjectCatalog(assetRoot);
        if (!seasons)
        {
            var contextual = new EnemyHandlerRegistry(assetRoot).Handlers.Where(handler =>
                handler.Handler is EnemyHandlerKind.TargetCartCrystal or EnemyHandlerKind.GreatFairy).ToArray();
            FailIf(contextual.Length == 0 || contextual.Any(handler => !handler.SupportsStandaloneConstruction ||
                catalog.Enemies.Single(entry => entry.Id == handler.Id && entry.SubId == handler.SubId).Supported),
                "Room-owned native enemy producers must retain construction without exposing contextual actors in F4.");
        }
        if (seasons)
        {
            var native = new EnemyHandlerRegistry(assetRoot).Handlers.ToArray();
            var preview = new DebugObjectPreview(assetRoot);
            foreach (var (id, subId, kind, mode) in new[] {
                (EnemyId.Leever, 0, EnemyHandlerKind.Leever, 0x10),
                (EnemyId.Leever, 1, EnemyHandlerKind.Leever, 0x10),
                (EnemyId.Lynel, 0, EnemyHandlerKind.Lynel, 0x92),
                (EnemyId.Lynel, 1, EnemyHandlerKind.Lynel, 0x92),
                (EnemyId.SpikedBeetle, 0, EnemyHandlerKind.SpikedBeetle, 0x97),
                (EnemyId.SpinyBeetle, 0, EnemyHandlerKind.SpinyBeetle, 0x90),
                (EnemyId.SpinyBeetle, 1, EnemyHandlerKind.SpinyBeetle, 0x90),
                (EnemyId.SpinyBeetle, 3, EnemyHandlerKind.SpinyBeetle, 0x90),
                (EnemyId.DekuScrub, 0, EnemyHandlerKind.DekuScrub, 0x80),
                (EnemyId.DekuScrub, 1, EnemyHandlerKind.DekuScrub, 0x80),
                (EnemyId.Piranha, 0, EnemyHandlerKind.Piranha, 0x84),
                (EnemyId.LikeLike, 0, EnemyHandlerKind.LikeLike, 0x22),
                (EnemyId.Whisp, 0, EnemyHandlerKind.Whisp, 0x9b),
                (EnemyId.CheepCheep, 0, EnemyHandlerKind.CheepCheep, 0x8f),
                (EnemyId.CheepCheep, 1, EnemyHandlerKind.CheepCheep, 0x8f),
                (EnemyId.Crow, 0, EnemyHandlerKind.Crow, 0x30),
                (EnemyId.Crow, 1, EnemyHandlerKind.Crow, 0x30),
                (EnemyId.BlueCrow, 0, EnemyHandlerKind.Crow, 0x30),
                (EnemyId.BlueCrow, 1, EnemyHandlerKind.Crow, 0x30),
                (EnemyId.Peahat, 0, EnemyHandlerKind.Peahat, 0xd5),
                (EnemyId.Peahat, 1, EnemyHandlerKind.Peahat, 0xd5),
                (EnemyId.ArmMimic, 0, EnemyHandlerKind.ArmMimic, 0xb7),
                (EnemyId.Moldorm, 0, EnemyHandlerKind.Moldorm, 0xb8),
                (EnemyId.SandCrab, 0, EnemyHandlerKind.SandCrab, 0x90),
                (EnemyId.FlyingTile, 0, EnemyHandlerKind.FlyingTile, 0x3a), (EnemyId.FlyingTile, 1, EnemyHandlerKind.FlyingTile, 0x3a),
                (0x4a, 0, EnemyHandlerKind.SwordEnemy, 0xb4), (0x4a, 1, EnemyHandlerKind.SwordEnemy, 0xb4),
                (0x48, 0, EnemyHandlerKind.SwordEnemy, 0x9f), (0x48, 1, EnemyHandlerKind.SwordEnemy, 0x9f),
                (0x4b, 0, EnemyHandlerKind.BallChainSoldier, 0xb5),
                (0x12, 1, EnemyHandlerKind.Gibdo, 0x95),
                (0x25, 0, EnemyHandlerKind.GopongaFlower, 0xa3), (0x30, 0, EnemyHandlerKind.Tektite, 0x91),
                (0x30, 1, EnemyHandlerKind.Tektite, 0x91), (0x3a, 0, EnemyHandlerKind.WaterTektite, 0x90),
                (0x31, 0, EnemyHandlerKind.Stalfos, 0xa8), (0x31, 1, EnemyHandlerKind.Stalfos, 0xa8), (0x31, 2, EnemyHandlerKind.Stalfos, 0xa8),
                (0x31, 3, EnemyHandlerKind.Stalfos, 0xa8), (0x49, 0, EnemyHandlerKind.SwordEnemy, 0xa0), (0x49, 1, EnemyHandlerKind.SwordEnemy, 0xa0),
                (0x40, 0, EnemyHandlerKind.Wizzrobe, 0x2f), (0x40, 1, EnemyHandlerKind.Wizzrobe, 0x2f), (0x40, 2, EnemyHandlerKind.Wizzrobe, 0x2f),
                (0x45, 0, EnemyHandlerKind.Pincer, 0x32) })
            {
                var handler = native.Single(entry => entry.Id == id && entry.SubId == subId);
                var entry = catalog.Enemies.Single(enemy => enemy.Id == id && enemy.SubId == subId);
                FailIf(handler.Handler != kind || handler.CollisionMode != mode || !entry.Supported ||
                    preview.GetTexture(entry, false) is null,
                    $"Seasons debug enemy ${id:x2}:${subId:x2} requires its native handler, collision mode and preview.");
            }
            FailIf(native.Length != 205 || native.Count(entry => entry.Classification == EnemyHandlerClassification.Unimplemented) != 45 ||
                native.Single(entry => entry.Id == 0x06) is not { Handler: EnemyHandlerKind.Gleeok, CollisionMode: 0x8d, SupportsStandaloneConstruction: false } ||
                native.Count(entry => entry.Handler == EnemyHandlerKind.PoeSister) != 4 ||
                native.Where(entry => entry.Handler == EnemyHandlerKind.PoeSister).Any(entry => entry.CollisionMode != 0x46 || entry.SupportsStandaloneConstruction) ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Syger) is not { Handler: EnemyHandlerKind.Syger, CollisionMode: 0xc4, SupportsStandaloneConstruction: false } ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Digdogger) is not { Handler: EnemyHandlerKind.Digdogger, CollisionMode: 0x8a, SupportsStandaloneConstruction: false } ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Manhandla) is not { Handler: EnemyHandlerKind.Manhandla, CollisionMode: 0xe1, SupportsStandaloneConstruction: false } ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Magunesu) is not { Handler: EnemyHandlerKind.Magunesu, CollisionMode: 0x9e, SupportsStandaloneConstruction: true } ||
                native.Where(entry => entry.Id == EnemyId.Armos).Count() != 2 || native.Where(entry => entry.Id == EnemyId.Armos).Any(entry => entry.SubId is not (0 or 1) || entry.Handler != EnemyHandlerKind.ArmosPuzzle || entry.SupportsStandaloneConstruction) ||
                native.Single(entry => entry.Id == 0x33) is not { SubId: 0, Handler: EnemyHandlerKind.BabyCucco,
                    CollisionMode: 0, SupportsOrderedConstruction: true, SupportsCombatSource: false, SupportsStandaloneConstruction: false } ||
                catalog.Enemies.Single(entry => entry.Id == 0x33 && entry.SubId == 0).Supported ||
                native.Single(entry => entry.Id == SeasonsEnemyId.KingMoblin) is not { SubId: 0, Handler: EnemyHandlerKind.KingMoblin,
                    CollisionMode: 0x8e, SupportsOrderedConstruction: true, SupportsCombatSource: true, SupportsStandaloneConstruction: false } ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Agunima) is not { Handler: EnemyHandlerKind.Agunima, CollisionMode: 0x43, SupportsStandaloneConstruction: false } ||
                native.Single(entry => entry.Id == 0x7f) is not {Handler:EnemyHandlerKind.MedusaHead,SupportsStandaloneConstruction:false} ||
                native.Single(entry => entry.Id == EnemyId.Wallmaster) is not {Handler:EnemyHandlerKind.Wallmaster,SupportsStandaloneConstruction:false} ||
                native.Where(entry=>entry.Id==EnemyId.Podoboo).Any(entry=>entry.Handler!=EnemyHandlerKind.Podoboo||entry.SupportsStandaloneConstruction!=(entry.SubId==0)) ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Gohma) is not { Handler: EnemyHandlerKind.Gohma, CollisionMode: 0xcb, SupportsStandaloneConstruction: false } ||
                native.Where(entry => entry.Id == 0x0f).Any(entry => entry.SubId is not (1 or 2 or 3) ||
                    entry.Handler != EnemyHandlerKind.RollingSpikeTrap || entry.CollisionMode != 0x93 || entry.SupportsStandaloneConstruction) ||
                native.Single(entry => entry.Id == 0x38) is not { SubId: 0, Handler: EnemyHandlerKind.GreatFairy,
                    CollisionMode: 0, SupportsOrderedConstruction: true, SupportsCombatSource: false, SupportsStandaloneConstruction: true } ||
                catalog.Enemies.Single(entry => entry.Id == 0x38 && entry.SubId == 0).Supported ||
                native.Single(entry => entry.Id == 0x37) is not { SubId: 0, Handler: EnemyHandlerKind.Butterfly,
                    CollisionMode: 0, SupportsOrderedConstruction: true, SupportsCombatSource: false, SupportsStandaloneConstruction: false } ||
                native.Where(entry => entry.Id == 0x53).Any(entry => entry.SubId is not (0 or 2) ||
                    entry.Handler != EnemyHandlerKind.Dragonfly || entry.CollisionMode != 0x02 || entry.SupportsCombatSource) ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Omuai) is not { Handler: EnemyHandlerKind.Omuai, CollisionMode: 0x42, SupportsStandaloneConstruction: false } ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Mothula) is not { Handler: EnemyHandlerKind.Mothula, CollisionMode: 0xca, SupportsStandaloneConstruction: false } ||
                native.Where(entry => entry.Id == 0x45 && entry.SubId != 0).Any(entry =>
                    entry.Handler != EnemyHandlerKind.Pincer || entry.SupportsStandaloneConstruction) ||
                native.Where(entry => entry.Classification == EnemyHandlerClassification.Unimplemented)
                    .Any(entry => entry.SupportsCombatSource || entry.SupportsStandaloneConstruction) ||
                native.Single(entry => entry.Id == 0x4d) is not {Handler:EnemyHandlerKind.HardhatBeetle,CollisionMode:0xb6,SupportsStandaloneConstruction:true} ||
                native.Single(entry => entry.Id == EnemyId.Spark) is not { Handler: EnemyHandlerKind.Spark, CollisionMode: 0x96, SupportsStandaloneConstruction: true } ||
                native.Single(entry => entry.Id == EnemyId.PolsVoice) is not { Handler: EnemyHandlerKind.PolsVoice, CollisionMode: 0xa1, SupportsStandaloneConstruction: true } ||
                native.Count(entry => entry.Id == SeasonsEnemyId.Facade) != 2 ||
                native.Where(entry => entry.Id == SeasonsEnemyId.Facade).Any(entry => entry.SubId is not (0 or 1) || entry.Handler != EnemyHandlerKind.Facade || entry.CollisionMode != 0x0f) ||
                native.Single(entry => entry.Id == SeasonsEnemyId.Dodongo) is not { Handler: EnemyHandlerKind.Dodongo, CollisionMode: 0xc9 } ||
                native.Single(entry => entry.Id == EnemyId.Thwimp) is not { Handler: EnemyHandlerKind.Thwomp, CollisionMode: 0xa6 } ||
                native.Single(entry => entry.Id == EnemyId.Thwomp) is not { Handler: EnemyHandlerKind.Thwomp, CollisionMode: 0xa7 } ||
                native.Where(entry => entry.Id == 0x2a).Any(entry => entry.SubId is not (2 or 3) ||
                    entry.Handler != EnemyHandlerKind.GiantBladeTrap || entry.CollisionMode != 0xa5 || !entry.SupportsStandaloneConstruction) ||
                native.Where(entry => entry.Id == 0x50).Any(entry => entry.SubId is not (0 or 1) ||
                    entry.Handler != EnemyHandlerKind.FireballShooter || entry.CollisionMode != 0 || entry.SupportsCombatSource) ||
                native.Where(entry=>entry.Id==0x78).Any(entry=>entry.SubId is <0 or >3||entry.Handler!=EnemyHandlerKind.Aquamentus||entry.CollisionMode!=0xc8||entry.SupportsStandaloneConstruction) ||
                native.Where(entry=>entry.Id==0x35).Any(entry=>entry.SubId is <0 or >3||entry.Handler!=EnemyHandlerKind.Floormaster||entry.CollisionMode!=0x24||!entry.SupportsStandaloneConstruction) ||
                native.Where(entry=>entry.Id==0x70).Any(entry=>entry.SubId is not (0 or 1)||entry.Handler!=EnemyHandlerKind.BrotherGoriyas||entry.CollisionMode!=0x41||!entry.SupportsStandaloneConstruction) ||
                native.Single(entry=>entry.Id==0x0a) is not {Handler:EnemyHandlerKind.BoomerangMoblin,SubId:0,CollisionMode:0x91,SupportsStandaloneConstruction:true} ||
                native.Where(entry=>entry.Id==0x0e).Any(entry=>entry.SubId is < 0 or > 5 || entry.Handler!=EnemyHandlerKind.BladeTrap || entry.CollisionMode!=0x93 || !entry.SupportsStandaloneConstruction) ||
                native.Single(entry => entry.Id == 0x08) is not {Handler:EnemyHandlerKind.RiverZora,CollisionMode:0x0f,SupportsStandaloneConstruction:true} ||
                native.Single(entry => entry.Id == EnemyId.Buzzblob) is not { Handler: EnemyHandlerKind.BuzzBlob, CollisionMode: 0x9a, SupportsStandaloneConstruction: true } ||
                native.Single(entry => entry.Id == 0x43) is not {Handler:EnemyHandlerKind.Gel,CollisionMode:0xb1,SupportsStandaloneConstruction:true} ||
                native.Where(entry => entry.Id == 0x34).Any(entry=>entry.SubId is <0 or >1 || entry.Handler!=EnemyHandlerKind.Zol ||
                    entry.CollisionMode!=0x2a || !entry.SupportsStandaloneConstruction) ||
                native.Where(entry => entry.Id is 0x0c or 0x20 or 0x22).Any(entry => entry.SubId < 0 || entry.SubId > (entry.Id == 0x0c ? 2 : 1) ||
                    entry.Handler != EnemyHandlerKind.ArrowMoblin || !entry.SupportsStandaloneConstruction) ||
                native.Where(entry => entry.Id == 0x09).Any(entry => entry.SubId is < 0 or > 3 ||
                    entry.CollisionMode != 0x90 || !entry.SupportsStandaloneConstruction || entry.Handler != EnemyHandlerKind.Octorok) ||
                native.Where(entry => entry.Id == 0x32).Any(entry => entry.SubId is < 0 or > 1 ||
                    entry.CollisionMode != 0xa9 || !entry.SupportsCombatSource || entry.Handler != EnemyHandlerKind.Keese) ||
                native.Where(entry => entry.Id == 0x17).Any(entry => entry.SubId is < 0 or > 2 ||
                    entry.CollisionMode != 0x99 || !entry.SupportsStandaloneConstruction || entry.Handler != EnemyHandlerKind.Ghini) ||
                native.Single(entry => entry.Id == 2) is not { EnemyName: "ENEMY_GENERAL_ONOX", CollisionMode: 0x89 } ||
                native.Single(entry => entry.Id == 0x16) is not { Handler: EnemyHandlerKind.Beamos, CollisionMode: 0x00, SupportsStandaloneConstruction: true } ||
                !native.Single(entry => entry.Id == 0x54).EnemyName.Equals("ENEMY_BLAINO",StringComparison.Ordinal) ||
                native.Where(entry => entry.Id == 0x10).Any(entry => entry.SubId is < 0 or > 3 || entry.CollisionMode != 0x10 || entry.Handler != EnemyHandlerKind.Rope) ||
                native.Where(entry => entry.Id == 0x51 && entry.SubId != 0).Any(entry => entry.SubId is not (1 or 2 or 3) || entry.CollisionMode != 0x39 || entry.Handler != EnemyHandlerKind.Beetle),
                "Seasons debug identities must retain native handlers, collision modes and implemented common variants.");
        }
        int[] expectedDrops = seasons ? [0,1,2,3,4,5,6,7,8,9,0x0c,0x0d,0x0e,0x0f] : [0,1,2,3,4,5,6,7,8,9,0x0f];
        FailIf(!catalog.Drops.Select(entry => entry.SubId).SequenceEqual(expectedDrops),
            "Debug drop availability must preserve native unused masks and Seasons' ore rows.");
    }
}
