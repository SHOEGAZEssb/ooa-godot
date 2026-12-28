namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsJewelBridgeRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, CheckJewelBridge);

    private static void CheckJewelBridge(FrontendValidationRoot root, bool batched)
    {
        const int room = 0xe4, flags = 0xc7e4, solved = 0x40, torch = 0x77, lower = 0x76, upper = 0x66;
        const int layout = 0xcf00, helper = 0xd240, part = 0xd0c0;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var sounds = s.Sound.AttachPlayRequestAudit();
        s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
        s.Inventory.GiveTreasure(TreasureId.Slingshot, 1);
        s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
        s.Inventory.EquipA(TreasureId.Slingshot);
        s.Inventory.SelectSlingshotSeeds(0);
        s.Inventory.EquipB(0);
        var start = PackedPosition(0x57);
        var graphics = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
        graphics.LoadHudGraphics(); // the overworld torch uses the shared BG palette zero.
        graphics[0xcc4c] = graphics[0xcc4b] = room;
        graphics[0xcd2a] = 0xff;
        graphics.Call(0x381a, 0);
        graphics[0xcd00] = 1;
        int tick = 0;
        BraceletRom Enter(bool completed)
        {
            s.LoadRoom(room, 0);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Down);
            // hold enemies during the shot. Their real placement and walk are compared separately.
            s.DisabledObjects = 4;
            var native = new BraceletRom(s.Room, start, ObjectDirection.Down, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.InitializeWalkingAnimation();
            native.SetNativeByte(0xcc49, 0);
            native.SetNativeByte(0xcc4c, room);
            native.SetNativeByte(flags, completed ? (byte)solved : (byte)0);
            native[0xcd00] = 1;
            native[0xcc8a] = 4;
            // loadTilesetAndRoomLayout applies the native flag-dependent water and torch overrides.
            graphics[flags] = completed ? (byte)solved : (byte)0;
            graphics.Call(0x3737, 0); // loadTilesetGraphics resets the torch animation.
            graphics.Call(0x3836, 0);
            for (int i = 0; i < 0x80; i++) native[layout + i] = graphics[layout + i];
            native.LoadTileMappings(Enumerable.Range(0xd000, 0x800).Select(p => graphics.BankByte(3, p)).ToArray());
            native.ParseObjectAddress(0x67a5);
            FailIf(native[helper + 1] != 0x90 || native[helper + 2] != 2 ||
                s.Entities.InteractionSlots.Resolve(2) is not SeasonsJewelBridge,
                "Seasons $0:$e4 must bind $90:$02 in slot 2.");
            return native;
        }

        var rom = Enter(false);
        var slots = s.Entities.PartSlots;
        var reservations = new List<EnemyAiSlotReservation>();
        try
        {
            for (int i = 0; i < ObjectSlotPool.Capacity; i++)
            {
                var reserved = new EnemyAiSlotReservation();
                reservations.Add(reserved);
                slots.Bind(reserved, i);
                rom[part + i * 256] = 1;
            }
            rom.AdvanceInteractions(1);
            app.Step(1, Vector2.Zero);
        }
        finally
        {
            foreach (var reserved in reservations) { slots.Release(reserved); reserved.Node.Free(); }
            for (int i = 0; i < ObjectSlotPool.Capacity; i++) rom[part + i * 256] = 0;
        }
        rom.AdvanceInteractions(2);
        app.Step(1, Vector2.Zero);
        FailIf(slots.Resolve(0) != null || rom[part] != 0 || rom[helper + 4] != 1,
            "Seasons $90:$02 must not retry a refused torch allocation.");

        rom = Enter(false);
        void Compare()
        {
            string at = $"Seasons $0:$e4 $90:$02 update {tick}, batch={batched}";
            foreach (byte pos in new byte[] { 0x65, 0x75, lower, upper, torch })
            {
                int tile = s.Room.GetPackedStorageMetatile(pos);
                FailIf(tile != rom[layout + pos], $"{at} position ${pos:x2} tile ${tile:x2}/${rom[layout + pos]:x2}.");
            }
            var actor = slots.Resolve(0) as LightableTorchRoomEntity;
            FailIf((actor != null) != (rom[part + 1] == 6) ||
                actor != null && (actor.PackedPosition != torch || actor.Initialized != (rom[part + 4] != 0) ||
                    actor.HitPending != ((rom[part + 0x2a] & 0x80) != 0) ||
                    actor.Position != new Vector2(rom[part + 13], rom[part + 11])),
                $"{at} PART $06 activation differs.");
            foreach (int offset in new[] { 0, 1, 2, 4, 6 })
                FailIf(s.Memory.ReadWramByte(helper + offset) != rom[helper + offset],
                    $"{at} byte ${helper + offset:x4} {s.Memory.ReadWramByte(helper + offset)}/{rom[helper + offset]}.");
            FailIf(s.Save.HasRoomFlag(0, room, solved) != ((rom.ReadNativeByte(flags) & solved) != 0),
                $"{at} room flag $40 differs.");
            foreach (int cue in new[] { 0x72, 0x4d, 0xb1 })
                FailIf(sounds.RequestsFor(cue) != rom.Sounds.Count(id => id == cue), $"{at} sound ${cue:x2} differs.");
        }
        void Step(int updates, bool fire = false)
        {
            app.Step(updates, Vector2.Zero, held: fire ? ["attack"] : [], pressed: fire ? ["attack"] : [],
                batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++tick, fire ? 1 : 0, interactions: true, parts: true);
                    rom.AdvanceChangedTiles();
                    graphics.Call(0x575e, 4); // updateAnimations
                    Compare();
                    if (rom[layout + torch] == 0xa1)
                        CheckSeasonsTilePixels(s.Room, graphics, torch, 0xa1);
                });
        }
        s.Sound.ClearPlayRequestAudit();
        Compare();
        Step(8);
        Step(1, true);
        Step(160);
        FailIf(rom[helper] != 0 || rom[layout + torch] != 0xa1 || rom[layout + lower] != 0xa7 ||
            rom[layout + upper] != 0xa7 || sounds.RequestsFor(0xb1) != 3 || sounds.RequestsFor(0x4d) != 1,
            $"Seasons $90:$02 Ember shot must light $77 and complete both bridge steps. Link {s.Link.Position}, seeds {s.Inventory.EmberSeeds}, " +
            $"torch ${rom[layout + torch]:x2}, flags ${rom.ReadNativeByte(flags):x2}, part {rom[part + 4]}, sounds {string.Join(',',sounds.Requests)}/{string.Join(',',rom.Sounds)}.");
        foreach (int pos in new[] { torch, lower, upper })
            CheckSeasonsTilePixels(s.Room, graphics, pos, rom[layout + pos]);
        s.LoadRoom(0xe5, 0);
        rom = Enter(true);
        s.Sound.ClearPlayRequestAudit();
        Compare();
        Step(3);
        FailIf(rom[helper] != 0 || slots.Resolve(0) != null || rom[layout + torch] != 0xa1,
            "Seasons $90:$02 solved re-entry must restore the torch without another PART.");
    }
}
