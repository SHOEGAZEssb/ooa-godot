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
                rom.LoadSave(session.Rooms.SaveData);rom.InitializeWalkingAnimation();rom[0xd01a]=0xc1;rom[0xcd00]=1;
                memory.SetField("wDisabledObjects",0x81);rom[0xcc8a]=0x81;
                player.RequestNativeState08Control(new object());rom.RequestState08();
                void Step(int count)=>app.Step(count,Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    rom.UpdateLinkItems(entities.FrameCounter,0);
                    foreach(int at in new[]{0xd005,0xd020,0xd021,0xd022,0xd023,0xd030,0xd031})
                        FailIf(memory.ReadWramByte(at)!=rom[at],$"{game}: state08 deferred animation byte ${at:x4} differs.");
                });
                Step(2);
                foreach(byte mode in new byte[]{2,8})
                {
                    int before=memory.ReadWramByte(0xd030);
                    memory.SetField("wcc50",mode);rom[0xcc50]=mode;
                    FailIf(memory.ReadWramByte(0xd030)!=before||rom[0xd030]!=before,
                        "Writing wcc50 must not select the new pose before Link's visit.");
                    Step(1);
                    FailIf(memory.ReadWramByte(0xd030)!=mode||memory.ReadField("wcc50")!=0||rom[0xcc50]!=0,
                        "Native state08 must consume the exact requested pose on its next visit.");
                }
                memory.SetField("wDisabledObjects",0);rom[0xcc8a]=0;Step(1);
                FailIf(!player.NativeNormalStateForInteraction||rom[0xd004]!=1,"Clearing the native mask must retire state08.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedForcedSwordSpinRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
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
                player.Inventory.SetScriptedActiveRing(0xff);
                player.WarpTo(new(80, 64));
                player.Face(Vector2I.Down);
                memory.SetField("wDisabledObjects", 0x81);

                // Staged mode-$03 sword pickup handoff: no A/B input initiates this spin.
                var rom = new BraceletRom(session.Rooms.CurrentRoom, player.PrecisePosition, 2, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xd01a] = 0xc1;
                rom[0xcd00] = 1;
                rom[0xcc8a] = 0x81;
                rom.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // sword graphics are resident in this fixture.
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
                    FailIf(rom.RandomCalls - initialNativeDraws != 1 ||
                        current.Calls - seed.Calls != 1 || current.Rng1 != rom[0xff94] || current.Rng2 != rom[0xff95],
                        $"{game}: forced sword child must draw once on creation, not when the spin begins.");
                    FailIf(!sounds.Requests.SequenceEqual(rom.Sounds) || memory.ReadField("wcc63") != rom[0xcc63],
                        $"{game}: forced sword child cue or parent handoff differs on update {update}.");
                });
            });
    }
}
