namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDragonflyScrollRom()
    {
        const int source = 0xc6, destination = 0xc5, dragonfly = 0x53, autumn = 2;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var graphics = new ScreenTransitionGraphicsDatabase(s.Rooms.AssetRoot);
            int Unique(OracleRoomData room) => graphics.ForTileset(room.TilesetId, room.TilesetStateModifier).Unique;
            foreach (int season in new[] { autumn, 1 })
            {
                // Isolate incoming allocations. The west edge enters the same Horon room pack.
                s.LoadRoom(source, season, spawn: false);
                int outgoing = Unique(s.Room);
                var edge = Enumerable.Range(1, 6).Select(row => new Vector2(6, row * 16 + 8))
                    .First(point => !s.Link.World.Collides(point) && s.Link.World.GetActiveTerrain(point).Terrain.Hazard == HazardType.None);
                s.Link.WarpTo(edge);
                s.Link.Face(Vector2I.Left);
                var rom = SharedNativeEnemyReference(s.Rooms, s.Link, dragonfly);
                var seed = s.Entities.Random.CaptureState();
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                app.Step(1, Vector2.Left);
                string where = $"Seasons $0:$c6 -> $0:$c5 $53:$00 season ${season:x2}";
                FailIf(!s.Transitions.ScrollActive || s.Room.Id != destination,
                    $"{where}: walking west from {edge} failed at {s.Link.Position}.");
                var scroll = new ScrollRom(false, 3, (int)(s.Link.PrecisePosition.X * 256),
                    (int)(s.Link.PrecisePosition.Y * 256), Unique(s.Room), outgoing, OracleGame.Seasons);
                rom.BeginScroll();
                rom.CopyRoom(s.Room);
                rom[0xcc30] = destination;
                rom[0xcc32] = (byte)season;
                rom[0xcd02] = rom[0xd008] = 3;
                rom.GeneratePlacementBuffer();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, destination));
                int before = rom.RandomCalls, frame = 0;
                Compare();
                app.StepLogicalUpdates(s.Transitions.ScrollTotalFrames, Vector2.Zero, afterUpdate: () =>
                {
                    frame++;
                    rom.AdvanceEnemies(s.Entities.FrameCounter);
                    scroll.Update();
                    Compare();
                });
                FailIf(s.Scrolling || scroll[0xcd04] != 2, $"{where}: scroll did not finish.");

                void Compare()
                {
                    var random = s.Entities.Random.CaptureState();
                    string at = $"{where} update {frame}";
                    FailIf(s.Transitions.ScrollActive != (scroll[0xcd04] != 2) ||
                        s.Entities.RoomEnemyCount != rom[0xcdd1] || rom[0xcdd1] != 2 ||
                        random.Calls - seed.Calls != rom.RandomCalls || random.Rng1 != rom[0xff94] || random.Rng2 != rom[0xff95] ||
                        frame == 1 && rom.RandomCalls - before != 2,
                        $"{at}: enemies {s.Entities.RoomEnemyCount}/{rom[0xcdd1]}, draws {random.Calls - seed.Calls}/{rom.RandomCalls}, preload {rom.RandomCalls - before}.");
                    for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
                    {
                        int address = 0xd080 + slot * 256;
                        var actor = s.Entities.EnemySlots.At(slot)?.PresentationNode as DragonflyCharacter;
                        bool occupied = rom[address] != 0;
                        bool visible = (rom[address + 0x1a] & 0x80) != 0;
                        FailIf(s.Entities.EnemySlots.IsReserved(slot) != occupied || (actor != null) != occupied ||
                            occupied != (slot < 2 && (frame == 0 || season == autumn)) ||
                            actor != null && (rom[address + 1] != dragonfly || actor.Visible != visible ||
                                (int)actor.State != rom[address + 4] ||
                                actor.InitializationPending != (rom[address + 4] == 0) ||
                                actor.Position != new Vector2(rom[address + 13], rom[address + 11])),
                            $"{at} slot ${slot:x2}: occupied {occupied}, visible {actor?.Visible}/{visible}, state {actor?.State}/{rom[address+4]}, position {actor?.Position}/({rom[address+13]},{rom[address+11]}).");
                    }
                }
            }
        }
        finally { root.Free(); }
    }
}
