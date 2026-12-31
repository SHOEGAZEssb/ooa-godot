namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsJewelMoldormRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, CheckJewelMoldorm);

    private static void CheckJewelMoldorm(FrontendValidationRoot root, bool batched)
    {
        const int room = 0xf4, flags = 0xc7f4, layout = 0xcf00, chest = 0x45;
        const int helper = 0xd240, part = 0xd0c0, signal = 0xcfc0, head = 0xd180;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var sounds = s.Sound.AttachPlayRequestAudit();
        var graphics = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
        graphics.LoadHudGraphics();
        graphics[0xcc4c] = graphics[0xcc4b] = room;
        graphics[0xcd2a] = 0xff;
        graphics.Call(0x381a, 0);
        graphics[0xcd00] = 1;
        s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
        s.Inventory.GiveTreasure(TreasureId.Slingshot, 1);
        s.Inventory.GiveTreasure(TreasureId.MysterySeeds, 8);
        s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
        s.Inventory.EquipA(TreasureId.Slingshot);
        s.Inventory.EquipB(0);
        int tick = 0;
        BraceletRom Enter(byte expectedFlags, bool ember = false)
        {
            s.Inventory.SelectSlingshotSeeds(ember ? 0 : 4);
            var reference = s.Save.Copy();
            s.LoadRoom(room, 0);
            s.Sound.SelectRoomMusic(0, room, s.Save);
            s.Sound.CheckPlayRoomMusic();
            var start = PackedPosition(0x36);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Left);
            var native = new BraceletRom(s.Room, start, ObjectDirection.Left, -1, game: OracleGame.Seasons);
            native.LoadSave(reference);
            native.InitializeWalkingAnimation();
            native.SetNativeByte(0xcc49, 0);
            native.SetNativeByte(0xcc4c, room);
            native.SetNativeByte(flags, (byte)(expectedFlags | 0x10));
            native.SetNativeByte(0xcc51, 3); // group0Music[$f4] at $04:4940
            native.SetNativeByte(0xcc62, 3);
            s.Entities.Random.RestoreState(s.Entities.Random.CaptureState() with { Rng1 = 0x15, Rng2 = 0x13 });
            native[0xff94] = 0x15;
            native[0xff95] = 0x13;
            native[0xcd00] = 1;
            graphics[flags] = expectedFlags;
            graphics.Call(0x3737, 0);
            graphics.Call(0x3836, 0);
            for (int i = 0; i < 0x80; i++) native[layout + i] = graphics[layout + i];
            native.LoadTileMappings(Enumerable.Range(0xd000, 0x800).Select(p => graphics.BankByte(3, p)).ToArray());
            native.ParseObjectAddress(0x64a1);
            FailIf(native[helper + 2] != 3 || native[part + 1] != 0x2b ||
                s.Entities.InteractionSlots.Resolve(2) is not SeasonsJewelMoldorm ||
                s.Entities.PartSlots.Resolve(0) is not SeasonsBuriedMoldorm,
                "$0:$f4 requires INTERAC $90:$03 and PART $2b:$00.");
            tick = 0;
            s.Sound.ClearPlayRequestAudit();
            native.ClearSounds();
            return native;
        }

        var rom = Enter(0, ember: true);
        string Context() => $"Seasons $0:$f4 $90:$03 update {tick}, batch={batched}";
        void Compare(string name, int actual, int expected) =>
            FailIf(actual != expected, $"{Context()} {name} ${actual:x2}/ROM ${expected:x2}.");
        void Step(int count = 1, bool fire = false, bool up = false)
        {
            string[] buttons = fire ? ["attack"] : [];
            app.Step(count, up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
            {
                rom.UpdateCombatFrame(++tick, fire ? 1 : up ? 0x40 : 0, interactions: true);
                rom.AdvanceChangedTiles();
                foreach (int pos in new[] { 0x22, 0x23, 0x32, 0x33, 0x34, chest })
                    Compare($"tile ${pos:x2}", s.Room.GetPackedStorageMetatile((byte)pos), rom[layout + pos]);
                var target = s.Entities.PartSlots.Resolve(0) as SeasonsBuriedMoldorm;
                int partId = s.Entities.PartSlots.Resolve(0) switch
                {
                    SeasonsBuriedMoldorm => 0x2b,
                    { PresentationNode: EnemyDeathPuffEffect { EnemyId: 0x4f } } => 2,
                    null => 0,
                    _ => -1
                };
                Compare("PART slot 0", partId, rom[part + 1]);
                if (target != null)
                {
                    Compare("part state", target.Initialized ? 1 : 0, rom[part + 4]);
                    int hit = rom[part + 0x2a];
                    Compare("pending hit", target.Hit, hit >= 0x80 ? hit : 0);
                }
                foreach (int offset in new[] { 0, 1, 2, 4, 6 })
                    Compare($"helper ${offset:x2}", s.Memory.ReadWramByte(helper + offset), rom[helper + offset]);
                Compare("signal", s.Memory.ReadWramByte(signal), rom[signal]);
                Compare("transitions", s.Memory.ReadField("wDisableScreenTransitions"), rom.ReadNativeByte(0xccab));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("flags", s.Save.GetRoomFlags(0, room), rom.ReadNativeByte(flags));
                Compare("music", s.Sound.NativeActiveMusic, rom.ReadNativeByte(0xcc51));
                Compare("enemy count", s.Entities.RoomEnemyCount, rom.ReadNativeByte(0xcc30));
                for (int slot = 0; slot < 4; slot++)
                {
                    int at = 0xd080 + (slot << 8);
                    var actor = s.Entities.EnemySlots.Resolve(slot)?.PresentationNode;
                    int sub = actor switch { MoldormSpawnerCharacter => 0, MoldormCharacter => 1,
                        MoldormTailCharacter tail => tail.SubId, _ => -1 };
                    Compare($"Moldorm slot {slot}", sub, rom[at + 1] == 0x4f ? rom[at + 2] : -1);
                    if (sub < 0) continue;
                    Compare("actual Moldorm enabled", (int?)s.Entities.EnemySlots.ReadPublishedEnabled(s.Entities.EnemySlots.At(slot)!) ?? -1, rom[at]);
                    Compare("Moldorm X", (int)actor!.Position.X, rom[at + 13]);
                    Compare("Moldorm Y", (int)actor.Position.Y, rom[at + 11]);
                }
                Compare("X-shaped Jewel", s.Inventory.HasTreasure(0x4f) ? 1 : 0, rom.ReadNativeByte(0xc69b) >> 7);
                for (int slot = 3; slot < 16; slot++)
                {
                    int at = 0xd040 + (slot << 8);
                    var puff = s.Entities.InteractionSlots.Resolve(slot)?.PresentationNode as StationaryDebrisEffect;
                    Compare($"puff {slot}", puff == null ? 0 : 5, rom[at + 1] == 5 ? 5 : 0);
                    if (puff == null) continue;
                    Compare("puff X", (int)puff.Position.X, rom[at + 13]);
                    Compare("puff Y", (int)puff.Position.Y, rom[at + 11]);
                }
                foreach (int cue in new[] { 0x4d, 0x73, 0x67, 0x98, 0x2d, 3 })
                    Compare($"sound ${cue:x2}", sounds.RequestsFor(cue), rom.Sounds.Count(id => id == cue));
            });
        }
        void Shoot()
        {
            Step(8);
            Step(fire: true);
            Step(24);
        }
        Shoot();
        Compare("Ember refusal", rom[signal], 0);
        Compare("Ember leaves target", rom[part + 1], 0x2b);
        rom = Enter(0);
        Shoot();
        Compare("transition lock before cancellation", rom.ReadNativeByte(0xccab), 1);
        s.LoadRoom(0xe4, 0);
        Compare("cancelled transition lock", s.Memory.ReadField("wDisableScreenTransitions"), 0);
        rom = Enter(0);
        Shoot();
        // keep the interaction and enemy pools full across the reveal, then free them.
        FillClinkSlots(s.Entities, rom.ReadNativeByte, rom.SetNativeByte, 220);
        var held = new List<EnemyAiSlotReservation>();
        for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
        {
            var reservation = new EnemyAiSlotReservation();
            held.Add(reservation);
            s.Entities.EnemySlots.Bind(reservation, slot);
            s.Entities.AddEntity(reservation);
            int at = 0xd080 + slot * 256;
            rom[at] = rom[at + 4] = rom[at + 0x29] = 1;
            rom[at + 1] = 0x70;
        }
        Step(210);
        Compare("skipped puffs", rom.Sounds.Count(id => id == 0x98), 0);
        for (int slot = 0; slot < held.Count; slot++)
        {
            s.Entities.RetireEntity(held[slot]);
            for (int offset = 0; offset < 64; offset++) rom[0xd080 + slot * 256 + offset] = 0;
        }
        Step(20);
        Compare("no retry", rom[0xd080], 0);
        Compare("still waiting", rom[helper + 4], 1);
        Compare("exit restored", rom.ReadNativeByte(0xccab), 0);
        rom = Enter(0);
        Shoot();
        Compare("Mystery Seed", rom[signal], 1);
        Compare("transition lock", rom.ReadNativeByte(0xccab), 1);
        for (int i = 0; i < 250 && rom[head + 4] != 9; i++) Step();
        Compare("head", rom[head + 1], 0x4f);
        Compare("head state", rom[head + 4], 9);
        Step(3);
        Compare("waiting for defeat", rom[signal], 0);
        Compare("battle music", rom.ReadNativeByte(0xcc51), 0x2d);
        // stage lethal damage after recoil. Both dispatchers must run the head death handler.
        var actor = s.Entities.Entities<MoldormCharacter>().Single();
        FailIf(!actor.TakeDeferredNoKnockbackHit(s.Link.Position, 8), $"{Context()} failed to stage lethal damage.");
        rom[head + 0x29] = 0;
        rom[head + 0x24] &= 0x7f;
        Step();
        Compare("head death signal", rom[signal], 1);
        Step(40);
        Compare("script finished", rom[helper], 0);
        Compare("chest", rom[layout + chest], 0xf1);
        Compare("solved", rom.ReadNativeByte(flags), 0x50);
        foreach (int pos in new[] { 0x22, 0x23, 0x32, 0x33, 0x34, chest })
            CheckSeasonsTilePixels(s.Room, graphics, pos, rom[layout + pos]);
        s.LoadRoom(0xe4, 0);
        rom = Enter(0x40);
        Step(3);
        Compare("solved helper", rom[helper], 0);
        Compare("restored chest", rom[layout + chest], 0xf1);
        s.Link.WarpTo(PackedPosition(0x65));
        rom.Word(0xd00c, 0x5800);
        rom.Word(0xd00a, 0x6800);
        Step(40, up: true);
        Step(fire: true);
        Compare("opened", rom[layout + chest], 0xf0);
        for (int i = 0; i < 120 && !s.Dialogue.IsOpen; i++) Step();
        Compare("obtained", rom.ReadNativeByte(0xc69b) >> 7, 1);
        FailIf(!s.Dialogue.IsOpen, $"{Context()} missing X-shaped Jewel text.");
        s.Dialogue.Close();
        rom.SetNativeByte(0xcba0, 0);
        Step(5);
        s.LoadRoom(0xe4, 0);
        rom = Enter(0x60);
        Step(3);
        Compare("persisted open chest", rom[layout + chest], 0xf0);
    }
}
