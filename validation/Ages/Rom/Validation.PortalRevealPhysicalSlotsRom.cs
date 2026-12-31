namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePortalRevealPhysicalSlotsRom()
    {
        ComparePlacedPortalGroundHeightRom();
        ComparePortalContactBeforeLaterInteractionRom();
        foreach (bool opened in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(0, 0x13, 0x02, opened);
            var seed = _random.CaptureState();
            LoadValidationRoom(0, 0x13);
            _player.WarpTo(new(72, 96), recordSafe: false);
            var native = new SomariaRom(_saveData, seed, _currentRoom, 0, 72, 96);
            native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xff70] = 0;
            var actors = _entities.EntityAdapters<PortalRevealRoomEntity>().ToArray();
            var addresses = actors.ToDictionary(actor => actor, actor => 0xd040 + _entities.InteractionSlots.RequireIndex(actor)*256);
            foreach (var actor in _entities.EntityAdapters<IRoomEntity>().Where(actor => actor is not PortalRevealRoomEntity).ToArray())
                _entities.RetireEntity(actor);
            for (int i = 0; i < 16; i++)
                if (!addresses.Values.Contains(0xd040 + i*256)) native[0xd040+i*256] = 0;
            void Compare()
            {
                var slots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
                foreach (var (actor, address) in addresses)
                {
                    FailIf((native[address] != 0) != (_entities.InteractionSlots.At((address-0xd040)/256) == actor),
                        "Portal reveal native slot lifetime differs.");
                    if (native[address] == 0) continue;
                    var physical = slots[(address-0xd040)/256];
                    foreach (var (field, offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                            $"Portal reveal {field} differs at ${address:x4}.");
                    if (native[address+4] != 0)
                        FailIf(!physical.fields.TryGetValue("var03",out var mask) || Convert.ToInt32(mask) != native[address+3],
                            "Portal reveal native flag selector differs.");
                }
            }
            Compare();
            _runtimeState.SetField("wScrollMode", 8); native[0xcd00] = 8;
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter); native.AdvanceInteractions(); Compare();
            _runtimeState.SetField("wScrollMode", 1); native[0xcd00] = 1;
            foreach (var actor in actors.Where(actor => !actor.Finished))
            {
                var position = actor.Node.Position;
                var packed = (byte)(((int)position.Y & 0xf0) | ((int)position.X>>4));
                _currentRoom.SetPackedLayoutWithoutGraphics(packed, 0x3a); native[0xcf00+packed] = 0x3a;
            }
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter+1); native.AdvanceInteractions(); Compare();
            FailIf(_saveData.GetRoomFlags(0,0x13) != native[0xc713], "Portal reveal script published a different room flag.");
        }
    }

    private void ComparePortalContactBeforeLaterInteractionRom()
    {
        foreach (bool temporary in new[] { false, true })
        {
            InitializeCompletedIntroRoom(0, 0x13);
            _entities.Clear();
            _runtimeState.SetField("wScrollMode", 1);
            _entities.EnableLinkCollisionsAndMenu();
            _runtimeState.SetField("wMenuDisabled", 0);
            _runtimeState.SetField("wDisabledObjects", 0);
            var database = new TimePortalDatabase();
            PortalRecord record = database.GetRoomPortals(0,0x13)[0] with { SubId=0xc0 };
            Vector2 center = new(record.X,record.Y);
            Vector2 outside = center + new Vector2(-16,0);
            Vector2 contact = center + new Vector2(-7,-6);
            _player.WarpTo(outside, recordSafe:false);
            _player.InitializeNativeLinkCollisionProperties();
            int packed = _currentRoom.GetPackedPosition(center);
            _currentRoom.SetPackedLayoutWithoutGraphics((byte)packed,0xd7);
            _saveData.SetRoomFlag(0,0x13,0x02,true);
            if (temporary) _saveData.SetTimePortalLocation(0,0x13,packed);
            var portal = new TimePortal();
            if (temporary)
                portal.InitializeTemporary(database.TemporaryVisual,_currentRoom,center,_saveData);
            else
                portal.InitializePlaced(record,_currentRoom,_saveData,()=>0,_=>{});
            var owner = new TimePortalRoomEntity(portal,_entities.OnTimePortalEntered,_entities);
            _entities.InteractionSlots.Bind(owner,1);
            _entities.AddEntity(owner);
            var later = new PortalContactOrderProbe(_entities, owner);
            _entities.InteractionSlots.Bind(later,2);
            _entities.AddEntity(later);
            var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,(int)outside.X,(int)outside.Y);
            native.InitializeLinkGameplay();
            native[0xcd00]=1; native[0xcc05]=1;
            native[0xcc2d]=0; native[0xcc30]=0x13;
            native[0xcc8a]=0; native[0xcc02]=0;
            native[0xcc2c]=0xd0;
            const int address=0xd140;
            native[address]=1; native[address+1]=(byte)(temporary?0xde:0xe1);
            native[address+2]=(byte)(temporary?0:record.SubId);
            native[address+11]=(byte)center.Y; native[address+13]=(byte)center.X;
            // state0 installs real collision and graphics data, returning
            // without checking an entry. The next active visit is eligible.
            _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,true);
            native.AdvanceInteractions();
            FailIf(portal.NativeState != (temporary?2:3) || native[address+4] != portal.NativeState,
                "Portal state-zero initialization must precede contact.");
            _player.WarpTo(contact,recordSafe:false);
            native.Word(0xd00a,(int)(contact.Y*256)); native.Word(0xd00c,(int)(contact.X*256));
            _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter+1,true);
            native.AdvanceInteractions();
            var expected = new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f);
            FailIf(expected != center || !portal.Entered || native[address] != 0 ||
                later.PositionAtVisit != expected || later.DisabledAtVisit != native[0xcc8a] || later.PortalOccupiedAtVisit,
                $"Portal {(temporary?"temporary":"placed")} must publish Link position and masks on its own slot before the next interaction: later={later.PositionAtVisit}/{later.DisabledAtVisit:x2}, native={expected}/{native[0xcc8a]:x2}.");
        }
    }

    private sealed class PortalContactOrderProbe(RoomEntityManager entities, TimePortalRoomEntity portal) : INativeInteractionRoomEntity, IFixedRoomEntity
    {
        internal bool PortalOccupiedAtVisit { get; private set; }
        internal Vector2 PositionAtVisit { get; private set; }
        internal int DisabledAtVisit { get; private set; }
        public Node2D? PresentationNode => null;
        public void SetTransitionDrawOffset(Vector2 offset) { }
        public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            PositionAtVisit = frame.Player.PrecisePosition;
            DisabledAtVisit = frame.Player.Inventory.RuntimeState.ReadField("wDisabledObjects");
            PortalOccupiedAtVisit = entities.InteractionSlots.IndexOf(portal) >= 0;
        }
    }

    private void ComparePlacedPortalGroundHeightRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetRoomFlag(0, 0x13, 0x02, false);
        var seed = _random.CaptureState();
        LoadValidationRoom(0, 0x13);
        _player.WarpTo(new(72, 96), recordSafe: false);
        var native = new SomariaRom(_saveData, seed, _currentRoom, 0, 72, 96);
        native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xff70] = 0;
        var adapter = _entities.EntityAdapters<TimePortalRoomEntity>().Single(actor =>
            actor.Node is TimePortal { Temporary: false } placed && placed.Record.X == 0x78);
        var portal = (TimePortal)adapter.Node;
        int index = _entities.InteractionSlots.RequireIndex(adapter), address = 0xd040 + index*256;
        foreach (var actor in _entities.EntityAdapters<IRoomEntity>().Where(actor => actor != adapter).ToArray())
            _entities.RetireEntity(actor);
        for (int i = 0; i < 16; i++)
            if (i != index) native[0xd040+i*256] = 0;
        void Compare()
        {
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][index];
            FailIf(native[address+1] != portal.NativeId || native[address+4] != portal.NativeState ||
                !captured.fields.TryGetValue("z_fixed", out var height) || Convert.ToInt32(height) != unchecked((short)native.Word(address+14)),
                "Placed time portal ground height/state differs from native parser and handler.");
        }
        Compare();
        int packed = _currentRoom.GetPackedPosition(portal.Position);
        _currentRoom.SetPackedLayoutWithoutGraphics((byte)packed, 0xd7); native[0xcf00+packed] = 0xd7;
        _runtimeState.SetField("wScrollMode", 1); native[0xcd00] = 1;
        for (int visit = 0; visit < 2; visit++)
        {
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter+visit);
            native.AdvanceInteractions(); Compare();
        }
    }

    [Godot.IgnoreMember]
    private void ValidatePlacedTriforceStonePhysicalSlotRom()
    {
        // Original parser clears the movable stone's counter. Restricted
        // dispatch initializes the interaction but must not run @notPushing
        // until its subsequent ordinary handler visit.
        ReinitializeGameplayForValidation();
        _saveData.SetRoomFlag(0,0x59,0xc0,false);
        var initialSeed = _random.CaptureState();
        LoadValidationRoom(0,0x59);
        _player.WarpTo(new(120,96), recordSafe: false);
        var original = new SomariaRom(_saveData, initialSeed, _currentRoom, 0,120,96);
        original[0xcc05] = 1; original.InitializeRoomInteractions(); original[0xff70] = 0;
        var movable = _entities.EntityAdapters<TriforceStonePlacedRoomEntity>().Single(actor => actor.NativePool == NativeObjectPool.Interaction);
        int movableSlot = _entities.InteractionSlots.RequireIndex(movable), movableAt = 0xd040 + movableSlot*256;
        foreach (var actor in _entities.EntityAdapters<IRoomEntity>().Where(actor => actor != movable).ToArray())
            _entities.RetireEntity(actor);
        for (int i = 0; i < 16; i++)
            if (i != movableSlot) original[0xd040+i*256] = 0;
        _runtimeState.SetField("wScrollMode", 8); original[0xcd00] = 8;
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter); original.AdvanceInteractions();
        void CompareMovableCounter()
        {
            var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][movableSlot].fields;
            FailIf(original[movableAt+4] != 1 || !fields.TryGetValue("counter1", out var counter) ||
                Convert.ToInt32(counter) != original[movableAt+6],
                "Movable Triforce stone must publish its actual retained push counter.");
        }
        CompareMovableCounter();
        _runtimeState.SetField("wScrollMode", 1); original[0xcd00] = 1;
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter+1); original.AdvanceInteractions();
        CompareMovableCounter();
        foreach (byte flag in new byte[] { 0x40, 0x80 })
        {
            ReinitializeGameplayForValidation(); _saveData.SetRoomFlag(0,0x59,flag);
            var seed = _random.CaptureState(); LoadValidationRoom(0,0x59);
            _player.WarpTo(new(120,96), recordSafe: false);
            var native = new SomariaRom(_saveData, seed, _currentRoom, 0,120,96);
            native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xff70] = 0;
            var stonePart = _entities.EntityAdapters<TriforceStonePlacedRoomEntity>().Single(actor => actor.NativePool == NativeObjectPool.Part);
            int index = _entities.PartSlots.RequireIndex(stonePart), address = 0xd0c0 + index*256;
            void Compare()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["part"][index];
                foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                        $"Triforce stone PART native {field} differs for room flag {flag:x2}.");
                if (stonePart.State == 1)
                    foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                            $"Triforce stone PART native render {field} differs for room flag {flag:x2}.");
            }
            Compare();
            native.AdvanceParts(_entities.FrameCounter); stonePart.UpdateFrame(new(_player,_entities.FrameCounter,false), []); Compare();
        }
    }
}
