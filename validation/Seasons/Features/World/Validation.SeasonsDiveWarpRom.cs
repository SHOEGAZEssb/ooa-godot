namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDiveWarpRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        var session = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        session.Inventory.GiveTreasure(TreasureId.Flippers, 0);
        // stage still water at the inclusive left edge, then re-enter one pixel north of the trigger.
        CompareSeasonsDive(session, app, batched, 0, 0x6e, 0x0d, new(0x60, 0x68));
        CompareSeasonsDive(session, app, batched, 0, 0x6e, 0x0d, new(0x68, 0x5f), approach: true);
    });

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnderwaterPassagesRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        s.Inventory.GiveTreasure(TreasureId.Flippers, 0);
        CompareSeasonsDive(s, app, batched, 0, 0x4d, 0x09, new(0x58, 0x18));
        CompareSeasonsDive(s, app, batched, 0, 0x3d, 0x08, new(0x68, 0x68));
        CompareSeasonsDive(s, app, batched, 0, 0x1d, 0x0a, new(0x88, 0x18));
        CompareSeasonsDive(s, app, batched, 4, 0xf4, 0x0b, new(0x78, 0x78));
        CompareSeasonsDive(s, app, batched, 4, 0xf5, 0x0c, new(0x78, 0x38));
        CompareSeasonsDive(s, app, batched, 0, 0x4d, 0x09, new(0x58, 0x0f), approach: true);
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
            warp.DestinationPosition, warp.NativeFadeDelay == 4 ? 0x83 : 3
        ];
        for (int i = 0; i < request.Length; i++)
        {
            int expected = rom.ReadNativeByte(warpDestVariables + i);
            FailIf(request[i] != expected,
                $"{context} ${warpDestVariables + i:x4} = ${request[i]:x2}, ROM ${expected:x2}.");
        }
    }

    private static void CompareSeasonsDive(SeasonsGameplaySession s, ApplicationValidationFixture app, bool batched,
        int group, int room, int subId, Vector2 start, bool approach = false)
    {
        string source = $"Seasons ${group}:${room:x2} $1f:${subId:x2}";
        s.LoadRoom(room, 0, group: group);
        s.Link.WarpTo(start);
        s.Link.Face(Vector2I.Down);
        var rom = new BraceletRom(s.Room, start, 2, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom.InitializeWalkingAnimation();
        rom[0xd009] = 0xff; // no entry momentum
        rom[0xcd00] = 1;
        rom[0xcc2d] = (byte)group;
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
        // $4d allocates three $36 NPCs first. In $1d Maku takes the first slot even without Essences.
        int slot = subId switch { 0x09 => 0xd540, 0x0a => 0xd340, _ => 0xd240 };
        FailIf(rom[slot + 1] != 0x1f || rom[slot + 2] != subId ||
            s.Memory.ReadWramByte(slot + 1) != 0x1f || s.Memory.ReadWramByte(slot + 2) != subId,
            $"{source} expected dive slot ${slot:x4} in the port and ROM.");
        int update = 0;
        var sounds = s.Sound.AttachPlayRequestAudit();
        void Step(int count, int keys) => app.Step(count, keys == 0x80 ? Vector2.Down : Vector2.Zero, MenuRomActions(keys),
            batched: batched, afterUpdate: () =>
            {
                rom.UpdateLinkItems(++update, keys, interactions: true);
                string context = $"{source} update {update}, batched={batched}";
                foreach (int offset in new[] { 0, 1, 2, 4, 0x0b, 0x0d, 0x26, 0x27 })
                    FailIf(s.Memory.ReadWramByte(slot + offset) != rom[slot + offset],
                        $"{context}: slot +${offset:x2} = ${s.Memory.ReadWramByte(slot + offset):x2}/${rom[slot + offset]:x2}.");
                if (s.Link.TopDownSwimming && !s.Transitions.IsTransitioning)
                    foreach (int address in new[] { 0xd020, 0xd030, 0xd031 })
                        FailIf(s.Memory.ReadWramByte(address) != rom[address],
                            $"{context}: native swimming animation byte {address:x4} {s.Memory.ReadWramByte(address):x2}/{rom[address]:x2}.");
                if (subId == 0x0a && update == 1)
                    FailIf(rom[0xd240] != 0 || s.Memory.ReadWramByte(0xd240) != 0 || s.Save.HasRoomFlag(0, room, 0x40),
                        $"{context} $22:$03 must retire without claiming the room flag.");
                FailIf(s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]) ||
                    s.Link.TopDownDiving != ((rom[0xcc5d] & 0x80) != 0) ||
                    s.Transitions.IsTransitioning != (rom.ReadNativeByte(0xcc67) == 3),
                    $"{context}: Link {s.Link.Position}/{rom[0xd00d]},{rom[0xd00b]}, swimming ${s.Link.TopDownSwimmingState:x2}/${rom[0xcc5d]:x2}, warp {s.Transitions.IsTransitioning}/${rom.ReadNativeByte(0xcc67):x2}.");
            });
        Step(12, 0);
        Step(1, 2);
        if (approach)
        {
            FailIf(!s.Link.TopDownDiving || s.Transitions.IsTransitioning, $"{source} expected dive outside at {s.Link.Position}.");
            for (int i = 0; i < 16 && !s.Transitions.IsTransitioning; i++) Step(1, 0x80);
        }
        CheckSeasonsInteractionWarp(s, rom, $"{source} dive at {s.Link.Position} update {update}");
        FailIf(sounds.Requests.Contains(SoundId.SndEnterCave) || rom.Sounds.Contains(SoundId.SndEnterCave),
            $"{source} bypasses the cave-entry sound.");
        rom.ApplyRequestedWarp();
        app.Step(32, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            update++;
            rom.AdvancePaletteThread();
            rom.UpdateFadeOutWarp();
            FailIf(s.Rooms.ActiveGroup != rom.ReadNativeByte(0xcc49) || s.RoomId != rom.ReadNativeByte(0xcc4c),
                $"{source} fade update {update} room {s.Rooms.ActiveGroup}:{s.RoomId:x2} vs {rom.ReadNativeByte(0xcc49)}:{rom.ReadNativeByte(0xcc4c):x2}.");
        });
        if (subId != 0x0d)
        {
            FailIf(s.Rooms.ActiveGroup != 7 || !s.Link.World.SideScrolling ||
                s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]),
                $"{source} underwater arrival {s.Rooms.ActiveGroup}:{s.RoomId:x2} {s.Link.Position}, ROM {rom[0xd00d]},{rom[0xd00b]}.");
            StageResidentGraphicsForBoundedReference(s.Entities, rom.ReadNativeByte, rom.SetNativeByte, source);
            rom.ClearSounds();
            s.Sound.ClearPlayRequestAudit();
            app.Step(60, Vector2.Down, batched: batched, afterUpdate: () =>
            {
                rom.AdvancePaletteThread();
                rom.UpdateLinkItems(++update, 0x80, interactions: true);
                rom.AdvanceScreenBoundary();
                rom.CheckTileWarps();
                var nativePosition = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
                FailIf(s.Link.PrecisePosition != nativePosition ||
                    s.Link.SideScrollSwimming && (s.Link.SideScrollAngle != rom[0xd009] || s.Link.SideScrollSpeedRaw != rom[0xd010]) ||
                    s.Transitions.IsTransitioning != (rom.ReadNativeByte(0xc4ab) != 0) ||
                    s.Link.SideScrollSwimmingState != rom[0xcc5d] || s.Link.SideScrollSwimmingState == 2 &&
                    (s.Memory.ReadWramByte(0xd030) != rom[0xd030] || s.Memory.ReadWramByte(0xd031) != rom[0xd031] ||
                     s.Memory.ReadWramByte(0xd020) != rom[0xd020]) || !sounds.Requests.SequenceEqual(rom.Sounds),
                    $"{source} arrival update {update} Link {s.Link.PrecisePosition}/{nativePosition}, " +
                    $"angle {s.Link.SideScrollAngle}/{rom[0xd009]}, speed {s.Link.SideScrollSpeedRaw}/{rom[0xd010]}, " +
                    $"swim {s.Link.SideScrollSwimmingState}/{rom[0xcc5d]}, fade {s.Transitions.IsTransitioning}/{rom.ReadNativeByte(0xc4ab)}, " +
                    $"sounds [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
            });
            FailIf(s.Transitions.IsTransitioning || !s.Link.SideScrollSwimming || s.Link.Position.Y <= 8,
                $"{source} Link must regain swimming control.");
            if (subId == 0x09)
            {
                var fish = s.Entities.Entities<CheepCheepCharacter>();
                FailIf(s.RoomId != 0xe1 || fish.Count != 2 || fish[0].Position.X >= 0xd8 || fish[1].Position.X >= 0x58 ||
                    fish.Any(actor => !actor.Visible || actor.State != 9),
                    $"{source} expected both ENEMY $2c:$00 swimming left in $7:$e1 after the dive.");
                // Reverse course through the same shaft. Only a requested upward exit can surface Link.
                for (int i = 0; i < 120 && !s.Transitions.IsTransitioning; i++)
                {
                    app.Step(1, Vector2.Up);
                    rom.UpdateLinkItems(++update, 0x40, interactions: true);
                    rom.AdvanceScreenBoundary();
                    rom.CheckTileWarps();
                    bool surfacing = rom.ReadNativeByte(0xcc6a) == 0x0a && rom.ReadNativeByte(0xcd00) == 0;
                    FailIf(s.Transitions.IsTransitioning != surfacing ||
                        s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]),
                        $"{source} ascent update {update} Link {s.Link.Position}/{rom[0xd00d]},{rom[0xd00b]}, " +
                        $"surfacing {s.Transitions.IsTransitioning}/{surfacing}.");
                }
                FailIf(!s.Transitions.IsTransitioning, $"{source} expected a return warp.");
                for (int i = 0; i < 120 && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                app.Step(1, Vector2.Zero);
                FailIf(s.Transitions.IsTransitioning || s.Rooms.ActiveGroup != group || s.RoomId != room ||
                    s.Link.TopDownDiving || s.Memory.ReadWramByte(slot + 2) != subId,
                    $"{source} expected a rearmed surface entrance, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} {s.Link.Position}.");
            }
            return;
        }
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
            if (s.Link.IsRoomWarpFalling)
                FailIf(s.Link.NativeDispatchSubstate(Player.WarpingState) != rom[0xd005] ||
                    rom[0xd005] == 1 && s.Link.NativeDispatchSpeedZ(Player.WarpingState) != unchecked((short)rom.Word(0xd014)) ||
                    s.Link.RoomWarpFallCollapsed && s.Link.NativeDispatchCounter1(Player.WarpingState) != rom[0xd006],
                    "Seasons dive: authoritative warp arrival substate, speed or countdown differs.");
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
        FailIf(rom.ReadNativeByte(0xccbd) != 0x34 || rom.ReadNativeByte(0xccbe) != 1 ||
            s.Memory.ReadField("wChestContentsOverride") != rom.ReadNativeByte(0xccbd) ||
            s.Memory.ReadField("wChestContentsOverride", 1) != rom.ReadNativeByte(0xccbe),
            $"$5:12 dive must arm the Gasha Seed chest, got ${s.Memory.ReadField("wChestContentsOverride"):x2}:" +
            $"${s.Memory.ReadField("wChestContentsOverride", 1):x2}, ROM ${rom.ReadNativeByte(0xccbd):x2}:${rom.ReadNativeByte(0xccbe):x2}.");
    }
}
