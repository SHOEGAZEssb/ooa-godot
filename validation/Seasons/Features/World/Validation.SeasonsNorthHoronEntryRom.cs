namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsNorthHoronEntryRom()
    {
        foreach (var (linked, flute, asked, rescued) in new[]
        {
            (false, false, false, false), (false, true, false, false),
            (true, false, false, false), (true, true, true, false),
            (true, false, true, true), (true, false, false, true),
            (false, false, true, false)
        })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.Inventory.AssignAnimalCompanion(SpecialObjectId.Moosh);
                if (flute) s.Inventory.GiveTreasure(TreasureId.Flute, 0x0d);
                s.Save.WriteField("wRickyState", 0x80);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda, asked);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire, rescued);
                s.Save.SetMapleKillCounter(0);
                s.DebugTravel(0, 0x87);
                s.Memory.SetField("wDisabledObjects", 0);
                s.Memory.SetField("wcc85", 0);
                s.Link.WarpTo(new(80, 80));
                s.Link.BeginCutsceneControl();
                var native = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.SetNativeByte(0xcc01, (byte)(linked ? 1 : 0));
                native.SetNativeByte(0xcca4, 0);
                native.SetNativeByte(0xcc9f, 0);
                native[0xd240] = 1; native[0xd241] = SeasonsInteractionId.CompanionScripts; native[0xd242] = 9;
                native[0xd340] = 1; native[0xd341] = SeasonsInteractionId.Miscellaneous1; native[0xd342] = 0x13;
                foreach (int address in new[] { 0xd240, 0xd241, 0xd242, 0xd340, 0xd341, 0xd342 })
                    FailIf(s.Memory.ReadWramByte(address) != native[address],
                        $"North Horon source allocation must preserve the logic slot at ${address:x4} before dispatch.");
                // Direct room travel does not necessarily request the seasonal
                // scroll banner. If present, it may not displace either placed
                // controller; the published on-foot replay checks all three.
                var banner = s.Entities.Entities<EraOrSeasonInfoDisplay>().SingleOrDefault();
                if (banner is not null)
                    FailIf(!ReferenceEquals(s.Entities.InteractionSlots.Resolve(4)?.PresentationNode, banner),
                        "The season banner must follow both original room-stream controllers.");
                var app = new ApplicationValidationFixture(root);
                for (int tick = 0; tick < 3; tick++)
                {
                    app.Step(1, Vector2.Zero);
                    native.AdvanceInteractions(s.Entities.FrameCounter);
                    FailIf(s.Save.ReadField("wAnimalCompanion") != native.ReadNativeByte(0xc610) ||
                        s.Save.ReadField("wRickyState") != native.ReadNativeByte(0xc643) ||
                        s.Memory.ReadField("wcc85") != native.ReadNativeByte(0xcc9f) ||
                        s.Memory.ReadWramByte(0xd240) != native.ReadNativeByte(0xd240) ||
                        s.Memory.ReadWramByte(0xd340) != native.ReadNativeByte(0xd340),
                        $"North Horon state0 differs from native at update {tick}, linked={linked}, flute={flute}, asked={asked}, rescued={rescued}.");
                }
                FailIf(s.Entities.InteractionSlots.Resolve(2) is not null ||
                    (s.Entities.InteractionSlots.Resolve(3) is null) != (asked && !rescued),
                    "The one-shot companion selection must retire while the rescue gate waits for its real flags.");
            }
            finally { root.Free(); }
        }
    }
}
