namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMoblinCannonsRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var entities = s.Entities;
            var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
            graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
            // load GFXH_COMMON_SPRITES and normalize objectGfxHeaderTable[$52,$93] to slots 0 and 1.
            graphics.Call(0x0602, bank: 0, accumulator: 0x83);
            graphics.Call(0x064e, speed: 31, angle: 0x6a, bank: 0, objectPage: 0x80,
                objectOffset: 0, dataAddress: 0x4188, restoresBank: false);
            graphics.Call(0x064e, speed: 31, angle: 0xab, bank: 0, objectPage: 0x82,
                objectOffset: 0, dataAddress: 0x746c, restoresBank: false);
            s.Sound.AttachPlayRequestAudit();
            var poses = new HashSet<int>();
            foreach (var (room, full, destroyed) in new[] {
                (0x7b, false, false), (0x6c, false, false), (0x7b, true, false),
                (0x7b, false, true), (0x5c, false, false) })
            {
                const int cannon = 0xd0c0;
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed, destroyed);
                s.LoadRoom(room, 0);
                s.Link.WarpTo(new(80, 104));
                s.Link.BeginCutsceneControl();
                var rom = new BraceletRom(s.Room, new(80, 104), 2, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom[0xcc0a] = 0x52;
                rom.SetNativeByte(0xcc0b, 0x93);
                rom[0xcbca] = 1;
                rom[0xcd00] = 1;
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
                // $5c also places an independent INTERAC $ab. Isolate the PART walk there.
                // select different masked angles on successive launches.
                var seed = entities.Random.CaptureState() with { Rng1 = 1, Rng2 = 2 };
                entities.Random.RestoreState(seed);
                rom[0xff94] = 1;
                rom[0xff95] = 2;
                int calls = rom.RandomCalls;
                s.Sound.ClearPlayRequestAudit();
                rom.ClearSounds();
                FailIf(rom[cannon + 1] != 0x2d || entities.PartSlots.Resolve(0) is not MoblinCannonRoomEntity,
                    $"Seasons $0:${room:x2}: missing placed PART $2d in slot 0.");
                int updates = destroyed ? 2 : room == 0x5c ? 2 : full ? 125 : 320;
                var launches = new HashSet<int>();
                int blasts = 0;
                for (int tick = 1; tick <= updates; tick++)
                {
                    if (full && tick == 114)
                    {
                        FillClinkSlots(entities, address => rom[address], (address, value) => rom[address] = value, 20);
                        // hold the other fifteen pages in a long, inert frame through both allocation attempts.
                        for (int i = 1; i < 16; i++)
                        {
                            entities.PartSlots.Bind(new EnemyAiSlotReservation(s.Link), i);
                            int at = cannon + i * 256;
                            rom[at] = rom[at + 4] = rom[at + 0x29] = 1;
                            rom[at + 1] = 0x2d;
                            rom[at + 0x20] = 40;
                        }
                    }
                    app.Step(1, Vector2.Zero);
                    rom.AdvanceParts();
                    if (room != 0x5c) rom.AdvanceInteractions(tick);
                    string context = $"Seasons $0:${room:x2} PART $2d update {tick}, full={full}";
                    var actor = entities.PartSlots.Resolve(0) as MoblinCannonRoomEntity;
                    FailIf((actor is null) != (rom[cannon] == 0) || destroyed != (actor is null),
                        $"{context}: state-zero keep flag/deletion differs.");
                    if (actor is null) continue;
                    ComparePart(actor, actor.Animation, cannon, 0x10);
                    var random = entities.Random.CaptureState();
                    FailIf(random.Rng1 != rom[0xff94] || random.Rng2 != rom[0xff95] ||
                        random.Calls - seed.Calls != rom.RandomCalls - calls,
                        $"{context}: RNG calls {random.Calls-seed.Calls}/{rom.RandomCalls-calls}.");
                    foreach (int cue in new[] { SoundId.SndStrongPound, SoundId.SndPoof, SoundId.SndBombLand, SoundId.SndExplosion })
                        FailIf(s.Sound.PlayRequestsFor(cue) != rom.Sounds.Count(id => id == cue),
                            $"{context}: sound ${cue:x2} requests {s.Sound.PlayRequestsFor(cue)}/{rom.Sounds.Count(id => id == cue)}.");
                    var puff = entities.Entities<StationaryDebrisEffect>().SingleOrDefault();
                    FailIf((puff is not null) != (rom[0xd240] != 0 && rom[0xd241] == 5) ||
                        puff is not null && (rom[0xd242] != 0x80 || puff.Position != new Vector2(rom[0xd24d], rom[0xd24b])),
                        $"{context}: INTERAC $05:$80 occupancy/position differs.");
                    foreach (int slot in Enumerable.Range(1, 15))
                    {
                        int at = cannon + slot * 256;
                        var bomb = entities.PartSlots.Resolve(slot) as CannonBombRoomEntity;
                        FailIf((bomb is not null) != (rom[at] != 0 && rom[at + 1] == 0x3f),
                            $"{context}: PART $3f slot {slot} occupancy differs.");
                        if (bomb is null) continue;
                        launches.Add(slot);
                        if (rom[at + 4] == 5) blasts++;
                        FailIf((int)bomb.State != rom[at + 4] || bomb.Angle != rom[at + 9] ||
                            bomb.ZFixed != (short)rom.Word(at + 14) || bomb.Flashes != rom[at + 7],
                            $"{context}: PART $3f slot {slot} state {(int)bomb.State}/{rom[at+4]}, angle {bomb.Angle}/{rom[at+9]}, Z {bomb.ZFixed}/{(short)rom.Word(at+14)}, flashes {bomb.Flashes}/{rom[at+7]}.");
                        ComparePart(bomb, bomb.Animation, at, bomb.State == CannonBombRoomEntity.Phase.Blast ? 0x0c : 0x24);
                    }

                    void ComparePart(Node2D node, EnemyAnimationPlayer animation, int at, int tileBase)
                    {
                        Vector2 expected = new(rom.Word(at+12) / 256f, rom.Word(at+10) / 256f);
                        FailIf(node.Position != expected || node.Visible != ((rom[at+0x1a] & 0x80) != 0) ||
                            animation.RemainingUpdates != rom[at+0x20] || animation.CurrentParameter != rom[at+0x21],
                            $"{context}: ${at:x4} position {node.Position}/{expected}, animation {animation.RemainingUpdates}/{rom[at+0x20]}, parameter {animation.CurrentParameter}/{rom[at+0x21]}.");
                        if (poses.Add(rom.Word(at + 0x1e)))
                            CompareSeasonsInteractionPixels(rom, graphics, animation.CurrentTexture, animation.CurrentOffset, at, context, tileBase);
                    }
                }
                if (updates == 320)
                    FailIf(launches.Count != 2 || blasts == 0 || entities.Entities<CannonBombRoomEntity>().Count != 1,
                        $"Seasons $0:${room:x2}: missing second launch or first blast retirement.");
                if (full) FailIf(launches.Count != 0 || rom.RandomCalls != calls, "Full PART pool consumed a cannon draw.");
            }
        }
        finally { root.Free(); }
        CompareCannonContact(destroy: true);
        CompareCannonContact(destroy: false);
        CompareCannonScroll();
    }

    private void CompareCannonContact(bool destroy)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.LoadRoom(0x7b, 0);
            var origin = destroy ? new Vector2(120, 32) : new Vector2(56, 72);
            s.Link.WarpTo(origin);
            s.Link.Face(Vector2I.Down);
            FailIf(s.Collision.Collides(origin), $"Seasons $7b: blocked cannon fixture at {origin}.");
            s.Inventory.GiveTreasure(TreasureId.Bombs, 0x10);
            s.Inventory.EquipA(TreasureId.Bombs);
            s.Inventory.EquipB(0);
            var rom = new BraceletRom(s.Room, origin, 2, 0xff, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom.InitializeWalkingAnimation();
            rom[0xcc0a] = 0x52;
            rom.SetNativeByte(0xcc0b, 0x93);
            rom[0xcd00] = 1;
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, 0x7b));
            s.Entities.Random.RestoreState(s.Entities.Random.CaptureState() with { Rng1 = 1, Rng2 = 0 });
            rom[0xff94] = 1;
            rom[0xff95] = 0;
            s.Sound.AttachPlayRequestAudit();
            s.Sound.ClearPlayRequestAudit();
            rom.ClearSounds();
            int hit = 0, health = s.Inventory.HealthQuarters;
            for (int tick = 1; tick <= (destroy ? 245 : 310); tick++)
            {
                bool attack = destroy && tick is 1 or 21;
                if (destroy && tick == 34)
                {
                    // move clear of the released item to isolate the PART contact.
                    s.Link.WarpTo(new(56, 72));
                    rom.Word(0xd00c, 56 * 256);
                    rom.Word(0xd00a, 72 * 256);
                }
                app.Step(1, Vector2.Zero, held: attack ? ["attack"] : [], pressed: attack ? ["attack"] : []);
                rom.UpdateCombatFrame(tick, attack ? 1 : 0, interactions: true);
                string at = $"Seasons $7b cannon destroy={destroy}, update {tick}";
                var part = s.Entities.PartSlots.Resolve(0) as MoblinCannonRoomEntity;
                FailIf((part != null) != (rom[0xd0c0] != 0) || part != null &&
                    (part.Visible != ((rom[0xd0da] & 0x80) != 0) || part.Remaining != rom[0xd0c6]),
                    $"{at}: cannon visible {part?.Visible}/${rom[0xd0da]:x2}, remaining {part?.Remaining}/{rom[0xd0c6]}.");
                if (destroy)
                {
                    if (rom[0xd0ea] == 0x97 && hit == 0) hit = tick;
                    foreach (int pos in new[] { 0x15, 0x16 })
                        FailIf(s.Room.GetMetatile(OracleRoomData.MetatileCenter(pos)) != rom[0xcf00+pos],
                            $"{at}: tile ${pos:x2} differs from ROM ${rom[0xcf00+pos]:x2}.");
                    for (int slot = 2; slot < 16; slot++)
                    {
                        int addr = 0xd040 + slot * 256;
                        var effect = s.Entities.InteractionSlots.Resolve(slot)?.PresentationNode as InteractionExplosionEffect;
                        FailIf((effect != null) != (rom[addr] != 0 && rom[addr+1] == 0x56) || effect != null &&
                            (effect.Position != new Vector2(rom[addr+13], rom[addr+11]) ||
                            effect.AnimationParameter != rom[addr+0x21] || effect.ZIndex != ObjectDrawPriority.BehindLinkZIndex),
                            $"{at}: INTERAC $56 slot {slot} position, priority or parameter differs.");
                        if (effect is not null)
                        {
                            var captured = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][slot];
                            foreach(var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("var03",3),("state",4) })
                                FailIf(!captured.fields.TryGetValue(name,out var value) || Convert.ToInt32(value)!=rom[addr+offset],
                                    $"{at}: INTERAC $56 actual capture {name} differs.");
                            FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != rom.Word(addr+12) ||
                                Convert.ToInt32(captured.fields["y_fixed"]) != rom.Word(addr+10),
                                "INTERAC $56 actual capture position differs.");
                            if (rom[addr+4] == 1)
                                foreach (var (name,offset) in new (string,int)[] { ("visible_flags",0x1a),("anim_counter",0x20),("anim_parameter",0x21) })
                                    FailIf(!captured.fields.TryGetValue(name,out var value) || Convert.ToInt32(value)!=rom[addr+offset],
                                        $"INTERAC $56 actual capture initialized {name} differs.");
                        }
                    }
                }
                else
                {
                    if (rom[0xd025] != 0 && hit == 0) hit = tick;
                    FailIf(s.Link.PendingContactDamageRaw != (sbyte)rom[0xd025] ||
                        s.Inventory.HealthQuarters != rom[0xc6a2] ||
                        tick == hit && (s.Link.InvincibilityFrames != rom[0xd02b] || s.Link.KnockbackFrames != rom[0xd02d]),
                        $"{at}: pending {s.Link.PendingContactDamageRaw}/{(sbyte)rom[0xd025]}, HP {s.Inventory.HealthQuarters}/{rom[0xc6a2]}, invulnerability {s.Link.InvincibilityFrames}/{rom[0xd02b]}, recoil {s.Link.KnockbackFrames}/{rom[0xd02d]}.");
                }
                foreach (int cue in new[] { SoundId.SndExplosion, SoundId.SndDamageLink })
                    FailIf(s.Sound.PlayRequestsFor(cue) != rom.Sounds.Count(id => id == cue),
                        $"{at}: sound ${cue:x2} differs.");
            }
            FailIf(hit == 0 || (destroy ? rom[0xd0c0] != 0 || rom[0xcf15] != 0xa6 || rom[0xcf16] != 0xa7 :
                s.Inventory.HealthQuarters != health - 4), $"Seasons $7b: missing cannon contact, destroy={destroy}, hit={hit}.");
            if (!destroy) return;
            s.LoadRoom(0x7b, 0);
            app.Step(1, Vector2.Zero);
            FailIf(s.Entities.PartSlots.Resolve(0) is not MoblinCannonRoomEntity { Visible: true } ||
                s.Room.GetMetatile(OracleRoomData.MetatileCenter(0x15)) != 0xa4 ||
                s.Room.GetMetatile(OracleRoomData.MetatileCenter(0x16)) != 0xa5,
                "Local PART $2d destruction must not persist across re-entry.");
        }
        finally { root.Free(); }
    }

    private void CompareCannonScroll()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.LoadRoom(0x6c, 0);
            s.Link.WarpTo(new(104, 40));
            var rom = new BraceletRom(s.Room, new(104, 40), 0, 0xff, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom[0xcc0a] = 0x52;
            rom.SetNativeByte(0xcc0b, 0x93);
            rom[0xcd00] = 1;
            var data = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
            rom.ParseObjectAddress(data.Root(0, 0x6c));
            app.Step(5, Vector2.Zero, afterUpdate: rom.AdvanceParts);
            var source = s.Room;
            s.Link.WarpTo(new(104, 6));
            s.Link.Face(Vector2I.Up);
            app.Step(1, Vector2.Up);
            FailIf(!s.Scrolling || s.Room.Id != 0x5c, "North from $6c should scroll into $5c.");
            rom.AdvanceParts();
            rom.BeginScroll();
            rom.CopyRoom(s.Room);
            rom[0xcc30] = 0x5c;
            rom.ParseObjectAddress(data.Root(0, 0x5c));
            var drawScroll=CreateDrawScroll(OracleGame.Seasons,source,s.Room,Vector2I.Up,new(104,5));
            for (int frame = 1, last = s.Transitions.ScrollTotalFrames; frame <= last + 1; frame++)
            {
                app.Step(1, Vector2.Zero);
                rom.AdvanceParts();
                if(drawScroll[0xcd04]!=2)drawScroll.Update();
                if (frame == last) { rom.FinishScroll(); rom[0xcd00] = 1; }
                for (int slot = 0; slot < 2; slot++)
                {
                    int at = 0xd0c0 + slot * 256;
                    var cannon = s.Entities.PartSlots.Resolve(slot) as MoblinCannonRoomEntity;
                    if (cannon is not null && (rom[at] & 3) == 2 && frame != last)
                        rom[at + 0x1a] = NativeScrollDrawFlags(OracleGame.Seasons, rom[at], rom[at + 0x1a],
                            new Vector2(rom[at + 0x0d], rom[at + 0x0b]), drawScroll.CameraOrigin);
                    FailIf((cannon != null) != (rom[at] != 0) || cannon != null &&
                        (cannon.Visible != ((rom[at+0x1a] & 128) != 0) ||
                        cannon.Animation.RemainingUpdates != rom[at+0x20]),
                        $"Seasons $6c->$5c scroll {frame} slot {slot}: cannon animation {cannon?.Animation.RemainingUpdates}/{rom[at+0x20]}.");
                }
            }
        }
        finally { root.Free(); }
    }
}
