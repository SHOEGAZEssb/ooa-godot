namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSeasonsDiveWarpRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        var session = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        session.Inventory.GiveTreasure(TreasureId.Flippers, 0);
        // stage still water at the inclusive left edge, then re-enter one pixel north of the trigger.
        CompareSeasonsDive(session, app, batched, new(0x60, 0x68));
        CompareSeasonsDive(session, app, batched, new(0x68, 0x5f));
    });

    private static void CheckSeasonsInteractionWarp(SeasonsGameplaySession s, BraceletRom rom, string context)
    {
        Warp warp = SomariaPrivate<Warp>(s.Transitions, "_pendingWarp");
        FailIf(!s.Transitions.IsTransitioning || warp.DestinationIsIndex || !warp.DirectFadeOut,
            $"{context} expected a direct fade to a room, got {warp}.");
        const int warpDestVariables = 0xcc63;
        int[] request = [
            0x80 | (warp.PreserveDestinationSeason ? 0x40 : 0) | warp.DestinationGroup,
            warp.DestinationRoom, (warp.DestinationParameter << 4) | warp.DestinationTransition,
            warp.DestinationPosition, 3
        ];
        for (int i = 0; i < request.Length; i++)
        {
            int expected = rom.ReadNativeByte(warpDestVariables + i);
            FailIf(request[i] != expected,
                $"{context} ${warpDestVariables + i:x4} = ${request[i]:x2}, ROM ${expected:x2}.");
        }
    }

    private static void CompareSeasonsDive(SeasonsGameplaySession s, ApplicationValidationFixture app, bool batched, Vector2 start)
    {
        s.LoadRoom(0x6e, 0);
        s.Link.WarpTo(start);
        s.Link.Face(Vector2I.Down);
        var rom = new BraceletRom(s.Room, start, 2, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom.InitializeWalkingAnimation();
        rom[0xd009] = 0xff; // no entry momentum
        rom[0xcd00] = 1;
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, 0x6e));
        const int slot = 0xd240;
        int update = 0;
        var sounds = s.Sound.AttachPlayRequestAudit();
        void Step(int count, int keys) => app.Step(count, keys == 0x80 ? Vector2.Down : Vector2.Zero, MenuRomActions(keys),
            batched: batched, afterUpdate: () =>
            {
                rom.UpdateLinkItems(++update, keys, interactions: true);
                string context = $"Seasons $0:6e $1f:$0d update {update}, batched={batched}";
                foreach (int offset in new[] { 0, 1, 2, 4, 0x0b, 0x0d, 0x26, 0x27 })
                    FailIf(s.Memory.ReadWramByte(slot + offset) != rom[slot + offset],
                        $"{context}: slot +${offset:x2} = ${s.Memory.ReadWramByte(slot + offset):x2}/${rom[slot + offset]:x2}.");
                FailIf(s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]) ||
                    s.Link.TopDownDiving != ((rom[0xcc5d] & 0x80) != 0) ||
                    s.Transitions.IsTransitioning != (rom.ReadNativeByte(0xcc67) == 3),
                    $"{context}: Link {s.Link.Position}/{rom[0xd00d]},{rom[0xd00b]}, swimming ${s.Link.TopDownSwimmingState:x2}/${rom[0xcc5d]:x2}, warp {s.Transitions.IsTransitioning}/${rom.ReadNativeByte(0xcc67):x2}.");
            });
        Step(12, 0);
        Step(1, 2);
        if (start.Y == 0x5f)
        {
            FailIf(!s.Link.TopDownDiving || s.Transitions.IsTransitioning, $"Expected dive outside $1f:$0d at {s.Link.Position}.");
            for (int i = 0; i < 16 && !s.Transitions.IsTransitioning; i++) Step(1, 0x80);
        }
        CheckSeasonsInteractionWarp(s, rom, $"Seasons $1f:$0d dive at {s.Link.Position} update {update}");
        FailIf(sounds.Requests.Contains(SoundId.SndEnterCave) || rom.Sounds.Contains(SoundId.SndEnterCave),
            "$1f:$0d bypasses the cave-entry sound.");
        rom.ApplyRequestedWarp();
        app.Step(32, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            update++;
            rom.AdvancePaletteThread();
            rom.UpdateFadeOutWarp();
            FailIf(s.Rooms.ActiveGroup != rom.ReadNativeByte(0xcc49) || s.RoomId != rom.ReadNativeByte(0xcc4c),
                $"Seasons $1f:$0d fade update {update} room {s.Rooms.ActiveGroup}:{s.RoomId:x2} vs {rom.ReadNativeByte(0xcc49)}:{rom.ReadNativeByte(0xcc4c):x2}.");
        });
        FailIf(s.Rooms.ActiveGroup != 5 || s.RoomId != 0x12 || s.Link.Position != new Vector2(0x98, 0x28),
            $"Expected $5:12/$29 after fade, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} {s.Link.Position}.");
        rom.ClearSounds();
        s.Sound.ClearPlayRequestAudit();
        int arrival = 0;
        app.Step(46, Vector2.Left, batched: batched, afterUpdate: () =>
        {
            arrival++;
            rom.AdvancePaletteThread();
            rom.UpdateLinkItems(++update, 0x20, interactions: true);
            FailIf(s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]) ||
                s.Link.RoomWarpFallZ != (sbyte)rom[0xd00f] ||
                s.Link.RoomWarpFallCollapsed != (rom[0xd005] == 2) ||
                s.Link.IsRoomWarpFalling != (rom[0xd004] == 0x0a) ||
                s.Transitions.IsTransitioning != (rom[0xd004] == 0x0a || rom.ReadNativeByte(0xc4ab) != 0) ||
                s.Link.TopDownSwimming != (rom[0xcc5d] != 0) ||
                s.Link.TopDownSwimming && (s.Link.TopDownSwimAngle != rom[0xd009] || s.Link.TopDownDiveCounter != rom[0xd007]) ||
                !sounds.Requests.SequenceEqual(rom.Sounds),
                $"Seasons $5:12 arrival {arrival}: {s.Link.Position}/{rom[0xd00d]},{rom[0xd00b]}, " +
                $"Z {s.Link.RoomWarpFallZ}/{(sbyte)rom[0xd00f]}, swim {s.Link.TopDownSwimmingState}/{rom[0xcc5d]}, angle {s.Link.TopDownSwimAngle}/{rom[0xd009]}, " +
                $"dive counter {s.Link.TopDownDiveCounter}/{rom[0xd007]}, warp {s.Transitions.IsTransitioning}/{rom[0xd004]}, " +
                $"fade {rom.ReadNativeByte(0xc4ab)}, sounds [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
        });
        FailIf(s.Transitions.IsTransitioning || s.Link.Position.X >= 0x98, "Link must regain control at $5:12/$29.");
    }
}
