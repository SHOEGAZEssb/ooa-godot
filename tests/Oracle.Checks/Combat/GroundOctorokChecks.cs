using System.Security.Cryptography;
using Oracle.Core;

internal static class GroundOctorokChecks
{
    internal static void Verify(string directory, bool verifyShield = false)
    {
        Verify(Game.Ages, new(0, 0x64), 1, 162, "87baba4675835162168a559362c9b801166c2cbec4a6e63a19316a84dda1c485");
        Verify(Game.Seasons, new(0, 0xd4), 2, 67, "4f9721d44408bdd6b377103e19ca057ba0d881c24711b9abf352e5f8697984e8");

        void Verify(Game game, LayoutAddress room, int expectedCount, int firstShot, string expectedHash)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var roomTilesets = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(roomTilesets, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layouts = LayoutPack.Read(layoutBytes, game);
            var layout = layouts.Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, false);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var artBytes = Open("orok", "-ground-octorok");
            var art = GroundOctorokArtwork.Read(artBytes, game);
            using var walkingBytes = Open("orwk");
            using var edgesBytes = Open("orst");
            using var warpBytes = Open("orwp");
            var walking = GroundWalking.Read(walkingBytes, game);
            var edges = OverworldEdges.Read(edgesBytes, game);
            var warps = WarpCatalog.Read(warpBytes, game);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            var start = new WalkingPosition(0x8800, 0x6800);

            if (verifyShield)
            {
                VerifyShield();
                VerifyWalkableShield();
                return;
            }

            var random = new OracleRandom(0x5070);
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, start);
            walk.EnableEnemiesWithArrival((_, _, _) => Admit(random), default);
            var group = walk.Enemies ?? throw new InvalidDataException($"{game} {room}: Octorok room was not admitted.");
            Check(group.Octoroks.Count == expectedCount && group.EnemyCount == expectedCount, "wrong actor count");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            Span<byte> noPart = stackalloc byte[9];
            noPart.Clear();
            for (var tick = 1; tick <= 205; tick++)
            {
                walk.Tick(DPad.None);
                Check(walk.Position == start && walk.Vitality.Health == 12, $"the motion fixture changed Link on update {tick}");
                Check(group.Octoroks.Any(actor => actor.StoneRequested) == (tick == firstShot), $"unexpected shot on update {tick}");
                trace.Write(random.State);
                foreach (var actor in group.Octoroks)
                {
                    trace.Write(actor.State);
                    trace.Write(actor.Timer);
                    trace.Write((byte)actor.Facing);
                    trace.Write(actor.Angle);
                    trace.Write(actor.WalkTimer);
                    trace.Write(art.Key(actor.Facing, actor.Pose));
                    trace.Write((byte)actor.PoseRemaining);
                    trace.Write(actor.Position.Y);
                    trace.Write(actor.Position.X);
                }
                var shot = group.OctorokStones.SingleOrDefault();
                for (var slot = 0; slot < RoomPartSlots.Capacity; slot++)
                {
                    if (shot is not null && shot.Slot == slot)
                    {
                        trace.Write(shot.State);
                        trace.Write((byte)shot.BounceRemaining);
                        trace.Write(shot.Angle);
                        trace.Write(shot.Position.Y);
                        trace.Write(shot.Position.X);
                        trace.Write(shot.Z);
                    }
                    else
                        trace.Write(noPart);
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(hash == expectedHash, $"native cohort and stone trace differs: {hash}.");
            VerifyScroll();

            // Make the same body and stone contacts as the original probes, independently of motion replay.
            VerifyHit(projectile: false);
            VerifyHit(projectile: true);

            var combat = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, start);
            var counters = Enumerable.Repeat(byte.MaxValue, GashaGrowth.SpotCount).ToArray();
            counters[0] = 19;
            combat.RestoreGashaPlots(1, counters);
            using var drops = Open("orir");
            combat.EnableEncounterOpenings(_ => null, motion, new OracleRandom(0x5070), default,
                ItemDropRules.Read(drops, game), [GameplayProgress.OpeningStoryComplete]);
            combat.EnableEnemiesWithArrival((_, _, _) => Admit(new OracleRandom(0x5070)), default);
            combat.Tick(DPad.None);
            var enemy = combat.Enemies!.Octoroks[0];
            combat.Enemies.ResolveCombat(new(enemy.Position, 3, 3, 2), start, null, combat.Vitality,
                new RoomWeaponContact(), darknutContactAllowed: true);
            Check(enemy.Health == 0, "fixture did not deliver the lethal sword strike");
            for (var tick = 0; tick < 60; tick++)
                combat.Tick(DPad.None);
            var growth = combat.CaptureProgress();
            Check(growth.GashaKills[0] == 20 && growth.GashaKills.Skip(1).All(value => value == byte.MaxValue),
                "one enemy death counts exactly once, with native saturation");
            Check(GameplayProgress.Decode(growth.Encode(), game).GashaKills.SequenceEqual(growth.GashaKills),
                "death count survives a save round-trip");
            Check(growth.GashaRewards.Maturity == 3, "the original combat prize quality rises by three");
            var withoutMaturity = new GameplayProgress(game, growth.Landing, growth.StoryFlags, growth.Rooms,
                growth.Inventory, growth.Dungeons, growth.Trees, growth.Hero, growth.GashaKills);
            var legacy = withoutMaturity.Encode()[..^GashaGrowth.SpotCount];
            legacy[4] = 1;
            var old = GameplayProgress.Decode(legacy, game);
            Check(old.Hero.PlantedSoil == 1 && old.GashaKills.All(value => value == 0),
                "older saves retain planted plots and begin with zero counters");

            RoomEnemyActors Admit(OracleRandom rng) => RoomEnemyActors.Admit(room, actors.Select(room.Group, room.Index),
                motion, collisions, rng, enableGroundOctoroks: true);

            void VerifyScroll()
            {
                var reverse = game == Game.Seasons;
                var neighbor = new LayoutAddress(0, (byte)(room.Index + (reverse ? -1 : 1)));
                var neighborTileset = reverse ? tilesets.SeasonsRoom(0, neighbor.Index, Season.Spring) : tilesets.AgesRoom(0, neighbor.Index);
                using var neighborProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(neighborTileset)}");
                var (neighborCollision, neighborTerrain) = MetatileProperties.Read(neighborProps, game, neighborTileset)
                    .Compose(layouts.Get(neighborTileset.Layout), false);
                var next = new LogicalRoomGround(neighbor, neighborTileset.Tileset, neighborCollision, neighborTerrain);

                foreach (var entering in new[] { false, true })
                {
                    var left = reverse != entering;
                    var direction = left ? DPad.Left : DPad.Right;
                    var initial = entering ? next : ground;
                    var seed = new OracleRandom(0x5070);
                    var play = new LogicalRoomWalk(walking, edges, warps,
                        address => address == ground.Address ? ground : address == next.Address ? next : null,
                        initial, new((ushort)(left ? 0x0800 : 0x9800), 0x6800));
                    var admissions = 0;
                    play.EnableEnemiesWithArrival((current, arrival, defeated) =>
                    {
                        admissions++;
                        return RoomEnemyActors.Admit(current.Address,
                            actors.Select(current.Address.Group, current.Address.Index), motion, current.Collision,
                            seed, arrival.Edge, defeated, enableGroundOctoroks: true);
                    }, default);
                    play.Tick(DPad.None);
                    for (var tick = 0; tick < 60 && play.Scrolling is null; tick++)
                        play.Tick(direction);
                    Check(play.Scrolling is not null && admissions == 2, "scroll did not prepare the arriving room's cast once");
                    var visible = (entering ? play.IncomingEnemies : play.Enemies)!.Octoroks;
                    Check(visible.Count == expectedCount && visible.All(octorok => octorok.Visible), "red Octorok sprites missing on their side of the scroll");
                    var positions = visible.Select(actor => (actor.Position, actor.Pose, actor.Timer)).ToArray();
                    var rngDuringScroll = seed.State;
                    for (var tick = 0; tick < 20; tick++)
                        play.Tick(direction);
                    Check(visible.Select(actor => (actor.Position, actor.Pose, actor.Timer)).SequenceEqual(positions) &&
                          seed.State == rngDuringScroll && play.Vitality.Health == 12, "scrolling advanced enemy AI or allowed contact");
                    var arriving = play.IncomingEnemies;
                    for (var tick = 0; tick < 60 && play.Scrolling is not null; tick++)
                        play.Tick(direction);
                    Check(play.Room.Address == (entering ? room : neighbor) && play.IncomingEnemies is null &&
                          ReferenceEquals(arriving, play.Enemies) && admissions == 2, "scroll reloaded enemy state instead of handing off the staged actors");
                }
            }

