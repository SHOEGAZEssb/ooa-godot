namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsBlainoEntranceRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(0, 0x78);
            s.Link.WarpTo(new(104, 68)); // approach the gym door on tile $36.
            for (int i = 0; i < 60 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
            FailIf(!s.Transitions.IsTransitioning, "Link must enter the gym through the $0:78 doorway.");
            SeasonsBlainoNpc? blaino = null;
            for (int i = 0; i < 180 && blaino is null; i++)
            {
                app.Step(1, Vector2.Zero);
                blaino = s.Entities.EntityAdapters<SeasonsBlainoNpc>().SingleOrDefault(actor => actor.Npc.Visible);
            }
            if (blaino is null || s.Rooms.ActiveGroup != 3 || s.RoomId != 0xb4)
                throw new InvalidOperationException("The gym doorway must spawn visible INTERAC_BLAINO $72:$00 in $3:b4.");
            var rom = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
            int slot = 0xd040 + s.Entities.InteractionSlots.RequireIndex(blaino) * 256;
            rom[slot] = 1;
            rom[slot + 1] = 0x72;
            rom[slot + 11] = 0x40;
            rom[slot + 13] = 0x50;
            rom.AdvanceInteractions(s.FrameCounter);
            byte header = InteractionGraphicsHeaders.For(s.Rooms.AssetRoot).Get(0x72, 0);
            int headers = s.Rooms.RuntimeState.FieldAddress("wLoadedObjectGfx");
            // Verify that the actual spawned NPC retains the header admitted by ROM state zero.
            FailIf(!Enumerable.Range(0, 8).Any(i => s.Rooms.RuntimeState.ReadWramByte(headers + i * 2) == header) ||
                !Enumerable.Range(0, 8).Any(i => rom.ReadNativeByte(headers + i * 2) == header),
                "Blaino's initial graphics residency differs from the native interaction visit.");
            var npc = blaino.Npc;
            var source = ValidationRom.LoadCleanUs(OracleGame.Seasons);
            int oam = 0x12 * 0x4000 + rom.Word(slot + 0x1e);
            string cells = string.Join(';', Enumerable.Range(0, source.Span[oam]).Select(cell =>
                string.Join(',', source.Slice(oam + 1 + cell * 4, 4).ToArray())));
            var frame = OracleGraphicsCache.GetAnimationDefinition(npc.CurrentScriptAnimationSource).Frames[npc.CurrentAnimationFrame];
            FailIf(rom[slot + 0x37] != ObjectDirection.Down || blaino.ReadByte(0x77) != rom[slot + 0x37] ||
                frame.EncodedOam != cells || npc.CurrentAnimationCounter != rom[slot + 0x20],
                $"Blaino's first visible pose differs from the Seasons ROM at the gym door: sprite {frame.EncodedOam}/{cells}, counter {npc.CurrentAnimationCounter}/{rom[slot + 0x20]}.");
            void CompareBounce(int update)
            {
                int z = (short)rom.Word(slot + 0x0e);
                int speed = (short)rom.Word(slot + 0x14);
                FailIf(blaino.ReadByte(0x4e) != (z & 0xff) || blaino.ReadByte(0x4f) != ((z >> 8) & 0xff) ||
                    blaino.ReadByte(0x54) != (speed & 0xff) || blaino.ReadByte(0x55) != ((speed >> 8) & 0xff) ||
                    npc.ScriptDrawOffset.Y != z >> 8,
                    $"Blaino bounce update {update}: live height/velocity or draw offset differs from ROM.");
            }
            CompareBounce(0);
            for (int update = 1; update <= 80; update++)
            {
                app.Step(1, Vector2.Zero);
                rom.AdvanceInteractions(s.FrameCounter);
                CompareBounce(update);
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsBlainoPunchesRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            EnterSeasonsNpcRoom(s, 1, 0xb4);
            s.Link.WarpTo(new(80.25f, 64.5f));
            var ring = s.Entities.EntityAdapters<SeasonsBoxingRoomEntity>().Single();
            ring.StartFighter();
            var fighter = s.Entities.EntityAdapters<SeasonsBlainoEnemy>().Single();
            var rom = SharedNativeEnemyReference(s.Rooms, s.Link, 0x54);
            int body = 0xd080 + fighter.Slot * 256;
            rom[body] = 1;
            rom[body + 1] = 0x54;
            rom[body + 0x0b] = rom[body + 0x0d] = 0x40;
            rom.AdvanceEnemies(1);
            fighter.UpdateFrame(new(s.Link, 1, false), []);
            var glove = fighter.Glove!;
            glove.UpdateFrame(new(s.Link, 1, false), []);
            int hand = 0xd080 + glove.Slot * 256;
            FailIf(rom[hand + 1] != 0x5f, "Blaino's glove slot differs from the Seasons ROM.");
            ring.EnterMatch();
            rom.SetNativeByte(0xcced, 2);

            // start immediately after each attack selection. Both actors then run through recovery.
            Vector2[] starts = [new(80, 24), new(123, 64), new(80, 91), new(36, 64)];
            SeasonsBoxingEnemy[] actors = [fighter, glove];
            int[] traceOffsets = [4,5,6,7,9,10,11,12,13,14,15,0x14,0x15,0x24,0x25,0x26,0x27,0x31,0x32,0x33];
            bool uppercutHit = false;
            for (int facing = 0; facing < starts.Length; facing++)
            for (int action = 2; action <= 5; action++)
            {
                fighter.SetXY(starts[facing]);
                rom.Word(body + 0x0a, (int)fighter.Position.Y << 8);
                rom.Word(body + 0x0c, (int)fighter.Position.X << 8);
                Set(fighter, 3, action - 1);
                Set(fighter, 4, 12);
                Set(fighter, 5, 0);
                Set(fighter, 0x30, facing);
                Set(fighter, 0x31, action);
                for (int frame = 1; frame <= 180; frame++)
                {
                    if (!uppercutHit && facing == 3 && action == 5 && glove.Read(5) == 2)
                    {
                        // the preceding post-object scan reported Link to the active uppercut.
                        Set(glove, 0x2a, 0x80);
                        uppercutHit = true;
                    }
                    rom.AdvanceEnemies(frame);
                    fighter.UpdateFrame(new(s.Link, frame, false), []);
                    glove.UpdateFrame(new(s.Link, frame, false), []);
                    foreach (var actor in actors)
                    {
                        int slot = 0xd080 + actor.Slot * 256;
                        foreach (int off in traceOffsets)
                            FailIf(actor.Read(off) != rom[slot + off],
                                $"Blaino action {action}, facing {facing}, frame {frame}, ENEMY ${actor.Read(1):x2}+${off:x2}: {actor.Read(off):x2}/{rom[slot + off]:x2}.");
                        FailIf(actor.Position != new Vector2(rom[slot + 0x0d], rom[slot + 0x0b]) ||
                            actor.CollisionZ != (sbyte)rom[slot + 0x0f], "Boxing sprite and collision origin diverged from ROM.");
                    }
                    if (uppercutHit)
                        FailIf(s.Link.EnemyContactZ != (sbyte)rom[0xd00f] ||
                            s.Link.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256 ||
                            s.Link.KnockbackFrames != rom[0xd02d] || s.Link.InvincibilityFrames != rom[0xd02b],
                            $"Blaino uppercut frame {frame}: Link's attachment, collision height or release differs.");
                    if (fighter.Read(0x31) == 0) break;
                    FailIf(frame == 180, $"Blaino action {action} failed to return to guard.");
                }
            }
            FailIf(!uppercutHit, "The uppercut never reached its active hit frames.");

            // isolate each target and probe both sides of the actual punch's XY and height boundaries.
            foreach (var actor in actors)
            {
                var other = actor == fighter ? (SeasonsBoxingEnemy)glove : fighter;
                Set(other, 0x24, other.Read(1));
                Set(actor, 0x24, 0x80 | actor.Read(1));
                Set(actor, 0x25, actor == fighter ? 0x3b : 0x40);
                Set(actor, 0x0f, -3);
                int slot = 0xd080 + actor.Slot * 256;
                foreach (int item in new[] { ItemCollisionType.FistPunch, ItemCollisionType.ExpertPunch })
                foreach (var (dx, dy, dz) in new[] { (-12,0,0),(-11,0,0),(-10,0,0),(10,0,0),(11,0,0),(12,0,0),
                    (0,-12,0),(0,-11,0),(0,-10,0),(0,10,0),(0,11,0),(0,12,0),(0,0,-8),(0,0,-7),(0,0,-6),(0,0,6),(0,0,7),(0,0,8) })
                {
                    Set(actor, 0x2a, 0);
                    Set(actor, 0x2b, 0);
                    Set(actor, 0x2d, 0);
                    Vector2 center = actor.Position + new Vector2(dx, dy);
                    int z = actor.CollisionZ + dz;
                    const byte radius = 5; // swordArcData entries $18-$1b, used by itemCode02Post.
                    rom.CheckDeclaredItemCollision(item, 0, center, z, radius);
                    s.Entities.ApplySwordHit(new(center - Vector2.One * radius, Vector2.One * (2 * radius)),
                        center, 0, EnemyKnockbackStrength.Low, itemZ: z, itemCollisionType: item);
                    s.Entities.ResolvePostObjectCollisions(s.Link);
                    FailIf(dx == 0 && dy == 0 && Math.Abs(dz) == 6 && rom[slot + 0x2a] != (0x80 | item) ||
                        actor.Read(0x2a) != rom[slot + 0x2a] || actor.Read(0x2b) != rom[slot + 0x2b],
                        $"Blaino ENEMY ${actor.Read(1):x2}, punch ${item:x2} at ({dx},{dy},{dz}): contact {actor.Read(0x2a):x2}/{rom[slot + 0x2a]:x2}, invincibility {actor.Read(0x2b):x2}/{rom[slot + 0x2b]:x2}.");
                }
            }

            // leave only the glove enabled and pass grounded Link across its moving hit volume.
            rom[0xcbca] = 0;
            rom[0xd00f] = 0;
            foreach (int mode in new[] { 0x57, 4, 0x58 }) // soft punch, lunge, hard punch
            foreach (var (dx, dy, z) in new[] { (0,0,0), (-12,0,0), (12,0,0), (0,-12,0), (0,12,0),
                (0,0,-8), (0,0,-7), (0,0,6), (0,0,7) })
            {
                var position = glove.Position + new Vector2(dx, dy);
                s.Link.WarpTo(position);
                rom.Word(0xd00c, (int)position.X << 8);
                rom.Word(0xd00a, (int)position.Y << 8);
                rom[0xd02a] = rom[0xd02b] = rom[0xd02d] = 0;
                Set(glove, 0x25, mode);
                Set(glove, 0x2a, 0);
                Set(glove, 0x0f, z);
                rom.CheckEnemyAndPartCollisions();
                glove.HandleLinkContact(s.Link);
                FailIf(dx == 0 && dy == 0 && z == 0 && rom[hand + 0x2a] != 0x80 ||
                    glove.Read(0x2a) != rom[hand + 0x2a] || s.Link.InvincibilityFrames != (sbyte)rom[0xd02b] ||
                    s.Link.KnockbackFrames != rom[0xd02d],
                    $"Blaino glove mode ${mode:x2} vs Link ({dx},{dy},{z}): contact {glove.Read(0x2a):x2}/{rom[hand + 0x2a]:x2}, recoil {s.Link.InvincibilityFrames},{s.Link.KnockbackFrames}/{(sbyte)rom[0xd02b]},{rom[0xd02d]}.");
            }
            void Set(SeasonsBoxingEnemy actor, int offset, int value)
            {
                actor.Write(offset, value);
                rom[0xd080 + actor.Slot * 256 + offset] = unchecked((byte)value);
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsBoxingRewardRom()
    {
        var root=StartSeasonsAfterImpa(false);
        try
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            void Step(Vector2 input=default,bool attack=false) => app.Step(1,input,
                attack ? ["attack"] : [],attack ? ["attack"] : []);
            void Enter()
            {
                EnterSeasonsNpcRoom(s,1,0xb4);
                app.Step(5,Vector2.Zero);
                s.Link.WarpTo(new(80,79)); s.Link.Face(Vector2I.Up); Step(attack:true);
            }
            void Text(int expected,int? choice=null)
            {
                for(int i=0;i<800 && !s.Dialogue.IsOpen;i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId!=expected,
                    $"Blaino expected TX_{expected:x4}, saw {s.Dialogue.SourceTextId:x4}, state={s.Memory.ReadWramByte(0xcced)}.");
                if(choice.HasValue) s.Dialogue.SubmitChoiceForValidation(choice.Value); else s.Dialogue.Close();
                Step();
            }
            void AcceptOffer(bool repeat=false)
            {
                Text(repeat ? 0x230a : 0x2300,0);
                Text(s.Save.HasGlobalFlag(0x1a) ? 0x230d : 0x2303,0);
                Text(0x2305);
                for(int i=0;i<6 && s.Memory.ReadField("wInBoxingMatch")==0;i++) Step();
                FailIf(s.Memory.ReadField("wInBoxingMatch")!=1 || s.Inventory.EquippedA!=0 || s.Inventory.EquippedB!=0,
                    "The opening bell must admit bare-handed Punch on both buttons.");
            }
            s.Inventory.AddRupees(-s.Inventory.Rupees);
            Enter(); Text(0x2300,0); Text(0x2304);
            s.Inventory.AddRupees(100);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.GiveTreasure(TreasureId.Shield, 1);
            s.Inventory.EquipB(TreasureId.Shield);
            s.Inventory.EquipA(TreasureId.Sword);
            var beforeBoxing = s.Save.Copy();
            int initialHealth = s.Inventory.HealthQuarters;
            Enter(); AcceptOffer();
            FailIf(s.Inventory.Rupees!=90,"Blaino's ordinary entrance fee is 10 Rupees.");
            var native=new BraceletRom(s.Room,s.Link.Position,3,0xff,game:OracleGame.Seasons);
            native.LoadSave(s.Save);
            native[0xd140]=1; native[0xd141]=0x5a; native[0xd144]=2;
            native[0xd156]=0x80; native[0xd157]=0xd2;
            foreach(var scenario in new[]{(0x22,0x16,0x7d,0x61,0),(0x21,0x40,0x50,0x40,1),(0x50,0x40,0x50,0x62,2)})
            {
                native[0xd144]=2; native[0xd28d]=(byte)scenario.Item1; native[0xd28b]=(byte)scenario.Item2;
                native[0xd00d]=(byte)scenario.Item3; native[0xd00b]=(byte)scenario.Item4;
                native.AdvanceInteractions(0);
                FailIf(native.ReadNativeByte(0xccec)!=scenario.Item5,"Seasons ROM boxing ring edge result differs.");
            }
            WinRound();
            Text(0x2306);
            for(int i=0;i<120 && !s.Dialogue.IsOpen;i++) Step();
            FailIf(!s.Dialogue.IsOpen || !s.Inventory.HasTreasure(0x48),"The first ring-out must grant Ricky's Gloves through giveitem.");
            s.Dialogue.Close(); app.Step(100,Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(1,0xb4,0x40),"First victory must persist the boxing room flag.");
            CheckResultEquipment(0x2306);
            TalkAfterWin();
            AcceptOffer(true);
            WinRound();
            Text(0x230b);
            app.Step(12, Vector2.Zero);
            FailIf(s.Inventory.Rupees != 110, "A repeat victory must credit the native 30-Rupee purse after the 10-Rupee entry.");
            CheckResultEquipment(0x230b);
            TalkAfterWin();
            AcceptOffer(true);
            for (int i = 0; i < 300 && s.Memory.ReadField("wInBoxingMatch") != 0; i++) Step(Vector2.Right);
            FailIf(s.Memory.ReadWramByte(0xccec) != 2, "Walking Link out of the ring must select the losing script.");
            DeclineThenRematch(0x2308);
            Text(0x2303, 0);
            Text(0x2305);
            s.Inventory.EquipA(TreasureId.Sword); Step();
            DeclineThenRematch(0x2309);
            FailIf(!s.Save.HasGlobalFlag(0x1a),"Equipping an item in a match must record cheating.");
            Text(0x230d,0); Text(0x2305);
            FailIf(s.Inventory.HealthQuarters != initialHealth, "Glove knockback must preserve Link's health throughout every round.");
            FailIf(s.Inventory.Rupees!=70,"A rematch after cheating must charge the 20-Rupee price.");

            void DeclineThenRematch(int resultText)
            {
                Text(resultText, 1);
                Text(0x2302);
                app.Step(40, Vector2.Zero);
                CheckResultEquipment(resultText);
                for (int i = 0; i < 50 && s.Link.Position.X > 79; i++) Step(Vector2.Left);
                Step(attack:true);
                Text(resultText, 0);
            }

            void CheckResultEquipment(int resultText)
            {
                var rom = new DialogueRom(beforeBoxing);
                rom[0xcc49] = 3; rom[0xcc4c] = 0xb4;
                if (resultText != 0x2306) rom[0xc8b4] |= 0x40;
                rom.AddNpc(1, 0x5a, 0, 0x50, 0x40);
                rom.InitializeNpcInteractions();
                rom[0xd158] = 0x89; rom[0xd159] = 0x64; // $0b:6489, putAwayLinksItems $00.
                rom.InitializeNpcInteractions();
                FailIf(rom[0xc680] != 0 || rom[0xc681] != 0 || rom[0xc600 | rom[0xcfdf]] != TreasureId.Shield ||
                    rom[0xc600 | rom[0xcfde]] != TreasureId.Sword, "Blaino must stow B and A in inventory before the bell.");

                // stage the deciding ring positions or the player's menu swap, then run the native result script.
                rom[0xd144] = 2; rom[0xd156] = 0x80; rom[0xd157] = 0xd2;
                rom[0xd28b] = rom[0xd00b] = 0x40;
                rom[0xd28d] = (byte)(resultText is 0x2306 or 0x230b ? 0x21 : 0x40);
                rom[0xd00d] = (byte)(resultText == 0x2308 ? 0x7e : 0x60);
                if (resultText == 0x2309)
                {
                    int slot = 0xc600 | rom[0xcfde];
                    rom[0xc681] = rom[slot]; rom[slot] = 0;
                }
                bool sawResult = false;
                int wait = resultText switch { 0x2308 => 0x64f9, 0x2309 => 0x6502, _ => 0x64d9 };
                for (int tick = 0; tick < 600 && rom.Word(0xd158) != wait; tick++)
                {
                    rom[0xc4ab] = 0; // supply completed palette fades and dismissed text; decline offered rematches.
                    rom.InitializeNpcInteractions();
                    if (!rom.Active) continue;
                    sawResult |= rom.Word(0xcba2) == resultText + 0x400;
                    rom[0xcba0] = 0; rom[0xcba5] = 1;
                }
                FailIf(!sawResult || rom.Word(0xd158) != wait,
                    $"Boxing equipment reference failed to finish TX_{resultText:x4}, cursor ${rom.Word(0xd158):x4}.");
                for (int address = 0xc680; address < 0xc692; address++) // B, A and the sixteen storage slots.
                    FailIf(s.Save.ReadWramByte(address) != rom[address],
                        $"Blaino TX_{resultText:x4}: inventory ${address:x4} is ${s.Save.ReadWramByte(address):x2}, ROM ${rom[address]:x2}.");
            }

            void TalkAfterWin()
            {
                var owner = s.Entities.EntityAdapters<SeasonsBoxingRoomEntity>().Single();
                var blaino = s.Entities.EntityAdapters<SeasonsBlainoNpc>().Single(actor => !actor.Finished);
                var rom = new DialogueRom(s.Save);
                rom[0xcc49] = (byte)s.Rooms.ActiveGroup;
                rom[0xcc4c] = 0xb4;
                rom.AddNpc(1, 0x5a, 0, 0x50, 0x40);
                rom.InitializeNpcInteractions(); // lobby initcollisions registers the controller once.
                rom[(rom[0xd179] << 8) | 0x44] = 2; // the opening bell retires the lobby sprite.
                rom.InitializeNpcInteractions();
                // resume at the post-fight placement helper, then at the wait after the prize.
                // Both script entries use the same live interaction and A-button list.
                rom[0xd144] = rom[0xcced] = 3;
                rom[0xd158] = 0xaa; rom[0xd159] = 0x64; // $0b:64aa, asm15 blainoScript_setBlainoPosition
                rom.InitializeNpcInteractions();
                int standIn = (rom[0xd179] << 8) | 0x40;
                Vector2 placed = new(rom[standIn + 13], rom[standIn + 11]);
                FailIf(rom[standIn + 1] != 0x72 || placed != new Vector2(64, 64) ||
                    blaino.Npc.Position != placed || owner.Npc.Position != new Vector2(rom[0xd14d], rom[0xd14b]),
                    "The visible Blaino and his A-button target must both stand at ($40,$40) after a victory.");
                for (int i = 0; i < 50 && s.Link.Position.X > 79; i++) Step(Vector2.Left);
                FailIf(s.Link.FacingVector != Vector2I.Left || !owner.Npc.CanScriptTalkTo(s.Link),
                    $"Link must be in talking range after approaching Blaino, Link={s.Link.Position}, Blaino={blaino.Npc.Position}.");
                rom[0xd158] = 0xd9; rom[0xd159] = 0x64; // $0b:64d9, blainoFightDoneScript@finishedTalking
                rom[0xd146] = rom[0xd147] = 0;
                rom[0xd00d] = (byte)s.Link.Position.X;
                rom[0xd00b] = (byte)s.Link.Position.Y;
                rom[0xd008] = ObjectDirection.Left;
                int? PressOrWait(bool press)
                {
                    Step(attack:press);
                    return rom.AdvanceTalkInteractions(press ? 1 : 0, talk:press);
                }
                PressOrWait(true);
                for (int i = 0; i < 12; i++) PressOrWait(false);
                FailIf(rom[0xcced] != 0 || s.Memory.ReadWramByte(0xcced) != 0 || s.Dialogue.IsOpen || rom.Active,
                    "The first A press after a win must return to blainoScript@waitUntilSpokenTo.");
                int? prompt = PressOrWait(true);
                for (int i = 0; i < 8 && prompt is null; i++) prompt = PressOrWait(false);
                FailIf(prompt != 0x230a || !s.Dialogue.IsOpen || s.Dialogue.SourceTextId != prompt,
                    $"A second A press must open the rematch offer in place, text {s.Dialogue.SourceTextId:x4}/{prompt:x4}.");
            }

            void WinRound()
            {
                var fighter=s.Entities.EntityAdapters<SeasonsBlainoEnemy>().Single();
                var glove=s.Entities.EntityAdapters<SeasonsBlainoGlove>().Single();
                var reference=SharedNativeEnemyReference(s.Rooms,s.Link,0x54);
                int body=0xd080+fighter.Slot*256;
                reference[body]=1; reference[body+1]=0x54;
                reference[body+0x0b]=0x40; reference[body+0x0d]=0x40;
                reference.SetNativeByte(0xcced,1);
                reference.AdvanceEnemies(s.Entities.FrameCounter);
                int hand=0xd080+glove.Slot*256;
                FailIf(reference[hand+1]!=0x5f,"ENEMY $54 must allocate its guard in the next original enemy slot.");
                foreach(var (actor,at) in new (SeasonsBoxingEnemy,int)[]{(fighter,body),(glove,hand)})
                    foreach(int offset in Enumerable.Range(3,0x15).Concat(Enumerable.Range(0x24,0x12)))
                        reference[at+offset]=(byte)actor.Read(offset);
                var rng=s.Random.CaptureState();
                reference[0xff94]=rng.Rng1; reference[0xff95]=rng.Rng2;
                reference.SetNativeByte(0xcced,2);
                bool sawGuard=false,sawRecoil=false;
                for(int i=0;i<4500 && s.Memory.ReadField("wInBoxingMatch")!=0;i++)
                {
                    Vector2 delta=fighter.Position-s.Link.Position;
                    Vector2 toward = new(Math.Sign(delta.X),0);
                    Vector2 input = Math.Abs(delta.Y)>5 ? new(0,Math.Sign(delta.Y)) :
                        Math.Abs(delta.X)>18 || s.Link.FacingVector!=(Vector2I)toward ? toward : Vector2.Zero;
                    Step(input,Math.Abs(delta.X)<=23 && Math.Abs(delta.Y)<=10 && (i%2)==0);
                    // before the first contact each engine independently advances the body, guard and RNG.
                    if (i<8)
                    {
                        reference.Word(0xd00a,(int)(s.Link.PrecisePosition.Y*256)); reference.Word(0xd00c,(int)(s.Link.PrecisePosition.X*256));
                        reference[0xffae]=reference[0xffb0]=(byte)s.Link.Position.Y;
                        reference[0xffaf]=reference[0xffb1]=(byte)s.Link.Position.X;
                        reference.AdvanceEnemies(s.Entities.FrameCounter);
                        foreach(var (actor,at) in new (SeasonsBoxingEnemy,int)[]{(fighter,body),(glove,hand)})
                        foreach(int off in new[]{4,5,6,7,9,10,11,12,13,14,15,0x10,0x25,0x30,0x31})
                            FailIf(actor.Read(off)!=reference[at+off],$"Blaino frame {i}, slot {actor.Slot}, byte ${off:x2}: {actor.Read(off):x2}/{reference[at+off]:x2}.");
                    }
                    sawGuard|=glove.Read(4)==2; sawRecoil|=fighter.Read(4)==15;
                }
                FailIf(s.Memory.ReadWramByte(0xccec)!=1 || !sawGuard || !sawRecoil,
                    $"Ordinary punches must open the guard and drive Blaino out, result={s.Memory.ReadWramByte(0xccec)}, guard={sawGuard}, recoil={sawRecoil}, positions={s.Link.Position}/{fighter.Position}, state={fighter.Read(4)}, mask={s.DisabledObjects}.");
            }
        }
        finally {root.Free();}
    }
}
