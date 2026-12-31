namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedLikeLikeRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckLikeLikeRoom(root, game, batched));
    }

    private static void CheckLikeLikeRoom(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        const int id = 0x24, enemies = 0xd080, stride = 0x100, linkSlot = 0xd000, active = 0x80;
        const int rng1 = 0xff94, rng2 = 0xff95, count = 0xcdd1, control = 0xcbca, scroll = 0xcd00;
        const int forceState = 0xcc4f, grabbed = 0x0d, textActive = 0xcba0, textId = 0xcba2;
        const int textOffset = 0x400, shieldLoss = 0x510b, damageCue = 0x5f, shieldFlag = 2;
        const int hold = 90, cooldown = 60, escapePresses = 19, approachPixels = 16;
        bool ages = game == OracleGame.Ages;
        // Ages $4:$5d places five uncounted ENEMY $59 producers before its two Like Likes.
        int firstSlot = ages ? 5 : 0;
        int first = enemies + firstSlot * stride;
        int warpsDisabled = ages ? 0xcc6e : 0xcc88;
        int group = ages ? 4 : 0, room = ages ? 0x5d : 0xbc, treasureFlags = ages ? 0xc69a : 0xc692;
        Vector2[] positions = ages ? [new(120,88), new(152,104)] :
            [new(72,40), new(72,56), new(104,72), new(120,72)];
        if (ages) root.LoadDebugRoom(group, room);
        else root._seasonsGameplay!.LoadRoom(room, season: 0, spawn: false);
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var dialogue = root._scene.Dialogue;
        var app = new ApplicationValidationFixture(root);
        var sounds = root._sound.AttachPlayRequestAudit();
        var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
        // Seasons objectGfxHeaderTable[$7f], normalized to tile zero.
        graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(0x064e, speed: 31, angle: 0x1a, bank: 0, objectPage: 0x80,
            objectOffset: 0, dataAddress: 0x6ae0, restoresBank: false);

        foreach (int presses in new[] { escapePresses - 1, escapePresses })
        {
            string context = $"{game} ${group}:${room:x2} $24:$00 presses={presses} batch={batched}";
            link.Inventory.GiveTreasure(TreasureId.Shield, 2);
            link.Inventory.EquipA(TreasureId.Shield);
            link.Inventory.EquipB(0);
            link.WarpTo(positions[0] + Vector2.Right * approachPixels);
            link.ResetLinkInvincibility();
            link.Face(Vector2I.Left);
            FailIf(session.Rooms.CurrentRoom.IsSolid(link.Position), $"{context} approach starts on solid terrain.");
            var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
            entities.Random.RestoreState(seed);
            entities.LoadRoom(group, session.Rooms.CurrentRoom);
            var rom = SharedNativeEnemyReference(session.Rooms, link, id);
            rom[rng1] = seed.Rng1;
            rom[rng2] = seed.Rng2;
            if (ages) rom[0xcc05] = 2;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(session.Rooms.AssetRoot).Root(group, room));
            rom[control] = 0;
            rom[scroll] = 1;
            rom[linkSlot + 8] = 3;
            rom[linkSlot + 9] = 24;
            rom.InitializeLinkOamVariables();
            rom.InitializeWalkingAnimation();
            int tick = 0, startFrame = entities.FrameCounter, health = link.HealthQuarters;
            int initialSounds = sounds.Requests.Count(cue => cue == SoundId.SndDamageLink);
            Vector2 Position(int at) => new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
            var actors = entities.Entities<LikeLikeCharacter>();
            FailIf(actors.Count != positions.Length || entities.RoomEnemyCount != positions.Length ||
                rom[count] != positions.Length, $"{context} expected {positions.Length} Like Likes, " +
                $"got {actors.Count}, counts {entities.RoomEnemyCount}/{rom[count]}.");
            for (int i = 0; i < firstSlot; i++)
                FailIf(entities.EnemySlots.Resolve(i)?.Node is not ItemDropProducer || rom[enemies + i * stride + 1] != 0x59,
                    $"{context} expected an item-drop producer in slot {i}.");
            for (int i = 0; i < positions.Length; i++)
            {
                int at = first + stride * i;
                FailIf(entities.EnemySlots.Resolve(firstSlot + i)?.Node != actors[i] || actors[i].Position != positions[i] ||
                    !actors[i].InitializationPending || actors[i].Health != rom[at + 0x29] ||
                    actors[i].Animation.RemainingUpdates != rom[at + 0x20] ||
                    rom[at + 1] != id || rom[at + 2] != 0 || Position(at) != positions[i],
                    $"{context} slot {firstSlot + i} expected {positions[i]}, got {actors[i].Position}/{Position(at)}.");
            }

            void Step(int updates, bool left = false, bool press = false)
            {
                app.StepLogicalUpdates(updates, left ? Vector2.Left : Vector2.Zero, press ? ["attack"] : [],
                    press ? ["attack"] : [], batched, () =>
                {
                    bool terminalGrab = rom[linkSlot + 4] == grabbed && rom[linkSlot + 5] == 4;
                    tick++;
                    rom.UpdateCombatFrame((startFrame + tick) & 0xff, left ? 0x20 : press ? 1 : 0);
                    string where = $"{context} update {tick}";
                    for (int i = 0; i < actors.Count; i++)
                    {
                        var actor = actors[i];
                        int at = first + i * stride;
                        FailIf(actor.Position != Position(at) || actor.State != rom[at + 4] ||
                            actor.Counter1 != rom[at + 6] || actor.Counter2 != rom[at + 7] ||
                            actor.Angle != rom[at + 9] || actor.CollisionEnabled != ((rom[at + 0x24] & active) != 0) ||
                            actor.PendingHit != ((rom[at + 0x2a] & active) != 0) || actor.Health != rom[at + 0x29] ||
                            actor.Animation.RemainingUpdates != rom[at + 0x20] || actor.AnimationParameter != rom[at + 0x21],
                            $"{where} slot {firstSlot + i} XY {actor.Position}/{Position(at)}, state {actor.State}/{rom[at + 4]}, " +
                            $"counters {actor.Counter1},{actor.Counter2}/{rom[at + 6]},{rom[at + 7]}, " +
                            $"angle {actor.Angle}/{rom[at + 9]}, collision {actor.CollisionEnabled}/{rom[at + 0x24]:x2}, " +
                            $"pending {actor.PendingHit}/{rom[at + 0x2a]:x2}, HP {actor.Health}/{rom[at + 0x29]}.");
                        if (!ages && i == 0)
                            CompareSeasonsInteractionPixels(rom, graphics, actor.CurrentAnimationTexture,
                                actor.Animation.CurrentOffset, at, where, tileBase: 12);
                    }
                    var rng = entities.Random.CaptureState();
                    FailIf(rng.Rng1 != rom[rng1] || rng.Rng2 != rom[rng2] || rng.Calls - seed.Calls != rom.RandomCalls,
                        $"{where} RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
                    int damageSounds = sounds.Requests.Count(cue => cue == SoundId.SndDamageLink) - initialSounds;
                    int nativeSounds = rom.Sounds.Count(cue => cue == damageCue);
                    if (rom[linkSlot + 4] == grabbed && rom[linkSlot + 5] == 1)
                    {
                        var memory = session.Rooms.RuntimeState;
                        var physical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                        FailIf(!link.NativeEnemyGrabCollisionRetained ||
                            Convert.ToInt32(physical.fields["collision_type"]) != rom[linkSlot + 0x24],
                            $"{where} held Link's actual collision byte must remain disabled until release.");
                        foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[linkSlot+offset],
                                $"{where} held Link's actual retained rendering {field} differs: sampled={value ?? "missing"} clone={memory.ReadWramByte(linkSlot+offset):x2} rom={rom[linkSlot+offset]:x2} visible={link.Visible} oamPublished={link.NativeLinkOamPublished}.");
                        FailIf(memory.ReadWramByte(linkSlot + 0x30) != rom[linkSlot + 0x30] ||
                            memory.ReadWramByte(linkSlot + 0x31) != rom[linkSlot + 0x31] ||
                            memory.ReadWramByte(linkSlot + 0x20) != rom[linkSlot + 0x20],
                            $"{where} held Link must retain the native cleared animation mode and frozen graphics cursor.");
                    }
                    if (rom[linkSlot + 4] == grabbed && rom[linkSlot + 5] == 4 || terminalGrab)
                    {
                        var physical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                        foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c), ("collision_type",0x24) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[linkSlot+offset],
                                $"{where} simple release must retain actual {field} {value}/{rom[linkSlot+offset]:x2}.");
                        if (terminalGrab)
                            foreach (var (field,offset) in new (string,int)[] { ("angle",0x09), ("speed",0x10), ("var33",0x33) })
                                FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[linkSlot+offset],
                                    $"{where} terminal simple release must retain actual {field} {value}/{rom[linkSlot+offset]:x2}.");
                    }
                    FailIf(link.PrecisePosition != Position(linkSlot) || link.EnemyGrabPending != (rom[forceState] == grabbed) ||
                        link.EnemyGrabActive != (rom[linkSlot + 4] == grabbed) ||
                        link.EnemyGrabActive && (link.EnemyGrabSubstate != rom[linkSlot + 5] ||
                            link.NativeDispatchSubstate(grabbed) != rom[linkSlot + 5]) ||
                        link.HealthQuarters != health || link.World.NativeWarpsDisabled != (rom.ReadNativeByte(warpsDisabled) != 0) ||
                        link.InvincibilityFrames != unchecked((sbyte)rom[linkSlot + 0x2b]) ||
                        link.NativeContactSignal != (rom[linkSlot + 0x2a] != 0) ||
                        rom[linkSlot + 0x2a] != 0 && link.NativeContactMask != rom[linkSlot + 0x2a] ||
                        link.NativeKnockbackAngle != rom[linkSlot + 0x2c] ||
                        dialogue.IsOpen != (rom[textActive] != 0) ||
                        link.Inventory.HasTreasure(TreasureId.Shield) != ((rom.ReadNativeByte(treasureFlags) & shieldFlag) != 0) ||
                        damageSounds != nativeSounds,
                        $"{where} Link {link.PrecisePosition}/{Position(linkSlot)}, grab {link.EnemyGrabPending}," +
                        $"{link.EnemyGrabSubstate}/{rom[forceState]},{rom[linkSlot + 4]},{rom[linkSlot + 5]}, " +
                        $"invincibility {link.InvincibilityFrames}/{unchecked((sbyte)rom[linkSlot + 0x2b])}, " +
                        $"contact {link.NativeContactSignal}/{rom[linkSlot + 0x2a]:x2}, angle {link.NativeKnockbackAngle}/{rom[linkSlot + 0x2c]}, " +
                        $"health {link.HealthQuarters}/{health}, warp gate {link.World.NativeWarpsDisabled}/{rom.ReadNativeByte(warpsDisabled)}, " +
                        $"text {dialogue.IsOpen}/{rom[textActive]}, shield {link.Inventory.HasTreasure(TreasureId.Shield)}/{rom.ReadNativeByte(treasureFlags):x2}, " +
                        $"damage sounds {damageSounds}/{nativeSounds}.");
                });
            }

            Step(2);
            // each source's first initialized enemy visit loads its header.
            // Compare native residency, not sprite presence alone.
            byte header = EnemyDefinitionDatabase.For(session.Rooms.AssetRoot).GraphicsHeader(id);
            int headers = ages ? 0xcc08 : 0xcc07;
            FailIf(!Enumerable.Range(0, 8).Any(slot => session.Rooms.RuntimeState.ReadWramByte(headers + slot * 2) == header) ||
                !Enumerable.Range(0, 8).Any(slot => rom.ReadNativeByte(headers + slot * 2) == header),
                $"{context}: native state-zero Like Like header ${header:x2} missing.");
            for (int i = 0; i < approachPixels && !link.EnemyGrabPending; i++) Step(1, left: true);
            FailIf(!link.EnemyGrabPending || !actors[0].PendingHit,
                $"{context} expected deferred capture in slot {firstSlot}, Link {link.Position}, enemy {actors[0].Position}.");
            Step(1);
            FailIf(actors[0].Counter2 != hold || !link.EnemyGrabActive, $"{context} capture did not begin.");
            for (int i = 0; i < presses; i++) { Step(1, press: true); Step(1); }
            Step(hold - 2 * presses - 1);
            FailIf(actors[0].Counter2 != 1 || actors[0].Counter1 != presses || dialogue.IsOpen,
                $"{context} wrong hold boundary.");
            Step(1, press: true);
            bool lost = presses < escapePresses;
            FailIf(dialogue.IsOpen != lost || lost && (dialogue.SourceTextId != shieldLoss || rom.Word(textId) != shieldLoss + textOffset) ||
                link.Inventory.HasTreasure(TreasureId.Shield) == lost || actors[0].Counter2 != cooldown,
                $"{context} expected shield loss={lost}, got text ${dialogue.SourceTextId:x4}/${rom.Word(textId) - textOffset:x4}, cooldown {actors[0].Counter2}.");
            Step(1);
            FailIf(link.EnemyGrabActive, $"{context} Link still grabbed after release.");
            if (lost) { dialogue.Close(); rom[textActive] = 0; }
            // the text branch freezes the enemy on Link's release update.
            Step(lost ? cooldown : cooldown - 1);
            FailIf(!actors[0].CollisionEnabled || actors[0].Counter2 != 0, $"{context} collision did not resume.");
            var released = link.PrecisePosition;
            Step(1, left: true);
            FailIf(link.PrecisePosition == released, $"{context} Link could not walk after release.");
        }
    }
}
