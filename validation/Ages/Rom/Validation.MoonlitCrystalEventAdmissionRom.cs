namespace Oracles;

public sealed partial class ValidationRoot
{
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
                    FailIf(actor.NativeState != native[address + 4] ||
                        actor.NativeCounter2 != native[address + 7] || actor.NativeCounter2 != 0x50,
                        "Crystal event state zero must snapshot wSwitchState into its native counter2.");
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
        });
    }
}
