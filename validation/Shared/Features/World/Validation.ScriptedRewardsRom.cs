namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateScriptedRewardsRom()
    {
        foreach (bool full in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0xe1);
            StepGameplayUpdates(3, Vector2.Zero);
            var worker = _entities.Entities<NpcCharacter>().Single(n => n.Record is { Id: 0x58, SubId: 0 });
            _player.WarpTo(worker.Position + Vector2.Down * 12);
            _player.Face(Vector2I.Up);
            FailIf(!_interactions.TryInteract(_player) || _dialogue.IsOpen, "Hardhat must queue A for its own slot visit.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_dialogue.IsOpen, "Hardhat native jump table yields before opening TX_1001.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(!_dialogue.IsOpen, "Hardhat must enter TX_1001 at its next native object visit.");
            _dialogue.Close();
            var hardhat = _entities.EntityAdapters<BlackTowerShovelWorkerRoomEntity>().Single().Script!;
            // the zero visit of wait 30 dispatches $de in this same call.
            for (int i = 0; i < 30; i++) hardhat.AdvanceObjectUpdate(_player);
            CompareScriptedReward(OracleGame.Ages, _entities, _player, _inventory, hardhat, worker, 0x65e2, 0x15, full);

            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.DebugTravel(3, 0x95);
                app.Step(2, Vector2.Zero);
                var leader = s.Entities.EntityAdapters<SeasonsDanceRoomEntity>().Single(actor => actor.ReadByte(0x42) == 1);
                leader.WriteByte(0x44, 5);
                leader.WriteByte(0x45, 2);
                app.Step(1, Vector2.Zero); // first win installs danceLeaderScript_boomerang.
                CompareScriptedReward(OracleGame.Seasons, s.Entities, s.Link, s.Inventory, leader.Script!, leader.Npc, 0x6645, 0x06, full);
            }
            finally { root.Free(); }
        }
        CompareDelayedTuneReward();
    }

    private void CompareDelayedTuneReward()
    {
        ReinitializeGameplayForValidation();
        LoadValidationRoom(4, 0xe1);
        var treasure = _entities.TrySpawnScriptTreasure(TreasureId.TuneOfEchoes, 0, _player, "nayruScript07:$de")
            ?? throw new InvalidOperationException("No slot for the Tune of Echoes.");
        int slot = _entities.InteractionSlot(treasure);
        var child = (GroundTreasureRoomEntity)_entities.InteractionSlots.Resolve(slot)!;
        var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
        int page = 0xd0 + slot;
        int at = page * 256 + 0x40;
        rom[0xffae] = 0x40;
        rom[0xffaf] = (byte)page;
        rom[at] = 1;
        rom[at + 1] = 0x60;
        rom[at + 2] = TreasureId.TuneOfEchoes;
        int collisions = _runtimeState.FieldAddress("wDisableLinkCollisionsAndMenu");
        int objects = _runtimeState.FieldAddress("wDisabledObjects");
        int forceState = _runtimeState.FieldAddress("wLinkForceState");
        rom[objects] = 0x80;
        _runtimeState.SetField("wDisabledObjects", 0x80);
        // initial state 0, fifteen visits in mode $06, then one visit with text still active.
        for (int visit = 0; visit < 17; visit++)
        {
            rom.Call(0x4973, bank: 9, objectPage: page);
            child.UpdateFrame(new(_player, 0, false, null), Array.Empty<RoomEntitySpawn>());
            bool obtained = (rom[0xc69a + (TreasureId.TuneOfEchoes >> 3)] & 0x20) != 0;
            FailIf((int)treasure.State != rom[at + 4] || treasure.SpawnSubstate != rom[at + 5] ||
                treasure.SpawnCounter != rom[at + 6] || _inventory.HasTreasure(TreasureId.TuneOfEchoes) != obtained ||
                _runtimeState.ReadWramByte(collisions) != rom[collisions] ||
                _runtimeState.ReadWramByte(objects) != rom[objects] || _runtimeState.ReadWramByte(forceState) != rom[forceState],
                $"Tune of Echoes $60:$25 mode $06 differs at visit {visit}, ROM state {rom[at+4]}:{rom[at+5]}, counter {rom[at+6]}.");
        }
        FailIf(!treasure.Held || !_dialogue.IsOpen, "Mode $06 must hold the tune during TX_0072.");
        _dialogue.Close();
        rom[_runtimeState.FieldAddress("wTextIsActive")] = 0;
        rom.Call(0x4973, bank: 9, objectPage: page);
        child.UpdateFrame(new(_player, 0, false, null), Array.Empty<RoomEntitySpawn>());
        FailIf(!treasure.Finished || rom[at] != 0 || _runtimeState.ReadWramByte(collisions) != rom[collisions] ||
            _runtimeState.ReadWramByte(objects) != rom[objects], "Mode $06 must delete the reward and clear both masks on text closure.");
    }

    private void CompareScriptedReward(OracleGame game, RoomEntityManager entities, Player link, InventoryState inventory,
        NpcInteractionCommandHost giver, NpcCharacter actor, int pc, int id, bool full)
    {
        bool ages = game == OracleGame.Ages;
        var rom = new LinkCollisionRom(bankedStack: true, game: game);
        var memory = entities.RuntimeState;
        if (full)
        {
            while (entities.InteractionSlotAvailable)
            {
                var effect = new StationaryDebrisEffect();
                effect.Initialize(entities.AssetRoot, new(24, 24), 0);
                entities.AddEntity(new InteractionSlotValidationEntity(effect, static _ => { }));
            }
        }
        foreach (var slot in entities.InteractionSlots.OccupiedSlots()) rom[0xd040 + slot.Index * 256] = 1;
        int giverPage = 0xd0 + entities.InteractionSlot(actor);
        int expectedSlot = entities.InteractionSlots.FindFree();
        int active = ages ? 0xffaf : 0xffad;
        rom[active - 1] = 0x40;
        rom[active] = (byte)giverPage;
        rom.Word(giverPage * 256 + 0x58, pc);
        link.SetScriptedZHigh(0xfd);
        rom[0xd004] = 1;
        rom[0xd00b] = (byte)link.Position.Y;
        rom[0xd00d] = (byte)link.Position.X;
        rom[0xd00f] = 0xfd;
        rom[0xd026] = rom[0xd027] = 6;
        void Giver()
        {
            rom[active] = (byte)giverPage;
            rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: giverPage);
            giver.AdvanceObjectUpdate(link);
        }
        Giver();
        int next = pc + 3;
        var pickup = entities.Entities<GroundTreasurePickup>().SingleOrDefault();
        FailIf(rom.Word(giverPage * 256 + 0x58) != next ||
            giver.NativeCounter1 != rom[giverPage * 256 + 0x46] || giver.NativeCounter1 != (full ? 0 : 3) ||
            inventory.HasTreasure(id) || (pickup is null) != full, $"{game} $de allocation, counter or early inventory write.");
        if (full)
        {
            Giver();
            FailIf(rom.Word(giverPage * 256 + 0x58) == next || giver.Counter != rom[giverPage * 256 + 0x46] || giver.Counter != 30 || inventory.HasTreasure(id),
                $"{game} full $de must consume the opcode and reach wait 30 on the next visit.");
            return;
        }
        int page = 0xd0 + expectedSlot;
        int at = page * 256 + 0x40;
        FailIf(entities.InteractionSlot(pickup!) != expectedSlot || pickup!.ZFixed != -3 * 256,
            $"{game} $de selected the wrong slot or Link height.");
        foreach (int offset in new[] { 0, 1, 2, 3, 0x0b, 0x0d, 0x0f })
            FailIf(memory.ReadWramByte(at + offset) != rom[at + offset], $"{game} $de child byte at ${at+offset:x4}.");
        var child = entities.InteractionSlots.Resolve(expectedSlot) as GroundTreasureRoomEntity
            ?? throw new InvalidOperationException($"{game} $de child is absent.");
        var origin = link.Position;
        void VisitChild()
        {
            rom[active] = (byte)page;
            rom.Call(ages ? 0x4973 : 0x4000, bank: 9, objectPage: page);
            child.UpdateFrame(new(link, 0, false, null), Array.Empty<RoomEntitySpawn>());
            bool obtained = (rom[(ages ? 0xc69a : 0xc692) + (id >> 3)] & 1 << (id & 7)) != 0;
            FailIf((int)pickup.State != rom[at + 4] || inventory.HasTreasure(id) != obtained,
                $"{game} $60 state or collection differs at ROM state ${rom[at+4]:x2}.");
        }
        VisitChild();
        link.WarpTo(origin + Vector2.Right * 40);
        rom[0xd00d] += 40;
        VisitChild();
        for (int i = 0; i < 3; i++)
        {
            Giver();
            FailIf(giver.NativeCounter1 != rom[giverPage * 256 + 0x46], $"{game} $de resume visit {i+1}.");
        }
        link.WarpTo(origin);
        rom[0xd00d] -= 40;
        memory.SetField("wScrollMode", 1);
        rom[memory.FieldAddress("wScrollMode")] = 1;
        VisitChild();
        FailIf(!inventory.HasTreasure(id), $"{game} returning to the treasure must collect it.");
    }
}