            void VerifyHit(bool projectile)
            {
                var enemies = Admit(new OracleRandom(0x5070));
                var updates = projectile ? firstShot + 8 : 1;
                for (var tick = 1; tick <= updates; tick++)
                    enemies.Tick(tick, start, collisions.Tiles);
                var contact = projectile ? enemies.OctorokStones.Single().Position : enemies.Octoroks[0].Position;
                var target = new WalkingPosition((ushort)((contact.X & 0xff00) + 0x600), (ushort)(contact.Y & 0xff00));
                var link = new LinkVitality();
                enemies.ResolveCombat(default, target, null, link, new RoomWeaponContact(), darknutContactAllowed: true);
                Check(link.PendingDamage == (projectile ? 0xfc : 0xfe) && link.Invulnerability == 0x22 &&
                    link.KnockbackAngle == 8 && link.Knockback == 0x0f, "contact response differs");
                enemies.Tick(updates + 1, target, collisions.Tiles);
                Check(!projectile || !enemies.OctorokStones.Any(), "stone survived a hit on Link");
            }

            void VerifyShield()
            {
                // Both native rooms fire the same stone with the original RNG;
                // select the collision instant independently of player movement.
                var cases = new[] { (3, ItemButtons.B, true, true), (1, ItemButtons.B, true, false),
                    (3, ItemButtons.None, true, false), (3, ItemButtons.B, false, false) };
                foreach (var (facing, held, usable, blocked) in cases)
                {
                    var enemies = Admit(new OracleRandom(0x5070));
                    for (var tick = 1; tick <= firstShot + 8; tick++)
                        enemies.Tick(tick, start, collisions.Tiles);
                    var stone = enemies.OctorokStones.Single();
                    var origin = stone.Position;
                    var target = new WalkingPosition((ushort)(origin.X + 0x600), (ushort)(origin.Y + 0x600));
                    var equipment = new ItemInventory();
                    equipment.Grant(InventoryItem.Shield, 1);
                    var shield = ShieldGuard.FromInput(equipment, held, target, facing, usable);
                    var link = new LinkVitality();
                    enemies.ResolveCombat(default, target, null, link, new RoomWeaponContact(), true, shield);
                    enemies.Tick(firstShot + 9, target, collisions.Tiles);
                    if (blocked)
                    {
                        Check(link.PendingDamage == 0 && link.Invulnerability == 0 && link.Knockback == 0,
                            "shield block applied damage or recoil to Link");
                        Check(stone.Active && stone.ShieldDeflected && stone.State == 3 && stone.Angle == 24 &&
                            stone.BounceRemaining == 32 && stone.Position == origin, "shield didn't start the native rebound");
                        enemies.Tick(firstShot + 10, target, collisions.Tiles);
                        Check(stone.Position.X == origin.X - 0x40 && stone.Z == -0xe0, "rebound fraction or height differs");
                    }
                    else
                    {
                        Check(link.PendingDamage == 0xfc && link.KnockbackAngle == 12 && link.Knockback == 15 &&
                            link.Invulnerability == 34 && !stone.Active, "a missed block didn't match native contact");
                    }
                }
            }

