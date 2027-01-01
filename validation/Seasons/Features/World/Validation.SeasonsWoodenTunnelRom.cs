namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsWoodenTunnelRom()
    {
        const byte group = 0, upper = 0xea, lower = 0xfa, left = 0x44, right = 0x45;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00, collisions = 0xce00;
        const int objects = 0xd000, page = 0x100, interaction = 0x40, id = 0x41, variant = 0x42,
            state = 0x44, y = 0x4b, x = 0x4d, visible = 0x5a, radiusY = 0x66, radiusX = 0x67;
        const int objectIndex = 0xcc48, grab = 0xcc75, child = 0xdc00;
        const byte link = 0xd0, companion = 0xd1, solid = 0x0f;
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(SeasonsInteractionId.WoodenTunnel);
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                Enter(left, right, Vector2I.Right, new(0x88, 0x68));
                Enter(right, left, Vector2I.Left, new(0x18, 0x68));
                Enter(lower, upper, Vector2I.Up, new(0x48, 0x28));
                ThrowTile();
                var south = Enter(upper, lower, Vector2I.Down, new(0x48, 0x68));
                WalkSouth(south);

                BraceletRom Enter(byte source, byte destination, Vector2I direction, Vector2 start)
                {
                    s.LoadRoom(source, 0, group: group);
                    s.Link.WarpTo(start);
                    s.Link.Face(direction);
                    FailIf(!s.Transitions.TryGetScreenTransitionDestination(direction, out int target) || target != destination,
                        $"Seasons $0:${source:x2} missing tunnel neighbor ${destination:x2}.");
                    var rom = new BraceletRom(s.Room, start, OracleObjectMath.StrictCardinalDirectionIndex(direction),
                        s.Inventory.ActiveRing, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(activeGroup, group);
                    rom.SetNativeByte(activeRoom, source);
                    rom.SetNativeByte(scrollMode, 1);
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, source));
                    var tunnel = s.Entities.EntityAdapters<SeasonsWoodenTunnelRoomEntity>().Single();
                    int slot = objects + page * s.Entities.InteractionSlots.RequireIndex(tunnel);
                    int tick = 0;
                    app.StepLogicalUpdates(2, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.AdvanceInteractions(s.FrameCounter);
                        string at = $"Seasons $0:${source:x2} tunnel pass {++tick}";
                        foreach (int field in new[] { id, variant, state, y, x, visible, radiusY, radiusX })
                            FailIf(tunnel.ReadByte(field) != rom[slot + field],
                                $"{at} field ${field:x2} = ${tunnel.ReadByte(field):x2} / ${rom[slot + field]:x2}.");
                        FailIf(!tunnel.Npc.Visible || tunnel.Npc.ZIndex != ObjectDrawPriority.FromVisible(rom[slot + visible]) ||
                            tunnel.BlocksLink(tunnel.Npc.Position), $"{at} expected foreground sprite with tile-only collision.");
                        CompareCollision(rom, tunnel, at);
                        var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(tunnel.Npc, "_scriptAnimation");
                        var pose = frames[tunnel.Npc.CurrentAnimationFrame];
                        CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, slot + interaction, at, tileBase);
                    });
                    foreach (byte index in new[] { companion, link })
                    {
                        s.Memory.SetField("wLinkObjectIndex", index);
                        rom.SetNativeByte(objectIndex, index);
                        app.StepLogicalUpdates(1, Vector2.Zero);
                        rom.AdvanceInteractions(s.FrameCounter);
                        CompareCollision(rom, tunnel, $"Seasons $0:${source:x2} Link object ${index:x2}");
                        ComparePassage(rom, tunnel.Npc.Position, direction);
                        FailIf(s.Room.IsSolid(tunnel.Npc.Position) != (index == companion),
                            $"Seasons $0:${source:x2} tunnel center did not follow mount state.");
                    }
                    return rom;
                }

                void ComparePassage(BraceletRom rom, Vector2 center, Vector2I direction)
                {
                    const int checkTileCollisionAtAllowHoles = 0x14bf, flags = 0xc201, carry = 0x10;
                    const int halfTile = OracleRoomData.MetatileSize / 2;
                    int address = collisions + s.Room.GetPackedPosition(center);
                    var probe = new LinkCollisionRom(game: OracleGame.Seasons);
                    probe[address] = rom[address];
                    var across = direction.X == 0 ? Vector2.Right : Vector2.Down;
                    for (int offset = -halfTile; offset < halfTile; offset++)
                    {
                        var point = center + across * offset;
                        probe.Call(checkTileCollisionAtAllowHoles, bank: 0, speed: (int)point.Y, angle: (int)point.X);
                        FailIf(s.Room.IsSolid(point) != ((probe[flags] & carry) != 0),
                            $"Seasons $0:${s.Room.Id:x2} tunnel collision ${rom[address]:x2} differs at {point}.");
                    }
                }

                void CompareCollision(BraceletRom rom, SeasonsWoodenTunnelRoomEntity tunnel, string at)
                {
                    var center = tunnel.Npc.Position;
                    int actual = s.Room.GetTerrainInfo(center).Collision;
                    int expected = rom[collisions + s.Room.GetPackedPosition(center)];
                    FailIf(actual != expected, $"{at} collision ${actual:x2} / ${expected:x2}.");
                }

                void ThrowTile()
                {
                    // Stage a liftable tile against Link's north wall in $fa, then use real Bracelet inputs.
                    const byte bush = 0xe5, floor = 0x04, idle = 0xff, pull = 16, north = 0;
                    const int pullUpdates = 11, liftUpdates = 20, flightWindow = 90;
                    var tunnel = s.Entities.EntityAdapters<SeasonsWoodenTunnelRoomEntity>().Single();
                    s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                    s.Inventory.EquipA(TreasureId.Bracelet);
                    s.Inventory.EquipB(0);
                    s.Link.WarpTo(new(88, 66));
                    s.Link.Face(Vector2I.Up);
                    Vector2 center = new(88, 56);
                    s.Room.SetPositionTileAndCollision(s.Link.Position, floor, 0, 0);
                    s.Room.SetPositionTileAndCollision(center, bush, solid, 0);
                    s.Room.SetUnderlyingMetatile(center, floor);
                    // both fixtures begin with the preceding Link wall-probe phase completed.
                    PublishWallProbesForValidation(s.Link);
                    var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, lower));
                    rom.AdvanceInteractions(s.FrameCounter);
                    int tick = 0;
                    bool grabbed = false, airborne = false, reopened = false;
                    Step(1, idle, true, true);
                    Step(pullUpdates, pull, true);
                    Step(liftUpdates, idle);
                    Step(1, north, true, true);
                    Step(flightWindow, idle);
                    FailIf(!grabbed || !airborne || !reopened, "Seasons $fa tunnel missed grab, reserved ITEM C flight or release.");

                    void Step(int count, byte angle, bool held = false, bool pressed = false)
                    {
                        app.StepLogicalUpdates(count, angle == idle ? Vector2.Zero : OracleObjectMath.StrictCardinalVector(angle),
                            held: held ? ["attack"] : [], pressed: pressed ? ["attack"] : [], batched: batched, afterUpdate: () =>
                        {
                            rom.Probe();
                            rom.Update(angle, held, pressed, updateInteractions: true);
                            CompareCollision(rom, tunnel, $"Seasons $fa Bracelet update {++tick}");
                            bool holding = rom.ReadNativeByte(grab) != 0;
                            grabbed |= holding;
                            airborne |= !holding && rom[child] != 0;
                            reopened |= airborne && !s.Room.IsSolid(tunnel.Npc.Position);
                        });
                    }
                }

                void WalkSouth(BraceletRom rom)
                {
                    const int boundaryX = 0xcd0c, boundaryY = 0xcd0d, request = 4, down = 0x80;
                    const int linkY = 0xd00a, timeout = 32, fadeWindow = 96, lowerExit = 1;
                    rom[boundaryX] = (byte)(s.Room.Width - 6);
                    rom[boundaryY] = (byte)(s.Room.Height - 7);
                    for (int tick = 1; tick <= timeout; tick++)
                    {
                        app.Step(1, Vector2.Down);
                        rom.UpdateLinkItems(s.FrameCounter, down, interactions: true);
                        rom.AdvanceScreenBoundary();
                        FailIf(s.Transitions.RoomPackTransitionActive != (rom[scrollMode] == request) ||
                            (int)(s.Link.PrecisePosition.Y * 256) != rom.Word(linkY),
                            $"Seasons $ea tunnel movement update {tick} Y {s.Link.PrecisePosition.Y} / {rom.Word(linkY) / 256f}, " +
                            $"pack transition {s.Transitions.RoomPackTransitionActive} / mode {rom[scrollMode]}.");
                        if (!s.Transitions.RoomPackTransitionActive) continue;
                        // $ea and $fa are in distinct room packs. Follow CUTSCENE_05 through the reload.
                        app.Step(fadeWindow, Vector2.Zero, batched: batched);
                        var entry = s.Entities.EntityAdapters<SeasonsWoodenTunnelRoomEntity>().Single();
                        FailIf(s.Scrolling || s.Room.Id != lower || !entry.Npc.Visible || entry.Npc.Record.SubId != lowerExit ||
                            s.Room.IsSolid(s.Link.Position) || s.Link.Position.X != entry.Npc.Position.X,
                            "Seasons $ea tunnel must arrive at the open $fa exit.");
                        return;
                    }
                    FailIf(true, "Seasons $ea tunnel failed to cross south.");
                }
            }
            finally { root.Free(); }
        }
    }
}
