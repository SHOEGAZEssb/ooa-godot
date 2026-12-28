
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void AssertNativeNpcAdmission(NpcCharacter npc, int slot, bool expected)
    {
        var native = new DialogueRom(_saveData);
        native.InitializeGameplay(_currentRoom, _random.CaptureState(), (int)_player.Position.X, (int)_player.Position.Y);
        // bank1.initializeGame copies the persistent linked-game byte to live WRAM.
        native[_runtimeState.FieldAddress("wIsLinkedGame")] = _saveData.IsLinkedGame ? (byte)1 : (byte)0;
        native.AddNpc(slot, npc.Record.Id, npc.Record.SubId, (int)npc.Position.X, (int)npc.Position.Y);
        native[0xd043 + slot * 0x100] = checked((byte)npc.Record.Var03);
        native.InitializeNpcInteractions();
        FailIf((native[0xd040 + slot * 0x100] != 0) != expected,
            $"Native NPC ${npc.Record.Id:x2}:${npc.Record.SubId:x2} state-zero admission differs from the declared stage.");
    }

    [Godot.IgnoreMember]
    private void ValidateNpcInitializationVisibility()
    {
        // clearDynamicInteractions and interactionDelete clear Object.visible. Allocation and graphics
        // setup leave bit 7 clear, so objectQueueDraw rejects even family variants until explicitly shown.
        var records = new NpcDatabase(AgesGameContent.AssetRoot).AllRecords;
        var actor = new NpcCharacter();
        var player = new Player { Position = new Vector2(0x50, 0x70) };
        AddChild(actor);
        try
        {
            foreach (NpcRecord record in records)
            {
                actor.Initialize(record, AgesGameContent.AssetRoot);
                actor.SetScriptAnimation(record.UpAnimation);
                actor.AdvanceAnimationUpdates(1);
                actor.SetActive(false);
                actor.SetActive(true);
                actor.SetFlagVisible(false);
                actor.SetFlagVisible(true);
                FailIf(!actor.Active || actor.Visible || actor.IsVisibleInTree(),
                    $"NPC {record.Group:x}:{record.Room:x2} ${record.Id:x2}:${record.SubId:x2}/v${record.Var03:x2} drew before its native visibility write.");

                // objectSetVisible80 and Link-relative draw priority both set
                // bit 7. Existing flag/script suppression must still win.
                actor.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
                FailIf(!actor.Visible || !actor.IsVisibleInTree(),
                    $"NPC ${record.Id:x2}:${record.SubId:x2} did not honor objectSetVisible80.");
                actor.SetFlagVisible(false);
                actor.UpdateDrawPriority(player.Position);
                FailIf(actor.Visible, "A native visibility write bypassed an imported deletion predicate.");
                actor.SetFlagVisible(true);
                FailIf(!actor.Visible, "Restoring an initialized NPC's flag lost its visibility.");
                actor.SetScriptVisible(false);
                actor.UpdateDrawPriority(player.Position);
                actor.SetActive(false);
                actor.SetActive(true);
                FailIf(actor.Visible, "Animation, priority or activation bypassed script hiding.");
                actor.SetScriptVisible(true);
                FailIf(!actor.Visible, "An explicit script show did not restore the initialized NPC.");
            }

            // a future interaction ID must inherit the rule without an ID list.
            NpcRecord future = records.First() with
            {
                Id = 0xff, SubId = 0xfe,
                Implementation = NpcImplementationClassification.EventOwned
            };
            actor.Initialize(future, AgesGameContent.AssetRoot);
            var deferred = new EventOwnedNpcRoomEntity(actor);
            FailIf(deferred.PrepareForScreenTransition(new List<RoomEntitySpawn>()) !=
                ScreenTransitionPresentation.Hidden || actor.Visible,
                "Preloading an unresolved event actor published its default pose.");
            for (int update = 0; update < 8; update++)
                deferred.Update(1.0 / 60.0, player);
            FailIf(actor.Visible || actor.IsVisibleInTree(),
                "Generic room updates exposed a deferred native actor.");
            actor.UpdateDrawPriority(player.Position);
            FailIf(!actor.Visible || deferred.PrepareForScreenTransition(new List<RoomEntitySpawn>()) !=
                ScreenTransitionPresentation.Visible,
                "The native initializer did not publish its resolved event actor.");
            actor.Initialize(future, AgesGameContent.AssetRoot);
            FailIf(actor.Visible, "Reusing a renderer retained its previous slot's native visibility.");
            actor.SetActive(false);
            actor.SetScriptVisible(true);
            FailIf(actor.Visible, "A script show resurrected a deleted actor.");
        }
        finally { actor.Free(); player.Free(); }
        CheckTransientNpcInitializationSlots();
        GD.Print($"Validated native visibility initialization for all {records.Count} imported NPC/family records, deferred updates, preloads, explicit show/hide and renderer reuse.");
    }

    private void CheckTransientNpcInitializationSlots()
    {
        // This room has three inactive stage variants; the original allocator
        // places them before the portal and only then runs interactionDelete.
        InitializeCompletedIntroRoom(0, 0x68, clearEntities: false);
        var native = new DialogueRom(_saveData);
        native.InitializeGameplay(_currentRoom, _random.CaptureState(), (int)_player.Position.X, (int)_player.Position.Y);
        var placements = new[] { (Id: 0x44, Sub: 2), (Id: 0x3a, Sub: 5), (Id: 0x3b, Sub: 2), (Id: 0x3c, Sub: 2) };
        for (int i = 0; i < placements.Length; i++)
        {
            int slot = i + 2;
            var (id, sub) = placements[i];
            var actor = _entities.InteractionSlots.At(slot)?.PresentationNode as NpcCharacter;
            FailIf(actor is null || actor.Record.Id != id || actor.Record.SubId != sub,
                $"Room $0:68 must allocate $d{slot:x}40 for 0x{id:x2}:0x{sub:x2} before its state-zero visit.");
            FailIf(i != 0 && (actor!.Active || actor.Visible),
                "A pending state-zero deletion may reserve a slot but must not present a rejected actor.");
            native.AddNpc(slot, id, sub, (int)actor!.Position.X, (int)actor.Position.Y);
        }
        var portal = _entities.InteractionSlots.At(6);
        FailIf(portal?.PresentationNode is not TimePortal,
            "The portal must retain the placement-order slot after the three rejected actors.");
        native.InitializeNpcInteractions();
        StepGameplayUpdates(1, Vector2.Zero);
        for (int slot = 2; slot <= 5; slot++)
        {
            bool nativeOccupied = native[0xd040 + slot * 0x100] != 0;
            FailIf(nativeOccupied != (slot == 2) || (_entities.InteractionSlots.At(slot) != null) != nativeOccupied,
                $"Room $0:68 state zero deletion at $d{slot:x}40 differs from native dispatch.");
        }
        FailIf(!ReferenceEquals(_entities.InteractionSlots.At(6), portal),
            "Deleting earlier slots must not compact the later portal's allocation.");

        LoadValidationRoom(0, 0x58);
        var rejected = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
            actor.Npc.Record is { Id: AgesInteractionId.MiscMan, SubId: 4 });
        int rejectedSlot = _entities.InteractionSlots.RequireIndex(rejected);
        native = new DialogueRom(_saveData);
        native.InitializeGameplay(_currentRoom, _random.CaptureState(), (int)_player.Position.X, (int)_player.Position.Y);
        native.AddNpc(rejectedSlot, rejected.Npc.Record.Id, rejected.Npc.Record.SubId,
            (int)rejected.Npc.Position.X, (int)rejected.Npc.Position.Y);
        FailIf(rejected.Npc.Active || rejected.Npc.Visible,
            "The $41:$04 stage variant must reserve its state-zero slot without drawing.");
        native.InitializeNpcInteractions();
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(native[0xd040 + rejectedSlot * 0x100] != 0 || _entities.InteractionSlots.At(rejectedSlot) is not null,
            "The $41:$04 stage variant must delete its slot on the same first visit as the ROM.");

        // The past shooting-gallery approach allocates Impa and Nayru even
        // before their story flags permit them to survive state zero.
        LoadValidationRoom(1, 0x58);
        native = new DialogueRom(_saveData);
        native.InitializeGameplay(_currentRoom, _random.CaptureState(), 0x38, 0x58);
        native[0xcc2c] = 0xd0; // wLinkObjectIndex
        var pastActors = new[] { (Id: 0x44, Sub: 4), (Id: 0x4f, Sub: 2), (Id: 0x36, Sub: 0x0d) };
        for (int i = 0; i < pastActors.Length; i++)
        {
            int slot = i + 2;
            var actor = _entities.InteractionSlots.At(slot)?.PresentationNode as NpcCharacter;
            FailIf(actor is null || actor.Record.Id != pastActors[i].Id || actor.Record.SubId != pastActors[i].Sub,
                $"Room $1:58 did not reserve $d{slot:x}40 before the first state-zero dispatch.");
            native.AddNpc(slot, pastActors[i].Id, pastActors[i].Sub, (int)actor!.Position.X, (int)actor.Position.Y);
        }
        _player.WarpTo(new Vector2(0x38, 0x58));
        native.InitializeNpcInteractions();
        StepGameplayUpdates(1, Vector2.Zero);
        for (int slot = 2; slot <= 4; slot++)
            FailIf((native[0xd040 + slot * 0x100] != 0) != (_entities.InteractionSlots.At(slot) is not null),
                $"Room $1:58 state-zero slot $d{slot:x}40 differs from the original.");

        var hobo = (NpcRoomEntity)_entities.InteractionSlots.At(2)!;
        for (int tick = 0; tick < 3; tick++)
        {
            native.InitializeNpcInteractions();
            hobo.UpdateFrame(new(_player, tick, false, null), Array.Empty<RoomEntitySpawn>());
        }
        // Compare the actor's own update, not a destination-blocking shortcut.
        foreach (var point in new[] { new Vector2(0x3f, 0x53), new Vector2(0x51, 0x3f), new Vector2(0x34, 0x48) })
        {
            _player.WarpTo(point + new Vector2(0.25f, 0.5f));
            native[0xd00a] = 0x80; native[0xd00b] = (byte)point.Y;
            native[0xd00c] = 0x40; native[0xd00d] = (byte)point.X;
            native.InitializeNpcInteractions();
            hobo.UpdateFrame(new(_player, 0, false, null), Array.Empty<RoomEntitySpawn>());
            FailIf(_player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                $"$44:$04 did not resolve Link contact from {point} with the ROM's subpixel-preserving NPC update.");
        }

        foreach (var (room, subid) in new[] { (0x45, 1), (0x68, 2) })
        {
            LoadValidationRoom(1, room);
            var pastGuy = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                actor.Npc.Record.Id == AgesInteractionId.PastGuy && actor.Npc.Record.SubId == subid);
            int slot = _entities.InteractionSlots.RequireIndex(pastGuy);
            native = new DialogueRom(_saveData);
            native.InitializeGameplay(_currentRoom, _random.CaptureState(), 0x50, 0x58);
            native.AddNpc(slot, AgesInteractionId.PastGuy, subid, (int)pastGuy.Npc.Position.X, (int)pastGuy.Npc.Position.Y);
            FailIf(pastGuy.Npc.Active || pastGuy.Npc.Visible, $"$43:${subid:x2} drew before its rejected state-zero visit.");
            native.InitializeNpcInteractions();
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(native[0xd040 + slot * 0x100] != 0 || _entities.InteractionSlots.At(slot) is not null,
                $"$43:${subid:x2} did not release its rejected allocation on the native update.");
        }
    }

}
