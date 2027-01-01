namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsNonDungeonEnemyPlacementRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (group, room, season, expectedActors) in new (int, int, int, int)[] {
                (0, 0x77, 0, 4), (0, 0x69, 1, 3), (0, 0x69, 3, 0), (0, 0x76, 0, 2), (0, 0xeb, 0, 2), (0, 0xe0, 0, 1),
                (0, 0xa2, 1, 8), (0, 0xa2, 3, 3), (0, 0x26, 0, 4), (0, 0xb3, 0, 3),
                (0, 0xc0, 0, 1), (0, 0xc1, 0, 2), (0, 0xc2, 0, 1), (0, 0x41, 0, 3), (0, 0x41, 1, 0),
                (0, 0x68, 0, 3), (0, 0x62, 0, 1),
                (0, 0x16, 0, 5), (0, 0x1e, 1, 1),
                (0, 0x29, 0, 3), (0, 0x28, 0, 1), (0, 0x39, 0, 1), (0, 0x9d, 0, 2),
                (0, 0x0a, 0, 2), (0, 0x27, 0, 2),
                (0, 0xb9, 0, 2), (0, 0xb9, 1, 0), (0, 0xb9, 2, 2), (0, 0xb9, 3, 1),
                (1, 0x68, 0, 2), (5, 0xb7, 0, 5), (5, 0xbb, 0, 4),
                (0, 0xc5, 0, 2), (0, 0xc5, 1, 2), (0, 0xc5, 2, 2), (0, 0xd6, 2, 3), (0, 0xd6, 3, 3) })
            {
                s.Entities.ClearRecentEnemyDefeats();
                s.LoadRoom(room, season, spawn: false, group: group);
                var seed = s.Entities.Random.CaptureState();
                s.Entities.LoadRoom(group, s.Room, EnemyPlacementContext.FromWarpDestination(0xf0));
                bool dragonflies = group == 0 && room is 0xc5 or 0xd6;
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, dragonflies ? 0x53 : EnemyId.Octorok);
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                native.GeneratePlacementBuffer();
                native[0xcc32] = (byte)season;
                native[0xcd00] = 0;
                native[0xcc4a] = 0xf0; // screen warp excludes the south edge.
                for (int address = 0xcec0; address < 0xcee0; address++) native[address] = 0;
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                string where = $"Seasons ${group:x}:${room:x2}, season ${season:x2}";
                int actors = 0;
                for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
                {
                    int at = 0xd080 + slot * 256;
                    var actor = s.Entities.EnemySlots.At(slot)?.PresentationNode;
                    FailIf(s.Entities.EnemySlots.IsReserved(slot) != (native[at] != 0),
                        $"{where}: ENEMY slot ${slot:x2} allocation differs.");
                    if (native[at] == 0) continue;
                    bool implemented = native[at + 1] switch
                    {
                        0x08 => actor is RiverZoraCharacter,
                        0x09 => actor is OctorokCharacter,
                        0x0b => actor is LeeverCharacter { InitializationPending: true, Visible: false } leever &&
                            leever.Record.SubId == native[at + 2] && leever.Record.AssetRoot == s.Rooms.AssetRoot,
                        0x0d => actor is LynelCharacter { InitializationPending: true, Visible: false } lynel &&
                            lynel.Record.SubId == native[at + 2] && lynel.Record.AssetRoot == s.Rooms.AssetRoot,
                        0x17 => actor is GhiniCharacter,
                        0x18 => actor is BuzzBlobCharacter,
                        0x1e => actor is PiranhaCharacter { InitializationPending: true, Visible: false },
                        0x20 => actor is ArrowMoblinCharacter,
                        0x2d => actor is PodobooTowerCharacter,
                        0x32 => actor is KeeseCharacter,
                        0x34 => actor is ZolCharacter,
                        0x25 => actor is GopongaFlowerCharacter,
                        0x30 => actor is TektiteCharacter,
                        0x3a => actor is WaterTektiteCharacter,
                        0x41 => actor is CrowCharacter { InitializationPending: true, Visible: false, Record.SubId: 1 },
                        0x48 => actor is SwordEnemyCharacter { InitializationPending: true, Visible: false } darknut &&
                            darknut.Record.SubId == native[at + 2] && darknut.Record.AssetRoot == s.Rooms.AssetRoot,
                        0x45 => actor is PincerCharacter,
                        0x53 => actor is DragonflyCharacter { InitializationPending: true, Visible: false },
                        0x1b => actor is SpinyBeetleCharacter { InitializationPending: true } beetle &&
                            beetle.Record.SubId == native[at + 2],
                        0x3e => actor is PeahatCharacter,
                        _ => throw new InvalidOperationException($"{where}: unexpected ENEMY ${native[at + 1]:x2} or actor {actor}.")
                    };
                    if (!implemented) continue;
                    actors++;
                    FailIf(actor!.Position != new Vector2(native[at + 13], native[at + 11]),
                        $"{where}: slot ${slot:x2} position {actor.Position}, retail ({native[at + 13]}, {native[at + 11]}).");
                }
                FailIf(actors != expectedActors, $"{where}: expected {expectedActors} active monster placements, got {actors}.");
                // RoomInitialized loads common graphics after the parser.
                // The native A-item display overwrites the first seven scratch bytes.
                native.InitializeHud(s.Inventory.HealthQuarters, s.Inventory.Rupees);
                native.LoadCommonGraphics();
                for (int address = 0xcec0; address < 0xcee0; address++)
                    FailIf(s.Memory.ReadWramByte(address) != native[address], $"{where}: placement scratch ${address:x4} differs: runtime {s.Memory.ReadWramByte(address):x2}, native {native[address]:x2}.");
                if (dragonflies)
                    CheckSeasonsDragonflies(s, app, native, seed.Calls, season, expectedActors);
                else app.Step(2, Vector2.Zero);
            }
        }
        finally { root.Free(); }
    }

    private static void CheckSeasonsDragonflies(SeasonsGameplaySession s, ApplicationValidationFixture app,
        BraceletRom native, int initialCalls, int season, int count)
    {
        int subId = s.Room.Id == 0xc5 ? 0 : 2;
        string where = $"Seasons $0:${s.Room.Id:x2} ENEMY $53:${subId:x2} season ${season:x2}";
        bool sawShadow = false;
        // Isolate the enemy pass from village NPCs. State zero still runs with enemies frozen.
        s.Link.BeginCutsceneControl();
        s.DisabledObjects = native[0xcc8a] = 0x06;
        int update = 0;
        void Compare()
        {
            update++;
            native.AdvanceEnemies(s.Entities.FrameCounter);
            var random = s.Entities.Random.CaptureState();
            FailIf(s.Entities.RoomEnemyCount != count || native[0xcdd1] != count ||
                random.Calls - initialCalls != native.RandomCalls || random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95],
                $"{where} update {update}: count {s.Entities.RoomEnemyCount}/{native[0xcdd1]}, RNG draws {random.Calls - initialCalls}/{native.RandomCalls}.");
            for (int slot = 0; slot < count; slot++)
            {
                int at = 0xd080 + slot * 256;
                var actor = s.Entities.EnemySlots.At(slot)?.PresentationNode as DragonflyCharacter;
                string context = $"{where} update {update}, slot ${slot:x2}";
                FailIf(s.Entities.EnemySlots.IsReserved(slot) != (native[at] != 0) || (actor != null) != (season == 2),
                    $"{context}: only autumn retains an occupied slot after dragonfly_state0.");
                if (actor is null) continue;
                bool shadow = native.QueuesTerrainShadow(at);
                sawShadow |= shadow;
                FailIf(actor.TerrainShadowDrawn != shadow,
                    $"{context}: dragonfly shadow {actor.TerrainShadowDrawn}/{shadow}.");
                var position = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                FailIf((int)actor.State != native[at + 4] || actor.Counter != native[at + 6] ||
                    actor.Angle != native[at + 9] || actor.Speed != native[at + 16] || actor.Position != position,
                    $"{context}: state ${(int)actor.State:x2}/${native[at+4]:x2}, counter {actor.Counter}/{native[at+6]}, angle {actor.Angle}/{native[at+9]}, speed {actor.Speed}/{native[at+16]}, XY {actor.Position}/{position}.");
                // enemy53Animations points at $76b6/$76be, each frame advances the pointer three bytes.
                int pointer = (actor.AnimationIndex == 0 ? 0x76b6 : 0x76be) + (actor.AnimationFrame + 1) * 3;
                FailIf(!actor.Visible || actor.CollisionEnabled || native[at + 0x24] != 0x53 ||
                    actor.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex || native[at + 0x1a] != 0xc1 ||
                    ((ITerrainShadowSource)actor).TerrainShadowZHigh != unchecked((sbyte)native[at + 15]) ||
                    native[at + 0x1c] != subId || actor.Animation.CurrentTextureForPalette(subId) != actor.CurrentDrawTexture ||
                    actor.AnimationParameter != native[at + 0x21] || pointer != native.Word(at + 0x22),
                    $"{context}: collision, priority, height, palette or animation ${pointer:x4}/${native.Word(at+0x22):x4} differs.");
                if (s.Room.Id == 0xd6 && slot == 0 && update == 4)
                {
                    // Stage one boundary after native direction selection. Each blocked phase
                    // must end immediately without moving or applying the braking decrement.
                    actor.Position = actor.Angle switch
                    {
                        0x08 => new(159, 64),
                        0x18 => new(0, 64),
                        > 0x08 and < 0x18 => new(80, 127),
                        _ => new(80, 0)
                    };
                    native.Word(at + 10, (int)actor.Position.Y << 8);
                    native.Word(at + 12, (int)actor.Position.X << 8);
                }
                if (s.Room.Id == 0xd6 && slot == 0 && update == 7)
                    FailIf(actor.State != DragonflyState.Resting || actor.Speed != 0x50,
                        $"{context}: expected state $05 at speed $50 after three blocked probes.");
            }
        }
        bool batched = s.Room.Id == 0xd6;
        app.Step(3, Vector2.Zero, batched: batched, afterUpdate: Compare);
        s.DisabledObjects = native[0xcc8a] = 0x02;
        if (season == 2) app.Step(450, Vector2.Zero, batched: batched, afterUpdate: Compare);
        FailIf(sawShadow != (season == 2), $"{where}: expected dragonfly shadows only in autumn.");
        s.DisabledObjects = 0;
        s.Link.EndCutsceneControl();
    }
}
