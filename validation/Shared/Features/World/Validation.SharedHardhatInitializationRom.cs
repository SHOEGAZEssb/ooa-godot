namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedHardhatInitializationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(5, 0xb4);
                else root._seasonsGameplay!.DebugTravel(4, 0x2b);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                foreach (bool scroll in new[] { false, true })
                {
                    world.Clear(); player.WarpTo(new(72, 152));
                    for (int index = 0; index < 2; index++)
                        room.SetPositionTileAndCollision(new(136 + index * 16, 72), 0xa0, 0, 0);
                    var native = SharedNativeEnemyReference(rooms, player, EnemyId.HardhatBeetle);
                    var rng = world.Random.CaptureState();
                    native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                    native[0xcd00] = scroll ? (byte)8 : (byte)1;
                    var adapters = new List<HardhatBeetleRoomEntity>();
                    for (int index = 0; index < 2; index++)
                    {
                        var position = new Vector2(136 + index * 16, 72);
                        var actor = new HardhatBeetleCharacter();
                        actor.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.HardhatBeetle, 0),
                            room, position, world.Random);
                        var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(EnemyId.HardhatBeetle, 0,
                            "hardhatBeetle.s").CombatSource(index, 0, "hardhatBeetle.s");
                        var adapter = new HardhatBeetleRoomEntity(actor, source, session.Sound.PlaySound);
                        world.EnemySlots.Bind(adapter, index); world.AddEntity(adapter); adapters.Add(adapter);
                        int slot = 0xd080 + index * 0x100;
                        native[slot] = 3; native[slot + 1] = EnemyId.HardhatBeetle;
                        native.Word(slot + 10, (int)position.Y * 256); native.Word(slot + 12, (int)position.X * 256);
                        FailIf(actor.Visible || actor.Initialized || actor.NativeStandardRandom is not null ||
                            actor.Health != native[slot + 0x29] || actor.Health != 0,
                            $"{game}: native state-zero allocation must not run initialization.");
                    }
                    if (scroll)
                    {
                        foreach (var adapter in adapters) adapter.PrepareForScreenTransition(new List<RoomEntitySpawn>());
                    }
                    else
                    {
                        new ApplicationValidationFixture(root).StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    }
                    native.AdvanceEnemies(world.FrameCounter);
                    for (int index = 0; index < adapters.Count; index++)
                    {
                        var actor = (HardhatBeetleCharacter)adapters[index].Node;
                        int slot = 0xd080 + index * 0x100;
                        FailIf(!actor.Initialized || native[slot + 4] != 8 || !actor.Visible ||
                            actor.NativeStandardRandom != native[slot + 0x3d] ||
                            actor.Health != native[slot + 0x29] || actor.Health == 0 ||
                            actor.Position != new Vector2(native.Word(slot+12), native.Word(slot+10)) / 256,
                            $"{game}: scroll={scroll} Hardhat {index} state {actor.Initialized}/{native[slot+4]}, visible {actor.Visible}, var3d {actor.NativeStandardRandom}/{native[slot+0x3d]}, XY {actor.Position}/{new Vector2(native.Word(slot+12), native.Word(slot+10))/256}, RNG {world.Random.CaptureState()}/{native[0xff94]},{native[0xff95]}.");
                    }
                    var initialized = world.Random.CaptureState();
                    FailIf(initialized.Rng1 != native[0xff94] || initialized.Rng2 != native[0xff95],
                        $"{game}: scroll={scroll} two Hardhat state-zero visits must consume the native two RNG draws.");
                    foreach (var adapter in adapters) adapter.PrepareForScreenTransition(new List<RoomEntitySpawn>());
                    var repeated = world.Random.CaptureState();
                    FailIf(repeated.Rng1 != initialized.Rng1 || repeated.Rng2 != initialized.Rng2 || repeated.Calls != initialized.Calls,
                        $"{game}: repeated presentation must not rerun enemyStandardUpdate state zero.");
                }
            });
    }
}
