
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareCompanionDrawOrder(Node2D companion, Player link, byte companionVisible, byte linkVisible, string context)
    {
        // earlier OAM entries win. Link ($d0) precedes the companion ($d1) in the same bucket.
        bool linkInFront = link.ZIndex > companion.ZIndex ||
            (link.ZIndex == companion.ZIndex && link.GetIndex() > companion.GetIndex());
        FailIf(linkInFront != ((linkVisible & 3) <= (companionVisible & 3)),
            $"{context}: native D0/D1 visible=${linkVisible:x2}/${companionVisible:x2}, Godot Z={link.ZIndex}/{companion.ZIndex}, Link in front={linkInFront}.");
    }

    [Godot.IgnoreMember]
    private void ValidateCompanionMountRom()
    {
        // drawAllSpritesUnconditionally clears each consumed entry's low byte
        // but leaves its object page in wObjectsToDraw. Read bucket 1 in OAM order.
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var renderer = new FrontendRom(game);
            foreach (int slot in new[] { 0xd000, 0xd100, 0xd240 })
            {
                renderer[slot] = 1;
                renderer[slot + 0x1a] = 0xc1;
            }
            renderer.Call(game == OracleGame.Ages ? 0x0da2 : 0x0d7e, 0);
            FailIf(renderer[0xc521] != 0xd2 || renderer[0xc523] != 0xd0 || renderer[0xc525] != 0xd1,
                $"{game}: equal-priority interaction, Link and companion queue pages were ${renderer[0xc521]:x2}, ${renderer[0xc523]:x2}, ${renderer[0xc525]:x2}.");
        }
        int hostCase2 = 0;
        foreach (int id in new[] { 0x0b, 0x0c, 0x0d })
        foreach (int cancel in new[] { 0, 1, 2 })
        foreach (bool batched in RomHostSchedules(hostCase2++))
        {
            ReinitializeGameplayForValidation(); PrepareCompanionFidelityRoom(); _entities.Clear();
            Vector2 position = new(72, 64);
            var actor = SpawnFidelityCompanion(id, position);
            _player.WarpTo(position + new Vector2(0, 8));
            var rom = new CompanionRom(id, position, 2, _currentRoom);
            rom.WaitForMount(_player.PrecisePosition);
            rom[0xd01a] = 0xc1; // ordinary Link after linkState0.
            int saveWrites = SaveWriteRequests;
            int update = 0;
            int previousAir = 0;
            bool finalized = false;
            void Compare(Vector2 movement, byte buttons)
            {
                rom.Update(CompanionMovement.AngleForInput(movement), buttons); update++;
                FailIf(_runtimeState.SpecialObjectSlotState != rom[0xd104],
                    $"Companion ${id:x2} mount/dismount update {update}: state ${_runtimeState.SpecialObjectSlotState:x2}, ROM ${rom[0xd104]:x2}.");
                FailIf(_runtimeState.ReadField("wDisableWarpTiles") != rom[0xcc90] ||
                    _runtimeState.ReadField("wWarpsDisabled") != rom[0xcc6e],
                    $"Companion ${id:x2} mount/dismount update {update} warp locks " +
                    $"{_runtimeState.ReadField("wDisableWarpTiles")}/{_runtimeState.ReadField("wWarpsDisabled")}, ROM {rom[0xcc90]}/{rom[0xcc6e]}.");
                if (id == SpecialObjectId.Ricky)
                {
                    CompareCompanionDrawOrder(actor.Node, _player, rom[0xd11a], rom[0xd01a], $"Ages Ricky mount/dismount update {update}");
                    FailIf(_runtimeState.ReadWramByte(0xd105) != rom[0xd105],
                        $"Ricky mount/dismount update {update}: substate ${_runtimeState.ReadWramByte(0xd105):x2}, ROM ${rom[0xd105]:x2}.");
                }
                bool riding = rom[0xcc2c] == 0xd1;
                finalized |= riding;
                if (!riding && rom[0xd001]==0 && rom[0xd004]==1 &&
                    (rom[0xcc5c]==0x81 || finalized && rom[0xcc5c]==0x82 || previousAir != 0 && rom[0xcc5c]==0))
                {
                    var physical = TasObjectSlots.CaptureSlot(_gameplaySession!,_player,true, "special", 0);
                    foreach(var (field,offset) in new (string,int)[] { ("var33",0x33),("visible_flags",0x1a),("collision_type",0x24) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[0xd000+offset],
                            $"Dismounted companion Link's actual retained {field} differs at update {update}: sampled={value ?? "missing"} clone={_runtimeState.ReadWramByte(0xd000+offset):x2} rom={rom[0xd000+offset]:x2} visibilityPublished={_player.NativeLinkVisibilityPublished} id={_player.NativeDispatchId} state={_player.NativeDispatchState}.");
                }
                previousAir = rom[0xcc5c];
                if (finalized)
                    foreach (int address in new[] { 0xd100, 0xd101, 0xd108, 0xd10a, 0xd10b, 0xd10c, 0xd10d })
                        FailIf(_runtimeState.ReadWramByte(address) != rom[address],
                            $"Companion ${id:x2} mount/dismount update{update}: native slot byte${address:x4} differs.");
                FailIf(_runtimeState.ReadField("wLinkInAir") != rom[0xcc5c],
                    $"Companion ${id:x2} mount/dismount update{update}: native air flags {_runtimeState.ReadField("wLinkInAir"):x2}/{rom[0xcc5c]:x2}.");
                FailIf(_player.CompanionRideActive != riding || _player.CompanionJumpActive != (rom[0xcc5c] != 0) ||
                    _player.Position != rom.LinkPixels,
                    $"ROM companion ${id:x2} mount update {update}: native ride={riding}, air=${rom[0xcc5c]:x2}, pos={rom.LinkPixels}; runtime ride={_player.CompanionRideActive}, air={_player.CompanionJumpActive}, pos={_player.Position}.");
                if (_player.CompanionJumpActive)
                    FailIf(_player.NativeDispatchAngle(1) != rom[0xd009] ||
                        _player.NativeDispatchSpeed(1) != rom[0xd010],
                        $"Companion ${id:x2} locked arc update {update}: physical motion differs from native.");
                FailIf(_saveData.ReadWramByte(0xc638) != rom[0xc638] ||
                    _saveData.ReadWramByte(0xc639) != rom[0xc639] || SaveWriteRequests != saveWrites,
                    $"Companion ${id:x2} mount update {update}: live save bytes $c638/$c639 must match native mounting without committing a file.");
            }
            void Step(int count, Vector2 movement = default, bool dismount = false, bool blocked = false)
            {
                int frame = 0;
                _runtimeState.SetWramByte(0xcc98, blocked ? (byte)1 : (byte)0);
                StepGameplayUpdates(count, movement, dismount ? ["item"] : [], dismount ? ["item"] : [], batched,
                    () =>
                    {
                        rom[0xcc98] = blocked ? (byte)1 : (byte)0;
                        Compare(movement, dismount && frame++ == 0 ? (byte)2 : (byte)0);
                        FailIf(_runtimeState.ReadWramByte(0xcc98) != 0, "Mount signal must clear after the companion pass.");
                        if (blocked) _runtimeState.SetWramByte(0xcc98, 1);
                    });
            }
            Step(3, blocked: true);
            if (cancel != 0)
            {
                Step(5);
                if (cancel == 2) { _player.BeginCarriedObjectPose(); rom[0xcc5a] = 1; }
                Step(35, blocked: cancel == 1);
                FailIf(((IPlayerRideableRoomEntity)actor).LinkRiding || rom[0xd104] != 1,
                    "A mount lock during the jump must cancel the companion's mount, allowing Link's existing arc to finish.");
                if (cancel == 2) { _player.EndCarriedObjectPose(); rom[0xcc5a] = 0; }
            }
            // wDisableWarps is a different signal and must not prohibit mounting.
            _runtimeState.SetWramByte(0xccb2, 1); rom[0xccb2] = 1;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Step(35);
                FailIf(!_player.CompanionRideActive, "ROM mount fixture did not complete mounting.");
                CompareCompanionMountSaveImageRom(rom);
                Step(35, dismount: true);
                FailIf(_player.CompanionRideActive || _player.CompanionJumpActive, "ROM dismount fixture did not land.");
                Step(10, Vector2.Down);
                Step(10, Vector2.Up);
            }
        }
        GD.Print("Validated native mounting/dismounting ownership, position and airborne gates through completion, walking away and repeated mounting in individual/batched gameplay.");
    }

    [Godot.IgnoreMember]
    private void ValidateCompanionMovementGameplayRom()
    {
        CompareCompanionBarrierRom();
        CompareCompanionBarrierDirectionsRom();
        CompareCompanionBarrierInitializationRom();
        CompareCompanionPlacementCapacityRom();
        int hostCase1 = 0;
        foreach (int id in new[] { 0x0b, 0x0c, 0x0d })
        foreach (bool wall in new[] { false, true })
        foreach (bool batched in RomHostSchedules(hostCase1++))
        {
            ReinitializeGameplayForValidation(); PrepareCompanionFidelityRoom(); _entities.Clear();
            if (wall)
                for (int y = 8; y < 128; y += 16)
                    _currentRoom.SetPositionTileAndCollision(new(88, y), 0, 15, 0);
            Vector2 initial = new(72.75f, 64.25f);
            IRoomEntity actor = id switch
            {
                0x0b => _entities.Spawn<RickyCompanionRoomEntity>(new RickyCompanionSpawn(initial, 1, 0, 0x2a, Riding: true)),
                0x0c => _entities.Spawn<DimitriCompanionRoomEntity>(new DimitriCompanionSpawn(initial, 1, 0, 0x2a, Riding: true)),
                _ => _entities.Spawn<MooshCompanionRoomEntity>(new MooshCompanionSpawn(initial, 1, 0, 0x2a, Riding: true))
            };
            CompanionRuntimeState.BeginAnimalRide(_runtimeState, _saveData, id, initial, 1);
            if(id==0x0b)_runtimeState.SetWramByte(0xd139,0x10);
            var rom = new CompanionRom(id, initial, 1, _currentRoom);
            int update = 0;
            Vector2 Position() => actor switch
            { RickyCompanionRoomEntity r => r.PrecisePosition, DimitriCompanionRoomEntity d => d.PrecisePosition, MooshCompanionRoomEntity m => m.ScreenTransitionPosition, _ => throw new InvalidOperationException() };
            int Direction() => actor switch
            { RickyCompanionRoomEntity r => r.Direction, DimitriCompanionRoomEntity d => d.Direction, MooshCompanionRoomEntity m => m.Direction, _ => throw new InvalidOperationException() };
            void Step(int count, Vector2 movement)
            {
                StepGameplayUpdates(count, movement, batched: batched, afterUpdate: () =>
                {
                    rom.Update(CompanionMovement.AngleForInput(movement)); update++;
                    FailIf(Position() != rom.Position || Direction() != rom[0xd108] || _player.Position != rom.LinkPixels ||
                        OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector) != rom[0xd008],
                        $"ROM companion ${id:x2} gameplay update {update}, wall={wall}, batch={batched}: native={rom.Position}/{rom.LinkPixels}/dir{rom[0xd108]}, runtime={Position()}/{_player.Position}/dir{Direction()}.");
                    FailIf(!_player.CompanionRideActive || !((IPlayerRideableRoomEntity)actor).LinkRiding,
                        "Ground movement lost mounted Link ownership.");
                    foreach (int address in new[] { 0xd100, 0xd101, 0xd108, 0xd10a, 0xd10b, 0xd10c, 0xd10d })
                        FailIf(_runtimeState.ReadWramByte(address) != rom[address],
                            $"Companion ${id:x2} gameplay update{update}: live native byte${address:x4} differs from original object motion.");
                });
            }
            Step(1, Vector2.Zero);
            foreach (Vector2 movement in new[] { Vector2.Right, new Vector2(1, -1), Vector2.Up, new Vector2(-1, -1),
                Vector2.Left, new Vector2(-1, 1), Vector2.Down, new Vector2(1, 1) })
            {
                Step(5, movement);
                Step(1, Vector2.Zero); // reset Ricky's hop countdown; jumps are a separate contract.
            }
            _dialogue.ShowGameplayMessage("Companion ROM gate", 100); rom[0xcba0] = 1;
            Step(4, Vector2.Right);
            _dialogue.Close(); rom[0xcba0] = 0;
            Step(3, Vector2.Right);
        }
        GD.Print("Validated all companion ground movement, diagonal turn timing, wall blocking, mounted Link anchors/facing and dialogue freeze/release through individual and batched gameplay updates against native species handlers.");
    }
}
