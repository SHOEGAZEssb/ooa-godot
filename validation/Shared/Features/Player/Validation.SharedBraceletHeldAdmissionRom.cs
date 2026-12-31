namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBraceletHeldAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var fixture = new ApplicationValidationFixture(root);
                var bracelet = ((PlayerWorld)player.World).Bracelet;
                void CompareParent(BraceletRom native)
                {
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["special"][2];
                    bool allocated = native[0xd200] != 0;
                    FailIf(slot.occupied != allocated, $"{game}: Bracelet parent physical allocation differs.");
                    if (!allocated) return;
                    foreach (var (field, offset) in new (string, int)[] {
                        ("enabled", 0), ("id", 1), ("subid", 2), ("var03", 3), ("state", 4) })
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd200 + offset],
                            $"{game}: Bracelet parent {field}={value}/{native[0xd200 + offset]}.");
                    if (native[0xd204] == 1)
                        CheckNativeLiftAnimation(slot, native, game, (int)session.Entities.FrameCounter);
                }
                session.Entities.Clear();
                // stage a reachable quiet floor location in each real room.
                Vector2[] candidates = Enumerable.Range(2, 6).SelectMany(y => Enumerable.Range(2, 6)
                    .Select(x => new Vector2(x * 16 + 8, y * 16 + 8))).ToArray();
                Vector2 point = candidates.First(candidate => !player.World.Collides(candidate) &&
                    !player.World.Collides(candidate + Vector2.Up * 12) &&
                    player.World.GetActiveTerrain(candidate).Terrain.Type == TerrainType.Normal);
                foreach (bool primary in new[] { true, false })
                {
                    player.WarpTo(point); player.Face(Vector2I.Up);
                    player.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                    player.Inventory.EquipA(primary ? TreasureId.Bracelet : 0);
                    player.Inventory.EquipB(primary ? 0 : TreasureId.Bracelet);
                    fixture.Step(1, Vector2.Zero, batched: batched);
                    var native = new BraceletRom(rooms.CurrentRoom, point, 0, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    string button = primary ? "attack" : "item";
                    root._scene.Dialogue.ShowMessage("Held input admission while the dialogue owns Link.", point.Y);
                    native[0xcba0] = 1;
                    fixture.Step(1, Vector2.Zero, held: [button], pressed: [button], batched: batched);
                    native.Update(held: true, pressed: true, primary: primary);
                    CompareParent(native);
                    FailIf(bracelet.State != BraceletState.Idle || native[0xd200] != 0,
                        $"{game}: blocked input must not allocate a Bracelet parent.");
                    root._scene.Dialogue.Close(); native[0xcba0] = 0;
                    fixture.Step(1, Vector2.Zero, held: [button], batched: batched);
                    native.Update(held: true, pressed: false, primary: primary);
                    CompareParent(native);
                    int grabbing = memory.FieldAddress("wBraceletGrabbingNothing");
                    FailIf(memory.ReadWramByte(0xd201) != ItemId.Bracelet || native[0xd201] != ItemId.Bracelet ||
                        bracelet.State != BraceletState.SeekingWall || native[0xd204] != 0 ||
                        memory.ReadWramByte(grabbing) != native.ReadNativeByte(grabbing) || memory.ReadWramByte(grabbing) != 0x80,
                        $"{game}: held Bracelet without a new edge must admit original state zero and publish its direction.");
                    fixture.Step(1, Vector2.Zero, batched: batched);
                    native.Update(held: false, primary: primary);
                    CompareParent(native);
                    FailIf(bracelet.State != BraceletState.Idle || native[0xd200] != 0,
                        $"{game}: releasing the hold must retire both parent slots.");

                    // Stage the exact preceding-frame wall byte: the current
                    // position touches a solid edge, but the prior Link probe
                    // did not. State zero must not read fresh geometry early.
                    // Use the real imported floor and solid pot in a central
                    // fixture area, not an arbitrary border or warp tile.
                    byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                    byte pot = game == OracleGame.Ages ? (byte)0xc3 : (byte)0xe5;
                    Vector2 center = new(88, 56), wall = new(88, 66);
                    for (int y = 40; y <= 88; y += 16)
                    for (int x = 56; x <= 120; x += 16)
                        rooms.CurrentRoom.SetPositionTileAndCollision(new(x, y), floor, 0, 0);
                    rooms.CurrentRoom.SetPositionTileAndCollision(center, pot, 0x0f, 0);
                    rooms.CurrentRoom.SetUnderlyingMetatile(center, floor);
                    player.WarpTo(wall); player.Face(Vector2I.Up);
                    FailIf(player.World.Collides(wall) || !RoomCollision.HasFullWall(player.World.GetAdjacentWallsBitset(wall), Vector2I.Up),
                        $"{game}: the staged source floor must expose the full upper edge.");
                    var wallNative = new BraceletRom(rooms.CurrentRoom, wall, 0, 0xff, game: game);
                    wallNative.LoadSave(rooms.SaveData);
                    memory.SetWramByte(0xd033,0);wallNative[0xd033]=0;
                    fixture.Step(1,Vector2.Zero,held:[button],pressed:[button],batched:batched);
                    wallNative.Update(held:true,pressed:true,primary:primary);
                    CompareParent(wallNative);
                    FailIf(bracelet.State != BraceletState.SeekingWall || wallNative[0xd204] != 0,
                        $"{game}: state zero must wait for the next published wall probe.");
                    wallNative.Probe();
                    var linkSlot = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                    FailIf(!linkSlot.fields.TryGetValue("var33", out var wallField) || wallField is not int wallBits ||
                        wallBits != wallNative[0xd033],
                        $"{game}: TAS must compare the actual preceding wall-probe byte.");
                    FailIf(!RoomCollision.HasFullWall(wallNative[0xd033],Vector2I.Up) ||
                        memory.ReadWramByte(0xd033)!=wallNative[0xd033],
                        $"{game}: the next wall publication must come from the original collision probes.");
                    fixture.Step(1,Vector2.Zero,held:[button],batched:batched);
                    wallNative.Update(held:true,primary:primary);
                    CompareParent(wallNative);
                    FailIf(bracelet.State != BraceletState.GrabbingWall || wallNative[0xd204] != 1,
                        $"{game}: held input must grab on the following visit when the wall bits are published: A={primary}, clone={bracelet.State}, ROM={wallNative[0xd204]}, walls={memory.ReadWramByte(0xd033):x2}/{wallNative[0xd033]:x2}, parent={memory.ReadWramByte(0xd201):x2}/{wallNative[0xd201]:x2}, Link={player.Position}/{wallNative[0xd00d]},{wallNative[0xd00b]}, terrain={player.World.GetActiveTerrain(player.Position).Terrain.Type}, facing={player.FacingVector}, nativeDir={wallNative[0xd008]}, input={memory.ReadField("wGameKeysPressed"):x2}, turning={memory.ReadField("wLinkTurningDisabled"):x2}, disabled={memory.ReadField("wDisabledObjects"):x2}, immobilized={memory.ReadField("wLinkImmobilized"):x2}, grab={memory.ReadField("wBraceletGrabbingNothing"):x2}, text={root._scene.Dialogue.IsOpen}.");
                    bool seenHeld = false, seenThrown = false;
                    void CompareChild()
                    {
                        CompareParent(wallNative);
                        var slot = TasObjectSlots.Capture(session, player, true).Slots["item"][6];
                        FailIf(slot.address != 0xdc00 || slot.occupied != wallNative.ChildActive,
                            $"{game}: reserved Bracelet slot allocation differs.");
                        if (!wallNative.ChildActive) return;
                        var fields = slot.fields;
                        bool thrown = wallNative[0xdc04] == 3;
                        seenHeld |= !thrown;
                        seenThrown |= thrown;
                        FailIf(Convert.ToInt32(fields["id"]) != wallNative[0xdc01] || Convert.ToInt32(fields["subid"]) != wallNative[0xdc02] ||
                            Convert.ToInt32(fields["state"]) != wallNative[0xdc04] || Convert.ToInt32(fields["x_fixed"]) != wallNative.Word(0xdc0c) ||
                            Convert.ToInt32(fields["y_fixed"]) != wallNative.Word(0xdc0a) || Convert.ToInt32(fields["z_fixed"]) != unchecked((short)wallNative.Word(0xdc0e)) ||
                            (bool)fields["visible"] != ((wallNative[0xdc1a] & 0x80) != 0),
                            $"{game}: reserved Bracelet child state/position differs, {System.Text.Json.JsonSerializer.Serialize(fields)}, " +
                            $"native state={wallNative[0xdc04]}, X={wallNative.Word(0xdc0c)}, Y={wallNative.Word(0xdc0a)}, Z={unchecked((short)wallNative.Word(0xdc0e))}.");
                        if (thrown)
                            FailIf(Convert.ToInt32(fields["angle"]) != wallNative[0xdc09] || Convert.ToInt32(fields["speed"]) != wallNative[0xdc10],
                                $"{game}: reserved Bracelet child throwing velocity differs.");
                    }
                    void StepChild(int angle = 0xff, bool held = false, bool pressed = false)
                    {
                        fixture.Step(1, angle == 0xff ? Vector2.Zero : OracleObjectMath.StrictCardinalVector(angle),
                            held: held ? [button] : [], pressed: pressed ? [button] : [], batched: batched);
                        wallNative.Update(angle, held, pressed, primary);
                        CompareChild();
                    }
                    CompareChild();
                    for (int visit = 0; visit < 6; visit++) StepChild(16, held: true);
                    StepChild(held: true); // no opposite direction reloads mode $14.
                    FailIf(wallNative[0xd220] != 1 || bracelet.NativeWallPullTerminal,
                        $"{game}: original wall pull must restart on the non-opposite visit.");
                    for (int visit = 0; visit < 11; visit++) StepChild(16, held: true);
                    for (int visit = 0; visit < 13; visit++) StepChild();
                    FailIf(!bracelet.HoldingTile || !seenHeld, $"{game}: original Bracelet must allocate and hold the metatile.");
                    // The native tail copies the current Link animation parameter, not the
                    // preceding parent visit. Exercise actual walking across both frame changes.
                    wallNative.InitializeWalkingAnimation();
                    var heights = new HashSet<int>();
                    for (int visit = 0; visit < 16; visit++)
                    {
                        fixture.Step(1, Vector2.Left, batched: batched);
                        wallNative.UpdateLinkItems(session.Entities.FrameCounter, 0x20);
                        CompareChild();
                        heights.Add(unchecked((short)wallNative.Word(0xdc0e)));
                    }
                    FailIf(heights.Count < 2, $"{game}: carry fixture must exercise both native walking offsets.");
                    fixture.Step(1, Vector2.Zero, batched: batched);
                    wallNative.UpdateLinkItems(session.Entities.FrameCounter, 0);
                    CompareChild();
                    // Stage the scroll presentation separately from the native
                    // logical position, including the $00/$ff byte boundary.
                    Vector2 originalPosition = player.PrecisePosition;
                    int originalX = wallNative.Word(0xd00c), originalY = wallNative.Word(0xd00a);
                    foreach (var logical in new[] { new Vector2(52.75f, 5.96875f), new Vector2(52.75f, 255.96875f) })
                    {
                        player.SetScrollingTransitionPosition(logical, new Vector2(16, -24));
                        var nativePosition = OracleObjectPosition.FromPixels(logical);
                        wallNative.Word(0xd00c, nativePosition.XFixed);
                        wallNative.Word(0xd00a, nativePosition.YFixed);
                        wallNative.Call(6, 0x54df);
                        CompareChild();
                    }
                    player.SetScrollingTransitionPosition(originalPosition, Vector2.Zero);
                    wallNative.Word(0xd00c, originalX);
                    wallNative.Word(0xd00a, originalY);
                    wallNative.Call(6, 0x54df);
                    CompareChild();
                    StepChild(0, held: true, pressed: true);
                    if (primary)
                    {
                        // A released Bracelet projectile no longer owns grab state,
                        // but its parent still owns turning. Native mount air keeps both.
                        FailIf(bracelet.State != BraceletState.Throwing || wallNative[0xd204] != 4,
                            $"{game}: throw parent did not reach native state4 before mounting.");
                        // StepChild above executes isolated parent/child visits.
                        // Stage the same actual WALK cursor before comparing
                        // the full Link update, which now begins the mount.
                        LinkNativeAnimationDatabase.For(rooms.AssetRoot).Set(memory, 0x10);
                        wallNative.InitializeWalkingAnimation();
                        FailIf(memory.ReadWramByte(0xd020) != wallNative[0xd020],
                            $"{game}: native WALK fixture must start with the same counter.");
                        player.BeginCompanionMount(player.PrecisePosition);
                        wallNative.BeginCompanionMountAir();
                        FailIf(player.NativeDispatchAngle(1) != wallNative[0xd009] ||
                            player.NativeDispatchSpeed(1) != wallNative[0xd010],
                            $"{game}: setLinkMountingSpeed must publish the physical mount angle/speed.");
                        var parents = new ParentItemSlotState[4];
                        for (int visit = 0; visit < 60; visit++)
                        {
                            fixture.Step(1, Vector2.Zero, batched: batched);
                            wallNative.UpdateLinkItems(session.Entities.FrameCounter, 0);
                            CompareChild();
                            if (visit < 8)
                            {
                                player.CollectLiveParentSlots(parents);
                                FailIf(player.NativeDispatchAngle(1) != wallNative[0xd009] ||
                                    player.NativeDispatchSpeed(1) != wallNative[0xd010],
                                    $"{game}: mount arc movement angle/speed differs at visit {visit}.");
                                FailIf(memory.ReadWramByte(0xd030) != wallNative[0xd030] ||
                                    memory.ReadWramByte(0xd020) != wallNative[0xd020] ||
                                    (parents[0].Enabled != 0) != (wallNative[0xd200] != 0),
                                    $"{game}: companion mount retained parent/native animation mismatch at visit {visit}: mode {memory.ReadWramByte(0xd030)}/{wallNative[0xd030]}, timer {memory.ReadWramByte(0xd020)}/{wallNative[0xd020]}, parent {parents[0].Enabled}/{wallNative[0xd200]}, turning {memory.ReadField("wLinkTurningDisabled")}/{wallNative[memory.FieldAddress("wLinkTurningDisabled")]}.");
                            }
                        }
                    }
                    else
                    {
                        // A new Feather edge is admitted while the released
                        // Bracelet still owns ParentItem2 state4. The native
                        // full Link dispatcher runs independent air momentum
                        // and gravity without prematurely clearing the throw.
                        player.Inventory.GiveTreasure(TreasureId.Feather, 1);
                        player.Inventory.EquipA(TreasureId.Feather);
                        wallNative.LoadSave(rooms.SaveData);
                        FailIf(bracelet.State != BraceletState.Throwing || wallNative[0xd204] != 4,
                            $"{game}: jump fixture must begin during the released throw animation.");
                        var parents = new ParentItemSlotState[4];
                        for (int visit = 0; visit < 60; visit++)
                        {
                            bool moving = visit < 12;
                            fixture.Step(1, moving ? Vector2.Left : Vector2.Zero,
                                held: visit == 0 ? ["attack"] : [], pressed: visit == 0 ? ["attack"] : [],
                                batched: batched);
                            wallNative.UpdateLinkItems(session.Entities.FrameCounter, (moving ? 0x20 : 0) | (visit == 0 ? 1 : 0));
                            CompareChild();
                            player.CollectLiveParentSlots(parents);
                            FailIf(player.PrecisePosition != new Vector2(wallNative.Word(0xd00c) / 256f,
                                    wallNative.Word(0xd00a) / 256f) ||
                                player.ObjectZFixed != unchecked((short)wallNative.Word(0xd00e)) ||
                                (parents[0].Enabled != 0) != (wallNative[0xd200] != 0),
                                $"{game}: thrown/Feather overlap visit {visit}: clone XY {player.PrecisePosition}, " +
                                $"Z {player.ObjectZFixed}, parent {parents[0].Enabled}; native XY " +
                                $"{wallNative.Word(0xd00c)/256f},{wallNative.Word(0xd00a)/256f}, " +
                                $"Z {unchecked((short)wallNative.Word(0xd00e))}, parent {wallNative[0xd200]}.");
                        }
                    }
                    FailIf(!seenThrown || wallNative.ChildActive || bracelet.LiftedObject is not null,
                        $"{game}: original thrown Bracelet child must retire on impact.");
                }
            });
    }
}
