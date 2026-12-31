namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateHeartPiecePickupRom()
    {
        foreach (byte pieces in new byte[] { 0, 3 })
        {
            InitializeCompletedIntroRoom(1, 0x86, clearEntities: false);
            CompareHeartPiecePickup(this, pieces);
        }
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            foreach (byte pieces in new byte[] { 0, 3 })
            {
                s.Save.SetRoomFlag(0, 0xd8, OracleSaveData.RoomFlagItem, false);
                s.DebugTravel(0, 0xd8);
                CompareHeartPiecePickup(root, pieces);
                s.DebugTravel(4, 0x0a);
                s.DebugTravel(0, 0xd8);
                new ApplicationValidationFixture(root).Step(3, Vector2.Zero);
                FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), "Seasons $0:$d8 must stay collected on re-entry.");
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateAgesHeartPieceProducerRom()
    {
        foreach (bool collected in new[] { false, true })
        foreach (bool full in new[] { false, true })
        {
            InitializeCompletedIntroRoom(1, 0x86, clearEntities: false);
            _saveData.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlagItem, collected);
            LoadValidationRoom(1, 0x86);
            _player.WarpTo(new(80, 90));
            var producer = _entities.EntityAdapters<StaticTreasureProducerRoomEntity>().Single();
            int parent = _entities.InteractionSlots.RequireIndex(producer);
            int parentAt = 0xd040 + (parent << 8);
            var native = new BraceletRom(_currentRoom, _player.Position, ObjectDirection.Up, _inventory.ActiveRing);
            native.LoadSave(_saveData);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveGroup"), 1);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveRoom"), 0x86);
            native.SetNativeByte(_runtimeState.FieldAddress("wDisabledObjects"), 2);
            native.SetResidentObjectGraphics(1, 0x5f);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(1, 0x86));
            FailIf(native[parentAt + 1] != 0xdc || native[parentAt + 2] != 7,
                "Ages Heart Piece source producer slot differs at room publication.");
            var physical = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][parent].fields;
            foreach (var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                FailIf(!physical.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[parentAt+offset],
                    $"Actual room-parser producer {field} {value}/{native[parentAt+offset]}.");
            if (full)
                while (_entities.InteractionSlotAvailable)
                {
                    var effect = new StationaryDebrisEffect();
                    effect.Initialize(AgesGameContent.AssetRoot, new(24, 24), 0);
                    var filler = new InteractionSlotValidationEntity(effect, static _ => {});
                    _entities.AddEntity(filler);
                    int at = 0xd040 + (_entities.InteractionSlots.RequireIndex(filler) << 8);
                    native[at] = 1;
                    native[at + 1] = 0x48;
                    native[at + 4] = 1;
                }
            _runtimeState.SetField("wDisabledObjects", 2);
            StepGameplayUpdates(1, Vector2.Zero);
            native.AdvanceInteractions(_entities.FrameCounter);
            int nativeSlot = Enumerable.Range(0, 16).FirstOrDefault(slot =>
                native[0xd040 + (slot << 8)] != 0 && native[0xd041 + (slot << 8)] == 0x60, -1);
            var child = _entities.Entities<GroundTreasurePickup>().SingleOrDefault();
            bool expected = !collected && !full;
            FailIf(!producer.Finished || native[parentAt] != 0 ||
                ReferenceEquals(_entities.InteractionSlots.At(parent), producer) ||
                (child is not null) != expected || (nativeSlot >= 0) != expected ||
                child is not null && _entities.InteractionSlot(child) != nativeSlot,
                $"Ages $dc:$07 producer admission differs, collected={collected}, full={full}.");
        }
    }

    private static void CompareHeartPiecePickup(GameRoot root, byte pieces)
    {
        var save = root._saveData;
        var inventory = root._inventory;
        var memory = root._entities.RuntimeState;
        var dialogue = root._scene.Dialogue;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        bool ages = save.Game == OracleGame.Ages;
        byte group = (byte)(ages ? 1 : 0), room = (byte)(ages ? 0x86 : 0xd8);
        const byte x = 0x78;
        byte y = (byte)(ages ? 0x28 : 0x18);
        int completion = ages ? 0x0049 : 0x0024;
        int health = ages ? 0xc6aa : 0xc6a2, maxHealth = health + 1, count = health + 2;
        int flags = (ages ? 0xc800 : 0xc700) + room, disabled = ages ? 0xcc8a : 0xcca4;
        int maturity = ages ? 0xc65f : 0xc65c;
        string where = $"{save.Game} ${group:x}:${room:x2} starting with {pieces} pieces";
        save.SetTextSpeed(4);
        dialogue.MessageSpeed = save.TextSpeed;
        save.WriteField("wNumHeartPieces", pieces);
        save.WriteField("wLinkHealth", 4);
        inventory.EquipA(0);
        inventory.EquipB(0);
        link.WarpTo(new(x, y));
        int initialMax = inventory.MaxHealthQuarters;
        var native = new DialogueRom(save);
        native[ages ? 0xcc2d : 0xcc49] = group;
        native[ages ? 0xcc30 : 0xcc4c] = room;
        native[0xd00b] = y;
        native[0xd00d] = x;
        if (ages)
        {
            native.AddNpc(2, 0x58, 2, 0x48, 0x38);
            native.AddNpc(3, 0xdc, 7, x, y);
        }
        else
        {
            native.AddNpc(2, 0x6b, 0x0a, x, y);
            native.AddNpc(3, 0x8a, 4, 0x48, 0x58);
        }
        int parentSlot = ages ? 3 : 2;
        var producer = root._entities.EntityAdapters<StaticTreasureProducerRoomEntity>().Single();
        FailIf(root._entities.InteractionSlots.RequireIndex(producer) != parentSlot ||
            root._entities.Entities<GroundTreasurePickup>().Any(),
            $"{where}: the producer must own the source slot before its first native visit.");
        bool sawPiece = false, sawContainer = false;
        int? text = null;
        for (int update = 1; update <= 600; update++)
        {
            bool tap = sawPiece && update % 4 == 0;
            string[] buttons = tap ? ["attack"] : [];
            // Dictionary lookups reuse wTextIndex. Capture each message at the handoff.
            text = native.AdvanceTalkInteractions(tap ? 1 : 0) ?? text;
            if (!native.Active) text = null;
            else if (!sawContainer && native[maxHealth] > initialMax) text = native.Word(0xcba2) - 0x400;
            app.Step(1, Vector2.Zero, buttons, buttons);
            if (update == 1)
            {
                var pickup = root._entities.Entities<GroundTreasurePickup>().Single();
                int actualSlot = root._entities.InteractionSlot(pickup);
                int address = 0xd040 + (actualSlot << 8);
                FailIf(!producer.Finished || native[0xd040 + (parentSlot << 8)] != 0 ||
                    native[address + 1] != InteractionId.Treasure || native[address + 4] != 1 ||
                    pickup.State != PickupState.Spawning,
                    $"{where}: producer did not allocate and initialize the native child in the same slot visit.");
            }
            int? actual = dialogue.IsOpen ? dialogue.SourceTextId : null;
            bool item = (native[flags] & OracleSaveData.RoomFlagItem) != 0;
            bool held = (native[disabled] & 1) != 0;
            bool locked = (memory.ReadField("wDisabledObjects") & 1) != 0;
            FailIf(inventory.HeartPieces != native[count] || inventory.MaxHealthQuarters != native[maxHealth] ||
                save.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem) != item ||
                actual != text || locked != held || inventory.HealthQuarters != native[health] ||
                dialogue.HeartPieceDisplayTimer != native.Text(0xd0ea) || save.GashaMaturity != native.Word(maturity),
                $"{where}, update {update}: " +
                $"pieces {inventory.HeartPieces}/{native[count]}, max {inventory.MaxHealthQuarters}/{native[maxHealth]}, " +
                $"flag {save.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem)}/{item}, " +
                $"text {actual:x4}/{text:x4}, lock {locked}/{held}, health {inventory.HealthQuarters}/{native[health]}, " +
                $"timer {dialogue.HeartPieceDisplayTimer}/{native.Text(0xd0ea)}, maturity {save.GashaMaturity}/{native.Word(maturity)}.");
            sawPiece |= text == 0x0017;
            sawContainer |= text == completion;
            if (sawPiece && !native.Active && !held) break;
        }
        FailIf(!sawPiece || sawContainer != (pieces == 3) || dialogue.IsOpen || link.IsHoldingItemTwoHands ||
            inventory.HeartPieces != (pieces + 1) % 4 || inventory.MaxHealthQuarters != initialMax + (pieces == 3 ? 4 : 0) ||
            !save.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem),
            $"{where} must finish TX_0017, award one container via TX_{completion:x4} only on the fourth piece and release Link.");
    }
}
