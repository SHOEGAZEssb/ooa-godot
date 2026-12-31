namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareSwordPhysicalSlots(GameplaySession session, Player player, BraceletRom rom, string context)
    {
        var slots = TasObjectSlots.Capture(session, player, true).Slots;
        var parent = slots["special"][2];
        var child = slots["item"][0];
        FailIf(parent.occupied != (rom[0xd200] != 0) || child.occupied != (rom[0xd600] != 0),
            context + ": actual sword parent/child allocation differs.");
        void Check(TasObjectSlot slot, string field, object expected)
        {
            FailIf(!slot.fields.TryGetValue(field, out var actual) || !Equals(actual, expected),
                context + $": slot 0x{slot.address:x4} {field} differs: {actual}/{expected}.");
        }
        if (parent.occupied == true)
        {
            Check(parent, "enabled", (int)rom[0xd200]);
            Check(parent, "anim_counter", (int)rom[0xd220]);
            Check(parent, "anim_parameter", (int)rom[0xd221]);
            Check(parent, "animation_pointer", rom.Word(0xd222));
            Check(parent, "var30", (int)rom[0xd230]);
            Check(parent, "var31", (int)rom[0xd231]);
            Check(parent, "var3a", (int)rom[0xd23a]);
            Check(parent, "var3f", (int)rom[0xd23f]);
            Check(parent, "subid", (int)rom[0xd202]);
            Check(parent, "var03", (int)rom[0xd203]);
            Check(parent, "state", (int)rom[0xd204]);
            if (rom[0xd204] is 2 or 3 or 5 or 6)
                Check(parent, "counter1", (int)rom[0xd206]);
        }
        if (child.occupied == true)
        {
            Check(child, "collision_type", (int)rom[0xd624]);
            Check(child, "var2a", (int)rom[0xd62a]);
            if ((rom[0xd61a]&0x80)!=0) Check(child, "oam_flags", (int)rom[0xd61c]);
            if (rom[0xd604] == 3)
            {
                Check(child, "counter1", (int)rom[0xd606]);
                FailIf(player.SwordUsesChargedPalette != (rom[0xd61c] == 0x0d),
                    context + ": charged weapon palette must follow the actual native child counter.");
            }
            if (rom[0xd604] != 0)
            {
                Check(child, "damage", (int)rom[0xd628]);
                Check(child, "var31", (int)rom[0xd631]);
                Check(child, "var3a", (int)rom[0xd63a]);
                FailIf(player.NativeSwordChildBaseDamage != rom[0xd63a],
                    context + $": actual retained sword base damage {player.NativeSwordChildBaseDamage}/{rom[0xd63a]} differs.");
            }
            if (player.NativeSwordContactArc is not null)
            {
                Check(child, "var30", (int)rom[0xd630]);
                Check(child, "collision_radius_y", (int)rom[0xd626]);
                Check(child, "collision_radius_x", (int)rom[0xd627]);
                Check(child, "x_fixed", rom.Word(0xd60c));
                Check(child, "y_fixed", rom.Word(0xd60a));
                Check(child, "z_fixed", (int)unchecked((short)rom.Word(0xd60e)));
            }
            Check(child, "related_obj1", rom.Word(0xd616));
            if (parent.occupied == true) Check(parent, "related_obj2", rom.Word(0xd218));
            Check(child, "direction", (int)rom[0xd608]);
            Check(child, "angle", (int)rom[0xd609]);
            Check(child, "visible_flags", (int)rom[0xd61a]);
            Check(child, "visible", (rom[0xd61a] & 0x80) != 0);
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedSwordWalkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var (directionHeld, grabSword) in new[] { (true, false), (false, false), (true, true) })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                Vector2 start = Enumerable.Range(2, 6)
                    .SelectMany(row => Enumerable.Range(2, 6).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => Enumerable.Range(0, 7).All(step =>
                        !player.World.Collides(point + Vector2.Up * step) &&
                        player.World.GetActiveTerrain(point + Vector2.Up * step).Terrain.Type == TerrainType.Normal));
                player.WarpTo(start);
                player.Face(Vector2I.Up);
                var app = new ApplicationValidationFixture(root);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;
                rom.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                const int animationMode = 0xd030, graphic = 0xd031, counter = 0xd020;
                const int up = 0x40, pressB = 2;
                void StepRom(int buttons) => rom.UpdateLinkItems(session.Entities.FrameCounter, buttons, interactions: grabSword);
                void CheckAnimation()
                {
                    FailIf(memory.ReadWramByte(animationMode) != rom[animationMode] ||
                        memory.ReadWramByte(graphic) != rom[graphic] || player.LinkAnimationCounter != rom[counter],
                        $"{game}: sword lock cursor mode/graphic/counter {memory.ReadWramByte(animationMode):x2}/{memory.ReadWramByte(graphic):x2}/{player.LinkAnimationCounter} vs ROM {rom[animationMode]:x2}/{rom[graphic]:x2}/{rom[counter]}.");
                    var link = TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                    FailIf(link.fields["animation_pointer"] is not int pointer || pointer != rom.Word(0xd022),
                        $"{game}: actual Link animation cursor must match the complete source-bank pointer.");
                }

                app.Step(1, Vector2.Zero, batched: batched);
                StepRom(0);
                CheckAnimation();
                // Three walk updates place Link in the second walk graphic.
                for (int step = 0; step < 3; step++)
                {
                    app.Step(1, Vector2.Up, batched: batched);
                    StepRom(up);
                    CheckAnimation();
                }
                Vector2 beforeSword = player.PrecisePosition;
                FailIf(beforeSword.Y >= start.Y, $"{game}: the fixture must walk before starting a sword swing.");
                GroundTreasurePickup? pickup = null;
                int child = 0;
                if (grabSword)
                {
                    pickup = session.Entities.TrySpawnScriptTreasure(TreasureId.Sword, 3, player, "treasure.s:@grabMode3")
                        ?? throw new InvalidOperationException("No interaction slot for the spin-slash sword.");
                    child = 0xd040 + 0x100 * session.Entities.InteractionSlot(pickup);
                    rom[child] = 1;
                    rom[child + 1] = 0x60;
                    rom[child + 2] = TreasureId.Sword;
                    rom[child + 3] = 3;
                    rom[child + 0x0b] = (byte)player.Position.Y;
                    rom[child + 0x0d] = (byte)player.Position.X;
                }
                var input = directionHeld ? Vector2.Up : Vector2.Zero;
                for (int step = 0; step < 3; step++)
                {
                    app.Step(1, input, held: step == 0 ? ["item"] : [],
                        pressed: step == 0 ? ["item"] : [], batched: batched);
                    StepRom((directionHeld ? up : 0) | (step == 0 ? pressB : 0));
                    CheckAnimation();
                    if (!grabSword) CompareSwordPhysicalSlots(session, player, rom, $"{game}: fractional walk then sword contact");
                    if (pickup is not null)
                    {
                        FailIf((int)pickup.State != rom[child + 4] || player.World.DialogueOpen,
                            $"{game}: a silent sword reward must remain an object, not a textbox, on visit {step + 1}.");
                        foreach (string field in new[] { "wLinkForceState", "wDisabledObjects" })
                            FailIf(memory.ReadField(field) != rom.ReadNativeByte(memory.FieldAddress(field)),
                                $"{game}: spin-slash sword {field} differs on visit {step + 1}.");
                        FailIf(rom[child + 4] != (step == 0 ? 1 : 3) ||
                            rom[child + 5] != (step == 2 ? 1 : 0),
                            $"{game}: the ROM fixture must initialize, collect, then take control on sequential visits.");
                    }
                    FailIf(!player.IsAttacking || rom[0xd200] == 0 || player.PrecisePosition != beforeSword ||
                        player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                        $"{game}: sword must retain its parent and stationary coordinates.");
                }
            });
    }
    [Godot.IgnoreMember]
    private void ValidateSharedSwordRestartContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool doubleEdged in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                player.Inventory.SetScriptedActiveRing(doubleEdged ? (int)RingId.DoubleEdged : 0xff);
                player.Inventory.SetScriptedHealth(player.Inventory.MaxHealthQuarters);
                Vector2 start = Enumerable.Range(2, 5)
                    .SelectMany(row => Enumerable.Range(2, 5).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => !player.World.Collides(point) &&
                        player.World.GetActiveTerrain(point).Terrain.Type == TerrainType.Normal);
                player.WarpTo(start);
                player.Face(Vector2I.Up);
                var app = new ApplicationValidationFixture(root);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, start, ObjectDirection.Up, player.Inventory.ActiveRing, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;
                rom.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                const int weapon = 0xd600, state = 4, contact = 0x2a, buttonB = 2;
                void Step(bool held, bool pressed = false)
                {
                    app.Step(1, Vector2.Zero, held ? ["item"] : [], pressed ? ["item"] : [], batched);
                    rom.UpdateLinkItems(session.Entities.FrameCounter, held ? buttonB : 0);
                    CompareSwordPhysicalSlots(session, player, rom, $"{game}: sword restart/charge");
                    FailIf((byte)player.PendingSwordContact != rom[weapon + contact],
                        $"{game}: sword child contact {(byte)player.PendingSwordContact:x2}/{rom[weapon + contact]:x2}.");
                }
                Step(false);
                Step(true, pressed: true);
                FailIf(player.SwordState != SwordActionState.Swing || rom[weapon + state] != 1,
                    $"{game}: the fixture must start both sword children before staging contact.");
                // stage the collision signal that a hit publishes on the child.
                player.QueueSwordEnemyContact();
                rom[weapon + contact] = 1;
                for (int visit = 0; visit < 3; visit++) Step(false);
                FailIf(player.SwordCanRestart == doubleEdged || player.PendingSwordContact == SwordContactFlags.None,
                    $"{game}: original child must retain the hit, with Double-Edged priority locking replacement.");
                int previousFrame = player.SwordStateFrame;
                int previousNativeDraws = rom.RandomCalls;
                var previousRng = session.Entities.Random.CaptureState();
                Step(true, pressed: true);
                if (doubleEdged)
                {
                    var currentRng = session.Entities.Random.CaptureState();
                    FailIf(rom[0xd200] != 0xe1 || rom[weapon + contact] != 1 ||
                        player.PendingSwordContact != SwordContactFlags.Enemy ||
                        player.SwordStateFrame != previousFrame + 1 ||
                        rom.RandomCalls != previousNativeDraws ||
                        currentRng.Calls != previousRng.Calls || currentRng.Rng1 != previousRng.Rng1 ||
                        currentRng.Rng2 != previousRng.Rng2,
                        $"{game}: Double-Edged must reject a new sword allocation, retaining the actual child and RNG.");
                    return;
                }
                FailIf(rom[weapon + contact] != 0, $"{game}: the native restarted swing did not clear the outgoing child's hit.");
                for (int visit = 0; visit < 20; visit++) Step(true);
                FailIf(player.SwordState != SwordActionState.Held || rom[weapon + state] != 2,
                    $"{game}: a clean restarted swing must enter held rather than cancel on the outgoing hit.");
                // Exact native contact $04 selects the return-to-held poke,
                // unlike ordinary enemy contact $01. Stage the collision
                // signal in both physical child owners.
                player.QueueSwordEnemyContact(SwordContactFlags.EnemySword);
                rom[weapon + contact] = 4;
                Step(true);
                FailIf(player.SwordState != SwordActionState.Poke || rom[0xd204] != 5 || rom[0xd202] != 1,
                    $"{game}: sword-to-sword contact must select native subtype one.");
                for (int visit = 0; visit < 30 && player.SwordState != SwordActionState.Held; visit++) Step(true);
                FailIf(player.SwordState != SwordActionState.Held || rom[0xd204] != 2,
                    $"{game}: subtype-one poke must return to the held state when the button remains down.");
                for (int visit = 0; visit < 60 && player.SwordState != SwordActionState.Charged; visit++) Step(true);
                FailIf(player.SwordState != SwordActionState.Charged || rom[weapon + state] != 3,
                    $"{game}: real charge visits must reach the native charged state and retained counter.");
                for (int visit = 0; visit < 12; visit++) Step(true);
                Step(false);
                FailIf(player.SwordState != SwordActionState.Spin || rom[weapon + state] != 4,
                    $"{game}: charged release must select the native spin.");
                // The native collision scan sets the child contact byte;
                // swordParent state4 must leave it untouched until retirement.
                player.QueueSwordEnemyContact();
                rom[weapon + contact] = 1;
                for (int visit = 0; visit < 6; visit++) Step(false);
                FailIf(rom[weapon + contact] != 1 || player.PendingSwordContact != SwordContactFlags.Enemy,
                    $"{game}: native spin must retain its live weapon contact flag.");
            });
    }

}
