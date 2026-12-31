namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedCompanionForcedDismountRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var (animal, water) in new (int, bool)[]
        {
            (SpecialObjectId.Ricky, false), (SpecialObjectId.Dimitri, false),
            (SpecialObjectId.Moosh, false), (SpecialObjectId.Dimitri, true)
        })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                world.Clear(); player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                var terrain = TilePropertyDatabase.For(rooms.AssetRoot);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    terrain.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    terrain.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                var start = new Vector2(72, 64);
                for (int dy = -16; dy <= 16; dy += 16)
                for (int dx = -16; dx <= 16; dx += 16)
                    room.SetPositionTileAndCollision(start + new Vector2(dx, dy), floor, 0, 0);
                const int direction = ObjectDirection.Down;
                player.WarpTo(start);
                IPlayerForcedMovement actor = animal switch
                {
                    SpecialObjectId.Ricky => world.Spawn<RickyCompanionRoomEntity>(new RickyCompanionSpawn(start, direction, room.Group, room.Id, Riding: true)),
                    SpecialObjectId.Dimitri => world.Spawn<DimitriCompanionRoomEntity>(new DimitriCompanionSpawn(start, direction, room.Group, room.Id, Riding: true)),
                    _ => world.Spawn<MooshCompanionRoomEntity>(new MooshCompanionSpawn(start, direction, room.Group, room.Id, Riding: true))
                };
                CompanionRuntimeState.BeginAnimalRide(memory, rooms.SaveData, animal, start, direction);
                actor.UpdatePlayerForcedMovement(player);
                memory.SetField("wForceCompanionDismount", 2);
                memory.SetWramByte(CompanionRuntimeState.Var38, water ? (byte)4 : (byte)0);
                var native = new BraceletRom(room, player.PrecisePosition, direction, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation(); native[0xcd00] = 1;
                native[0xd000] = 3; native[0xd001] = 9; native[0xd004] = 1;
                for (int offset = 0; offset < 64; offset++) native[0xd100 + offset] = memory.ReadWramByte(0xd100 + offset);
                int forceAddress = memory.FieldAddress("wForceCompanionDismount"), linkIndex = memory.FieldAddress("wLinkObjectIndex");
                native.SetNativeByte(forceAddress, 2); native.SetNativeByte(linkIndex, 0xd1);
                const byte initialPegasus = 62;
                int pegasusAddress = memory.FieldAddress("wPegasusSeedCounter");
                memory.SetField("wPegasusSeedCounter", initialPegasus);
                memory.SetField("wPegasusSeedCounter", 0, 1);
                native.SetNativeByte(pegasusAddress, initialPegasus);
                native.SetNativeByte(pegasusAddress + 1, 0);
                void ComparePegasus()
                {
                    int actual = memory.ReadField("wPegasusSeedCounter") |
                        memory.ReadField("wPegasusSeedCounter", 1) << 8;
                    int expected = native.ReadNativeByte(pegasusAddress) |
                        native.ReadNativeByte(pegasusAddress + 1) << 8;
                    FailIf(actual != expected,
                        $"{game}: animal 0x{animal:x2}, mounted Pegasus counter {actual}/{expected}.");
                }
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero, held:["attack"], pressed:["attack"], batched:batched);
                native.UpdateLinkItems(world.FrameCounter, 1, interactions:true);
                ComparePegasus();
                FailIf(native.ReadNativeByte(linkIndex) != 0xd1 ||
                    native[0xd01a] != (native[0xd11a] & 0x83) ||
                    !player.NativeLinkMountedVisibilityPublished || memory.ReadWramByte(0xd01a) != native[0xd01a],
                    $"{game}: animal ${animal:x2} must copy the actual companion visibility byte in the original post pass.");
                FailIf(native.ReadNativeByte(pegasusAddress) != initialPegasus,
                    $"{game}: mounted Link must retain its Pegasus timer.");
                FailIf(memory.ReadWramByte(0xd104) != native[0xd104] || memory.ReadWramByte(0xd105) != native[0xd105] ||
                    memory.ReadField("wForceCompanionDismount") != native.ReadNativeByte(forceAddress) ||
                    native[0xd104] != (water ? 5 : 6) || native.ReadNativeByte(forceAddress) != (water ? 0 : 2) ||
                    native[0xd600] != 0 || world.ReservedCompanionAttack is not null,
                    $"{game}: animal ${animal:x2}, water={water}, forced dismount must take precedence over A, respecting the native water gate.");
                if (water) return;
                app.Step(1, Vector2.Zero, batched:batched);
                native.UpdateLinkItems(world.FrameCounter, 0, interactions:true);
                ComparePegasus();
                FailIf(native.ReadNativeByte(pegasusAddress) != initialPegasus,
                    $"{game}: the forced dismount owner's visit still follows mounted Link's timer policy.");
                FailIf(memory.ReadWramByte(0xd030) != native[0xd030] ||
                    memory.ReadWramByte(0xd020) != native[0xd020] ||
                    memory.ReadWramByte(0xd034) != native[0xd034],
                    $"{game}: animal {animal:x2}, same-pass Link state-zero animation differs: " +
                    $"mode {memory.ReadWramByte(0xd030):x2}/{native[0xd030]:x2}, " +
                    $"counter {memory.ReadWramByte(0xd020)}/{native[0xd020]}, " +
                    $"graphic {memory.ReadWramByte(0xd034):x2}/{native[0xd034]:x2}.");
                FailIf(memory.ReadWramByte(0xd104) != native[0xd104] || memory.ReadWramByte(0xd105) != native[0xd105] ||
                    memory.ReadField("wForceCompanionDismount") != native.ReadNativeByte(forceAddress) ||
                    memory.ReadField("wLinkObjectIndex") != native.ReadNativeByte(linkIndex) ||
                    native.ReadNativeByte(linkIndex) != 0xd0 || native.ReadNativeByte(forceAddress) != 0,
                    $"{game}: animal ${animal:x2} must clear forced dismount only at the subsequent native state-6 visit.");
                app.Step(1, Vector2.Zero, batched:batched);
                native.UpdateLinkItems(world.FrameCounter, 0, interactions:true);
                ComparePegasus();
                FailIf(player.NativeDispatchAngle(1) != native[0xd009] ||
                    player.NativeDispatchSpeed(1) != native[0xd010],
                    $"{game}: animal ${animal:x2} locked dismount angle/speed differs from native.");
                FailIf(native.ReadNativeByte(pegasusAddress) != initialPegasus - 2,
                    $"{game}: Pegasus must resume on the first ordinary Link update after dismount.");
            });
    }
}
