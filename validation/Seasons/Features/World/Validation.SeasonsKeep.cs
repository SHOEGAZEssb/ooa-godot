namespace Oracles;

public sealed partial class ValidationRoot
{
    private enum KeepOutcome { Damage, Recovery, Defeat, HoldingBomb }

    [Godot.IgnoreMember]
    private void ValidateSeasonsKeepRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        foreach (var outcome in Enum.GetValues<KeepOutcome>())
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var world = s.Entities;
                var slots = world.InteractionSlots;
                var save = s.Save;
                s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                s.Inventory.EquipA(TreasureId.Bracelet);
                s.Sound.AttachPlayRequestAudit();
                BraceletRom Load(int group, int room, Vector2 start, int direction)
                {
                    s.LoadRoom(room, 0, group: group);
                    s.Link.WarpTo(start);
                    s.Link.Face((Vector2I)OracleObjectMath.StrictCardinalVector(direction * 8));
                    var rom = new BraceletRom(s.Room, start, direction, 0xff, game: OracleGame.Seasons);
                    rom.LoadSave(save);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(0xcc49, (byte)group);
                    rom.SetNativeByte(0xcc4c, (byte)room);
                    rom.SetNativeByte(0xcc01, (byte)(save.IsLinkedGame ? 1 : 0));
                    rom[0xcd00] = 1;
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                    world.Random.RestoreState(world.Random.CaptureState() with { Rng1 = 1, Rng2 = 2 });
                    rom[0xff94] = 1;
                    rom[0xff95] = 2;
                    rom.ClearSounds();
                    s.Sound.ClearPlayRequestAudit();
                    return rom;
                }

