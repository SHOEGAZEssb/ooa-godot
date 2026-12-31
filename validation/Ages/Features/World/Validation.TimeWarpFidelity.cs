
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTimeWarpLandingFidelity()
    {
        var landing = new TimeWarpLandingDatabase();
        int[] forceRooms = [0x5b, 0x5c, 0x5d, 0x6b, 0x6c, 0x6d, 0x75, 0x76,
            0x7b, 0x7c, 0x7d, 0x85, 0x86, 0x8c];
        for (int room = 0; room < 256; room++)
            FailIf(landing.SentBackByStrangeForce(room) != forceRooms.Contains(room),
                $"CUTSCENE_TIMEWARP strange-force dbrev room ${room:x2} changed.");

        LoadValidationRoom(0, 0x06);
        Vector2 point = _player.Position;
        foreach (byte tile in new byte[] { 0xf3, 0xfe, 0xff, 0xe4, 0xe5, 0xe6, 0xe7, 0xe8, 0xe9, 0xfc })
        {
            _currentRoom.ReplaceMetatile(point, _currentRoom.GetMetatile(point), tile, 0);
            FailIf(landing.CanStandOnTile(_currentRoom, point, false),
                $"checkLinkCanStandOnTile accepted invalid tile ${tile:x2} without Mermaid Suit.");
            if (tile != 0xfc)
                FailIf(landing.CanStandOnTile(_currentRoom, point, true),
                    $"Mermaid Suit incorrectly bypassed timewarp tile ${tile:x2}.");
        }
        FailIf(!landing.CanStandOnTile(_currentRoom, point, true),
            "TREASURE_MERMAID_SUIT $4a did not permit deep-water tile $fc.");
        _currentRoom.ReplaceMetatile(point, 0xfc, 0x3a, 0);
        Vector2 dugPoint = new(0x18, 0x18);
        _currentRoom.ReplaceMetatile(dugPoint, _currentRoom.GetMetatile(dugPoint), 0xd2, 0);

        // the destination tile is changed only after its actual full-room load,
        // before Link's 30-update arrival timer checks it.
        _saveData.ClearTimePortalLocation();
        _saveData.SetRoomFlag(1, 0x06, 0x10, false);
        StageHarpWarpRequest(_transitions, _player, point);
        AdvanceTimeWarpToPhase("TimeWarpArrivalFadeIn");
        _currentRoom.ReplaceMetatile(_player.Position, _currentRoom.GetMetatile(_player.Position), 0xf3, 0);
        AdvanceTimeWarpToPhase("TimeWarpArrivalEffect");
        for (int frame = 0; frame < 15; frame++) UpdateRoomWarpTransition(HarpFrame);
        FailIf(_player.Visible, "Rejected timewarp revealed Link before counter $10 reached zero.");
        UpdateRoomWarpTransition(HarpFrame);
        FailIf(!_player.Visible || _transitions.TimeWarpPhaseName != "TimeWarpRejectedFlicker",
            "Rejected timewarp did not enter substate 5 after $10 updates.");
        for (int frame = 0; frame < 119; frame++) UpdateRoomWarpTransition(HarpFrame);
        FailIf(_transitions.TimeWarpPhaseName != "TimeWarpRejectedFlicker",
            "Rejected timewarp skipped part of its $78-update flicker.");
        UpdateRoomWarpTransition(HarpFrame);
        FailIf(_transitions.TimeWarpPhaseName != "TimeWarpRejectedEffect",
            "Rejected timewarp failed to spawn its second $dd:$01 effect on update $78.");
        for (int frame = 0; frame < 16; frame++) UpdateRoomWarpTransition(HarpFrame);
        FailIf(_player.Visible || _transitions.TimeWarpPhaseName != "TimeWarpRejectedWait",
            "Rejected timewarp did not hide Link after its second $10-update effect.");
        for (int frame = 0; frame < 19; frame++) UpdateRoomWarpTransition(HarpFrame);
        FailIf(_transitions.TimeWarpPhaseName != "TimeWarpRejectedWait",
            "Rejected timewarp shortened its $14-update hidden wait.");
        UpdateRoomWarpTransition(HarpFrame);
        FailIf(_transitions.TimeWarpPhaseName != "TimeWarpReturnFadeOut" ||
            _saveData.HasRoomFlag(1, 0x06, 0x10),
            "Rejected timewarp did not restore unvisited room 1:06 before its direct return fade.");
        FinishTimeWarp();
        FailIf(_activeGroup != 0 || _currentRoom.Id != 0x06 || _saveData.TimePortalGroup != 0xff ||
            _dialogue.IsOpen || _player.InvincibilityFrames != -0x77 ||
            _entities.RuntimeState.ReadWramByte(AgesWramAddress.wLinkTimeWarpTile) != 0 || _entities.RuntimeState.ReadWramByte(AgesWramAddress.wcde0) != 0,
            "Obstructed timewarp did not return silently, suppress a new portal, clear warp state, and publish $89 after the completion visit.");
        FailIf(_currentRoom.GetMetatile(dugPoint) != 0xd2,
            "Failed timewarp discarded the source room's unsaved dug tile $d2 instead of restoring bank-2 layout.");

        // the room restriction applies to both eras and shows TX_5112 only
        // after the return arrival, unlike ordinary terrain rejection.
        LoadValidationRoom(0, 0x5b);
        int randomBeforeRestrictedWarp = _entities.RandomCalls;
        _sound.ClearPlayRequestAudit();
        StageHarpWarpRequest(_transitions, _player, _player.Position);
        AdvanceTimeWarpToPhase("TimeWarpArrivalEffect");
        FailIf(_entities.RandomCalls != randomBeforeRestrictedWarp ||
            _entities.Entities<NpcCharacter>().Count != 0 ||
            _sound.PlayRequestsFor(SoundId.SndWarpStart) != 1,
            "Strange-force initializeRoom must skip object parsing/RNG and create only $7c distortion with SND_WARP_START.");
        FailIf(_entities.RuntimeState.ReadWramByte(AgesWramAddress.wSentBackByStrangeForce) != 1,
            "Room $5b did not publish wSentBackByStrangeForce=$01 before arrival.");
        AdvanceTimeWarpToPhase("TimeWarpReturnFadeOut");
        FailIf(_entities.RuntimeState.ReadWramByte(AgesWramAddress.wSentBackByStrangeForce) != 2,
            "Strange-force return did not increment $01 to $02.");
        AdvanceTimeWarpToPhase("TimeWarpArrivalFadeIn");
        _currentRoom.ReplaceMetatile(_player.Position, _currentRoom.GetMetatile(_player.Position), 0x3a, 0);
        FinishTimeWarp();
        FailIf(_activeGroup != 0 || _currentRoom.Id != 0x5b || !_dialogue.IsOpen ||
            _entities.RuntimeState.ReadWramByte(AgesWramAddress.wSentBackByStrangeForce) != 0,
            "Strange-force return did not finish in room 0:5b with TX_5112 and cleared state.");
        _dialogue.Close();

        _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x40); // getGameProgress_1=$03 after d7
        LoadValidationRoom(0, 0x45);
        NpcCharacter boy = _entities.Entities<NpcCharacter>().Single(npc => npc.Record.Id == 0x3f);
        Vector2 npcPoint = boy.Position;
        int npcPacked = _currentRoom.GetPackedPosition(npcPoint);
        FailIf(!_entities.TimeWarpPositionOccupied(landing, npcPacked),
            "Room 0:45's $3f:$01 did not reserve its original short-position tile.");
        _saveData.SetRoomFlag(0, 0x45, 0x10);
        LoadValidationRoom(1, 0x45);
        _player.WarpTo(npcPoint, recordSafe: false);
        _currentRoom.ReplaceMetatile(npcPoint, _currentRoom.GetMetatile(npcPoint), 0x3a, 0);
        StageHarpWarpRequest(_transitions, _player, npcPoint);
        AdvanceTimeWarpToPhase("TimeWarpRejectedFlicker");
        FailIf(_player.Position != npcPoint,
            "wLinkCanPassNpcs did not prevent the occupied arrival tile from pushing Link.");
        FinishTimeWarp();
        FailIf(_activeGroup != 1 || !_saveData.HasRoomFlag(0, 0x45, 0x10),
            "NPC obstruction failed to return to 1:45 or cleared the already visited 0:45 flag.");
        foreach (bool directHarp in new[] { false, true })
        {
            LoadValidationRoom(0, 0x74);
            OctorokCharacter octorok = _entities.Entities<OctorokCharacter>().First();
            Vector2 enemyStart = new(80, 64);
            octorok.Position = enemyStart;
            for (int y = 48; y <= 80; y += 16)
            for (int x = 64; x <= 96; x += 16)
            {
                Vector2 tilePoint = new(x, y);
                _currentRoom.ReplaceMetatile(tilePoint, _currentRoom.GetMetatile(tilePoint), 0x3a, 0);
            }
            if (directHarp)
                StageHarpWarpRequest(_transitions, _player, _player.Position);
            else
                _transitions.ApplyTimePortalWarp(_player, _player.Position);
            for (int frame = 0; frame < 11; frame++) UpdateRoomWarpTransition(HarpFrame);
            FailIf(octorok.Position != enemyStart,
                "Timewarp updated an enemy during the initial fast palette fade.");
            UpdateRoomWarpTransition(HarpFrame);
            // The executed US ITEM_HARP instruction writes $6d (not $5b);
            // both source masks keep initialized enemies frozen even after
            // the palette fade, as verified by HarpEffectsRom's raw bytes.
            FailIf(octorok.Position != enemyStart ||
                _runtimeState.ReadField("wDisabledObjects") != (directHarp ? 0x6d : 0x81),
                "Timewarp must retain its source object mask and keep enemies frozen after the fade.");
            FinishTimeWarp();
        }
        GD.Print("Validated timewarp invalid tiles, Mermaid Suit, all 14 strange-force rooms, rejection counters, return fade, visit restoration, portal suppression, source update masks, and $89 post-visit invincibility.");
    }

    [Godot.IgnoreMember]
    private void ValidateTimePortalContactFidelity()
    {
        LoadValidationRoom(0, 0x13);
        var database = new TimePortalDatabase();
        PortalRecord record = database.GetRoomPortals(0, 0x13)[0] with { SubId = 0xc0 };
        Vector2 center = new(record.X, record.Y);
        _currentRoom.ReplaceMetatile(center, _currentRoom.GetMetatile(center), 0xd7, 0);
        for (int y = -9; y <= 9; y++)
        for (int x = -9; x <= 9; x++)
        {
            var portal = new TimePortal();
            portal.InitializePlaced(record, _currentRoom, _saveData, () => 0, _ => { });
            portal.UpdateFrame(0); // state zero performs the original tile/graphics gate.
            portal.UpdateFrame(1);
            bool expected = x >= -8 && x < 8 && y >= -8 && y < 8;
            bool contact = portal.CheckLinkContact(center + new Vector2(x, y), new Vector2(6, 6));
            FailIf(contact != expected, $"$e1 collision at ({x},{y}) must use unsigned summed-radius window [-8,7].");
            portal.Free();
        }
        FailIf(!_saveData.HasRoomFlag(0, 0x13, 0x02),
            "$e1 sub-ID bit 6 did not set room flag $02 on contact.");

        var temporary = new TimePortal();
        _saveData.SetTimePortalLocation(0, 0x13, 0x42);
        temporary.InitializeTemporary(database.TemporaryVisual, _currentRoom, center, _saveData);
        _player.WarpTo(center);
        temporary.UpdateFrame(2, _player);
        FailIf(temporary.CheckLinkContact(center, _player.NativeLinkCollisionRadii) || temporary.CurrentPalette != 1,
            "$de state 0 accepted arrival contact or advanced its palette before initialization finished.");
        temporary.UpdateFrame(4, _player);
        FailIf(temporary.CheckLinkContact(center, _player.NativeLinkCollisionRadii) || temporary.CurrentPalette != 2,
            "$de state 1 must cycle its palette while waiting for Link to leave.");
        _player.WarpTo(center + new Vector2(-9, 0));
        temporary.UpdateFrame(5, _player);
        FailIf(temporary.CheckLinkContact(_player.Position, _player.NativeLinkCollisionRadii),
            "$de negative collision edge -9 must remain inside the summed-radius window.");
        _player.WarpTo(center + new Vector2(9, 0));
        temporary.UpdateFrame(6, _player);
        _saveData.SetTimePortalLocation(0, 0x13, 0x47);
        temporary.UpdateFrame(7, _player);
        FailIf(!temporary.Expired || temporary.Visible,
            "$de state 2 did not delete a stale portal after wPortalPos changed from $42 to $47.");
        temporary.Free();
        LoadValidationRoom(0, 0x13);
        FailIf(_entities.InteractionSlots.At(2)?.PresentationNode is not TimePortal { Temporary: true } ||
            !_entities.InteractionSlots.OccupiedSlots().Any(slot => slot.Index > 2 && slot.Entity.PresentationNode is TimePortal { Temporary: false }),
            "initializeRoom must restore saved INTERAC $de before placing room $0:$13's permanent portal.");
        GD.Print("Validated $e1/$de asymmetric collision boundaries, bit-6 entry flag, return-portal initialization, leave gate, palette cadence, and stale-position deletion.");
    }

    [Godot.IgnoreMember]
    private void ValidateTemporaryTimePortalWatchdogRom()
    {
        LoadValidationRoom(0, 0x13);
        const byte packed = 0x47;
        _saveData.SetTimePortalLocation(0, 0x13, packed);
        LoadValidationRoom(0, 0x13);
        FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wcddd) != 1 ||
            _entities.InteractionSlots.At(2)?.PresentationNode is not TimePortal { Temporary: true, Visible: false },
            "Saved portal room entry must reserve its state-zero slot and arm the source watchdog.");
        _entities.Clear();
        _player.WarpTo(new Vector2(40, 72));
        _runtimeState.SetField("wMenuDisabled", 0);
        _runtimeState.SetWramByte(AgesWramAddress.wcddd, 2);
        var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
            (int)_player.Position.X, (int)_player.Position.Y);
        const int first = 0xd240, second = 0xd340;
        int menuAddress = _runtimeState.FieldAddress("wMenuDisabled");
        rom[menuAddress] = 0;
        rom[AgesWramAddress.wcddd] = 2;
        rom[AgesWramAddress.wPortalPos] = packed;
        for (int i = first; i <= 0xdf40; i += 0x100) rom[i] = 0;
        var native = SomariaPrivate<FrontendRom>(rom, "_rom");

        void Watchdog()
        {
            _entities.AdvanceTemporaryTimePortalWatchdog();
            native.Call(0x7a3a, 2);
            FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wcddd) != rom[AgesWramAddress.wcddd],
                "Temporary portal watchdog must preserve the native decrement/retry counter.");
            foreach (int slot in new[] { 2, 3 })
            {
                int address = 0xd040 + slot * 0x100;
                var portal = _entities.InteractionSlots.At(slot)?.PresentationNode as TimePortal;
                FailIf((portal is not null) != (rom[address] != 0) || portal is not null &&
                    (!portal.Temporary || portal.Position != new Vector2(rom[address + 0x0d], rom[address + 0x0b])),
                    "Temporary portal watchdog must allocate the same first free state-zero slot and position as the ROM.");
                if (portal is not null)
                {
                    var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
                    foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4),
                        ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a) })
                        FailIf(captured.fields[field] is not int value || value != rom[address + offset],
                            $"Temporary portal TAS {field} differs from ROM.");
                    FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != rom.Word(address + 12) ||
                        Convert.ToInt32(captured.fields["y_fixed"]) != rom.Word(address + 10) ||
                        Convert.ToInt32(captured.fields["z_fixed"]) != unchecked((short)rom.Word(address + 14)) ||
                        captured.fields["visible"] is not bool visible || visible != ((rom[address + 0x1a] & 0x80) != 0),
                        "Temporary portal TAS position/visibility differs from ROM.");
                    if (portal.NativeState != 0)
                    {
                        FailIf(captured.fields["var03"] is not int packedValue || packedValue != rom[address + 3],
                            "Temporary portal TAS captured tile differs from ROM.");
                        foreach (var (field, offset) in new (string, int)[] { ("collision_radius_y", 0x26), ("collision_radius_x", 0x27) })
                            FailIf(captured.fields[field] is not int value || value != rom[address + offset],
                                $"Temporary portal TAS {field} differs from ROM.");
                    }
                    else
                        FailIf(portal.NativeCollisionRadius.HasValue, "Pending temporary portal published its radii before the native visit.");
                }
            }
        }

        Watchdog(); // 2 -> 1, no birth.
        Watchdog(); // 1, first state-zero birth.
        Watchdog(); // 1 again, later duplicate birth before a portal visit.
        FailIf(rom[first] == 0 || rom[second] == 0 ||
            _entities.InteractionSlots.At(2)?.PresentationNode is not TimePortal { Visible: false } ||
            _entities.InteractionSlots.At(3)?.PresentationNode is not TimePortal { Visible: false },
            "Watchdog births must remain hidden before their native visits.");

        void Visit(int address)
        {
            rom[0xffae] = 0x40; rom[0xffaf] = (byte)(address >> 8);
            byte[] caller = [0x16, (byte)(address >> 8), 0xcd, 0x68, 0x7b, 0xc9];
            for (int i = 0; i < caller.Length; i++) rom[0xc100 + i] = caller[i];
            native.Call(0xc100, 0x10);
        }

        using (var pass = _entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player))
            while (pass.MoveNext()) { }
        Visit(first); Visit(second);
        FailIf(rom[first] == 0 || rom[second] != 0 ||
            _entities.InteractionSlots.At(2)?.PresentationNode is not TimePortal { Temporary: true, NativeInitializationPending: false } ||
            _entities.InteractionSlots.At(3) is not null ||
            _runtimeState.ReadWramByte(first) != rom[first] ||
            _runtimeState.ReadWramByte(second) != rom[second] ||
            _runtimeState.ReadWramByte(AgesWramAddress.wcddd) != rom[AgesWramAddress.wcddd] || rom[AgesWramAddress.wcddd] != 2,
            "The live portal visit must refresh the watchdog and delete a duplicate only in a later slot.");
        Watchdog();

        // Execute the actual state-two visits in both engines, including a
        // full palette cycle and animation frame boundary. The native
        // OAM backup is unchanged by the live palette rotation.
        for (int frame = 0; frame < 16; frame++)
        {
            rom[0xcc00] = (byte)frame; // wFrameCounter
            _entities.UpdateNativeInteractionPass(_player, frame, lcdDisabled: true);
            Visit(first);
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][2];
            foreach (var (field, offset) in new (string, int)[] { ("oam_flags_backup", 0x1b), ("oam_flags", 0x1c), ("oam_tile_base", 0x1d),
                        ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a) })
                FailIf(captured.fields[field] is not int value || value != rom[first + offset],
                    $"Temporary portal frame {frame}: {field} differs from native.");
            FailIf(captured.fields["animation_pointer"] is not int cursor || cursor != rom.Word(first + 0x22),
                $"Temporary portal frame {frame}: animation cursor differs from native.");
        }

        // The menu gate clears only the high visibility bit; reopening the
        // menu resumes the live portal without changing its low flags.
        foreach (byte menu in new byte[] { 1, 0 })
        {
            _runtimeState.SetField("wMenuDisabled", menu);
            rom[menuAddress] = menu;
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            Visit(first);
            var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][2].fields;
            FailIf(fields["visible_flags"] is not int flags || flags != rom[first + 0x1a],
                $"Temporary portal menu={menu}: actual visible byte differs from native.");
        }

        // A stale state-two portal deletes its physical page on its own
        // visit. A subsequent producer can reuse that lower page before
        // the general end-of-pass presenter cleanup runs.
        const byte replacementPacked = 0x48;
        _saveData.SetTimePortalLocation(0, 0x13, replacementPacked);
        rom[AgesWramAddress.wPortalPos] = replacementPacked;
        var expired = (TimePortalRoomEntity)_entities.InteractionSlots.At(2)!;
        expired.UpdateFrame(new RoomEntityFrame(_player, _entities.FrameCounter, false, null), []);
        Visit(first);
        FailIf(!expired.Finished || rom[first] != 0 || _runtimeState.ReadWramByte(first) != 0,
            "A stale portal must clear its physical allocation before a later producer runs.");
        _runtimeState.SetWramByte(AgesWramAddress.wcddd, 1);
        rom[AgesWramAddress.wcddd] = 1;
        Watchdog();
        FailIf(ReferenceEquals(_entities.InteractionSlots.At(2), expired) || rom[first] == 0 ||
            _runtimeState.ReadWramByte(first) != rom[first],
            "The replacement portal must reuse the released earlier page.");
        using (var pass = _entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player))
            while (pass.MoveNext()) { }
        Visit(first);
        FailIf(_entities.InteractionSlots.At(2)?.PresentationNode is not TimePortal replacement ||
            replacement.NativeState != rom[first + 4] || _runtimeState.ReadWramByte(first) != rom[first],
            "Retirement of the expired portal must never erase the replacement's live page.");

        // Restore the original saved arrival used by the independent scroll check.
        _saveData.SetTimePortalLocation(0, 0x13, packed);
        rom[AgesWramAddress.wPortalPos] = packed;

        // A saved portal allocated by room entry receives its state-zero
        // visit on the first restricted incoming scroll pass, not one update
        // after the initial scroll presentation.
        _entities.Clear();
        for (int offset = 0; offset < 0x40; offset++) rom[first + offset] = 0;
        rom[AgesWramAddress.wcddd] = 1;
        native.Call(0x7a3a, 2);
        _entities.BeginScreenTransition(0, _currentRoom, Vector2.Right * _currentRoom.Width, _player);
        _runtimeState.SetField("wMenuDisabled", 0);
        _runtimeState.SetField("wScrollMode", 8);
        rom[0xcd00] = 8;
        _entities.DispatchScrollingObjects(_player);
        Visit(first);
        var incoming = _entities.Entities<TimePortal>().Single(portal => portal.Temporary);
        FailIf(incoming.NativeState != rom[first + 4] || incoming.NativeShortPosition != rom[first + 3] ||
            _runtimeState.ReadWramByte(first) != rom[first] ||
            incoming.Visible != ((rom[first + 0x1a] & 0x80) != 0) ||
            incoming.NativeVisibleFlags != rom[first + 0x1a] || incoming.NativeState != 2,
            "The first restricted incoming portal visit must match the native state, position latch and visibility.");

        _saveData.ClearTimePortalLocation();
        LoadValidationRoom(0, 0x13);
        FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wcddd) != 0,
            "Room entry without a saved portal must clear the original watchdog.");
        // The placed $e1:$01 updates the subtype while the tile is hidden,
        // but sets enabled bit 7 only once the portal tile is revealed.
        // Compare the physical slot throughout both states.
        _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved, false);
        LoadValidationRoom(0, 0x39);
        var placed = _entities.Entities<TimePortal>().Single();
        int placedIndex = _entities.InteractionSlot(placed);
        int page = 0xd040 + placedIndex * 256;
        _player.WarpTo(new(80, 80));
        var placedRom = new BraceletRom(_currentRoom, _player.PrecisePosition, 0, 0xff);
        placedRom.LoadSave(_saveData);
        _entities.ObjectGraphics.ClearResidentHeaders();
        int residentHeaders = _runtimeState.FieldAddress("wLoadedObjectGfx");
        _runtimeState.SetWramByte(residentHeaders - 2, 0);
        placedRom.SetNativeByte(residentHeaders - 2, 0);
        for (int i = 0; i < 16; i++) placedRom.SetNativeByte(residentHeaders + i, 0);
        placedRom[0xcc2d] = 0; placedRom[0xcc30] = 0x39; placedRom[0xcd00] = 1;
        placedRom[page] = 1; placedRom[page + 1] = 0xe1; placedRom[page + 2] = 1;
        placedRom.Word(page + 10, (int)placed.Position.Y * 256);
        placedRom.Word(page + 12, (int)placed.Position.X * 256);
        void ComparePlaced()
        {
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][placedIndex];
            foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4),
                        ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a) })
                FailIf(captured.fields[field] is not int value || value != placedRom[page + offset],
                    $"Placed portal TAS {field} differs from ROM.");
            if (placed.NativeState != 0)
            {
                foreach (var (field, offset) in new (string, int)[] { ("collision_radius_y", 0x26), ("collision_radius_x", 0x27),
                             ("oam_flags_backup", 0x1b), ("oam_flags", 0x1c) })
                    FailIf(captured.fields[field] is not int value || value != placedRom[page + offset],
                        $"Placed portal TAS {field} differs from ROM.");
                FailIf(captured.fields["sprite_tile_offset"] is not int tileOffset || tileOffset != (placedRom[page + 0x1d] & 31),
                    "Placed portal source-relative tile selection differs from ROM.");
                FailIf(captured.fields["animation_pointer"] is not int cursor || cursor != placedRom.Word(page + 0x22),
                    "Placed portal TAS native animation cursor differs from ROM.");
            }
            else
                FailIf(placed.NativeCollisionRadius.HasValue || placed.NativeOamFlags.HasValue ||
                    placed.NativeAnimationPointer.HasValue, "Hidden placed portal published graphics or radii before native tile admission.");
            FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != placedRom.Word(page + 12) ||
                Convert.ToInt32(captured.fields["y_fixed"]) != placedRom.Word(page + 10) ||
                captured.fields["visible"] is not bool visible || visible != ((placedRom[page + 0x1a] & 0x80) != 0),
                "Placed portal TAS position/visibility differs from ROM.");
        }
        ComparePlaced();
        void VisitPlaced()
        {
            placedRom.AdvanceInteractions(_entities.FrameCounter);
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            ComparePlaced();
        }
        VisitPlaced();
        FailIf(placed.NativeSubId != 0x81 || placed.NativeState != 0,
            "The $e1:$01 source must publish bit 7 before the tile is revealed.");
        _currentRoom.ReplaceMetatile(placed.Position, _currentRoom.GetMetatile(placed.Position), 0xd7, 0);
        placedRom.CopyRoom(_currentRoom);
        VisitPlaced();
        FailIf(placed.NativeState != 3, "The revealed active portal must reach source state three.");
        // Once active, prove the first countdown and subsequent frame changes
        // through the original handler, not just the state-zero selection.
        for (int visit = 0; visit < 12; visit++) VisitPlaced();
        GD.Print("Validated native temporary portal allocation, liveness counter and earlier-slot duplicate rejection.");
    }

    private void AdvanceTimeWarpToPhase(string phase)
    {
        for (int frame = 0; frame < 1000 && _transitions.TimeWarpPhaseName != phase && IsTransitioning; frame++)
            UpdateRoomWarpTransition(HarpFrame);
        FailIf(_transitions.TimeWarpPhaseName != phase,
            $"Timewarp expected {phase}, reached {_transitions.TimeWarpPhaseName} in {_activeGroup:x1}:{_currentRoom.Id:x2}.");
    }
}
