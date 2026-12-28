namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateDekuScrubAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckDekuScrubAnimation(root, game, batched));
    }

    private static void CheckDekuScrubAnimation(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        const int id = SeasonsInteractionId.DekuScrub, slot = 0xd240, counter = 0x20, parameter = 0x21, oam = 0x1e;
        const int up = 0x40, down = 0x80, distance = 32, transition = 10, hold = 127;
        bool ages = game == OracleGame.Ages;
        int group = ages ? 1 : 5, room = ages ? 0x90 : 0x0b;
        string context = $"{game} ${group}:${room:x2} INTERAC $d6:$00 batched={batched}";
        var app = new ApplicationValidationFixture(root);
        var link = root._scene.Player;
        var save = root._saveData;
        if (ages)
        {
            save.SetLinkedGame(true);
            root.LoadDebugRoom(group, room);
            // isolate the linked NPC from the two unrelated enemies behind obj_Pointer.
            root._entities.RuntimeState.SetField("wDisabledObjects", 4);
        }
        else
        {
            save.WriteField("wAnimalCompanion", SpecialObjectId.Ricky);
            root._seasonsGameplay!.LoadRoom(room, 0, group: group);
        }
        var npc = root._entities.Entities<NpcCharacter>().Single(actor => actor.Record.Id == id);
        Vector2 origin = ages ? new(56,24) : new(120,72);
        link.WarpTo(origin + Vector2.Down * distance);
        link.Face(Vector2I.Up);
        FailIf(link.World.Collides(link.Position), $"{context}: blocked approach at {link.Position}.");
        var rom = new BraceletRom(root._rooms.CurrentRoom, link.Position, 0, link.Inventory.ActiveRing, game: game);
        rom.LoadSave(save);
        rom.InitializeWalkingAnimation();
        rom[0xcc01] = (byte)(ages ? 1 : 0);
        rom[0xcc2d] = (byte)group;
        rom[0xcd00] = 1;
        rom[0xcc8a] = (byte)(ages ? 4 : 0);
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(root._rooms.AssetRoot).Root(group, room));
        FailIf(rom[slot + 1] != id || rom[slot + 2] != 0, $"{context}: missing native slot $d2.");
        var bytes = ValidationRom.LoadCleanUs(game);
        int pointers = ages ? 0x5b61a : 0x52bf5;
        int Pose(int index) => bytes.Span[pointers + 2 * index] | bytes.Span[pointers + 2 * index + 1] << 8;
        var sheet = ages ? default : LoadSeasonsNpcGraphics(id);
        if (!ages)
        {
            // load the cave background palette, then copy its sixth palette to OBJ6 as state zero does.
            sheet.Graphics.Call(0x04e7, bank: 0, accumulator: 0x77);
            sheet.Graphics.Call(0x04e7, bank: 0, accumulator: 0x86);
        }
        var checkedPoses = new Dictionary<int, (ulong Pixels, Vector2 Offset)>();
        int tick = 0, drawFlagsChecked = 0, start = save.ReadField("wPlaytimeCounter");
        Step(3);
        Step(1, up);
        Step(transition + hold + 1);
        FailIf(rom.Word(slot + oam) != Pose(3), $"{context}: expected the emerged loop.");
        Step(1, down);
        Step(transition + hold + 1);
        FailIf(rom.Word(slot + oam) != Pose(0), $"{context}: expected the hidden loop.");
        Step(1, up);
        Step(3);
        Step(1, down);
        Step(transition + 1);
        FailIf(rom.Word(slot + oam) != Pose(0),
            $"{context}: interrupted emergence failed to return to the bush.");
        FailIf(drawFlagsChecked == 0, $"{context}: expected native draw flag coverage after initialization.");
        FailIf(checkedPoses.Count != 4 || checkedPoses.Values.Distinct().Count() != 4,
            $"{context}: expected four distinct Scrub poses.");

        void Step(int count, int key = 0) => app.StepLogicalUpdates(count, key == up ? Vector2.Up : key == down ? Vector2.Down : Vector2.Zero,
            batched: batched, afterUpdate: () =>
        {
            rom.UpdateLinkItems((start + ++tick) & 0xff, key, interactions: true);
            int address = rom.Word(slot + oam);
            string at = $"{context} update {tick}";
            if (!ages)
                FailIf(npc.NativeState?[0x70] != rom[slot + 0x30] || npc.NativeState?[0x73] != rom[slot + 0x33],
                    $"{at}: Scrub useTextID or textID+1 differs from the ROM.");
            FailIf(rom[slot] == 0 || !npc.Visible || npc.Position != origin ||
                link.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                $"{at}: Scrub visible={npc.Visible} at {npc.Position}, Link {link.PrecisePosition} vs {rom[0xd00d]},{rom[0xd00b]}.");
            // The native slot has not published its draw byte before the
            // first state-one presentation visit. Once either side owns a
            // draw byte, compare it and require real post-init coverage.
            if (npc.NativeDrawFlags is not null || rom[slot + 0x1a] != 0)
            {
                FailIf(npc.NativeDrawFlags != rom[slot + 0x1a],
                    $"{at}: live draw flags {npc.NativeDrawFlags:x2}/{rom[slot + 0x1a]:x2}.");
                drawFlagsChecked++;
                if (drawFlagsChecked == 1 && npc.NativeState is { } liveState)
                {
                    var sample = TasObjectSlots.Capture(root._gameplaySession!, link, link.NativeObjectSlotAllocated)
                        .Slots["interaction"][liveState.Page - 0xd0];
                    FailIf(sample.address != slot || !sample.fields.TryGetValue("visible_flags", out var flags) ||
                        !Equals(flags, (int)rom[slot + 0x1a]) ||
                        !Equals(sample.fields["anim_counter"], (int)rom[slot + counter]) ||
                        !Equals(sample.fields["anim_parameter"], (int)rom[slot + parameter]),
                        $"{at}: TAS slot sampling must use the live NPC presentation state.");
                }
            }
            FailIf(npc.CurrentAnimationCounter != rom[slot + counter] || npc.CurrentAnimationParameter != rom[slot + parameter],
                $"{at}: counter {npc.CurrentAnimationCounter}/{rom[slot + counter]}, parameter " +
                $"${npc.CurrentAnimationParameter:x2}/${rom[slot + parameter]:x2}, native OAM ${address:x4}.");
            var pose = (npc.CurrentAnimationPixelHash, npc.CurrentAnimationOffset);
            if (!checkedPoses.TryAdd(address, pose))
            {
                FailIf(checkedPoses[address] != pose, $"{at}: pixels or offset changed for native OAM ${address:x4}.");
                return;
            }
            if (ages) return;
            var frame = SomariaPrivate<List<NpcCharacterAnimationFrame>>(npc, "CurrentAnimation")[npc.CurrentAnimationFrame];
            CompareObjectPixels(game, rom, sheet.Graphics, frame.Texture, frame.Offset, slot, at, sheet.TileBase);
        });
    }
}
