
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGoronPunchArrivalRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(5, 0xc3);
        _player.WarpTo(new(152, 144));
        var native = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff);
        native.LoadSave(_saveData);
        native[0xcc2d]=5; native[0xcc30]=0xc3; native[0xcd00]=1;
        var seed = _random.CaptureState();
        native[0xff94]=seed.Rng1; native[0xff95]=seed.Rng2;
        native.ParseObjectAddress(0x7437); // group5Mapc3ObjectData in clean US bank $12.
        int births=0;
        // The original admitted standing-arrival interaction pass continues
        // the Gorons' script and animation clocks even during the white fade.
        for (int visit=0; visit<35; visit++)
        {
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled:true);
            native.AdvanceInteractions(_entities.FrameCounter);
            foreach (int slot in new[]{2,3})
            {
                int address=0xd040+slot*256;
                var actor=(GoronCaveRoomEntity)_entities.InteractionSlots.Resolve(slot)!;
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
                foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("var03",3) })
                    FailIf(captured.fields[field] is not int value || value != native[address+offset],
                        $"Goron punch slot {slot:x} {field} differs at visit {visit}.");
                FailIf(!captured.fields.TryGetValue("visible", out var visible) ||
                    Convert.ToBoolean(visible) != ((native[address+0x1a]&0x80)!=0) ||
                    !captured.fields.TryGetValue("visible_flags", out var flags) ||
                    Convert.ToInt32(flags) != native[address+0x1a] ||
                    ((native[address+0x1a]&0x80)!=0 &&
                    (!captured.fields.TryGetValue("oam_flags", out var palette) ||
                    Convert.ToInt32(palette) != native[address+0x1c])),
                    $"Goron punch slot {slot:x} actual visibility/palette differs on visit {visit}.");
                FailIf(actor.Npc.CurrentAnimationCounter!=native[address+0x20] ||
                    actor.Npc.CurrentAnimationParameter!=native[address+0x21],
                    $"Goron punch slot {slot:x} animation differs at visit {visit}: clone {actor.Npc.CurrentAnimationCounter}/{actor.Npc.CurrentAnimationParameter}, ROM {native[address+0x20]}/{native[address+0x21]}.");
            }
            for(int slot=2;slot<16;slot++)
            {
                int address=0xd040+slot*256;
                var owner=_entities.InteractionSlots.Resolve(slot);
                FailIf((owner is not null)!=(native[address]!=0),$"Goron punch visit {visit}, slot {slot:x} allocation differs.");
                if(owner is FallingRockRoomEntity rock)
                {
                    births++;
                    FailIf(native[address+1]!=0x92 || rock.SubId!=native[address+2] || rock.Var03!=native[address+3] ||
                        rock.State!=native[address+4] || rock.Angle!=native[address+9] || rock.Speed!=native[address+16] ||
                        rock.PrecisePosition!=new Vector2(native.Word(address+12),native.Word(address+10))/256 ||
                        rock.ZFixed!=unchecked((short)native.Word(address+14)),
                        $"Goron punch debris visit {visit} slot {slot:x} native state/motion differs.");
                }
            }
            var actual=_random.CaptureState();
            FailIf(actual.Rng1!=native[0xff94]||actual.Rng2!=native[0xff95],$"Goron punch visit {visit} original RNG differs.");
        }
        FailIf(births<8,"Both original Goron punches must spawn their four shared falling-rock objects.");
    }

    [Godot.IgnoreMember]
    private void ValidateGoronArrivalGraphicsRom()
    {
        LoadValidationRoom(2, 0xfd);
        StepGameplayUpdates(4, Vector2.Zero);
        _saveData.SetRoomFlag(2, 0xfd, 0x80);
        // The original reference has Goron header $2a already resident.
        // Preserve the warm base across the warp; the two waits belong to
        // refreshObjectGfx_body's base and extra-header redraw, not a cold load.
        byte header = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.Goron, 0x0c);
        _entities.ObjectGraphics.Require(header);
        FailIf(!WarpDatabase.For(AgesGameContent.AssetRoot).TryGetTileWarpSource(2, 0xfd, 0x48, out var warp),
            "Goron guard source room lost its native cave warp.");
        _player.WarpTo(new(132, 76));
        _transitions.ApplyWarp(_player, warp);
        for (int i = 0; i < 80 && _rooms.ActiveGroup != 5; i++)
            Application.StepHostUpdates(1, Vector2.Zero);
        FailIf(_rooms.ActiveGroup != 5 || _rooms.CurrentRoom.Id != 0xdd,
            "Goron cave native warp must reach room $5:dd.");
        var memory = _entities.RuntimeState;
        // The native capture publishes offset $1f on loading, then $1c
        // after the first complete object pass: refreshObjectGfx_body's
        // unconditional base wait and each appended header's redraw wait.
        FailIf(_transitions.NativeArrivalPaletteOffset != 31,
            "Goron cave fade must start from the native visible offset $1f.");
        Application.StepHostUpdates(1, Vector2.Zero);
        int waits = 0;
        byte playtime = _saveData.ReadField("wPlaytimeCounter");
        while (_gameplaySession!.ObjectPassSuspended && waits < 8)
        {
            waits++;
            Application.StepHostUpdates(1, Vector2.Zero);
            FailIf(_saveData.ReadField("wPlaytimeCounter") != playtime,
                "A native graphics transfer resampled the logical update clock.");
        }
        FailIf(waits != 2 || _transitions.NativeArrivalPaletteOffset != 28,
            $"Goron cave first pass must contain two native VBlank waits, then offset $1c; got {waits}/{_transitions.NativeArrivalPaletteOffset}.");
        FailIf(memory.ReadField("wInteractionIDToLoadExtraGfx") != 0 ||
            memory.ReadField("wLoadedTreeGfxIndex") != 0,
            "The original extra graphics request must be consumed by the arrival refresh.");
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateGoronDancerSlotRom()
    {
        ReinitializeGameplayForValidation();
        LoadValidationRoom(2, 0xed);
        _player.WarpTo(new Vector2(0x58, 0x78));
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
            0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
        native[0xcc05] = 1;
        native.InitializeRoomInteractions();
        native[0xcd00] = 1;
        // A retired clone owner left bit7 in physical page D7. The actual
        // native allocator starts at enabled=1, not a stale update flag.
        FailIf(_entities.InteractionSlots.At(7) is not null,
            "The stale-slot fixture requires an unallocated support dancer page.");
        _runtimeState.SetWramByte(0xd740, 0x81);

        void Visit()
        {
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native.AdvanceInteractions(_entities.FrameCounter);
        }

        for (int visit = 0; visit < 4; visit++)
        {
            Visit();
            var actor = _entities.EntityAdapters<GoronCaveRoomEntity>().Single(entity =>
                entity.Npc.Record is { Id: AgesInteractionId.Goron, SubId: 0 });
            int slot = _entities.InteractionSlot(actor.Npc), address = 0xd040 + slot * 256;
            if (native[address + 4] == 1)
            {
                var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slot].fields;
                FailIf(!fields.TryGetValue("var31",out var latch) || Convert.ToInt32(latch)!=native[address+0x31],
                    $"Graceful Goron first actual source state1 button latch visit {visit}: {latch}/{native[address+0x31]:x2}.");
            }
        }
        var dancers = _entities.EntityAdapters<GoronCaveRoomEntity>().Where(entity =>
            entity.Npc.Record is { Id: AgesInteractionId.Goron, SubId: 1 }).ToArray();
        FailIf(dancers.Length != 7, "The original dance hall allocates seven supporting Gorons.");
        void AssertSlots(bool dancing)
        {
            var slots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
            foreach (var dancer in dancers)
            {
                int slot = _entities.InteractionSlot(dancer.Npc), address = 0xd040 + slot * 256;
                var fields = slots[slot].fields;
                FailIf(native[address + 1] != 0x66 || native[address + 2] != 1 ||
                    native[address + 4] != (dancing ? 2 : 1),
                    $"Support dancer slot {slot}: original physical dispatch differs.");
                foreach (var (field, expected) in new (string, int)[]
                {
                    ("enabled", native[address]),
                    ("collision_radius_y", native[address + 0x26]), ("collision_radius_x", native[address + 0x27]),
                    ("x_fixed", native.Word(address + 12)), ("y_fixed", native.Word(address + 10)),
                    ("z_fixed", unchecked((short)native.Word(address + 14))),
                    ("anim_counter", native[address + 0x20]), ("anim_parameter", native[address + 0x21]),
                    ("oam_flags_backup", native[address + 0x1b]), ("oam_flags", native[address + 0x1c]),
                    ("animation_pointer", native.Word(address + 0x22)),
                    ("angle", native[address + 0x09]), ("invincibility_counter", native[address + 0x2b]),
                    ("var31", native[address + 0x31]),
                    ("related_obj2", native.Word(address + 0x18))
                })
                    FailIf(!fields.TryGetValue(field, out object? observed) || observed is null ||
                        Convert.ToInt32(observed) != expected,
                        $"Support dancer slot {slot}: {field} {fields[field]}/{expected}, dancing={dancing}.");
                if (!dancing)
                    FailIf(!fields.TryGetValue("var37", out var facingBase) || Convert.ToInt32(facingBase) != native[address + 0x37],
                        $"Support dancer slot {slot}: actual imported directional animation base differs.");
            }
        }
        AssertSlots(false);
        // wScrollMode=$08 admits only state zero or enabled bit7. The
        // actual restricted dispatch must freeze every initialized dancer,
        // including the reused D7 page, over multiple visits.
        native[0xcd00] = 8;
        for (int visit = 0; visit < 3; visit++)
        {
            _entities.DispatchScrollingObjects(_player);
            native.AdvanceInteractions(_entities.FrameCounter);
            AssertSlots(false);
        }
        native[0xcd00] = 1;
        // Enter the real state2 branch with a deliberately nonzero fractional
        // Link height. Both physical dispatchers independently copy it.
        _runtimeState.SetWramByte(0xcfd4, 1); native[0xcfd4] = 1;
        _runtimeState.SetWramByte(0xcfd2, 6); native[0xcfd2] = 6;
        _player.SetCutsceneDrawZFixed(-0x345); native.Word(0xd00e, -0x345);
        Visit();
        AssertSlots(true);
        _player.SetCutsceneDrawZFixed(-0x189); native.Word(0xd00e, -0x189);
        Visit();
        AssertSlots(true);
        _runtimeState.SetWramByte(0xcfd4, 0); native[0xcfd4] = 0;
        Visit();
        AssertSlots(false); // @gotoState1 retains the last copied Z.

        // Stage the same instructor state immediately after the source
        // script handoff. Execute the actual subsequent original state2
        // dispatch, including one real jump pattern selected from the
        // imported native rounds, not precomputed countdowns or height.
        var instructor = _entities.EntityAdapters<GoronCaveRoomEntity>().Single(entity =>
            entity.Npc.Record is { Id: AgesInteractionId.Goron, SubId: 0 });
        var host = instructor.Host!;
        var dance = host.Dance!;
        int instructorSlot = _entities.InteractionSlot(instructor.Npc);
        int instructorAddress = 0xd040 + instructorSlot * 256;
        var instructorFields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][instructorSlot].fields;
        FailIf(instructorFields["counter1"] is not int scriptCounter || scriptCounter != native[instructorAddress + 6] ||
            instructorFields["collision_radius_y"] is not int initialY || initialY != native[instructorAddress + 0x26] ||
            instructorFields["collision_radius_x"] is not int initialX || initialX != native[instructorAddress + 0x27] ||
            instructorFields["angle"] is not int facingAngle || facingAngle != native[instructorAddress + 9] ||
            instructorFields["invincibility_counter"] is not int facingCooldown || facingCooldown != native[instructorAddress + 0x2b] ||
            instructorFields["oam_flags_backup"] is not int initialBackup || initialBackup != native[instructorAddress + 0x1b] ||
            instructorFields["oam_flags"] is not int initialFlags || initialFlags != native[instructorAddress + 0x1c] ||
            instructorFields["animation_pointer"] is not int initialCursor || initialCursor != native.Word(instructorAddress + 0x22) ||
            instructorFields["var31"] is not int button || button != native[instructorAddress + 0x31],
            "Graceful Goron must publish the actual state1 script countdown, collision radii and native facing registers.");
        dance.ScriptEnded();
        FailIf(dance.State != 2 || dance.Counter != 29,
            "The instructor must finish the source script handoff before the demonstration.");
        native[instructorAddress + 4] = 2;
        native[instructorAddress + 5] = 0;
        native[instructorAddress + 6] = 29;
        int level = -1, pattern = -1;
        string[] levels = ["platinum", "gold", "silver", "bronze"];
        for (int l = 0; l < levels.Length && pattern < 0; l++)
        {
            var moves = host.Database.Bytes("dance-" + levels[l]);
            for (int round = 0; round < 10 && pattern < 0; round++)
                for (int beat = 0; beat <= 11; beat++)
                    if (moves.Skip(round * 16 + beat).Take(5).All(move => move == 2))
                    { level = l; pattern = round; break; }
        }
        FailIf(pattern < 0, "The original dance tables must contain a five-B jump pattern.");
        foreach (var (address, value) in new (int, int)[]
        { (0xcfdd, level), (0xcfde, 1), (0xcee0, pattern), (0xcfd2, 2), (0xcfd4, 0) })
        {
            _runtimeState.SetWramByte(address, (byte)value);
            native[address] = (byte)value;
        }
        var random = _random.CaptureState();
        native[0xff94] = random.Rng1;
        native[0xff95] = random.Rng2;
        _player.SetCutsceneDrawZFixed(0);
        native.Word(0xd00e, 0);
        bool jumped = false, landed = false;
        int visits = 0;
        while (dance.State == 2 && visits < 800)
        {
            int before = dance.Substate;
            Visit();
            visits++;
            if (dance.Substate == 3) jumped = true;
            if (before == 3 && dance.Substate != 3) landed = true;
            var expectedZ = unchecked((short)native.Word(instructorAddress + 14));
            var expectedSpeedZ = unchecked((short)native.Word(instructorAddress + 0x14));
            FailIf(dance.State != native[instructorAddress + 4] || dance.Substate != native[instructorAddress + 5] ||
                dance.Counter != native[instructorAddress + 6] || dance.ZFixed != expectedZ || dance.SpeedZ != expectedSpeedZ,
                $"Graceful Goron visit {visits}: state {dance.State}/{native[instructorAddress+4]}, substate {dance.Substate}/{native[instructorAddress+5]}, countdown {dance.Counter}/{native[instructorAddress+6]}, Z {dance.ZFixed}/{expectedZ}, speedZ {dance.SpeedZ}/{expectedSpeedZ}.");
            if (dance.State is >= 2 and <= 4)
            {
                var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][instructorSlot].fields;
                FailIf(fields["substate"] is not int substate || substate != dance.Substate ||
                    fields["counter1"] is not int counter || counter != dance.Counter ||
                    fields["z_fixed"] is not int z || z != expectedZ ||
                    fields["speed_z"] is not int speedZ || speedZ != expectedSpeedZ ||
                    fields["collision_radius_y"] is not int radiusY || radiusY != native[instructorAddress + 0x26] ||
                    fields["collision_radius_x"] is not int radiusX || radiusX != native[instructorAddress + 0x27] ||
                    fields["angle"] is not int angle || angle != native[instructorAddress + 0x09] ||
                    fields["invincibility_counter"] is not int cooldown || cooldown != native[instructorAddress + 0x2b] ||
                    fields["oam_flags_backup"] is not int backup || backup != native[instructorAddress + 0x1b] ||
                    fields["oam_flags"] is not int flags || flags != native[instructorAddress + 0x1c] ||
                    fields["animation_pointer"] is not int cursor || cursor != native.Word(instructorAddress + 0x22),
                    $"Graceful Goron visit {visits}: TAS capture does not expose the active native dance registers.");
            }
        }
        FailIf(!jumped || !landed || dance.State != 3,
            "The source demonstration must jump, land, and reach the real player-input state.");
        ValidateGoronSupportScriptContinuationRom();
    }

    [Godot.IgnoreMember]
    private void ValidateGoronSupportScriptContinuationRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xed);
        _player.WarpTo(new Vector2(0x58, 0x78));
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
            0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
        native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xcd00] = 1;
        void Visit()
        {
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native.AdvanceInteractions(_entities.FrameCounter);
        }
        for (int i = 0; i < 4; i++) Visit();
        var support = _entities.EntityAdapters<GoronCaveRoomEntity>().First(a => a.Npc.Record.SubId == 1);
        int slot = _entities.InteractionSlot(support.Npc), at = 0xd040 + slot * 256;
        int idleAddress = native.Word(at + 0x18);
        FailIf(!support.Host!.TryInteract(support.Npc), "Supporting dancer must accept its actual A-button latch.");
        native[at + 0x31] = 1;
        bool opened = false, progressed = false, returned = false, observedCall = false;
        for (int i = 0; i < 12; i++)
        {
            Visit();
            int pointer = native.Word(at + 0x18);
            var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot].fields;
            FailIf(fields["related_obj2"] is not int observed || observed != pointer,
                $"Supporting dancer continuation at visit {i}: {fields["related_obj2"]}/{pointer:x4}.");
            progressed |= pointer != idleAddress;
            // The original call stores the address of the scriptjump at the
            // caller; it is consumed by retscript, not cleared on return.
            if (pointer >= idleAddress + 6)
            {
                observedCall = true;
                FailIf(!fields.TryGetValue("var35", out var low) || !fields.TryGetValue("var36", out var high) ||
                    low is not int lo || lo != native[at + 0x35] || high is not int hi || hi != native[at + 0x36] ||
                    native.Word(at + 0x35) != idleAddress + 4,
                    $"Supporting dancer visit {i}: actual active native script return differs.");
            }
            else
                FailIf(fields.ContainsKey("var35") || fields.ContainsKey("var36"),
                    $"Supporting dancer visit {i}: stale return bytes must not be published outside a call.");
            if (_dialogue.IsOpen)
            {
                opened = true;
                FailIf(native[0xcba0] == 0, "Original supporting dancer did not open text.");
                // Leave both actual interpreters blocked for this visit;
                // then dismiss the same textbox before the next dispatch.
                if (i > 3) { _dialogue.Close(); native[0xcba0] = 0; }
            }
            if (opened && pointer == idleAddress && !_dialogue.IsOpen) { returned = true; break; }
        }
        FailIf(!opened || !progressed || !returned || !observedCall, "Supporting dancer must traverse the native call/text/return path.");
        // The script interpreter is disposed at the actual outgoing room
        // handoff, before the physical interaction page is deleted.
        FailIf(!support.Host.TryInteract(support.Npc), "Supporting dancer must have a live button latch before the scroll.");
        native[at + 0x31] = 1;
        var instructor = _entities.EntityAdapters<GoronCaveRoomEntity>().Single(a => a.Npc.Record.SubId == 0);
        int instructorSlot = _entities.InteractionSlot(instructor.Npc), instructorAt = 0xd040 + instructorSlot * 256;
        var instructorBefore = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][instructorSlot].fields;
        FailIf(!instructorBefore.TryGetValue("var31", out var instructorLatch) ||
            Convert.ToInt32(instructorLatch) != native[instructorAt + 0x31],
            "Graceful Goron must have its actual registered latch before scroll.");
        _transitions.BeginValidationScroll(_player, Vector2I.Down, 0xfd);
        native.BeginObjectScroll();
        FailIf(!_entities.IsOutgoingEntity(support), "Supporting dancer must retain its outgoing physical allocation.");
        for (int visit = 0; visit < 2; visit++)
        {
            _entities.DispatchScrollingObjects(_player);
            native.AdvanceInteractions(_entities.FrameCounter+visit);
            var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot].fields;
            FailIf(!fields.TryGetValue("var31", out var button) || Convert.ToInt32(button) != native[at+0x31] ||
                !fields.TryGetValue("related_obj2", out var cursor) || Convert.ToInt32(cursor) != native.Word(at+0x18),
                "Outgoing supporting dancer must retain its actual script latch and continuation until native deletion.");
            FailIf(!_entities.IsOutgoingEntity(instructor) || native[instructorAt] == 0,
                "Graceful Goron's physical page must also be retained during scroll.");
            var instructorFields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][instructorSlot].fields;
            FailIf(!instructorFields.TryGetValue("var31", out instructorLatch) ||
                Convert.ToInt32(instructorLatch) != native[instructorAt + 0x31],
                "Outgoing Graceful Goron must retain its actual A-button latch until native deletion.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGoronDanceScrollEntry()
    {
        var results = new List<string>();
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _player.ApplicationUpdateOwned = true;
            var observations = new List<string>();
            for (int repeat = 0; repeat < 2; repeat++)
            {
                LoadValidationRoom(2, 0xfd);
                var rosa = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                    actor.Npc.Record is { Id: AgesInteractionId.Rosa, SubId: 1 });
                int rosaSlot = _entities.InteractionSlot(rosa.Npc);
                int address = 0xd040 + rosaSlot * 256;
                var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                    0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
                native[0xcc05] = 1;
                native.InitializeRoomInteractions();
                FailIf(native[address] != 1 || native[address + 1] != 0x68 ||
                    native[address + 2] != 1 || native[address + 4] != 0 || !rosa.ReservesInitializationSlot,
                    "Unlinked Rosa must reserve its original room-placement slot until state zero.");
                StepGameplayUpdates(1, Vector2.Zero);
                native[0xcd00] = 1;
                native.AdvanceInteractions();
                FailIf(native[address] != 0 || _entities.InteractionSlots.Resolve(rosaSlot) is not null,
                    "Unlinked Rosa did not retire on the first native interaction visit.");
                // the open north passage in group2Mapfd leads to group2Maped.
                _player.WarpTo(new Vector2(0x58, 0x18));
                FailIf(_rooms.CurrentRoom.GetTerrainInfo(_player.Position).Collision != 0,
                    "Room 2:fd dance approach is not floor.");
                var drawSource=_currentRoom;
                var outgoing = _entities.Entities<NpcCharacter>().Where(n => n.Record.Id == 0x66 && n.Active).ToArray();
                for (int i = 0; i < 40 && !IsTransitioning; i++)
                    StepGameplayUpdates(1, Vector2.Up, ["move_up"], ["move_up"]);
                FailIf(!IsTransitioning || _rooms.CurrentRoom.Id != 0xed,
                    "Room 2:fd north passage failed to scroll to 2:ed.");
                var drawScroll=CreateDrawScroll(OracleGame.Ages,drawSource,_currentRoom,Vector2I.Up,new(0x58,5));
                StepGameplayUpdates(1, Vector2.Zero);
                drawScroll.Update();
                var incoming = _entities.Entities<NpcCharacter>().Where(n => n.Record.Id == 0x66).ToArray();
                FailIf(_player.FacingVector != Vector2I.Up || outgoing.Any(n => !n.Active || !n.Visible) ||
                    incoming.Length != 8 || incoming.Any(n => !n.Active || !n.Visible),
                    $"Goron scroll 2:fd -> 2:ed: facing {_player.FacingVector}; " +
                    $"outgoing {outgoing.Count(n => n.Active && n.Visible)}/{outgoing.Length}; " +
                    $"incoming {incoming.Count(n => n.Active && n.Visible)}/{incoming.Length} (expected 8).");
                string Snapshot() => string.Join(";", incoming.Select(n =>
                    $"{n.Position}:{n.CurrentAnimationFrame}:{n.CurrentScriptAnimationSource}"));
                string frozen = Snapshot();
                var outgoingFlags = outgoing.ToDictionary(n => n, n => (byte)(n.NativeDrawFlags ?? 0x80));
                void CheckOutgoingVisibility()
                {
                    foreach (var actor in outgoing)
                    {
                        byte flags = outgoingFlags[actor];
                        flags = NativeScrollDrawFlags(OracleGame.Ages, 2, flags,
                            actor.Position, drawScroll.CameraOrigin);
                        outgoingFlags[actor] = flags;
                        FailIf(!actor.Active || actor.Visible != ((flags & 0x80) != 0),
                            "Outgoing Goron must retain its live actor and the native scroll draw eligibility.");
                    }
                }
                void AdvanceDraw()
                {
                    if(drawScroll[0xcd04]!=2) drawScroll.Update();
                    if(IsTransitioning) CheckOutgoingVisibility();
                }
                // after setup and some scrolling, the lower dancer row (source
                // yh=$68) must already be inside the viewport before completion.
                for (int tick = 0; tick < 16; tick += batched ? 4 : 1)
                    StepGameplayUpdates(batched ? 4 : 1, Vector2.Zero, batched: batched, afterUpdate: AdvanceDraw);
                observations.Add($"{_player.PrecisePosition}:{incoming[0].TransitionDrawOffset}:{Snapshot()}");
                FailIf(incoming.Any(n => n.TransitionDrawOffset != incoming[0].TransitionDrawOffset) ||
                    incoming[0].TransitionDrawOffset.Y is <= -128 or >= 0,
                    "Room 2:ed dancers do not share the incoming room's scroll offset.");
                foreach (var dancer in incoming.Where(n => n.Record.SubId == 1 && n.Position.Y == 0x68))
                {
                    Vector2 screen = _transitions.WorldToGameplayScreen(dancer.Position) +
                        dancer.TransitionDrawOffset + dancer.SourceOamWrapOffset;
                    FailIf(screen.Y is < 0 or >= 128 || !dancer.IsVisibleInTree(),
                        $"Room 2:ed dancer ${dancer.Record.Var03:x2} is not presented during scrolling: {screen}.");
                }
                for (int i = 0; i < 100 && IsTransitioning; i++)
                {
                    CheckOutgoingVisibility();
                    FailIf(incoming.Any(n => !n.Active || !n.Visible) || Snapshot() != frozen || _player.FacingVector != Vector2I.Up,
                        "Goron scroll changed frozen actors or Link's facing before completion.");
                    StepGameplayUpdates(1, Vector2.Zero,afterUpdate:AdvanceDraw);
                }
                FailIf(IsTransitioning || _entities.OutgoingEntities<NpcCharacter>().Count != 0 ||
                    Snapshot() != frozen || incoming.Any(n => n.TransitionDrawOffset != Vector2.Zero),
                    "Goron scroll failed to retire outgoing actors and retain destination poses at completion.");
                StepGameplayUpdates(4, Vector2.Zero, batched: batched);
                FailIf(incoming.Any(n => !n.Active || !n.Visible), "Room 2:ed lost dancers after scroll completion.");
                observations.Add($"{_player.PrecisePosition}:{Snapshot()}");
                _roomEvents.Get<GoronCaveEvent>().Cancel();
                FailIf(incoming.Any(n => n.Active || n.Visible),
                    "Explicit Goron event cancellation retained destination actors.");
            }
            results.Add(string.Join("\n", observations));
        }
        FailIf(results[0] != results[1], "Goron scroll differs between individual and batched gameplay updates.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom5c3GoronEntry()
    {
        foreach(int progress in new[]{0,1,2})
        {
            string single=RunGoronEntry(progress,false);
            ReinitializeGameplayForValidation();
            string batched=RunGoronEntry(progress,true);
            FailIf(single!=batched,$"Room $5:c3 entry differs across host batching at progress {progress}.");
            ReinitializeGameplayForValidation();
        }
    }
    private string RunGoronEntry(int progress,bool batched)
    {
        _player.ApplicationUpdateOwned = true;
        _saveData.SetGlobalFlag(AgesGlobalFlag.SavedGoronElder,progress!=0);
        _saveData.SetRoomFlag(5,0xc3,0x40,progress!=0);
        if(progress==2) _inventory.GiveTreasure(TreasureId.Essence,4);
        var observations=new List<string>();
        for(int repeat=0;repeat<2;repeat++)
        {
            LoadValidationRoom(1,0x28);
            var room=_rooms.CurrentRoom;
            var warps=new WarpDatabase(AgesGameContent.AssetRoot);
            Vector2 entrance=Vector2.Zero;
            for(int y=0;y<room.Height;y+=16)
            for(int x=0;x<room.Width;x+=16)
            {
                var position=new Vector2(x+8,y+8);
                if(TryGetResolvedTileWarp(warps,1,room,room.GetPackedPosition(position),room.GetMetatile(position),out var warp)&&
                    warp.DestinationGroup==5&&warp.DestinationRoom==0xc3)
                    entrance=position;
            }
            FailIf(entrance==Vector2.Zero,"Room $1:28 lacks its imported cave entrance to $5:c3.");
            Vector2 approach=entrance+Vector2.Down*20;
            FailIf(room.GetTerrainInfo(approach).Collision!=0,$"Goron cave approach {approach} is not floor.");
            _player.WarpTo(approach);
            for(int i=0;i<40&&!IsTransitioning;i++)
                StepGameplayUpdates(1,Vector2.Up,["move_up"],["move_up"]);
            FailIf(!IsTransitioning,"Walking into the Goron cave failed to begin the $1:28 -> $5:c3 warp.");
            for(int i=0;i<150&&_rooms.ActiveGroup!=5;i++) StepGameplayUpdates(1,Vector2.Zero);
            FailIf(_rooms.ActiveGroup!=5||_rooms.CurrentRoom.Id!=0xc3||!IsTransitioning,
                "Goron cave regression missed the destination-entry transition.");
            // initializeRoom parses objects; state-zero interaction dispatch
            // belongs to the next updateAllObjects, after warp selection.
            StepGameplayUpdates(1,Vector2.Zero);
            var cave=_roomEvents.Get<GoronCaveEvent>();
            string Snapshot()=>string.Join(";",cave.Actors.Where(a=>a.Actor.Active).Select(a=>
                $"{a.Actor.Record.Id:x2}:{a.Actor.Record.SubId:x2}:{a.Actor.Record.Var03:x2}:{a.Actor.Position}:{a.Actor.CurrentScriptAnimationSource}:{a.Actor.CurrentAnimationFrame}:{a.CommandIndex}:{a.Counter}:{a.MovementCounter}"));
            var active=cave.Actors.Where(a=>a.Actor.Active).ToArray();
            // goron_subid05Script_A/B and subid04/06 delete opposite D5
            // populations on their initial dispatch. The distant $05 actors
            // select goron_beginNappingLoop animation $04 before appearing.
            FailIf(active.Length!=(progress==0?4:progress==1?5:2)||
                active.Any(a=>a.Actor.Record.Id==0x66&&
                    (progress==2?a.Actor.Record is not {SubId:5,Var03:3 or 4}:a.Actor.Record is {SubId:5,Var03:3 or 4})),
                $"Room $5:c3 exposed the wrong Goron population during entry, progress {progress}.");
            FailIf(active.Where(a=>a.Actor.Record is {Id:AgesInteractionId.Goron,SubId:5}).Any(a=>
                a.Actor.CurrentScriptAnimationSource!=cave.Database.Animation(0x66,4)),
                "Room $5:c3 exposed standing sprites before the initial Goron nap animation $04.");
            // The original standing destination uses its ordinary interaction
            // pass while the palette is still fading. The source-ROM punch
            // arrival test compares counters/births/RNG on those visits.
            // Keep the entry snapshot at each visit to enforce batching parity.
            observations.Add(Snapshot());
            StepGameplayUpdates(4,Vector2.Zero,batched:batched);
            observations.Add(Snapshot());
            for(int i=0;i<150&&IsTransitioning;i++)
            {
                StepGameplayUpdates(1,Vector2.Zero);
                observations.Add(Snapshot());
            }
            FailIf(IsTransitioning,"Goron cave entrance walk did not finish.");
            StepGameplayUpdates(4,Vector2.Zero,batched:batched);
            observations.Add(Snapshot());
        }
        return string.Join("\n",observations);
    }

    [Godot.IgnoreMember]
    private void ValidateRoom5c3GoronBoundaries()
    {
        LoadValidationRoom(5,0xc3);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        void Step(int frames) => StepGameplayUpdates(frames,Vector2.Zero);
        var pacing=cave.Actors.Single(a=>a.Actor.Record.SubId==4);
        var napper=cave.Actors.Single(a=>a.Actor.Record is {SubId:5,Var03:2});
        Step(1);
        FailIf(pacing.Actor.Position!=new Vector2(0x98,0x80)||pacing.MovementCounter!=63,
            "Goron $04 initialization must yield at var3c=$3f before applying SPEED_80.");
        Step(62);
        FailIf(pacing.Actor.Position.X!=121||pacing.MovementCounter!=1,
            "Goron $04 must move 31 pixels in 62 subsequent updates.");
        Step(1);
        FailIf(pacing.Actor.Position.X!=120||pacing.MovementCounter!=127,
            "Goron $04 zero counter must reverse and decrement the new $80 counter in the same update.");
        Step(1);
        FailIf(pacing.Actor.Position.X!=121||pacing.MovementCounter!=126,
            "Goron $04 did not begin the return leg on the following update.");
        // the napping rectangle uses $18 radii plus Link's $06, not the
        // misleading '12 pixels' comment in scriptHelper.s.
        _player.WarpTo(new Vector2(169,152)); Step(4);
        FailIf(napper.Actor.CurrentScriptAnimationSource!=cave.Database.Animation(0x66,4),
            "Goron $05 must nap outside the $1e collision range.");
        StepGameplayUpdates(1,Vector2.Right,["move_right"],["move_right"]); Step(3);
        FailIf(napper.Actor.CurrentScriptAnimationSource==cave.Database.Animation(0x66,4),
            "Goron $05 did not wake at the inclusive negative $1e boundary.");
        // approach the pacing actor from the lower floor, correcting X by
        // walking while the actor continues its independent half-pixel pace.
        _player.WarpTo(pacing.Actor.Position+new Vector2(0,24));
        StepGameplayUpdates(12,Vector2.Up,["move_up"],["move_up"]);
        StepGameplayUpdates(6,Vector2.Right,["move_right"],["move_right"]);
        StepGameplayUpdates(1,Vector2.Up,["move_up"],["move_up"]); Step(1);
        FailIf(!pacing.Actor.CanTalkTo(_player),"Room 5:c3 pacing Goron is unreachable from its lower floor.");
        StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int i=0;i<8&&!_dialogue.IsOpen;i++) Step(1);
        FailIf(!_dialogue.IsOpen||!_dialogue.CurrentMessage.Contains("It's terrible!"),
            "Pacing Goron did not select TX_2479 before rescue.");
        _dialogue.Close(); Step(10);
        FailIf(!cave.BlocksGameplay,"Pacing Goron failed to retain input during its wait 30.");
        cave.Cancel(); cave.Cancel();
        FailIf(_player.CutsceneControlled||cave.HasState||_saveData.HasGlobalFlag(AgesGlobalFlag.SavedGoronElder),
            "Cancellation during the Goron wait committed rescue or retained input.");
        _saveData.SetGlobalFlag(AgesGlobalFlag.SavedGoronElder);
        _saveData.SetRoomFlag(5,0xc3,0x40);
        LoadValidationRoom(5,0xc3); Step(3);
        var elder=cave.Actors.Single(a=>a.Actor.Record.Id==0x8b);
        FailIf(!elder.Actor.Active||_dialogue.IsOpen||cave.BlocksGameplay,
            "Saved elder re-entry replayed the Crown Key cutscene.");
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        LoadValidationRoom(5,0xc3); Step(3);
        FailIf(cave.Actors.Any(a=>a.Actor.Record.Id==0x8b&&a.Actor.Active),
            "Goron elder ignored GLOBALFLAG_FINISHEDGAME suppression.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom5c3Gorons()
    {
        string first=RunGoronCave(false);
        ReinitializeGameplayForValidation();
        string batched=RunGoronCave(true);
        FailIf(first!=batched,"Room 5:c3 state/RNG/counters differ between single and batched host updates.");
        ValidateGoronBombFlowerCancellation();
    }

    [Godot.IgnoreMember]
    private void ValidateGoronBombFlowerCancellation()
    {
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();
            _inventory.GiveTreasure(TreasureId.BombFlower,0);
            LoadValidationRoom(5,0xc3); StepGameplayUpdates(4,Vector2.Zero);
            // reach the automatic $66:$06/v$01 gate through the lower floor.
            _player.WarpTo(new Vector2(0x78,0x98));
            FailIf(_rooms.CurrentRoom.GetTerrainInfo(_player.Position).Collision!=0,
                "Room $5:c3 Bomb Flower cancellation approach must start on floor.");
            StepGameplayUpdates(40,Vector2.Left,["move_left"],["move_left"],batched);
            for(int i=0;i<1200&&!_entities.Entities<GroundTreasurePickup>().Any(n=>!n.Finished&&n.Record.TreasureObject=="TREASURE_OBJECT_BOMB_FLOWER_01");i++)
                AdvanceGoronDialogue(1);
            var flower=_entities.Entities<GroundTreasurePickup>().SingleOrDefault(n=>!n.Finished&&n.Record.TreasureObject=="TREASURE_OBJECT_BOMB_FLOWER_01");
            FailIf(flower is null||!flower.Visible,"Room $5:c3 cancellation never reached its visible Bomb Flower.");
            _roomEvents.Get<GoronCaveEvent>().Cancel();
            StepGameplayUpdates(2,Vector2.Zero,batched:batched);
            FailIf(!flower!.Finished||GodotObject.IsInstanceValid(flower)&&flower.Visible||_player.CutsceneControlled||
                _saveData.HasGlobalFlag(AgesGlobalFlag.SavedGoronElder),
                "Room $5:c3 cancellation retained its Bomb Flower or input lock, or committed elder rescue.");
        }
    }

    private string RunGoronCave(bool batched)
    {
        var observations=new List<string>();
        _saveData.SetGlobalFlag(AgesGlobalFlag.SavedGoronElder, false);
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
        _saveData.SetRoomFlag(5,0xc3,0x40,false);
        LoadValidationRoom(5,0xc3);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        void Step(int count) => StepGameplayUpdates(count,Vector2.Zero,batched:batched);
        void Observe() => observations.Add(string.Join(";",cave.Actors.Select(a=>
            $"{a.Actor.Record.Id:x2}:{a.Actor.Record.SubId:x2}:{a.Actor.Record.Var03:x2}:{a.Actor.Active}:{a.CommandIndex}:{a.Counter}:{a.MovementCounter}"))+
            $"/{_entities.RandomCalls}/{_player.Position}/{_saveData.GetRoomFlags(5,0xc3)}");
        void TalkStationary(GoronCaveScriptHost host,string fragment)
        {
            bool fromLeft=host.Actor.Position.Y>128;
            Vector2 direction=fromLeft?Vector2.Right:Vector2.Up;
            string action=fromLeft?"move_right":"move_up";
            Vector2 start=host.Actor.Position-direction*24;
            FailIf(_rooms.CurrentRoom.GetTerrainInfo(start).Collision!=0,
                $"Room 5:c3 approach starts outside floor at {start}.");
            _player.WarpTo(start);
            StepGameplayUpdates(20,direction,[action],[action],batched);
            Step(2);
            FailIf(!host.Actor.CanTalkTo(_player)||_player.Position.DistanceTo(host.Actor.Position)<12,
                $"Room 5:c3 Goron ${host.Actor.Record.SubId:x2}/v${host.Actor.Record.Var03:x2} unreachable from floor.");
            for(int repeat=0;repeat<2;repeat++)
            {
                StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
                for(int i=0;i<10&&!_dialogue.IsOpen;i++) Step(1);
                FailIf(!_dialogue.IsOpen||!_dialogue.CurrentMessage.Contains(fragment),
                    $"Room 5:c3 ambient Goron expected '{fragment}', got '{_dialogue.CurrentMessage}'.");
                _dialogue.Close(); Step(35);
            }
        }
        Step(4);
        FailIf(cave.Actors.Count!=6 || cave.Actors.Count(a=>a.Actor.Active)!=4,
            "Room 5:c3 must initialize six source slots and retain $06/v$00,$06/v$01,$05/v$02,$04 before D5.");
        var left=cave.Actors.Single(a=>a.Actor.Record is {SubId:6,Var03:0});
        var right=cave.Actors.Single(a=>a.Actor.Record is {SubId:6,Var03:1});
        var pacing=cave.Actors.Single(a=>a.Actor.Record.SubId==4);
        FailIf(left.Actor.Position!=new Vector2(0x28,0x60) || right.Actor.Position!=new Vector2(0x48,0x60),
            "Room 5:c3 punching Gorons lost source coordinates.");
        Vector2 old=pacing.Actor.Position;
        Step(8);
        FailIf(pacing.Actor.Position.X>=old.X,
            "Goron $66:$04 must pace left initially.");
        TalkStationary(cave.Actors.Single(a=>a.Actor.Record is {SubId:5,Var03:2}),"This is the home");
        _player.WarpTo(new Vector2(0x78,0x98));
        StepGameplayUpdates(48,Vector2.Left,["move_left"],["move_left"],batched);
        StepGameplayUpdates(48,Vector2.Up,["move_up"],["move_up"],batched);
        Step(1);
        FailIf(!right.Actor.CanTalkTo(_player),
            $"Room 5:c3 worker unreachable through floor: Link {_player.Position}, Goron {right.Actor.Position}.");
        for(int repeat=0;repeat<2;repeat++)
        {
            StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
            for(int i=0;i<8&&!_dialogue.IsOpen;i++) Step(1);
            FailIf(!_dialogue.IsOpen || !_dialogue.CurrentMessage.Contains("Help! Hurry!"),
                $"Room 5:c3 right worker expected TX_247d, got '{_dialogue.CurrentMessage}'.");
            Observe();
            int frame=right.Actor.CurrentAnimationFrame;
            Step(12);
            FailIf(right.Actor.CurrentAnimationFrame!=frame,"Non-always-update Goron animated during text.");
            _dialogue.Close(); Step(30);
            FailIf(!cave.BlocksGameplay||right.Counter!=1,"Goron TX_247d wait 30 ended early.");
            Step(5);
            FailIf(cave.BlocksGameplay||_player.CutsceneControlled,
                "Goron $66:$06 conversation retained input after wait 30.");
        }
        _inventory.GiveTreasure(TreasureId.BombFlower,0);
        _player.WarpTo(new Vector2(0x78,0x98));
        StepGameplayUpdates(40,Vector2.Left,["move_left"],["move_left"],batched);
        for(int i=0;i<300&&!_dialogue.IsOpen;i++) Step(1);
        FailIf(!_dialogue.IsOpen||!_dialogue.ChoiceActive,
            $"Room 5:c3 Bomb Flower approach did not reach TX_247e (Link {_player.Position}, worker {right.Actor.Position}, command {right.CommandIndex}).");
        Observe();
        _dialogue.SubmitChoiceForValidation(1); Step(31);
        FailIf(!_dialogue.IsOpen||!_dialogue.ChoiceActive,
            "Goron Bomb Flower refusal must insist with TX_247f.");
        _dialogue.SubmitChoiceForValidation(0); Step(31);
        FailIf(!_dialogue.IsOpen,"Goron acceptance lost TX_2480.");
        _dialogue.Close();
        // scripts.s $66:$06 B creates TREASURE_BOMB_FLOWER/$01 at
        // (yh,xh)=($60,$38), holds it for 50 updates, then deletes it.
        for(int i=0;i<400&&!_entities.Entities<GroundTreasurePickup>().Any(n=>!n.Finished&&n.Record.TreasureObject=="TREASURE_OBJECT_BOMB_FLOWER_01");i++) Step(1);
        var flower=_entities.Entities<GroundTreasurePickup>().SingleOrDefault(n=>!n.Finished&&n.Record.TreasureObject=="TREASURE_OBJECT_BOMB_FLOWER_01");
        FailIf(flower is null,"Room $5:c3 never created its INTERAC_TREASURE $60 Bomb Flower display.");
        var flowerVisual=cave.Context.Treasures.GetObjectVisual(0x56); // treasureObjectData49/$01
        FailIf(!flower!.Visible||!flower.IsVisibleInTree()||flower.PixelHash==0||
            flower.Position!=new Vector2(0x38,0x60)||flower.ZIndex!=9||flower.ZFixed!=0||
            flower.Record.Sprite!=flowerVisual.Sprite||flower.Record.Animation!=flowerVisual.Animation||right.Counter!=50,
            "Room $5:c3 Bomb Flower display lost source graphic $56, visiblec2, position ($38,$60), or wait 50.");
        Step(49);
        FailIf(flower.Finished||!flower.Visible||right.Counter!=1,
            "Room $5:c3 Bomb Flower display disappeared before the source wait 50 expired.");
        Step(1);
        FailIf(!flower.Finished||GodotObject.IsInstanceValid(flower)&&flower.Visible,
            "Room $5:c3 goron_deleteTreasure did not remove the Bomb Flower on wait 50's zero update.");
        for(int i=0;i<1500&&!_dialogue.IsOpen;i++) Step(1);
        FailIf(!_dialogue.IsOpen,
            $"Room 5:c3 rescue did not reach elder dialogue; worker command {right.CommandIndex}.");
        for(int i=0;i<1000&&!_saveData.HasGlobalFlag(AgesGlobalFlag.SavedGoronElder);i++)
        { if(_dialogue.IsOpen) _dialogue.Close(); Step(1); }
        FailIf(!_saveData.HasGlobalFlag(AgesGlobalFlag.SavedGoronElder)||!_inventory.HasTreasure(TreasureId.CrownKey)||!_saveData.HasRoomFlag(5,0xc3,0x40),
            "Goron elder must award Crown Key $43 and persist global $2f / room $40.");
        Observe();
        if(_dialogue.IsOpen) _dialogue.Close(); Step(40);
        if(_dialogue.IsOpen) _dialogue.Close(); Step(4);
        FailIf(_player.CutsceneControlled,"Goron rescue did not release input.");
        LoadValidationRoom(5,0xc3); Step(4);
        FailIf(cave.Actors.Count(a=>a.Actor.Record.Id==0x8b&&a.Actor.Active)!=1,
            "Saved elder must respawn once on room 5:c3 re-entry.");
        TalkStationary(cave.Actors.Single(a=>a.Actor.Record is {SubId:5,Var03:2}),"full of energy");
        for(int y=3;y<=5;y++) for(int x=1;x<=5;x++)
            FailIf(_rooms.CurrentRoom.GetMetatile(new Vector2(x*16+8,y*16+8))!=(((x+y)&1)==0?0xa2:0xa1),
                $"Room 5:c3 persisted barrier tile ${y*16+x:x2} differs from source.");
        Observe();
        _inventory.GiveTreasure(TreasureId.Essence,4);
        LoadValidationRoom(5,0xc3); Step(4);
        FailIf(cave.Actors.Count(a=>a.Actor.Active)!=2 || cave.Actors.Any(a=>a.Actor.Active &&
            a.Actor.Record is not {SubId:5,Var03:3 or 4}),
            "After D5 room 5:c3 must retain only $66:$05/v$03 and v$04.");
        TalkStationary(cave.Actors.Single(a=>a.Actor.Record is {SubId:5,Var03:3}),"traveling around");
        TalkStationary(cave.Actors.Single(a=>a.Actor.Record is {SubId:5,Var03:4}),"full of energy");
        Observe();
        cave.Cancel(); cave.Cancel();
        FailIf(_player.CutsceneControlled||cave.HasState,"Goron room cancellation retained state/input.");
        return string.Join("\n",observations);
    }
}
