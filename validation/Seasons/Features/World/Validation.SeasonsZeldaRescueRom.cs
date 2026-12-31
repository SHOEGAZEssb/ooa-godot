namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsZeldaRescueRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.Sword, 1);
                s.Inventory.EquipA(TreasureId.Sword);
                s.Inventory.EquipB(0);
                s.Save.WriteField("wActiveRing", (byte)RingId.DoubleEdged);
                Visit(false, false);
                Visit(true, true);
                Visit(true, false);
                Visit(true, false, guardsFirst: true);
                Visit(true, false, scroll: true);

                void Visit(bool asked, bool saved, bool scroll = false, bool guardsFirst = false)
                {
                    const byte room = 0x77, group = 0, first = 2, last = 8;
                    const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, signal = 0xcfc0;
                    const int disabled = 0xcca4, transitions = 0xccab, enemies = 0xcc30, linkId = 0xd001;
                    const int scrollMode = 0xcd00, scrolling = 8, normal = 1;
                    const int initialEnemies = 4, guards = 4, timeout = 1500, firstWave = 3, secondWave = 38;
                    const int walkId = 8, forceState = 0xcc6a, linkOverride = 0xcc72, walkRight = 0x10;
                    const int disableLinkContact = 0xcbca, lastGuard = initialEnemies + guards - 1;
                    const int enabled = 0x40, id = 0x41, subId = 0x42, var03 = 0x43, state = 0x44, substate = 0x45;
                    const int wait = 0x46, move = 0x47, y = 0x4b, x = 0x4d;
                    s.Memory.SetField("wIsLinkedGame", 1);
                    s.Save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda, asked);
                    s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire, saved);
                    s.Entities.ClearRecentEnemyDefeats();
                    var seed = s.Entities.Random.CaptureState() with { Rng1 = 0x34, Rng2 = 0x12 };
                    s.Entities.Random.RestoreState(seed);
                    if (scroll)
                    {
                        s.LoadRoom(room - 1, 0);
                        var edge = Enumerable.Range(1, 6).Select(row => new Vector2(154, row * 16 + 8))
                            .First(point => !s.Link.World.Collides(point) && s.Link.World.GetActiveTerrain(point).Terrain.Hazard == HazardType.None);
                        s.Link.WarpTo(edge);
                        s.Link.Face(Vector2I.Right);
                        app.Step(1, Vector2.Right);
                        FailIf(!s.Transitions.ScrollActive || s.Room.Id != room, $"Expected $0:$76 -> $0:$77 from {edge}.");
                    }
                    else
                    {
                        s.LoadRoom(room, 0, group: group);
                        s.Link.WarpTo(guardsFirst ? new(80, 104) : new(41, 96));
                        s.Link.Face(Vector2I.Up);
                    }
                    var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.SetNativeByte(0xcc01, 1);
                    rom.SetNativeByte(0xcc49, group);
                    rom.SetNativeByte(0xcc4c, room);
                    rom.SetNativeByte(scrollMode, normal);
                    rom.SetNativeByte(0xcc51, (byte)s.Sound.NativeActiveMusic);
                    rom.SetNativeByte(0xcc62, (byte)s.Sound.NativeRoomMusic);
                    rom.InitializeWalkingAnimation();
                    rom[0xff94] = seed.Rng1;
                    rom[0xff95] = seed.Rng2;
                    rom.GeneratePlacementBuffer();
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                    string scenario = $"Seasons $0:$77 asked={asked} saved={saved} scroll={scroll} guardsFirst={guardsFirst} batched={batched}";
                    FailIf(s.Entities.InteractionSlots.Resolve(first) is not SeasonsZeldaRescueRoom ||
                        rom[0xd241] != SeasonsInteractionId.ZeldaKidnappedRoom, $"{scenario} missing placed controller.");
                    int update = 0, texts = 0, battle = 0, rings = s.Inventory.UnappraisedRingCount;
                    bool active = asked && !saved, returning = false, queuedDuringWalk = false, attack = false;
                    var walkingPixels = new HashSet<ulong>();
                    if (active && !scroll)
                    {
                        // isolate the scripted gate from incidental contact until the staged final encounter.
                        s.Entities.DisableLinkCollisionsAndMenu();
                        rom[disableLinkContact] = 1;
                    }
                    if (scroll)
                    {
                        const int scrollTimeout = 160;
                        rom.SetNativeByte(scrollMode, scrolling);
                        while (s.Transitions.ScrollActive && update < scrollTimeout)
                            app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Step);
                        FailIf(s.Transitions.ScrollActive, $"{scenario} scroll did not finish.");
                        rom.SetNativeByte(scrollMode, normal);
                        app.StepLogicalUpdates(2, Vector2.Zero, batched: batched, afterUpdate: Step);
                        FailIf(s.DisabledObjects == 0, $"{scenario} rescue did not start after scroll.");
                        return;
                    }
                    for (; update < timeout; )
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, attack ? ["attack"] : [], attack ? ["attack"] : [], batched, Step);
                        attack = false;
                        if (!active && update == 2) return;
                        if (s.Dialogue.IsOpen)
                        {
                            Compare("text order", s.Dialogue.SourceTextId ?? -1, texts switch
                            {
                                6 => 0x0054, 7 => 0x050a, _ => 0x0504 + texts
                            });
                            texts++;
                            s.Dialogue.Close();
                            rom.SetNativeByte(textActive, 0);
                        }
                        if (rom[signal] == 3 && rom.ReadNativeByte(disabled) == 0 && ++battle is firstWave or secondWave)
                        {
                            // retire one group at a time so each must independently hold the script gate.
                            bool retireGuards = (battle == firstWave) == guardsFirst;
                            if (battle == secondWave)
                            {
                                s.Entities.EnableLinkCollisionsAndMenu();
                                rom[disableLinkContact] = 0;
                            }
                            foreach (int slot in Enumerable.Range(retireGuards ? initialEnemies : 0, retireGuards ? guards : initialEnemies))
                            {
                                int page = 0xd080 + slot * 256;
                                FailIf(rom[page] == 0, $"{scenario} missing enemy {slot}.");
                                if (battle == secondWave && slot == lastGuard)
                                {
                                    // leave the last guard in sword reach and let combat and its death puff release the gate.
                                    const int targetX = 41, targetY = 80, stun = 0x2e, stunTicks = 90;
                                    var guard = (ArrowMoblinCharacter)s.Entities.EnemySlots.At(slot)!.PresentationNode!;
                                    guard.Position = new(targetX, targetY);
                                    guard.ApplyBoomerangStun(stunTicks);
                                    rom.Word(page + 10, targetY * 256);
                                    rom.Word(page + 12, targetX * 256);
                                    rom[page + stun] = stunTicks;
                                    attack = true;
                                    continue;
                                }
                                s.Entities.RetireEntity(s.Entities.EnemySlots.At(slot)!);
                                // enemyDelete clears the full slot. The collision pass reads collisionType even when enabled is zero.
                                const int enemyBytes = 0x40;
                                for (int offset = 0; offset < enemyBytes; offset++) rom.SetNativeByte(page + offset, 0);
                                rom.SetNativeByte(enemies, (byte)(rom.ReadNativeByte(enemies) - 1));
                            }
                        }
                        if (active && (rom.ReadNativeByte(0xc6ce) & 8) != 0)
                        {
                            returning = true;
                            app.Step(15, Vector2.Right, batched: batched, afterUpdate: Step);
                            Compare("text count", texts, 8);
                            Compare("ring count", s.Inventory.UnappraisedRingCount, rings + 1);
                            Compare("ring", s.Inventory.UnappraisedRingAt(rings), (int)RingId.BlueJoy | 0x40);
                            FailIf(walkingPixels.Count < 2 || !guardsFirst && !queuedDuringWalk, $"{scenario} missed the walking handoff.");
                            FailIf(!s.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire) || battle < secondWave ||
                                s.DisabledObjects != 0 || s.Memory.ReadField("wDisableScreenTransitions") != 0,
                                $"{scenario} incomplete rescue.");
                            return;
                        }
                    }
                    throw new InvalidOperationException($"{scenario} timed out at signal ${rom[signal]:x2}.");

                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{scenario} update {update} {field} ${actual:x2}/ROM ${expected:x2}.");

                    void Step()
                    {
                        update++;
                        if (rom.ReadNativeByte(scrollMode) == scrolling)
                        {
                            rom.AdvanceEnemies(s.FrameCounter);
                            rom.AdvanceInteractions(s.FrameCounter);
                        }
                        else rom.UpdateCombatFrame(s.FrameCounter, attack ? 1 : returning ? walkRight : 0, interactions: true);
                        if (!guardsFirst && battle >= secondWave && rom[signal] == 3)
                        {
                            const int guardPage = 0xd080 + lastGuard * 256, hp = 0x29, knockback = 0x2d;
                            var mob = s.Entities.EnemySlots.At(lastGuard)?.PresentationNode as ArrowMoblinCharacter;
                            Compare("guard lifetime", mob == null ? 0 : 1, rom[guardPage]);
                            Compare("guard HP", mob?.Health ?? 0, rom[guardPage + hp]);
                            Compare("guard recoil", mob?.KnockbackCounter ?? 0, rom[guardPage + knockback]);
                        }
                        Compare("enemy count", s.Entities.RoomEnemyCount, rom.ReadNativeByte(enemies));
                        Compare("objects", s.DisabledObjects, rom.ReadNativeByte(disabled));
                        if (!scroll) Compare("music", s.Sound.NativeActiveMusic, rom.ReadNativeByte(0xcc51));
                        Compare("transitions", s.Memory.ReadField("wDisableScreenTransitions"), rom.ReadNativeByte(transitions));
                        Compare("signal", s.Memory.ReadWramByte(signal), rom[signal]);
                        Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                            rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                        Compare("Link ID", s.Memory.ReadWramByte(linkId), rom[linkId]);
                        Compare("Link override", s.Memory.ReadField("wLinkIDOverride"), rom.ReadNativeByte(linkOverride));
                        Compare("Link force", s.Memory.ReadField("wLinkForceState"), rom.ReadNativeByte(forceState));
                        if (rom[linkId] == walkId)
                        {
                            queuedDuringWalk |= rom.ReadNativeByte(forceState) == 8;
                            foreach (int address in new[] { 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
                                Compare($"Link animation ${address:x4}", s.Memory.ReadWramByte(address), rom[address]);
                            var texture = s.Link.NativeLinkBodyFrame.Texture;
                            FailIf(!s.Link.ZeldaRescueWalkActive || !TextureHasOpaquePixel(texture), $"{scenario} missing Link sprite.");
                            walkingPixels.Add(OracleGraphicsCache.PixelHash(texture.GetImage()));
                        }
                        if (rom[signal] >= 4 || returning)
                        {
                            Compare("Link direction", s.Memory.ReadWramByte(0xd008), rom[0xd008]);
                            var position = OracleObjectPosition.FromPixels(s.Link.PrecisePosition);
                            Compare("Link Y", position.YFixed, rom.Word(0xd00a));
                            Compare("Link X", position.XFixed, rom.Word(0xd00c));
                        }
                        Compare("saved", s.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire) ? 1 : 0,
                            (rom.ReadNativeByte(0xc6ce) >> 3) & 1);
                        Compare("reward", s.Inventory.UnappraisedRingAt(rings), rom.ReadNativeByte(0xc5c0 + rings));
                        for (int slot = first; slot <= last; slot++)
                        {
                            int page = 0xd000 + slot * 256;
                            if (s.Entities.InteractionSlots.Resolve(slot) is GroundTreasureRoomEntity)
                            {
                                Compare("treasure", InteractionId.Treasure, rom[page + id]);
                                continue;
                            }
                            var npc = s.Entities.InteractionSlots.Resolve(slot) as NativeNpcRoomEntity;
                            Compare($"slot {slot}", npc?.Npc.Record.Id ?? 0, rom[page + enabled] != 0 ? rom[page + id] : 0);
                            if (npc == null) continue;
                            foreach (int offset in new[] { subId, var03, state, substate, wait, move, y, x })
                                Compare($"slot {slot} +${offset:x2}", npc.ReadByte(offset), rom[page + offset]);
                            if (npc is SeasonsZeldaRescueActor && (update == 2 || npc.Npc.Record.Id == SeasonsInteractionId.RescueImpa && rom[page + move] == 1))
                            {
                                var (graphics, tileBase) = LoadSeasonsNpcGraphics(npc.Npc.Record.Id, npc.Npc.Record.SubId);
                                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(npc.Npc, "_scriptAnimation");
                                var pose = frames[npc.Npc.CurrentAnimationFrame];
                                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + enabled,
                                    $"{scenario} slot {slot} update {update}", tileBase);
                            }
                        }
                        if (rom[signal] == 3 && battle == 0)
                        {
                            int occupied = Enumerable.Range(0, EnemySlotPool.Capacity).Count(i => rom[0xd080 + i * 256] != 0);
                            Compare("combat slots", s.Entities.EnemySlots.ReservedCount, occupied);
                            if (occupied == initialEnemies && rom.ReadNativeByte(disabled) != 0) return;
                            Compare("combatants", occupied, initialEnemies + guards);
                            for (int slot = initialEnemies; slot < initialEnemies + guards; slot++)
                            {
                                int page = 0xd080 + slot * 256;
                                var actor = s.Entities.EnemySlots.At(slot)?.PresentationNode;
                                var enemy = actor switch { SwordEnemyCharacter sword => sword.Record,
                                    ArrowMoblinCharacter arrow => arrow.Record, _ => throw new InvalidOperationException($"Missing guard {slot}.") };
                                Compare($"guard {slot}", enemy.Id, rom[page + 1]);
                                Compare($"guard {slot} subid", enemy.SubId, rom[page + 2]);
                                Compare($"guard {slot} actual enabled", (int?)s.Entities.EnemySlots.ReadPublishedEnabled(s.Entities.EnemySlots.At(slot)!) ?? -1, rom[page]);
                                if (rom.ReadNativeByte(disabled) == 0) continue;
                                Compare($"guard {slot} Y", (int)actor.Position.Y, rom[page + 11]);
                                Compare($"guard {slot} X", (int)actor.Position.X, rom[page + 13]);
                            }
                        }
                    }
                }
            }
            finally { root.Free(); }
        }
    }
}
