using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private async Task ValidateRoom149StonePresentationRom()
    {
        ReinitializeGameplayForValidation();
        LoadValidationRoom(1, 0x49);
        _player.WarpTo(new(80, 112), recordSafe: false);
        var family = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff);
        family.LoadSave(_saveData);
        family.SetNativeByte(_runtimeState.FieldAddress("wActiveGroup"), 1);
        family.SetNativeByte(_runtimeState.FieldAddress("wActiveRoom"), 0x49);
        family[0xcd00] = 1;
        family.GeneratePlacementBuffer();
        family.ParseObjectAddress(0x5ff7); // actual group1Map49ObjectData
        int firstBoyThrow = -1, firstFatherThrow = -1;
        for (int visit = 0; visit < 360; visit++)
        {
            StepGameplayUpdates(1, Vector2.Zero);
            family.AdvanceInteractions(_entities.FrameCounter);
            var owner = _entities.EntityAdapters<Room149BallRoomEntity>().Single();
            int index = _entities.InteractionSlots.RequireIndex(owner), at = 0xd040+index*256;
            var slot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][index];
            foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("substate",5) })
                FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != family[at+offset],
                    $"Room149 ordinary ball actual source {field} differs on visit {visit+1} ({value}/{family[at+offset]}).");
            foreach (var (field, offset) in new (string, int)[] { ("z_fixed",14), ("speed_z",20) })
                FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != unchecked((short)(family[at+offset] | family[at+offset+1]<<8)),
                    $"Room149 ordinary ball {field} differs on visit {visit+1} ({value}/{unchecked((short)(family[at+offset] | family[at+offset+1]<<8))}).");
            if (family[0xcfd3] == 2 && firstBoyThrow < 0) firstBoyThrow = visit+1;
            if (family[0xcfd3] == 1 && firstFatherThrow < 0) firstFatherThrow = visit+1;
            FailIf(_runtimeState.ReadWramByte(0xcfd3) != family[0xcfd3],
                $"Room149 catch signal differs on visit {visit+1} ({_runtimeState.ReadWramByte(0xcfd3)}/{family[0xcfd3]}).");
        }
        // Original state0 loads the script without running it. The next
        // admitted visit loads the wait, then 30 decrements launch the
        // boy; the father's setanimation consumes its own visit.
        FailIf(firstBoyThrow != 32 || firstFatherThrow != 93,
            $"Room149 actual first native throws {firstBoyThrow}/{firstFatherThrow} (expected 32/93 including state0).");
        ReinitializeGameplayForValidation();
        _inventory.GiveTreasure(TreasureId.Essence, 6);
        LoadValidationRoom(1, 0x49);
        _player.WarpTo(new(0x50, 0x70), recordSafe: false);
        var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 2, 0x50, 0x70);
        // group1Map49ObjectData: original boy/father/observer stream.
        int[][] placements = [[0x3c, 0x0e, 0x48, 0x78], [0x3a, 0x0c, 0x48, 0x38], [0x43, 0x06, 0x28, 0x78]];
        for (int i = 0; i < placements.Length; i++)
        {
            int slot = 0xd240 + i * 256;
            rom[slot] = 1; rom[slot + 1] = (byte)placements[i][0]; rom[slot + 2] = (byte)placements[i][1];
            rom[slot + 11] = (byte)placements[i][2]; rom[slot + 13] = (byte)placements[i][3];
        }
        StepGameplayUpdates(1, Vector2.Zero);
        rom.AdvanceInteractions(_entities.FrameCounter);
        foreach (var actor in _entities.EntityAdapters<Room149NpcRoomEntity>())
        {
            int slot = _entities.InteractionSlots.RequireIndex(actor), at = 0xd040 + slot * 256;
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
            foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[at + offset],
                    $"Room149 actual family {field} differs from original.");
        }
        string captureDirectory = OS.GetEnvironment("OOA_POST_D7_SCREENSHOT_OUTPUT");
        if (!string.IsNullOrEmpty(captureDirectory))
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using Image capture = GetViewport().GetTexture().GetImage();
            capture.SavePng(System.IO.Path.Combine(captureDirectory, "room149-stone.png"));
        }
        var palette = rom.CreateMenuView();
        var colors = Enumerable.Range(1, 3).Select(shade =>
        {
            int rgb = palette.HudColor(true, 6, shade);
            return new Color((rgb & 31) / 31f, (rgb >> 5 & 31) / 31f, (rgb >> 10 & 31) / 31f);
        }).ToArray();
        void CheckStonePixels(NpcCharacter actor, string context)
            => CompareInteractionPalettePixelsRom(rom, actor, 6, context);
        var observer = _entities.Entities<NpcCharacter>().Single(npc => npc.Record.Id == 0x43);
        var defaultActor = NpcCharacter.CreateFromRecord(observer.BaseRecord, AgesGameContent.AssetRoot);
        try
        {
            // pastGuySubid3Script writes oamFlags=$06 while retaining the
            // graphics-default animation, without an explicit setanimation.
            defaultActor.SetBasePalette(6);
            defaultActor.AdvanceAnimationUpdates(5);
            defaultActor.SetScriptPaletteOverride(new Room149FamilyDatabase().StonePalette);
            CheckStonePixels(defaultActor, "Observer default-facing stone palette");
            FailIf(defaultActor.CurrentAnimationFrame != 0 ||
                SomariaPrivate<double>(defaultActor, "_animationTicks") != 5,
                "Recoloring default-facing stone frames must preserve the animation clock.");
            defaultActor.SetFacingDirection(Vector2I.Right);
            CheckStonePixels(defaultActor, "Observer other-facing stone palette");
            defaultActor.SetScriptPaletteOverride(null);
            defaultActor.SetBasePalette(observer.BaseRecord.Palette);
            FailIf(defaultActor.CurrentAnimationUsesColor(colors[1]),
                "Clearing the stone override must restore ordinary facing colors immediately.");
        }
        finally { defaultActor.Free(); }
        void Compare()
        {
            foreach (int id in new[] { 0x3a, 0x43 })
            {
                var actor = _entities.Entities<NpcCharacter>().Single(npc => npc.Record.Id == id);
                int slot = id == 0x3a ? 0xd340 : 0xd440;
                CheckStonePixels(actor, $"Room $1:$49 stone ${id:x2}");
                CompareInteractionOamRom(rom, actor, slot, $"Room $1:$49 stone ${id:x2}");
            }
        }
        Compare();
        StepGameplayUpdates(20, Vector2.Zero, batched: true, afterUpdate: () =>
        {
            rom.AdvanceInteractions(_entities.FrameCounter); Compare();
        });
    }
}
