namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateMoonlitCrystalEventAdmissionRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var link = root._scene.Player;
            var memory = rooms.RuntimeState;
            var data = new DungeonMechanicDatabase();
            const int group = 4, room = 0x5f;
            foreach (var (global, local) in new[] { (false, false), (true, false), (false, true) })
            {
                rooms.SaveData.SetGlobalFlag(data.MoonlitGlobalFlag, global);
                rooms.SaveData.SetRoomFlag(group, room, (byte)data.MoonlitRoomFlag, local);
                root.LoadDebugRoom(group, room);
                world.DisableLinkCollisionsAndMenu();
                memory.SetField("wDisabledObjects", 0);
                memory.SetWramByte(AgesGameContent.SwitchStateAddress, 0x50);

                var actor = world.Entities<MoonlitGrottoCrystalEventRoomEntity>().Single();
                int slot = world.InteractionSlot(actor);
                int address = 0xd040 + slot * 0x100;
                FailIf(actor.NativeState != 0 || actor.Finished || slot < 2,
                    "Crystal event must reserve its physical slot before its flag check.");

                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Armos);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), group);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                native.SetNativeByte(AgesGameContent.SwitchStateAddress, 0x50);
                native[address] = 1;
                native[address + 1] = AgesInteractionId.DungeonEvents;
                native[address + 2] = 0x0d;
                native.AdvanceInteractions(world.FrameCounter);

                using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link);
                while (pass.MoveNext()) { }
                bool live = world.Entities<MoonlitGrottoCrystalEventRoomEntity>().Count != 0;
                FailIf(live != (native[address] != 0) || live != !(global || local),
                    $"Crystal event must retire on its first native visit: global={global}, local={local}.");
                if (live)
                {
                    var sampled = TasObjectSlots.Capture(session, link, true).Slots["interaction"][slot];
                    FailIf(sampled.occupied != true ||
                        Convert.ToInt32(sampled.fields["enabled"]) != native[address],
                        "Crystal event physical enabled differs from native.");
                    FailIf(actor.NativeState != native[address + 4] ||
                        actor.NativeCounter2 != native[address + 7] || actor.NativeCounter2 != 0x50,
                        "Crystal event state zero must snapshot wSwitchState into its native counter2.");
                }
            }

            // PART $24 uses mode $03. Compare the actual bank-$07 seed contact
            // rather than assuming an accepted hit always consumes the item.
            var collisions = new ObjectCollisionRom();
            var seeds = new SeedSatchelDatabase(AgesGameContent.AssetRoot);
            foreach (var seed in new[] { seeds.Ember, seeds.Scent, seeds.Pegasus, seeds.Gale, seeds.Mystery })
            foreach (bool outside in new[] { true, false })
            {
                rooms.SaveData.SetGlobalFlag(data.MoonlitGlobalFlag, false);
                rooms.SaveData.SetRoomFlag(group, room, (byte)data.MoonlitRoomFlag, false);
                root.LoadDebugRoom(group, room);
                var crystal = world.Entities<MoonlitGrottoCrystalRoomEntity>().Single();
                memory.SetField("wDisabledObjects", 0);
                using (var setup = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link))
                    while (setup.MoveNext()) { }
                int column = seed.SeedItem == ItemId.MysterySeed ? 0x1a : seed.Collision & 0x7f;
                const int part = 0xd0c0, item = 0xd700;
                int radius = seed.CollisionRadiusX;
                var center = crystal.Position + new Vector2(outside ? 4 + radius : -(4 + radius), 0);
                var bounds = new Rect2(center - new Vector2(radius, seed.CollisionRadiusY),
                    new Vector2(2 * radius, 2 * seed.CollisionRadiusY));

                collisions.ClearObjects();
                collisions[part + 0x24] = 0xa4;
                collisions[part + 0x25] = 3;
                collisions[part + 0x26] = collisions[part + 0x27] = 4;
                collisions[part + 0x0b] = (byte)crystal.Position.Y;
                collisions[part + 0x0d] = (byte)crystal.Position.X;
                collisions[item + 1] = (byte)seed.SeedItem;
                collisions[item + 0x24] = (byte)(0x80 | column);
                collisions[item + 0x26] = (byte)seed.CollisionRadiusY;
                collisions[item + 0x27] = (byte)radius;
                collisions[item + 0x0b] = (byte)center.Y;
                collisions[item + 0x0d] = (byte)center.X;
                collisions.Call(ObjectCollisionRom.Scan);

                bool contacted = collisions.Dispatches.Contains((part, column, 0x20));
                var response = crystal.ApplySeedCollision(bounds, center, seed, column, new List<RoomEntitySpawn>());
                FailIf(contacted == outside || response.Contact != contacted ||
                    response.DisableCollision != ((collisions[item + 0x24] & 0x80) == 0) ||
                    crystal.BreakPending != ((collisions[part + 0x2a] & 0x80) != 0) ||
                    response.Effect != (!contacted ? SeedHitResult.None :
                        seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate),
                    $"Crystal seed contact ${seed.SeedItem:x2}, outside={outside}: native effect20 must signal the projectile's own impact lifecycle.");
            }

            // The crystal creates INTERAC $82:$80 during the PART pass.
            // Both the ordinary sarcophagus and this debris subtype execute
            // interactionInitGraphics before branching in state zero.
            foreach (bool warm in new[] { false, true })
            {
                rooms.SaveData.SetRoomFlag(group, room, (byte)data.MoonlitRoomFlag, false);
                root.LoadDebugRoom(group, room);
                memory.SetField("wDisabledObjects", 0);
                var crystal = world.Entities<MoonlitGrottoCrystalRoomEntity>().Single();
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Armos);
                const int cursor = 0xcc06, headers = 0xcc08, child = 0xd240;

                // Execute actual PART $24 state zero. The direct $cf layout
                // write must be distinct from objectMakeTileSolid's $ce byte.
                const int part = 0xd0c0;
                native[part] = 1;
                native[part + 1] = 0x24;
                native[part + 2] = (byte)crystal.SwitchMask;
                native[part + 0x0b] = (byte)crystal.Position.Y;
                native[part + 0x0d] = (byte)crystal.Position.X;
                int allocatedPacked = rooms.CurrentRoom.GetPackedPosition(crystal.Position);
                FailIf(crystal.Visible || crystal.NativeInitialized ||
                    rooms.CurrentRoom.GetMetatile(crystal.Position) != native[0xcf00 + allocatedPacked] ||
                    rooms.CurrentRoom.GetTerrainInfo(crystal.Position).Collision != native[0xce00 + allocatedPacked],
                    "Crystal allocation must retain the original layout and hidden presentation until its first visit.");
                native.AdvanceParts();
                using (var setup = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link))
                    while (setup.MoveNext()) { }
                void CheckCrystal()
                {
                    int slot = world.PartSlots.IndexOf(crystal);
                    var snapshot = TasObjectSlots.Capture(session, link, true).Slots["part"][slot];
                    foreach (var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4),
                        ("visible_flags",0x1a),("collision_type",0x24),("collision_mode",0x25),("collision_radius_y",0x26),("collision_radius_x",0x27) })
                        FailIf(!snapshot.fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != native[part+offset],
                            $"Crystal PART capture {name} differs from native.");
                    FailIf(Convert.ToInt32(snapshot.fields["x_fixed"]) != native.Word(part+12) ||
                        Convert.ToInt32(snapshot.fields["y_fixed"]) != native.Word(part+10) ||
                        Convert.ToBoolean(snapshot.fields["hit_pending"]) != ((native[part+0x2a]&0x80) != 0),
                        "Crystal PART actual position or collision latch differs.");
                }
                CheckCrystal();
                int packed = rooms.CurrentRoom.GetPackedPosition(crystal.Position);
                FailIf(native[0xcf00 + packed] != 0x0a || native[0xce00 + packed] != 0x0f ||
                    rooms.CurrentRoom.GetMetatile(crystal.Position) != native[0xcf00 + packed] ||
                    rooms.CurrentRoom.GetTerrainInfo(crystal.Position).Collision != native[0xce00 + packed] ||
                    !SeedShooterRecord.Load(AgesGameContent.AssetRoot).CanPassSolidTile(rooms.CurrentRoom, crystal.Position),
                    "PART $24 must publish the item-passable logical tile $0a and full collision $0f, without changing its background graphics.");
                // Independently stage a resident cursor and a spare slot.
                // The native child must either reuse $72 or replace slot 3.
                for (int address = cursor; address < headers + 16; address++)
                {
                    byte value = address == cursor ? (byte)3 :
                        warm && address == headers + 10 ? (byte)0x72 : (byte)0;
                    memory.SetWramByte(address, value);
                    native.SetNativeByte(address, value);
                }
                native[child] = 1;
                native[child + 1] = 0x82;
                native[child + 2] = 0x80;
                native.AdvanceInteractions(world.FrameCounter);
                // Execute the native collision scan against the actual crystal
                // geometry, with a level-one sword in the reserved item slot.
                collisions.ClearObjects();
                const int sword = 0xd600;
                collisions[part + 0x24] = 0xa4;
                collisions[part + 0x25] = 3;
                collisions[part + 0x26] = collisions[part + 0x27] = 4;
                collisions[part + 0x3e] = 8;
                collisions[part + 0x0b] = (byte)crystal.Position.Y;
                collisions[part + 0x0d] = (byte)crystal.Position.X;
                collisions[sword + 1] = 5;
                collisions[sword + 0x24] = 0x80 | ItemCollisionType.L1Sword;
                collisions[sword + 0x26] = collisions[sword + 0x27] = 4;
                collisions[sword + 0x0b] = (byte)crystal.Position.Y;
                collisions[sword + 0x0d] = (byte)crystal.Position.X;
                bool accepted = crystal.ApplySwordHit(crystal.CollisionBounds, crystal.Position, 2,
                    EnemyKnockbackStrength.None, new List<RoomEntitySpawn>());
                collisions.Call(ObjectCollisionRom.Scan);
                FailIf(!accepted || !crystal.MeleeReportsContact ||
                    !collisions.Dispatches.Contains((part, ItemCollisionType.L1Sword, 0x26)) ||
                    (byte)crystal.MeleeContactFlags != collisions[sword + 0x2a] ||
                    crystal.BreakPending != ((collisions[part + 0x2a] & 0x80) != 0),
                    "A crystal's effect26 must publish its PART contact bit without consuming the sword.");
                var transfers = new List<byte>();
                using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link))
                    while (pass.MoveNext()) transfers.Add(pass.Current);
                var debris = world.Entities<SarcophagusRoomEntity>().Single();
                FailIf(debris.State != native[child + 4] || debris.Counter != native[child + 6] ||
                    !transfers.SequenceEqual(warm ? Array.Empty<byte>() : new byte[] { 0x72 }),
                    $"Crystal debris must initialize its real native graphics once on its birth visit; warm={warm}, transfers={string.Join(",", transfers)}.");
                for (int address = cursor; address < headers + 16; address++)
                {
                    // wcc07 is VRAM loader scratch, not a residency byte.
                    if (address == cursor + 1) continue;
                    FailIf(memory.ReadWramByte(address) != native.ReadNativeByte(address),
                        $"Crystal debris graphics residency ${address:x4}, warm={warm}: clone ${memory.ReadWramByte(address):x2}, ROM ${native.ReadNativeByte(address):x2}.");
                }
                native[part+0x2a] = collisions[part+0x2a];
                native.AdvanceParts();
                CheckCrystal();
                int physicalSlot = world.PartSlots.RequireIndex(crystal);
                var destination = rooms.Load(4, 0x61);
                byte previousFlags = native[part + 0x1a];
                world.BeginScreenTransition(4, destination, Vector2.Right * destination.Width, link);
                try
                {
                    world.SetScreenTransitionOffsets(new(-512, 0), Vector2.Zero);
                    byte expectedFlags = NativeScrollDrawFlags(OracleGame.Ages, 2, previousFlags,
                        new Vector2(native[part+0x0d],native[part+0x0b]), new Vector2(512, 0), part);
                    world.ApplyNativeScrollDrawBoundary();
                    var captured = TasObjectSlots.Capture(session, link, true).Slots["part"][physicalSlot];
                    FailIf(expectedFlags != 0 || !ReferenceEquals(world.PartSlots.Resolve(physicalSlot), crystal) ||
                        crystal.Visible || Convert.ToInt32(captured.fields["visible_flags"]) != expectedFlags,
                        "Outgoing crystal must clear the full native visibility byte and retain physical allocation.");
                }
                finally { world.FinishScreenTransition(); }

            }
        });
    }
}
