namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSubrosiaMenuAdmissionRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.DebugTravel(0, 0xb0);
                s.Link.WarpTo(PackedPosition(0x37));
                app.Step(8, Vector2.Zero, batched: batched);
                for (int tick = 0; tick < 90 && !s.Transitions.SubrosiaWarpActive; tick++)
                    app.Step(1, Vector2.Left, batched: batched);
                FailIf(!s.Transitions.SubrosiaWarpActive, "Native swamp portal failed to start.");
                bool Ready() => s.Transitions.SubrosiaWarpActive &&
                    s.Memory.ReadWramByte(0xc2ef) == 0 && s.Memory.ReadWramByte(0xd005) == 7 &&
                    s.Memory.ReadWramByte(0xd008) == ObjectDirection.Down &&
                    s.Memory.ReadField("wMenuDisabled") == 0 && (s.DisabledObjects & 0x81) == 0;
                for (int tick = 0; tick < 400 && !Ready(); tick++)
                    app.Step(1, Vector2.Left, batched: batched);
                FailIf(!Ready() || s.Rooms.ActiveGroup != 1 || s.RoomId != 0x57,
                    "Expected the original main-thread release before the final Link warp visit.");

                // The original b2_updateMenus has no Link state-$0a gate.
                // This fresh Start edge arrives before the Link update.
                var native = new MenuRom(s.Save, s.Room);
                foreach (string field in new[] { "wScrollMode", "wMenuDisabled", "wDisableLinkCollisionsAndMenu" })
                    native[s.Memory.FieldAddress(field)] = s.Memory.ReadField(field);
                native[0xd004] = s.Memory.ReadWramByte(0xd004);
                native[0xd005] = s.Memory.ReadWramByte(0xd005);
                native[0xd008] = s.Memory.ReadWramByte(0xd008);
                var position = s.Link.PrecisePosition;
                var rng = s.Random.CaptureState();
                int portalTimer = s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().Single().Npc.CurrentAnimationCounter;
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                native.Update(8, 0x28, s.FrameCounter + 1);
                app.Step(1, Vector2.Left, held: ["inventory"], pressed: ["inventory"], batched: batched);
                FailIf(native[0xcbcb] != 1 || !s.Menus!.Lifecycle.IsActive || !s.Menus.Inventory.IsActive, "The original fresh Start edge must open inventory before Link regains control.");
                FailIf(!Ready() || s.Link.PrecisePosition != position ||
                    s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().Single().Npc.CurrentAnimationCounter != portalTimer,
                    "Opening the menu must prevent the same-update Link and portal animation visits.");
                var result = s.Random.CaptureState();
                FailIf(result.Rng1 != native[0xff94] || result.Rng2 != native[0xff95],
                    "Opening the inventory must not consume the suspended gameplay RNG.");
            }
            finally { root.Free(); }
        }
    }
}
