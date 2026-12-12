namespace Oracles;

public sealed partial class ValidationRoot
{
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
                (1, 0x68, 0, 2), (5, 0xb7, 0, 4), (5, 0xbb, 0, 4) })
            {
                s.Entities.ClearRecentEnemyDefeats();
                s.LoadRoom(room, season, spawn: false, group: group);
                var seed = s.Entities.Random.CaptureState();
                s.Entities.LoadRoom(group, s.Room, EnemyPlacementContext.FromWarpDestination(0xf0));
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.Octorok);
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                native.GeneratePlacementBuffer();
                native[0xcc32] = (byte)season;
                native[0xcd00] = 0;
                native[0xcc4a] = 0xf0; // Screen warp excludes the south edge.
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
                        0x17 => actor is GhiniCharacter,
                        0x18 => actor is BuzzBlobCharacter,
                        0x20 => actor is ArrowMoblinCharacter,
                        0x2d => actor is PodobooTowerCharacter,
                        0x32 => actor is KeeseCharacter,
                        0x34 => actor is ZolCharacter,
                        0x25 => actor is GopongaFlowerCharacter,
                        0x30 => actor is TektiteCharacter,
                        0x3a => actor is WaterTektiteCharacter,
                        0x45 => actor is PincerCharacter,
                        0x1b when actor is null => false,
                        _ => throw new InvalidOperationException($"{where}: unexpected ENEMY ${native[at + 1]:x2} or actor {actor}.")
                    };
                    if (!implemented) continue;
                    actors++;
                    FailIf(actor!.Position != new Vector2(native[at + 13], native[at + 11]),
                        $"{where}: slot ${slot:x2} position {actor.Position}, retail ({native[at + 13]}, {native[at + 11]}).");
                }
                FailIf(actors != expectedActors, $"{where}: expected {expectedActors} active monster placements, got {actors}.");
                for (int address = 0xcec0; address < 0xcee0; address++)
                    FailIf(s.Memory.ReadWramByte(address) != native[address], $"{where}: placement scratch ${address:x4} differs.");
                app.Step(2, Vector2.Zero);
            }
        }
        finally { root.Free(); }
    }
}
