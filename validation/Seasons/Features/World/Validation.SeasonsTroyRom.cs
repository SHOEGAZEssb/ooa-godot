namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTroyRom()
    {
        const int group = 5, room = 0x0f, slot = 2, page = 0xd200, enemyCount = 0xcc30;
        const int exit = 0x9d, upstairs = 0x44, closed = 0xac, active = 0xcba0, choice = 0xcba5;
        const int clockSecret = 0x20, returnSecret = 0x30, rng1 = 0xff94, rng2 = 0xff95;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var entities = s.Entities;
            var codes = new LinkedGameNpcDatabase(SeasonsGameContent.AssetRoot);

            BraceletRom Enter()
            {
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(new(120, 87));
                s.Link.Face(Vector2I.Up);
                var native = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up,
                    s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.InitializeWalkingAnimation();
                native.SetNativeByte(0xcc49, group);
                native.SetNativeByte(0xcc4c, room);
                native[0xcd00] = 1;
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                FailIf(native[page + 0x41] != SeasonsInteractionId.Troy ||
                    entities.InteractionSlots.Resolve(slot) is not SeasonsTroyRoomEntity, "Missing $ca:$00 in $5:$0f.");
                for (int i = 0; i < 6; i++)
                {
                    native.AdvanceInteractions(s.FrameCounter);
                    app.Step(1, Vector2.Zero);
                }
                return native;
            }

            var rom = Enter();
            FailIf(rom[page + 0x40] != 0 || entities.InteractionSlots.Resolve(slot) != null,
                "$ca must disappear before GLOBALFLAG_FINISHEDGAME.");
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            rom = Enter();
            var actor = (SeasonsTroyRoomEntity)entities.InteractionSlots.Resolve(slot)!;

            void Talk() => app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            void Await(Func<bool> ready, string condition)
            {
                for (int tick = 0; tick < 600 && !ready(); tick++) app.Step(1, Vector2.Zero);
                FailIf(!ready(), $"Troy timed out waiting for {condition}, state {actor.ReadByte(0x44)}, " +
                    $"counter {actor.ReadByte(0x46)}, mask ${s.Memory.ReadField("wDisabledObjects"):x2}, TX_{s.Dialogue.SourceTextId:x4}.");
            }

            void Text(int text, int? answer = null)
            {
                Await(() => s.Dialogue.IsOpen, $"TX_{text:x4}");
                FailIf(s.Dialogue.SourceTextId != text, $"Troy expected TX_{text:x4}, got TX_{s.Dialogue.SourceTextId:x4}.");
                if (text == 0x4c0a && s.Memory.ReadWramByte(0xccf8) == 6)
                    FailIf(!s.Dialogue.CurrentMessage.Contains("0:6"), "TX_4c0a must display BCD seconds without a leading zero.");
                if (text == 0x4c0c)
                {
                    var values = codes.GenerateSecretValues(returnSecret, s.Save);
                    var secret = string.Concat(values.Select(symbol => codes.SecretSymbols[symbol]));
                    FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(secret)), "Troy displayed the wrong return secret.");
                }
                if (answer.HasValue) s.Dialogue.SubmitChoiceForValidation(answer.Value);
                else s.Dialogue.Close();
                app.Step(1, Vector2.Zero);
            }

            Talk();
            Text(0x4c00, 0);
            Await(() => s.Menus!.Lifecycle.IsOpenFor(s.SecretEntry), "MENU_SECRET");
            s.SecretEntry.Submit(codes.GenerateSecretValues(clockSecret, s.Save));
            Await(() => !s.SecretEntry.IsActive, "secret menu close");
            Text(0x4c03, 1);
            Text(0x4c04);
            FailIf(!s.Save.HasGlobalFlag(SeasonsGlobalFlag.BeganClockShopSecret), "Clock shop secret was not recorded.");

            var exitRefreshes = new List<byte>();
            entities.RoomTileChanged += () => exitRefreshes.Add(s.Room.GetPackedStorageMetatile(exit));
            int update = 0;
            void Compare()
            {
                string at = $"$ca:$00 update {++update}";
                foreach (int offset in new[] { 0x43, 0x44, 0x46, 0x70, 0x73, 0x78, 0x79, 0x7a, 0x7b })
                    FailIf(actor.ReadByte(offset) != rom[page + offset],
                        $"{at} byte ${offset:x2} port ${actor.ReadByte(offset):x2} ROM ${rom[page + offset]:x2}.");
                FailIf(actor.Npc.Visible != ((rom[page + 0x5a] & 0x80) != 0) ||
                    s.Memory.ReadField("wDisabledObjects") != rom.ReadNativeByte(0xcca4) ||
                    s.Room.GetMetatile(PackedPosition(exit)) != rom[0xcf00 + exit],
                    $"{at} visibility, input mask or exit differs.");
            }

            void Step(bool attack = false)
            {
                app.Step(1, Vector2.Zero, held: attack ? ["attack"] : [], pressed: attack ? ["attack"] : []);
                rom.UpdateLinkItems(s.FrameCounter, attack ? 1 : 0, interactions: true);
                rom.AdvanceChangedTiles();
                Compare();
                FailIf(s.Room.GetTerrainInfo(PackedPosition(exit)).Collision != rom[0xce00 + exit] ||
                    exitRefreshes.Count != (rom[0xcf00 + exit] == closed ? 1 : 0),
                    $"Troy update {update} exit $9d collision or refresh timing differs.");
                int text = rom.ReadNativeByte(active + 2) + (rom.ReadNativeByte(active + 3) << 8) - 0x400;
                FailIf(s.Dialogue.IsOpen != (rom.ReadNativeByte(active) != 0) ||
                    s.Dialogue.IsOpen && s.Dialogue.SourceTextId != text, $"Troy TX_{s.Dialogue.SourceTextId:x4}/{text:x4}.");
            }

            // scriptCmd_setTile continues into wait 15 even when the queue refuses the write.
            foreach (bool full in new[] { true, false })
            {
                rom = Enter();
                actor = (SeasonsTroyRoomEntity)entities.InteractionSlots.Resolve(slot)!;
                exitRefreshes.Clear();
                Step(true);
                foreach (int text in new[] { 0x4c0e, 0x4c05, 0x4c06 })
                {
                    for (int i = 0; i < 90 && !s.Dialogue.IsOpen; i++) Step();
                    FailIf(s.Dialogue.SourceTextId != text || !s.Dialogue.IsOpen, $"Missing Troy prompt TX_{text:x4}.");
                    if (text == 0x4c06) s.Dialogue.Close();
                    else s.Dialogue.SubmitChoiceForValidation(0);
                    rom.SetNativeByte(active, 0);
                    rom.SetNativeByte(choice, 0);
                    if (full && text == 0x4c05)
                    {
                        const int queueCapacity = 31;
                        for (int i = 0; i < queueCapacity; i++)
                        {
                            FailIf(!s.Rooms.TrySetTile(exit, upstairs), "Could not fill Troy's tile queue.");
                            rom.SetTile(exit, upstairs);
                        }
                    }
                }
                FailIf(s.Room.GetPackedStorageMetatile(exit) != (full ? upstairs : closed),
                    $"Troy exit $9d changed incorrectly with full queue={full}.");
            }
            for (int i = 0; i < 90 && actor.ReadByte(0x44) != 2; i++) Step();
            FailIf(actor.ReadByte(0x44) != 2 || s.Room.GetMetatile(PackedPosition(exit)) != closed, "Troy did not seal the cave.");

            // Isolate the interaction pass before enemy AI. Supply the same defeats to both sides.
            void Play(bool timeout)
            {
                var seed = entities.Random.CaptureState();
                rom[rng1] = seed.Rng1;
                rom[rng2] = seed.Rng2;
                int draws = rom.RandomCalls;
                // getFreeEnemySlot can fail independently of wNumEnemies. Exhaust the pool
                // for the first refill, then release the reservations for the next one.
                if (timeout)
                    for (int i = 0; i < EnemySlotPool.Capacity; i++)
                    {
                        entities.EnemySlots.Bind(null, i);
                        rom[0xd080 + i * 256] = 1;
                    }
                for (int tick = 1; tick <= 1800; tick++)
                {
                    int previous = actor.ReadByte(0x78);
                    actor.UpdateFrame(new(s.Link, tick, false, null), []);
                    rom.AdvanceInteractions(tick);
                    Compare();
                    var random = entities.Random.CaptureState();
                    FailIf(random.Rng1 != rom[rng1] || random.Rng2 != rom[rng2] || random.Calls - seed.Calls != rom.RandomCalls - draws ||
                        entities.RoomEnemyCount != rom.ReadNativeByte(enemyCount) ||
                        s.Memory.ReadWramByte(0xccf7) != rom.ReadNativeByte(0xccf7) || s.Memory.ReadWramByte(0xccf8) != rom.ReadNativeByte(0xccf8),
                        $"Troy tick {tick} count {entities.RoomEnemyCount}/{rom.ReadNativeByte(enemyCount)}, timer or RNG differs.");
                    if (timeout && tick == 1)
                    {
                        FailIf(actor.ReadByte(0x78) != 4 || entities.RoomEnemyCount != 0, "Failed allocations must consume wave entries.");
                        for (int i = 0; i < EnemySlotPool.Capacity; i++)
                        {
                            entities.EnemySlots.Release(i);
                            rom[0xd080 + i * 256] = 0;
                        }
                        continue;
                    }
                    if (actor.ReadByte(0x78) != previous)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            var enemy = entities.EnemySlots.Resolve(i)!;
                            int start = 0xd080 + i * 256;
                            var record = enemy.Node switch
                            {
                                RopeCharacter rope => rope.Record,
                                ArrowMoblinCharacter moblin => moblin.Record,
                                SwordEnemyCharacter sword => sword.Record,
                                WizzrobeCharacter wizzrobe => wizzrobe.Record,
                                LynelCharacter lynel => lynel.Record,
                                _ => throw new InvalidOperationException($"Unexpected Troy enemy {enemy.Node}.")
                            };
                            FailIf(record.Id != rom[start + 1] || record.SubId != rom[start + 2] ||
                                enemy.Node.Position != new Vector2(rom[start + 13], rom[start + 11]),
                                $"Troy tick {tick} slot {i} enemy ${record.Id:x2}:${record.SubId:x2} at {enemy.Node.Position} differs.");
                            if (timeout) continue;
                            entities.RetireEntity(enemy);
                            rom[start] = 0;
                        }
                        if (!timeout) rom.SetNativeByte(enemyCount, 0);
                    }
                    if (actor.ReadByte(0x44) != 2)
                    {
                        FailIf(tick != (timeout ? 1800 : 362) || actor.ReadByte(0x7a) != (timeout ? 1 : 0),
                            $"Wrong Troy result at tick {tick}.");
                        return;
                    }
                }
                throw new InvalidOperationException("Troy game never ended.");
            }

            Play(true);
            Text(0x4c08);
            Text(0x4c09, 0);
            Text(0x4c06);
            Await(() => actor.ReadByte(0x44) == 2, "retry");
            FailIf(entities.RoomEnemyCount != 0 || s.Link.Position != new Vector2(120, 136), "Troy retry left arena state.");
            // Resume the isolated ROM at the same state-2 boundary after the retry.
            rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            for (int offset = 0x40; offset < 0x80; offset++) rom[page + offset] = (byte)actor.ReadByte(offset);
            Play(false);
            Text(0x4c0a);
            Text(0x4c0b);
            Await(() => s.Dialogue.IsOpen, "sword upgrade");
            s.Dialogue.Close();
            Text(0x4c0c, 1);
            Text(0x4c0d);
            Await(() => s.Memory.ReadField("wDisabledObjects") == 0, "input release");
            FailIf(!exitRefreshes.SequenceEqual(new byte[] { closed, upstairs }) ||
                !s.Save.HasGlobalFlag(SeasonsGlobalFlag.DoneClockShopSecret) || s.Inventory.SwordLevel != 2 ||
                s.Save.ReadField("wShortSecretIndex") != returnSecret || s.Room.GetMetatile(PackedPosition(exit)) != upstairs,
                "Troy did not finish the sword upgrade and restore the staircase.");
            Enter();
            Talk();
            Text(0x4c0c, 1);
            Text(0x4c0d);

            // Exercise the alternate reward through normal game updates, including each enemy's
            // initialization and part allocation. Stage defeats after the wave has run.
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.DoneClockShopSecret, false);
            rom = Enter();
            actor = (SeasonsTroyRoomEntity)entities.InteractionSlots.Resolve(slot)!;
            FailIf(actor.ReadByte(0x43) != 1 || rom[page + 0x43] != 1, "Noble Sword must select the Master Sword reward.");
            Talk();
            Text(0x4c0e, 0);
            Text(0x4c05, 0);
            Text(0x4c06);
            Await(() => actor.ReadByte(0x44) == 2, "second challenge");
            for (int wave = 1; wave <= 3; wave++)
            {
                s.Link.ApplyInteractionInvincibility(240);
                Await(() => actor.ReadByte(0x78) == wave * 4, $"wave {wave}");
                app.Step(150, Vector2.Zero);
                var enemies = entities.EntityAdapters<IRoomEntity>().Where(e => e.NativePool == NativeObjectPool.Enemy).ToArray();
                FailIf(enemies.Length != 4 || entities.RoomEnemyCount != 4, $"Troy wave {wave} did not retain four live enemies.");
                if (wave == 2)
                    FailIf(entities.EntityAdapters<EnemySwordRoomEntity>().Count() != 2, "Expected two Darknut swords.");
                foreach (var enemy in enemies) entities.RetireEntity(enemy);
            }
            Text(0x4c0a);
            Text(0x4c0b);
            Await(() => s.Dialogue.IsOpen, "Master Sword");
            s.Dialogue.Close();
            Text(0x4c0c, 1);
            Text(0x4c0d);
            Await(() => s.Memory.ReadField("wDisabledObjects") == 0, "Master Sword input release");
            FailIf(s.Inventory.SwordLevel != 3 || !s.Save.HasGlobalFlag(SeasonsGlobalFlag.DoneClockShopSecret),
                "Troy must grant the Master Sword when Link already owns the Noble Sword.");
        }
        finally { root.Free(); }
    }
}