                foreach (var (linked, visited) in new[] { (false,false), (true,false), (false,true), (true,true) })
                {
                    save.SetLinkedGame(linked);
                    s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                    save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed, visited);
                    save.SetGlobalFlag(SeasonsGlobalFlag.VisitedMoblinHouse, visited);
                    save.SetRoomFlag(0, 0x5b, 0x40, visited);
                    var rom = Load(0, 0x5b, new(72, 68), 0);
                    for (int tick = 1; tick <= 4; tick++)
                    {
                        bool talk = tick == 4 && linked && visited;
                        string[] keys = talk ? ["attack"] : [];
                        app.Step(1, Vector2.Zero, keys, keys);
                        rom.UpdateLinkItems(tick, talk ? 1 : 0, interactions: true);
                        var npc = slots.Resolve(3) as NativeNpcRoomEntity;
                        FailIf(slots.Resolve(2) != null || rom[0xd240] != 0 ||
                            (npc != null) != (linked && visited) || (npc != null) != (rom[0xd340] != 0),
                            $"Keep $db:$00 gates linked={linked}, visited={visited}, update {tick}.");
                        if (npc == null) continue;
                        if (tick == 2) CompareKeepActor(rom, npc, 3);
                        FailIf(npc.ReadByte(0x7e) != 5 || rom[0xd37e] != 5 ||
                            npc.Npc.ScriptButtonSensitive != (tick > 1),
                            $"Keep Tokay secret index or collision registration at {tick}.");
                        if (talk) FailIf(s.Dialogue.SourceTextId != 0x531e || rom.Word(0xcba2) != 0x571e,
                            $"Keep Tokay offer TX_{s.Dialogue.SourceTextId:x4}, ROM ${rom.Word(0xcba2):x4}.");
                    }
                }
                s.Dialogue.Close();
                save.SetLinkedGame(false);
                s.Memory.SetField("wIsLinkedGame", 0);
                save.SetGlobalFlag(SeasonsGlobalFlag.VisitedMoblinHouse, false);
                save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed, true);
                save.SetRoomFlag(0, 0x5b, 0x40, false);
                var outside = Load(0, 0x5b, new(72, 24), 2);
                int update = 0;
                void Escape(int count) => app.Step(count, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    outside.UpdateLinkItems(++update, 0, interactions: true);
                    string at = $"Keep escape update {update}";
                    foreach (int slot in new[] { 2, 3, 4, 5, 6 })
                    {
                        var actor = slots.Resolve(slot) as NativeNpcRoomEntity;
                        int page = 0xd000 + slot * 256;
                        FailIf((actor != null) != (outside[page + 0x40] != 0),
                            $"{at} slot {slot} {actor?.Npc.Record.Id:x2}/ROM {outside[page + 0x41]:x2}.");
                        if (actor == null) continue;
                        if (actor.Npc.Record.Id is 0x95 or 0x96 && update is 1 or 12 or 29)
                            CompareKeepActor(outside, actor, slot);
                        foreach (int offset in new[] { 0x41, 0x42, 0x43, 0x46, 0x47, 0x4b, 0x4d })
                            FailIf(actor.ReadByte(offset) != outside[page + offset],
                                $"{at} slot {slot} +${offset:x2} {actor.ReadByte(offset):x2}/ROM {outside[page + offset]:x2}.");
                    }
                    FailIf(s.DisabledObjects != outside.ReadNativeByte(0xcca4) ||
                        s.Memory.ReadField("wTmpcfc0") != outside[0xcfc0] ||
                        save.GetRoomFlags(0, 0x5b) != outside.ReadNativeByte(0xc75b),
                        $"{at} input, signal or completion flag differs.");
                });
                Escape(1);
                FailIf(s.Dialogue.SourceTextId != 0x3f05 || outside.Word(0xcba2) != 0x4305,
                    $"Keep escape TX_{s.Dialogue.SourceTextId:x4}, ROM ${outside.Word(0xcba2):x4}.");
                s.Dialogue.Close();
                outside.SetNativeByte(0xcba0, 0);
                Escape(82);
                FailIf(!save.HasRoomFlag(0, 0x5b, 0x40) || s.DisabledObjects != 0, "Keep escape never released control.");

                save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed, false);
                save.SetRoomFlag(0, 0x5b, 0x40, false);
                // stage Link just off the active stair so a direct load does not trigger the return warp.
                var fight = Load(3, 0xb9, new(126,104), 3);
                var king = world.Entities<SeasonsKingMoblin>().Single();
                var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
                graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
                graphics.Call(0x04e7, bank: 0, accumulator: 0x8c);
                var bytes = ValidationRom.LoadCleanUs(OracleGame.Seasons).Span;
                for (int i = 0; i < 4; i++)
                {
                    int header = 0xfdafb + 3 * (0x91 + i);
                    graphics.Call(0x064e, speed: 31, angle: bytes[header], bank: 0, objectPage: 0x80 + i * 2,
                        objectOffset: 0, dataAddress: (bytes[header+1] & 127) * 256 + bytes[header+2], restoresBank: false);
                }
                var poses = new HashSet<int>();
                update = 0;
                int calls = fight.RandomCalls;
                long seed = world.Random.CaptureState().Calls;
                bool holding = outcome == KeepOutcome.HoldingBomb;
                bool defeat = holding || outcome == KeepOutcome.Defeat;
                int raisedSlot = holding ? 0xd2c4 : 0xd1c4;
                int health = s.Inventory.HealthQuarters;
                bool heldBlast = false;
                int bombHitUpdate = 0;
                void Fight(int count, bool left = false, int keys = 0) => app.Step(count, left ? Vector2.Left :
                    (keys & 0x40) != 0 ? Vector2.Up : (keys & 0x10) != 0 ? Vector2.Right : Vector2.Zero,
                    MenuRomActions(keys), MenuRomActions(keys),
                    batched: batched, afterUpdate: () =>
                {
                    fight.UpdateCombatFrame(++update, left ? 0x20 : keys, interactions: true);
                    fight.AdvanceChangedTiles();
                    string at = $"Keep fight update {update}";
                    void Check(string name, int actual, int expected) =>
                        FailIf(actual != expected, $"{at} {name} ${actual:x}/ROM ${expected:x}.");
                    if (fight[0xd0ab] == 0 && poses.Add(fight.Word(0xd09e)))
                        CompareSeasonsInteractionPixels(fight, graphics, king.CurrentAnimationTexture,
                            king.Animation.CurrentOffset, 0xd080, at, 0);
                    Check("invincibility",king.InvincibilityCounter,fight[0xd0ab]);
                    Check("var2a bit 7", king.NativeHitPending ? 0x80 : 0, fight[0xd0aa] & 0x80);
                    Check("var2a", king.HitStatus, fight[0xd0aa]);
                    if (fight[0xd0aa] == 0x97)
                    {
                        Check("previous bomb hit", bombHitUpdate, 0);
                        Check("bomb hit invincibility", fight[0xd0ab], 30);
                        bombHitUpdate = update;
                    }
                    else if (bombHitUpdate != 0 && update == bombHitUpdate + 1)
                    {
                        Check("consumed bomb hit", fight[0xd0aa] & 0x80, 0);
                        Check("post-hit invincibility", fight[0xd0ab], 29);
                    }
                    Check("anim",king.AnimationParameter,fight[0xd0a1]);
                    Check("state", (int)king.State, fight[0xd084]);
                    Check("X", (int)(king.Position.X * 256), fight.Word(0xd08c));
                    Check("health", king.Health, fight[0xd0a9]);
                    Check("delay", king.Counter, fight[0xd086]);
                    Check("signal", s.Memory.ReadField("wTmpcfc0"), fight[0xcfc0]);
                    Check("mask", s.DisabledObjects, fight.ReadNativeByte(0xcca4));
                    Check("menu", s.Memory.ReadField("wMenuDisabled"), fight[0xcc02]);
                    Check("Link HP", s.Inventory.HealthQuarters, fight[0xc6a2]);
                    Check("pending damage", s.Link.PendingContactDamageRaw, (sbyte)fight[0xd025]);
                    if (holding && fight[0xd1c4] == 5)
                    {
                        heldBlast = true;
                        Check("blast protection", fight[0xcc02], 1);
                        Check("Link invincibility", (int)s.Link.InvincibilityFrames, (sbyte)fight[0xd02b]);
                        Check("Link recoil", (int)s.Link.KnockbackFrames, fight[0xd02d]);
                        Check("held bomb released", s.Link.IsCarryingObject ? 1 : 0, 0);
                    }
                    Check("door", s.Room.GetMetatile(new(136,104)), fight[0xcf68]);
                    for (byte tile = 2; tile <= 7; tile++)
                        Check("wall", s.Room.GetPackedStorageMetatile(tile), fight[0xcf00 + tile]);
                    Check("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        fight.ReadNativeByte(0xcba0) == 0 ? 0 : fight.Word(0xcba2) - 0x400);
                    Check("RNG", (int)(world.Random.CaptureState().Calls - seed), fight.RandomCalls - calls);
                    foreach (int slot in Enumerable.Range(0, 16))
                    {
                        var bomb = world.PartSlots.Resolve(slot) as SeasonsKeepBomb;
                        int part = 0xd0c0 + slot * 256;
                        Check($"PART {slot}", bomb == null ? 0 : 0x3f, fight[part + 1]);
                        if (bomb == null) continue;
                        Check("bomb state", (int)bomb.Current, fight[part + 4]);
                        Check("bomb X", (int)(bomb.Position.X * 256), fight.Word(part + 12));
                        Check("bomb Y", (int)(bomb.Position.Y * 256), fight.Word(part + 10));
                        Check("bomb Z", bomb.ZFixed, (short)fight.Word(part + 14));
                        Check("bomb flashes", bomb.Flashes, fight[part + 7]);
                    }
                    foreach (int cue in new[] { 0x70, 0x78, 0x63, 0xbc, SoundId.SndBombLand, SoundId.SndExplosion, SoundId.SndDamageLink })
                        Check($"sound ${cue:x2}", s.Sound.PlayRequestsFor(cue), fight.Sounds.Count(id => id == cue));
                });
                Fight(20, true);
                while (!s.Dialogue.IsOpen && update < 80) Fight(1, true);
                FailIf(s.Dialogue.SourceTextId != 0x3f04, "Keep boss introduction did not start.");
                s.Dialogue.Close();
                fight.SetNativeByte(0xcba0, 0);
                Fight(170);
                while (fight[0xd0c4] != 4 && update < 340) Fight(1);
                FailIf(fight[0xd0c4] != 4 || world.PartSlots.Resolve(0) is not SeasonsKeepBomb,
                    $"Expected first grounded bomb at {update}.");
                void StageLastHitPoint()
                {
                    king.Health = 1;
                    fight[0xd0a9] = 1;
                }

                // a shorter pickup delay puts the king mid-lift when the blast arrives.
                if (defeat) StageLastHitPoint();
                var returned = (SeasonsKeepBomb)world.PartSlots.Resolve(0)!;
                // stand below the landing point, lift with the bracelet, then throw north.
                s.Link.WarpTo(new(33, 98));
                s.Link.Face(Vector2I.Up);
                fight.Word(0xd00c, 33 << 8);
                fight.Word(0xd00a, 98 << 8);
                fight[0xd008] = fight[0xd009] = 0;
                Fight(1);
                Fight(1, keys: 1);
                Fight(24);
                FailIf(!s.Link.IsCarryingObject || fight[0xd0c4] != 2, $"Keep lift {returned.Current}/{fight[0xd0c4]}.");
                for (int i = 0; i < 48 && fight[0xd00d] < 63; i++) Fight(1, keys: 0x10);
                Fight(2, keys: 0x40);
                Fight(1, keys: 0x41);
                if (holding)
                {
                    // stage an extra PART $3f from an earlier volley, then let it bounce and land.
                    FailIf(!world.TryCreatePart(new KeepBombSpawn(king)), "Keep extra bomb allocation failed.");
                    var extra = (SeasonsKeepBomb)world.PartSlots.Resolve(1)!;
                    extra.Position = new(63, 14);
                    fight[0xd1c0] = 1;
                    fight[0xd1c1] = 0x3f;
                    fight[0xd1cd] = 63;
                    fight[0xd1cb] = 14;
                    fight.Word(0xd1d6, 0xd080);
                    Fight(1);
                    extra.ThrowFromPlatform();
                    fight[0xd1c4] = 3;
                    fight[0xd1e4] |= 0x80;
                    Fight(59);
                    Fight(1, keys: 1);
                }
                else Fight(60);
                FailIf(fight[0xd0c4] != 4, $"Keep throw {returned.Current}/{fight[0xd0c4]} at {returned.Position}, update {update}.");
                var landing = returned.Position;
                // keep the original pickup delay to exercise the empty-handed recovery.
                if (outcome == KeepOutcome.Recovery) StageLastHitPoint();
                while (fight[0xd0c4] != 5 && update < 480) Fight(1);
                FailIf(fight[0xd0c4] != 5 || (fight[raisedSlot] == 1) != defeat,
                    $"Keep blast at {landing}, update {update}, {king.State}, expected {outcome}.");
                FailIf(s.Link.IsCarryingObject != holding || holding && fight[0xd1c4] != 2,
                    $"Keep second pickup at {update}, Link {s.Link.Position}, PART {fight[0xd1c4]} at {fight[0xd1cd]},{fight[0xd1cb]}.");
                Fight(60);
                FailIf(bombHitUpdate == 0 || update <= bombHitUpdate, "Missing Seasons PART $3f hit or following enemy update.");
                if (outcome == KeepOutcome.Damage)
                {
                    FailIf(king.Health != 4, $"Expected a single hit from the first return, got {king.Health} HP.");
                    Fight(100);
                }
                else if (outcome == KeepOutcome.Recovery)
                {
                    for (int i = 0; i < 30 && fight.ReadNativeByte(0xcba0) == 0; i++) Fight(1);
                    FailIf(s.Dialogue.SourceTextId != 0x3f06, $"Missing warning after early hit, state {king.State} HP {king.Health}.");
                    s.Dialogue.Close();
                    fight.SetNativeByte(0xcba0, 0);
                    Fight(2);
                }
                else
                {
                    for (int i = 0; i < 300 && fight.ReadNativeByte(0xcc67) == 0; i++) Fight(1);
                    FailIf(!save.HasGlobalFlag(0x16), $"Keep survived, state {king.State} bomb={king.Bomb?.Current}, returned to {landing} at {update}.");
                    CheckSeasonsInteractionWarp(s, fight, "Keep collapse");
                    // the script's $91 mask can freeze a live explosion before partDelete.
                    FailIf(holding && (!heldBlast || s.Inventory.HealthQuarters != health),
                        $"Keep collapse held blast={heldBlast}, Link HP {s.Inventory.HealthQuarters}/{health}.");
                    for (int i = 0; i < 220 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                    FailIf(s.RoomId != 0x5b || s.Dialogue.SourceTextId != 0x3f05, $"Keep warp to {s.RoomId:x2} TX_{s.Dialogue.SourceTextId:x4}.");
                    FailIf(holding && (world.Entities<SeasonsKeepBomb>().Any() || s.Link.IsCarryingObject ||
                        s.Link.PendingContactDamageRaw != 0 || s.Inventory.HealthQuarters != health),
                        "Keep warp retained a bomb, carrying pose or deferred damage.");
                    s.Dialogue.Close();
                    app.Step(82, Vector2.Zero);
                    FailIf(!save.HasRoomFlag(0,0x5b,0x40) || s.DisabledObjects != 0 || s.Memory.ReadField("wMenuDisabled") != 0 ||
                        holding && s.Inventory.HealthQuarters != health,
                        "Keep escape after warp did not restore control.");
                }

                // the other $db placements use different unlocks and the same linked-game script.
                save.SetLinkedGame(true);
                s.Memory.SetField("wIsLinkedGame", 1);
                foreach (var (room, slot, secret) in new[] { (0xb5, 5, 6), (0xa3, 3, 9) })
                foreach (bool unlocked in new[] { false, true })
                {
                    if (room == 0xb5) save.SetRoomFlag(0, 0x81, 0x80, unlocked);
                    else s.Inventory.GiveTreasure(TreasureId.Essence, unlocked ? 1 : 0);
                    var rom = Load(3, room, new(80, 104), 0);
                    for (int tick = 1; tick <= 2; tick++)
                    {
                        app.Step(1, Vector2.Zero);
                        rom.UpdateLinkItems(tick, 0, interactions: true);
                        var npc = slots.Resolve(slot) as NativeNpcRoomEntity;
                        int page = 0xd000 + slot * 256;
                        FailIf((npc?.Npc.Record.Id == 0xdb) != unlocked || (rom[page + 0x41] == 0xdb) != unlocked ||
                            unlocked && (npc!.ReadByte(0x7e) != secret || rom[page + 0x7e] != secret ||
                                npc.Npc.ScriptButtonSensitive != (tick > 1)),
                            $"Keep secret {secret} in ${room:x2}, unlocked={unlocked}, update {tick}, actor {npc?.Npc.Record.Id:x2}/ROM {rom[page + 0x41]:x2}.");
                        if (unlocked && tick == 2) CompareKeepActor(rom, npc!, slot);
                    }
                }
            }
            finally { root.Free(); }
        }
        CheckKeepRoute();
    }

    private static void CompareKeepActor(BraceletRom rom, NativeNpcRoomEntity actor, int slot)
    {
        var npc = actor.Npc;
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(npc.Record.Id, npc.Record.SubId);
        var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(npc, "_scriptAnimation")[npc.CurrentAnimationFrame];
        CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, 0xd040 + slot * 256,
            $"Keep actor ${npc.Record.Id:x2}:${npc.Record.SubId:x2}", tileBase);
    }

    private void CheckKeepRoute()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            s.Inventory.EquipA(TreasureId.Bracelet);
            foreach (bool destroyed in new[] { true, false })
            foreach (byte room in new byte[] { 0x4b, 0x5b, 0x5c, 0x6b, 0x6c, 0x7b })
            {
                s.Save.SetGlobalFlag(0x16, destroyed);
                s.LoadRoom(room, 0, spawn: false);
                var rom = new BraceletRom(s.Room, new(72, 24), 2, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.LoadSeasonsKeepLayout(room);
                for (int i = 0; i < 80; i++)
                {
                    byte pos = (byte)(i / 10 * 16 + i % 10);
                    FailIf(s.Room.GetPackedStorageMetatile(pos) != rom[0xcf00 + pos],
                        $"Keep ${room:x2} layout destroyed={destroyed} tile ${pos:x2}.");
                }
            }
            s.LoadRoom(0x5b, 0);
            s.Link.WarpTo(PackedPosition(0x43));
            void Enter(int destination, Vector2 direction)
            {
                for (int i = 0; i < 50 && !s.Transitions.IsTransitioning; i++) app.Step(1,direction);
                for (int i = 0; i < 180 && s.Transitions.IsTransitioning; i++) app.Step(1,Vector2.Zero);
                FailIf(s.RoomId != destination || s.Rooms.ActiveGroup != 3,
                    $"Keep expected {destination:x2}, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} at {s.Link.Position}.");
            }
            Enter(0xb8, Vector2.Up);
            s.Link.WarpTo(PackedPosition(0x25));
            Enter(0xb9, Vector2.Down);
            for (int i = 0; i < 90 && !s.Dialogue.IsOpen; i++) app.Step(1,Vector2.Left);
            FailIf(s.Dialogue.SourceTextId != 0x3f04, $"Stair arrival at {s.Link.Position}, room {s.RoomId:x2}.");
            s.Dialogue.Close();
            for (int i = 0; i < 420 && s.Entities.PartSlots.Resolve(0) is not SeasonsKeepBomb { Current: SeasonsKeepBomb.Step.Ground }; i++)
                app.Step(1, Vector2.Zero);
            var bomb = (SeasonsKeepBomb)s.Entities.PartSlots.Resolve(0)!;
            s.Link.WarpTo(bomb.Position.Floor() + Vector2.Down * 12);
            s.Link.Face(Vector2I.Up);
            app.Step(1, Vector2.Zero);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(24,Vector2.Zero);
            FailIf(!s.Link.IsCarryingObject || bomb.Current != SeasonsKeepBomb.Step.Carried,
                $"Keep bomb pickup failed at {bomb.Position}, Link {s.Link.Position}, state {bomb.Current}.");
            app.Step(1, Vector2.Up, ["attack"], ["attack"]);
            app.Step(8, Vector2.Zero);
            FailIf(s.Link.IsCarryingObject || !bomb.ReservedBraceletChildActive || bomb.Position.Y >= s.Link.Position.Y,
                $"Keep bomb throw at {bomb.Position}, Link {s.Link.Position}, state {bomb.Current}.");
        }
        finally {root.Free();}
    }
}
