namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedState08AnimationLatchRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game,(root,batched)=>
            {
                var session=root._gameplaySession!;var player=root._scene.Player;
                var entities=session.Entities;var memory=session.Rooms.RuntimeState;
                var app=new ApplicationValidationFixture(root);
                if(game==OracleGame.Ages)root.LoadDebugRoom(0,0x33);else root._seasonsGameplay!.DebugTravel(0,0x97);
                entities.Clear();player.ClearNativeItemParents();player.Inventory.EquipA(0);player.Inventory.EquipB(0);
                player.WarpTo(new(80.25f,64.5f));player.Face(Vector2I.Down);
                var rom=new BraceletRom(session.Rooms.CurrentRoom,player.PrecisePosition,2,0xff,game:game);
                rom.LoadSave(session.Rooms.SaveData);rom[0xcd00]=1;
                // Execute both real state00 visits rather than staging a
                // guessed palette/radius pair in the isolated native fixture.
                player.ClearNativeLinkRegistersForRoomLoad();
                player.RequestNativeLinkInitialization();
                rom[0xd004]=0;
                app.Step(1,Vector2.Zero,batched:batched);
                rom.UpdateLinkItems(entities.FrameCounter,0);
                FailIf(!player.NativeLinkOamPublished || !player.NativeLinkCollisionRadiiPublished ||
                    memory.ReadWramByte(0xd01b)!=rom[0xd01b] || memory.ReadWramByte(0xd01c)!=rom[0xd01c] ||
                    memory.ReadWramByte(0xd026)!=rom[0xd026] || memory.ReadWramByte(0xd027)!=rom[0xd027],
                    $"{game}: state08 must begin with the same actual initialized palette and collision geometry.");
                FailIf(!player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a) != rom[0xd01a],
                    $"{game}: state08 fixture must start with an actual normal visibility publication.");
                memory.SetField("wDisabledObjects",0x81);rom[0xcc8a]=0x81;
                player.RequestNativeState08Control(new object());rom.RequestState08();
                void Step(int count)=>app.Step(count,Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    rom.UpdateLinkItems(entities.FrameCounter,0);
                    var link = TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                    FailIf(!link.fields.TryGetValue("visible_flags",out var visible) || visible is not int byteValue || byteValue != rom[0xd01a],
                        $"{game}: state08 must retain the known actual visibility byte.");
                    foreach(var (field,address) in new (string,int)[]
                    {
                        ("oam_flags_backup",0xd01b),("oam_flags",0xd01c),("collision_type",0xd024),
                        ("collision_radius_y",0xd026),("collision_radius_x",0xd027)
                    })
                        FailIf(!link.fields.TryGetValue(field,out var value) || value is not int observed || observed!=rom[address],
                            $"{game}: state08 must retain the actual initialized {field} register.");
                    if (rom[0xd030] == 0x10 && (rom[0xd01a]&0x80)!=0)
                        FailIf(!link.fields.TryGetValue("var34",out var variant) || Convert.ToInt32(variant)!=rom[0xd034],
                            $"{game}: actual state08 WALK composer must select its source variant despite forced presentation.");
                    foreach(int at in new[]{0xd005,0xd020,0xd021,0xd022,0xd023,0xd030,0xd031})
                        FailIf(memory.ReadWramByte(at)!=rom[at],$"{game}: state08 deferred animation byte ${at:x4} differs.");
                });
                Step(2);
                foreach(byte mode in new byte[]{2,8,0x10})
                {
                    int before=memory.ReadWramByte(0xd030);
                    memory.SetField("wcc50",mode);rom[0xcc50]=mode;
                    FailIf(memory.ReadWramByte(0xd030)!=before||rom[0xd030]!=before,
                        "Writing wcc50 must not select the new pose before Link's visit.");
                    Step(1);
                    FailIf(memory.ReadWramByte(0xd030)!=mode||memory.ReadField("wcc50")!=0||rom[0xcc50]!=0,
                        "Native state08 must consume the exact requested pose on its next visit.");
                }
                // The post-Link invincibility owner still executes while
                // this state is held. Verify its live palette write/restore.
                player.SetNativeContactRecoilCounters(10);
                player.ClearInteractionKnockback();
                rom[0xd02b]=10;
                Step(12);
                FailIf(rom[0xd02b]!=0 || player.InvincibilityFrames!=0 || rom[0xd01c]!=rom[0xd01b],
                    $"{game}: state08 must finish the live invincibility palette restore.");
                memory.SetField("wDisabledObjects",0);rom[0xcc8a]=0;Step(1);
                FailIf(!player.NativeNormalStateForInteraction||rom[0xd004]!=1,"Clearing the native mask must retire state08.");
                // Independent item-get case: leave the completed state08
                // lifecycle behind, and start both handlers on the same
                // walkable room with a real state00 visit.
                if(game==OracleGame.Ages)root.LoadDebugRoom(0,0x33);else root._seasonsGameplay!.DebugTravel(0,0x97);
                entities.Clear();player.ClearNativeItemParents();player.Inventory.EquipA(0);player.Inventory.EquipB(0);
                var room = session.Rooms.CurrentRoom;
                for(int y=0;y<room.HeightInTiles;y++)
                for(int x=0;x<room.WidthInTiles;x++)
                    room.SetPositionTileAndCollision(new(x*16+8,y*16+8),game==OracleGame.Ages?(byte)0x3a:(byte)4,0,0);
                player.WarpTo(new(80.25f,64.5f));player.Face(Vector2I.Down);
                rom=new BraceletRom(room,player.PrecisePosition,2,0xff,game:game);
                rom.LoadSave(session.Rooms.SaveData);rom[0xcd00]=1;rom[0xd004]=0;
                player.ClearNativeLinkRegistersForRoomLoad();player.RequestNativeLinkInitialization();
                app.Step(1,Vector2.Zero,batched:batched);rom.UpdateLinkItems(entities.FrameCounter,0);
                app.Step(1,Vector2.Down,batched:batched);rom.UpdateLinkItems(entities.FrameCounter,0x80);
                FailIf(player.NativeDispatchAngle(1)!=rom[0xd009] || player.NativeDispatchSpeed(1)!=rom[0xd010] ||
                    rom[0xd009]!=16 || rom[0xd010]==0,
                    $"{game}: item-get must start with actual nonzero motion; angle={player.NativeDispatchAngle(1)}/{rom[0xd009]}, speed={player.NativeDispatchSpeed(1)}/{rom[0xd010]}, state={player.NativeDispatchState}/{rom[0xd004]}.");
                memory.SetField("wDisabledObjects",0x81);rom[0xcc8a]=0x81;
                player.RequestGetItemState(0);rom.RequestGetItemState(0);
                void ItemGetStep()
                {
                    app.Step(1,Vector2.Zero,batched:batched);
                    rom.UpdateLinkItems(entities.FrameCounter,0);
                    var physical = TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                    foreach(var (field,address) in new (string,int)[]
                    {
                        ("angle",0xd009),("speed",0xd010),("var33",0xd033),
                        ("visible_flags",0xd01a),("collision_type",0xd024),
                        ("oam_flags_backup",0xd01b),("oam_flags",0xd01c),
                        ("collision_radius_y",0xd026),("collision_radius_x",0xd027)
                    })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=rom[address],
                            $"{game}: item-get must preserve actual {field} through state {rom[0xd004]:x2}:{rom[0xd005]:x2}.");
                }
                ItemGetStep();ItemGetStep();ItemGetStep();
                FailIf(rom[0xd004]!=4 || rom[0xd005]!=1,"Native item-get pose must remain active under mask.");
                memory.SetField("wDisabledObjects",0);rom[0xcc8a]=0;ItemGetStep();
                FailIf(rom[0xd004]!=1 || player.NativeDispatchState!=1,"Native item-get must release on actual mask clear.");

                // The same actually initialized palette survives state02.
                // Run the real invisible wait, recovery damage and flashing
                // post-Link owner in both ROMs, not staged OAM bytes.
                player.SetLocalRespawnPosition(new(40,40),Vector2I.Down);
                rom[0xcc21]=40;rom[0xcc22]=40;rom[0xcc23]=2;
                player.RequestForcedRespawn();rom[0xcc4f]=2;rom[0xcc51]=2;
                bool sawFlash=false,sawBackup=false;
                for(int visit=0;visit<30;visit++)
                {
                    app.Step(1,Vector2.Zero,batched:batched);
                    rom.UpdateLinkItems(entities.FrameCounter,0);
                    if (rom[0xd004]!=2 || rom[0xd005]!=3) continue;
                    var physical=TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                    foreach(var (field,address) in new (string,int)[]
                    {
                        ("oam_flags_backup",0xd01b),("oam_flags",0xd01c)
                    })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=rom[address],
                            $"{game}: actual respawn recovery palette must match at visit {visit}: {field}.");
                    sawFlash |= rom[0xd01c]==0x0d;
                    sawBackup |= rom[0xd01c]==rom[0xd01b];
                }
                FailIf(!sawFlash || !sawBackup || rom[0xd004]!=1 || player.NativeDispatchState!=1,
                    $"{game}: respawn recovery must exercise both invincibility palette phases and return to normal Link.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedState08AdjacentWallRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                bool ages = game == OracleGame.Ages;
                foreach (byte parameter in new byte[] { 0xff, 0 })
                {
                    if (ages) root.LoadDebugRoom(4, 0x65);
                    else root._seasonsGameplay!.DebugTravel(4, 0x19);
                    session.Entities.Clear();
                    player.ClearNativeItemParents();
                    player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                    byte position = ages ? (byte)0x58 : (byte)0x57;
                    FailIf(!rooms.TrySetTile(position, ChestDatabase.ClosedTile),
                        $"{game}: native chest fixture requires its collision tile.");
                    var start = new Vector2((position & 0x0f) * 16 + 8.25f, (position >> 4) * 16 + 18.25f);
                    player.WarpTo(start); player.Face(Vector2I.Up);
                    var native = new BraceletRom(rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
                    native.LoadSave(rooms.SaveData); native.InitializeWalkingAnimation(); native[0xcd00] = 1;
                    var app = new ApplicationValidationFixture(root);
                    void Step() { app.StepLogicalUpdates(1, Vector2.Zero, batched: batched); native.UpdateLinkItems(session.Entities.FrameCounter, 0); }
                    Step();
                    byte prior = native[0xd033];
                    FailIf((prior & 0xc0) != 0xc0 || !player.NativeWallProbeComparable || memory.ReadWramByte(0xd033) != prior,
                        $"{game}: real normal visit must publish both nonzero chest wall probes.");
                    memory.SetField("wDisabledObjects", 0x81); native[0xcc8a] = 0x81;
                    player.RequestNativeState08Control(new object(), parameter); native.RequestState08(); native[0xcc50] = parameter;
                    for (int visit = 0; visit < 4; visit++)
                    {
                        Step();
                        var physical = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                        FailIf(physical.fields["var33"] is not int observed || observed != native[0xd033],
                            $"{game} state08 parameter {parameter:x2} visit {visit}: actual wall register differs.");
                    }
                    FailIf(native[0xd033] != (parameter == 0 ? 0 : prior),
                        $"{game}: state08 entry must clear only when wcc50 was zero.");
                    memory.SetField("wDisabledObjects", 0); native[0xcc8a] = 0; Step();
                    FailIf(native[0xd004] != 1 || !player.NativeNormalStateForInteraction ||
                        !player.NativeWallProbeComparable || memory.ReadWramByte(0xd033) != native[0xd033],
                        $"{game}: state08 exit must retain the actual wall byte.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedForcedSwordSpinRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int ring in new[] { 0xff, (int)RingId.DoubleEdged, (int)RingId.Whimsical })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var entities = session.Entities;
                var memory = session.Rooms.RuntimeState;
                var app = new ApplicationValidationFixture(root);
                var ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(TreasureId.Sword);
                player.Inventory.SetScriptedActiveRing(ring);
                player.WarpTo(new(80, 64));
                player.Face(Vector2I.Down);
                // Staged mode-$03 sword pickup handoff: no A/B input initiates this spin.
                var rom = new BraceletRom(session.Rooms.CurrentRoom, player.PrecisePosition, 2, ring, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xd01a] = 0xc1;
                rom[0xcd00] = 1;
                rom.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // sword graphics are resident in this fixture.
                // State08 intentionally retains the preceding physical angle.
                // Execute actual down input on both engines before the forced
                // gate; WarpTo resets the clone's angle whereas the native
                // fixture constructor starts with its facing angle.
                app.Step(1, Vector2.Down, batched: batched);
                rom.UpdateLinkItems(entities.FrameCounter, 0x80);
                FailIf(player.NativePlanarAngle != rom[0xd009] || rom[0xd009] != 16 ||
                    player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                    $"{game}: forced spin fixture must first publish matching actual Down motion.");
                memory.SetField("wDisabledObjects", 0x81);
                rom[0xcc8a] = 0x81;
                player.RequestNativeState08Control(new object(), 0xff);
                rom.RequestState08();
                rom[0xcc50] = 0xff;
                app.Step(2, Vector2.Zero, batched: batched,
                    afterUpdate: () => rom.UpdateLinkItems(entities.FrameCounter, 0));
                FailIf(rom[0xd004] != 8 || rom[0xd005] != 1,
                    $"{game}: test did not enter the ROM's scripted item-use state.");

                var seed = entities.Random.CaptureState();
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                rom.ClearSounds();
                int initialNativeDraws = rom.RandomCalls;
                var sounds = root._sound.AttachPlayRequestAudit();
                memory.SetField("wcc63", 0xff);
                rom[0xcc63] = 0xff;
                int update = 0;
                app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(entities.FrameCounter, 0);
                    var current = entities.Random.CaptureState();
                    byte state = ++update == 1 ? (byte)1 : (byte)4;
                    FailIf(rom[0xd204] != state || rom[0xd604] != state,
                        $"{game}: ROM sword parent and child missed the expected state on update {update}.");
                    var slots = TasObjectSlots.Capture(session, player, player.NativeObjectSlotAllocated).Slots;
                    var physicalLink = slots["special"][0];
                    foreach (var (field, address) in new[] { ("angle", 0xd009), ("speed", 0xd010) })
                        FailIf(!physicalLink.fields.TryGetValue(field, out var observed) ||
                            observed is not int value || value != rom[address],
                            $"{game}: forced spin must retain actual Link {field} from the preceding normal visit.");
                    var parent = slots["special"][2];
                    var weapon = slots["item"][0];
                    foreach (var (slot, address) in new[] { (parent, 0xd200), (weapon, 0xd600) })
                    {
                        FailIf(slot.address != address || slot.occupied != (rom[address] != 0),
                            $"{game}: replay must capture native sword allocation at {address:x4}.");
                        foreach (var (field, value) in new[] { ("id", (int)rom[address + 1]), ("subid", (int)rom[address + 2]), ("state", (int)rom[address + 4]) })
                            FailIf(!slot.fields.TryGetValue(field, out var actual) || !Equals(actual, value),
                                $"{game}: sword slot {address:x4} {field} {actual}/{value} differs.");
                        if (slot.fields.TryGetValue("enabled", out var enabled))
                            FailIf(!Equals(enabled, (int)rom[address]), $"{game}: sword slot {address:x4} enabled differs.");
                    }
                    int expectedDraws = ring == (int)RingId.Whimsical ? 2 : 1;
                    FailIf(rom.RandomCalls - initialNativeDraws != expectedDraws ||
                        current.Calls - seed.Calls != expectedDraws || current.Rng1 != rom[0xff94] || current.Rng2 != rom[0xff95],
                        $"{game}: forced sword child must draw at creation, not when the spin begins, ring {ring:x2}.");
                    CompareSwordPhysicalSlots(session, player, rom, $"{game}: forced sword spin");
                    FailIf(!sounds.Requests.SequenceEqual(rom.Sounds) || memory.ReadField("wcc63") != rom[0xcc63],
                        $"{game}: forced sword child cue or parent handoff differs on update {update}.");
                });
            });
    }
}