            void VerifyWalkableShield()
            {
                var spawn = RoomTileState.CellCenter(game == Game.Ages ? 0x56 : 0x12);
                var play = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, spawn);
                var seed = new OracleRandom(game == Game.Ages ? (ushort)0x5070 : (ushort)0x7007);
                play.EnableGroundEffects(initialFacing: 2);
                play.EnableEnemiesWithArrival((_, _, _) => Admit(seed), default);
                play.Inventory.Grant(InventoryItem.Shield, 1);
                var blockUpdate = game == Game.Ages ? 169 : 60;
                for (var tick = 1; tick <= blockUpdate; tick++)
                {
                    var direction = game == Game.Ages
                        ? tick <= 16 ? DPad.Down : tick <= 20 ? DPad.Right : tick == 21 ? DPad.Left : DPad.None
                        : tick <= 8 ? DPad.Right : DPad.None;
                    play.Tick(direction, direction == DPad.None ? ItemButtons.B : ItemButtons.None);
                    Check(play.Vitality.Health == 12, $"took damage before a walkable block on update {tick}");
                    var blocked = play.Enemies?.OctorokStones.SingleOrDefault(stone => stone.ShieldDeflected);
                    Check((blocked is not null) == (tick == blockUpdate), $"unexpected walkable shield block on update {tick}");
                    if (blocked is not null)
                        Check(blocked.Angle == (game == Game.Ages ? 24 : 8) && blocked.BounceRemaining == 32,
                            "walkable shield rebound differs");
                }
                var expected = game == Game.Ages ? new WalkingPosition(0x6b00, 0x6800) : new WalkingPosition(0x3000, 0x1800);
                Check(play.Position == expected, $"natural approach reached {play.Position}, expected {expected}");
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {room}: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
