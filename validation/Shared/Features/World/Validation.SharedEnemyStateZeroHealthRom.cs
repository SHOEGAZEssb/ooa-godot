namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedEnemyStateZeroHealthRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game,(root,batched)=>
            {
                if(game==OracleGame.Ages)root.LoadDebugRoom(5,0xb4);
                else root._seasonsGameplay!.DebugTravel(4,0x2b);
                var session=root._gameplaySession!;
                var world=session.Entities;
                var player=root._scene.Player;
                var rooms=session.Rooms;
                var room=rooms.CurrentRoom;
                var app=new ApplicationValidationFixture(root);
                // Ages has no imported circular trap placement. Exercise the
                // actual game-specific variant catalog rather than inventing one.
                var registered=new EnemyHandlerRegistry(rooms.AssetRoot).Handlers
                    .Where(entry=>(entry.Id==EnemyId.BladeTrap || entry.Id==EnemyId.Leever || entry.Id==0x40 || entry.Handler==EnemyHandlerKind.SwordEnemy) && entry.SupportsStandaloneConstruction)
                    .OrderBy(entry=>entry.Id).ThenBy(entry=>entry.SubId).Select(entry=>((int)entry.Id,(int)entry.SubId));
                foreach(var (id,sub) in new (int,int)[]{(8,0),(0x31,0),(EnemyId.WaterTektite,0),(EnemyId.GopongaFlower,0),(EnemyId.SpikedBeetle,0),(EnemyId.PodobooTower,0)}.Concat(registered).Concat(game == OracleGame.Ages ? [(EnemyId.Gibdo, 0),(EnemyId.Bubble,0),(0x55,0)] : Array.Empty<(int, int)>()))
                foreach(bool scroll in new[]{false,true})
                {
                    world.Clear();player.WarpTo(new(72,104));
                    // Each native reference begins with a fresh residency
                    // page. Don't carry leases between independent variants.
                    world.ObjectGraphics.ClearResidentHeaders();
                    rooms.RuntimeState.SetField("wLoadedObjectGfxIndex",0);
                    var position=sub==3 && id==0x0e?new Vector2(32,0x44):new Vector2(104,72);
                    room.SetPositionTileAndCollision(position,0xa0,0,0);
                    var seed=world.Random.CaptureState();
                    var native=SharedNativeEnemyReference(rooms,player,id);
                    const int slot=0xd080;
                    native[slot]=3;native[slot+1]=(byte)id;native[slot+2]=(byte)sub;
                    native.Word(slot+10,(int)position.Y*256);native.Word(slot+12,(int)position.X*256);
                    native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;native[0xcd00]=scroll?(byte)8:(byte)1;
                    FailIf(!world.TrySpawnEnemy(id,sub,position,"Native state-zero allocation proof",out var error),error);
                    var adapter=world.EnemySlots.Resolve(0)!;
                    var actor=(EnemyCharacter)adapter.Node;
                    if (id == EnemyId.Leever)
                    {
                        var source = ((INativeEnemySlotIdentity)adapter).Source;
                        FailIf(actor is not LeeverCharacter leever || leever.Record.Id != id || leever.Record.SubId != sub ||
                            leever.Record.AssetRoot != rooms.AssetRoot ||
                            source is not { } descriptor || descriptor.Id != id || descriptor.SubId != sub ||
                            descriptor.AssetRoot != rooms.AssetRoot || descriptor.CountsAsEnemy ||
                            !descriptor.Source.StartsWith("Native state-zero allocation proof", StringComparison.Ordinal) ||
                            world.RoomEnemyCount != 0 || !actor.Position.IsEqualApprox(position),
                            $"{game}: standalone Leever must preserve its imported variant, spawn origin, uncounted source and allocated slot.");
                    }
                    string at=$"{game} ENEMY${id:x2}:${sub:x2} scroll={scroll}, batch={batched}";
                    FailIf(actor.Health!=native[slot+0x29] || actor.Visible || !actor.InitializationPending ||
                        actor.NativeStandardRandom is not null || world.Random.Calls!=seed.Calls,
                        at+": allocation must not publish properties, visibility or consume state-zero RNG.");
                    if(scroll)
                        ((IScreenTransitionPreloadRoomEntity)adapter).PrepareForScreenTransition(new List<RoomEntitySpawn>());
                    else app.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
                    native.AdvanceEnemies(world.FrameCounter);
                    var actual=world.Random.CaptureState();
                    FailIf(actor.InitializationPending || native[slot+4]==0 ||
                        actor.Health!=native[slot+0x29] || actor.Visible!=((native[slot+0x1a]&128)!=0) ||
                        actor.NativeStandardRandom!=native[slot+0x3d] ||
                        actual.Rng1!=native[0xff94] || actual.Rng2!=native[0xff95] ||
                        actual.Calls-seed.Calls!=native.RandomCalls,
                        at+$": first visit health={actor.Health}/{native[slot+0x29]}, visible={actor.Visible}/{(native[slot+0x1a]&128)!=0}, seed={actor.NativeStandardRandom}/{native[slot+0x3d]}, calls={actual.Calls-seed.Calls}/{native.RandomCalls}.");
                    if (actor is WizzrobeCharacter or BubbleCharacter or CandleCharacter)
                        FailIf(actor.Animation.RemainingUpdates != native[slot+0x20] ||
                            actor.AnimationParameter != native[slot+0x21] ||
                            actor is WizzrobeCharacter && actor.Animation.NativeAnimationPointer != native.Word(slot + 0x22),
                            at+": first visit must publish the original animation counter and parameter.");
                    ((IScreenTransitionPreloadRoomEntity)adapter).PrepareForScreenTransition(new List<RoomEntitySpawn>());
                    var repeated=world.Random.CaptureState();
                    FailIf(repeated.Rng1!=actual.Rng1 || repeated.Rng2!=actual.Rng2 || repeated.Calls!=actual.Calls ||
                        repeated.PlacementIndex!=actual.PlacementIndex || repeated.PlacementBufferReady!=actual.PlacementBufferReady ||
                        repeated.LastResult!=actual.LastResult || !repeated.PlacementBuffer.SequenceEqual(actual.PlacementBuffer),
                        at+": presentation must not repeat native initialization.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedPincerStateZeroHealthRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                // Published spawner placements in both original room streams.
                if (game == OracleGame.Ages) root.LoadDebugRoom(5, 0x57);
                else root._seasonsGameplay!.LoadRoom(0xc0, 0);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                Vector2 position = game == OracleGame.Ages ? new(136, 56) : new(104, 104);
                // Controlled native mounted threshold fixture, using the original
                // Pincer origin and a traversable floor before either CPU runs.
                Vector2 approach = position + new Vector2(-4.25f, -34.25f);
                var room = rooms.CurrentRoom;
                var types = TilePropertyDatabase.For(rooms.AssetRoot);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                for (int dy = -16; dy <= 16; dy += 16)
                for (int dx = -16; dx <= 16; dx += 16)
                    room.SetPositionTileAndCollision(approach + new Vector2(dx, dy), floor, 0, 0);
                player.WarpTo(game == OracleGame.Ages ? new(184, 56) : new(40, 40));
                var seed = world.Random.CaptureState();
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Pincer);
                const int address = 0xd080;
                native[address] = 3; native[address + 1] = EnemyId.Pincer;
                native.Word(address + 10, (int)position.Y * 256); native.Word(address + 12, (int)position.X * 256);
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                FailIf(!world.TrySpawnEnemy(EnemyId.Pincer, 0, position, "Original Pincer spawner placement", out var error), error);
                var parent = (PincerCharacter)world.EnemySlots.Resolve(0)!.Node;
                FailIf(parent.Health != native[address + 0x29] || parent.NativeStandardRandom is not null ||
                    !parent.InitializationPending || world.Random.Calls != seed.Calls,
                    $"{game}: Pincer allocation must retain state zero, zero health and unchanged RNG until dispatch.");
                var app = new ApplicationValidationFixture(root);
                for (int step = 0; step < 3; step++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceEnemies(world.FrameCounter);
                    for (int slot = 0; slot < 16; slot++)
                    {
                        int at = address + slot * 256;
                        var actual = world.EnemySlots.Resolve(slot)?.Node as PincerCharacter;
                        FailIf((actual is not null) != (native[at] != 0), $"{game}: Pincer slot {slot} allocation differs at step {step}.");
                        if (actual is null) continue;
                        FailIf(actual.Record.SubId != native[at + 2] || actual.State != native[at + 4] ||
                            actual.Health != native[at + 0x29] || (native[at + 4] == 0
                                ? actual.NativeStandardRandom is not null || native[at + 0x3d] != 0
                                : actual.NativeStandardRandom != native[at + 0x3d]),
                            $"{game}: Pincer slot {slot}: native initialization/state/health/RNG differs at step {step}.");
                    }
                    var now = world.Random.CaptureState();
                    FailIf(now.Rng1 != native[0xff94] || now.Rng2 != native[0xff95] || now.Calls - seed.Calls != native.RandomCalls,
                        $"{game}: Pincer producer/child dispatch RNG order differs at step {step}.");
                }
                // Native objectCheckLinkWithinDistance reads the unprojected
                // D0 pose before the late rider copy, not the new D1 centre.
                var head = world.EnemySlots.OccupiedSlots().Select(slot => slot.Entity.Node)
                    .OfType<PincerCharacter>().Single(actor => actor.Record.SubId == 1);
                int headAddress = address + head.NativeSlot * 256;
                FailIf(head.State != 9 || native[headAddress + 4] != 9 || head.Visible,
                    $"{game}: native Pincer head must wait at the source threshold.");
                player.WarpTo(approach);
                var ricky = world.Spawn<RickyCompanionRoomEntity>(new RickyCompanionSpawn(approach, ObjectDirection.Down,
                    room.Group, room.Id, Riding: true));
                CompanionRuntimeState.BeginAnimalRide(rooms.RuntimeState, rooms.SaveData, SpecialObjectId.Ricky, approach, ObjectDirection.Down);
                rooms.RuntimeState.SetWramByte(0xd139, 0x10);
                ricky.UpdatePlayerForcedMovement(player);
                native.LoadSave(rooms.SaveData);
                native[0xcd00] = 1; native[0xd000] = 3; native[0xd001] = 9; native[0xd004] = 1;
                native[0xd008] = ObjectDirection.Down;
                native.Word(0xd00a, (int)player.PrecisePosition.Y * 256);
                native.Word(0xd00c, (int)player.PrecisePosition.X * 256);
                native.SetNativeByte(game == OracleGame.Ages ? 0xcc2c : 0xcc48, 0xd1);
                for (int offset = 0; offset < 64; offset++) native[0xd100 + offset] = rooms.RuntimeState.ReadWramByte(0xd100 + offset);
                for (int step = 0; step < 2; step++)
                {
                    app.StepLogicalUpdates(1, new Vector2(1, 1), batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0x90, interactions: true);
                    FailIf(head.State != native[headAddress + 4] || head.Visible != ((native[headAddress + 0x1a] & 0x80) != 0) ||
                        head.Visible != (step == 1),
                        $"{game}: Pincer must retain its invisible D0-distance gate on mounted approach update {step + 1}; state {head.State}/{native[headAddress + 4]}.");
                    if (step == 0)
                    {
                        var current = OracleObjectMath.ToPixelPosition(player.PrecisePosition);
                        FailIf(Math.Abs(current.X - position.X) + Math.Abs(current.Y - position.Y) >= 40,
                            $"{game}: the mounted fixture must cross the actual $28 distance in the first late rider copy.");
                    }
                }
            });
    }

}
