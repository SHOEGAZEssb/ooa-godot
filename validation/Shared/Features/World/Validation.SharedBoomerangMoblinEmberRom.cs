namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBoomerangMoblinEmberRom()
    {
        CheckSharedMoblinEmberRom(EnemyId.BoomerangMoblin);
        CheckSharedLandedEmberContactRom();
    }

    private void CheckSharedLandedEmberContactRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game, (root,batched) =>
            {
                var session=root._gameplaySession!;
                var world=session.Entities;
                var rooms=session.Rooms;
                var player=root._scene.Player;
                if(game==OracleGame.Ages)root.LoadDebugRoom(4,0x17);
                else root._seasonsGameplay!.DebugTravel(4,0x14);
                world.Clear(); player.ClearNativeItemParents();
                var room=rooms.CurrentRoom;
                for(int y=2;y<=6;y++)
                for(int x=2;x<=8;x++) room.SetPositionTileAndCollision(new(x*16+8,y*16+8),0xa0,0,0);
                player.WarpTo(new(72,72));player.Face(Vector2I.Right);
                EnsureSeedSatchel(player.Inventory);
                player.Inventory.GiveTreasure(TreasureId.EmberSeeds,0x10);
                player.Inventory.SelectSatchelSeeds(0);
                player.Inventory.EquipA(TreasureId.SeedSatchel);player.Inventory.EquipB(TreasureId.None);
                var native=new BraceletRom(room,player.PrecisePosition,ObjectDirection.Right,player.Inventory.ActiveRing,game:game);
                native.LoadSave(rooms.SaveData);
                native[0xcbca]=0;native[0xcd00]=native[0xcdd1]=1;
                native[0xd008]=ObjectDirection.Right;native.InitializeWalkingAnimation();
                var fixture=new ApplicationValidationFixture(root);
                const int item=0xd700;
                fixture.StepLogicalUpdates(1,Vector2.Zero,["attack"],["attack"],batched);
                native.UpdateCombatFrame(world.FrameCounter,1);
                for(int i=0;i<30 && native[item+4]!=3;i++)
                {
                    fixture.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
                    native.UpdateCombatFrame(world.FrameCounter,0);
                }
                var seed=world.Entities<EmberSeedEffect>().SingleOrDefault();
                FailIf(seed is null||seed.State!=EmberState.Burning||native[item+4]!=3,
                    $"{game}: native and clone must enter the landed Ember state.");
                // isolate the post-object collision signal already published by the scan.
                // native applyDamageToBothObjects retains Item.var2a, so the next item
                // handler sees it without restarting or skipping the burn animation.
                native[item+0x2a]=1;
                seed!.QueueNativeCollision(new(true,SeedHitResult.Activate,true));
                bool retired=false;
                for(int visit=1;visit<=8;visit++)
                {
                    fixture.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
                    native.UpdateCombatFrame(world.FrameCounter,0);
                    var data=TasObjectSlots.Capture(session,player,true).Slots["item"][1];
                    retired=native[item]==0;
                    FailIf(data.occupied==retired,
                        $"{game}: landed Ember visit {visit} occupancy {data.occupied}/{!retired}.");
                    if(retired)break;
                    FailIf(Convert.ToInt32(data.fields["counter1"])!=native[item+6]||
                        Convert.ToInt32(data.fields["anim_counter"])!=native[item+0x20]||
                        Convert.ToInt32(data.fields["anim_parameter"])!=native[item+0x21],
                        $"{game}: landed Ember visit {visit}: counters or animation differ, clone {seed.FlameCounter}/{seed.NativeAnimationCounter}/{seed.NativeAnimationParameter}, native {native[item+6]}/{native[item+0x20]}/{native[item+0x21]}.");
                }
                FailIf(!retired,$"{game}: retained hit must retire the landed Ember on its native terminal frame.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedArrowMoblinEmberRom() => CheckSharedMoblinEmberRom(EnemyId.ArrowMoblin);

    private void CheckSharedMoblinEmberRom(int enemy)
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x17);
                else root._seasonsGameplay!.DebugTravel(4, 0x14);
                world.Clear();
                var room = rooms.CurrentRoom;
                // Declared test floor isolates the real item and enemy passes.
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(40, 72)); // initialize the enemy out of body-contact range
                player.Face(Vector2I.Right);
                EnsureSeedSatchel(player.Inventory);
                player.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
                player.Inventory.SelectSatchelSeeds(0);
                player.Inventory.EquipA(TreasureId.SeedSatchel);
                player.Inventory.EquipB(TreasureId.None);
                const int slot = 0xd080, partSlot = 0xd0c0;
                var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(enemy, 0);
                string handler = enemy == EnemyId.BoomerangMoblin ? "boomerangMoblin.s" : "moblinsAndShroudedStalfos.s";
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(enemy, 0, handler).CombatSource(0, 0, handler);
                EnemyCharacter moblin;
                IRoomEntity adapter;
                Func<int> stun;
                if (enemy == EnemyId.BoomerangMoblin)
                {
                    var actor = new BoomerangMoblinCharacter();
                    actor.Initialize(definition, room, new(84, 72), world.Random);
                    moblin = actor;
                    adapter = new BoomerangMoblinRoomEntity(actor, source, world, session.Sound.PlaySound);
                    stun = () => actor.StunCounter;
                }
                else
                {
                    var actor = new ArrowMoblinCharacter();
                    actor.Initialize(definition, room, new(84, 72), world.Random);
                    moblin = actor;
                    adapter = new ArrowMoblinRoomEntity(actor, source, session.Sound.PlaySound, world);
                    stun = () => actor.StunCounter;
                }
                world.EnemySlots.Bind(adapter, 0);
                world.AddEntity(adapter);
                var seed = world.Random.CaptureState();
                var native = SharedNativeEnemyReference(rooms, player, enemy);
                native[0xcbca] = 0;
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native[slot] = 1;
                native[slot + 1] = (byte)enemy;
                native.Word(slot + 0x0c, 84 * 256);
                native.Word(slot + 0x0a, 72 * 256);

                var fixture = new ApplicationValidationFixture(root);
                fixture.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                // Stage the seed approach after native state zero; both
                // subsequent collision scans include body and item contact.
                player.WarpTo(new(72,72)); player.Face(Vector2I.Right);
                native.Word(0xd00a, 72 * 256); native.Word(0xd00c, 72 * 256);
                int tick = 0, lit = 0;
                bool retired = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++tick == 1 ? 1 : 0);
                    var part = world.Entities<BurningEnemyPart>().SingleOrDefault();
                    bool nativeFlame = native[partSlot] != 0 && native[partSlot + 1] == 0x12;
                    if (nativeFlame && lit == 0) lit = tick;
                    FailIf((part is not null) != nativeFlame || part is not null &&
                        (part.InitializationPending != (native[partSlot + 4] == 0) ||
                         part.Counter != native[partSlot + 6]),
                        $"{game} update {tick}: Ember collision must allocate and time the shared flame PART like the ROM.");
                    if (part is not null)
                    {
                        int index = world.PartSlots.OccupiedSlots().Single(pair => pair.Entity.Node == part).Index;
                        var flame = TasObjectSlots.Capture(session, player, true).Slots["part"][index];
                        foreach (var (field, offset) in new (string, int)[]
                            { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("counter1",6) })
                            FailIf(!flame.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[partSlot + offset],
                                $"{game}: actual burn PART {field} differs at update {tick}.");
                    }
                    retired = native[slot] == 0 || native[slot + 1] != enemy;
                    FailIf((world.EnemySlots.At(0)?.Node != moblin) != retired,
                        $"{game} update {tick}: the enemy must retire on the native post-flame visit.");
                    if (retired) return;
                    var captured = TasObjectSlots.Capture(session, player, true).Slots["enemy"][0];
                    FailIf(!captured.fields.TryGetValue("stun_counter", out var countdown) ||
                        countdown is not int observed || observed != native[slot + 0x2e],
                        $"{game} update {tick}: native live Moblin stun countdown differs in strict capture.");
                    FailIf(moblin.Health != native[slot + 0x29] ||
                        stun() != native[slot + 0x2e] ||
                        moblin.InvincibilityCounter != (sbyte)native[slot + 0x2b] ||
                        moblin.CollisionEnabled != ((native[slot + 0x24] & 0x80) != 0) ||
                        moblin.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                        $"{game} update {tick}: Ember health, collision, stun, or fixed position differs.");
                }
                fixture.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
                for (int i = 0; i < 100 && !retired; i++)
                    fixture.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(lit == 0 || !retired, $"{game}: a real Satchel Ember seed must burn and kill the Moblin (lit={lit}, retired={retired}, position={moblin.Position}).");
            });
    }
}
