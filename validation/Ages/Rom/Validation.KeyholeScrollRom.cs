
namespace Oracles;

public partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownKeyholeRevealAdmissionRom()
    {
        foreach (bool opened in new[]{false,true})
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(0,0x0a,OracleSaveData.RoomFlag80,opened);
            LoadValidationRoom(0,0x0a); _entities.Clear();
            _player.WarpTo(new(120,72));
            var database=new KeyholeControllerDatabase(AgesGameContent.AssetRoot);
            FailIf(!database.TryGet(0,0x0a,out var source),"Original Crown keyhole placement missing.");
            var controller=new KeyholeControllerRoomEntity(source,_saveData,_rooms);
            _entities.AddEntity(controller);
            int address=0xd040+_entities.InteractionSlots.RequireIndex(controller)*0x100;
            var rom=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,120,72);
            rom[address]=1; rom[address+1]=(byte)source.Id; rom[address+2]=(byte)source.SubId;
            rom[address+0x0b]=(byte)source.Position.Y; rom[address+0x0d]=(byte)source.Position.X;
            int tick=_entities.FrameCounter;
            void Visit(byte mode)
            {
                _runtimeState.SetField("wScrollMode",mode); rom[0xcd00]=mode;
                _entities.UpdateNativeInteractionPass(_player,++tick);
                rom.AdvanceInteractions(tick);
                bool alive=rom[address]!=0;
                if (alive)
                {
                    var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][(address-0xd040)/256];
                    foreach (var (field, offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[address+offset],
                            $"Crown keyhole native {field} differs at scroll mode {mode}.");
                }
                FailIf((_entities.InteractionSlots.Resolve((address-0xd040)/256)==controller)!=alive ||
                    controller.Finished==alive || alive && controller.Initialized!=(rom[address+4]!=0),
                    $"Crown keyhole $90:$11, opened={opened}, scroll mode {mode}: native initialization/retirement differs.");
            }
            Visit(2); Visit(2); Visit(4); Visit(8);
            FailIf(controller.Initialized||controller.Finished,
                "Pending Crown controller must survive every reveal mode without ordinary-room bit.");
            Visit(1);
            FailIf(controller.Initialized==opened||controller.Finished!=opened,
                "Ordinary room visit must initialize or retire Crown based on original room flag.");
            _entities.Clear();
        }
    }

    private void CompareKeyholeScrollRom()
    {
        var database = new KeyholeControllerDatabase(AgesGameContent.AssetRoot); int fixture = 0;
        foreach (var row in new[] { (Group:0,Room:0x0a), (Group:1,Room:0x0e), (Group:1,Room:0xa5), (Group:0,Room:0x5c) })
        foreach (bool completed in new[] { false,true })
        foreach (bool batch in RomHostSchedules(fixture++))
        {
            ReinitializeGameplayForValidation();
            // deliberately oppose the source record's room flag and the live
            // destination flag. getThisRoomFlags reads active room identity.
            _saveData.SetRoomFlag(row.Group,row.Room,OracleSaveData.RoomFlag80,!completed);
            _saveData.SetRoomFlag(4,0xa6,OracleSaveData.RoomFlag80,completed);
            LoadValidationRoom(4,0xa5); _entities.Clear();
            _inventory.EquipA(0); _inventory.EquipB(0);
            _player.WarpTo(new(220.25f,88.5f)); _player.Face(Vector2I.Right);
            FailIf(_collision.Collides(_player.Position),"Keyhole scroll fixture must approach the original room$4:$a5 exit floor.");
            var seed = _random.CaptureState();
            var rom = new SomariaRom(_saveData,seed,_currentRoom,1,220,88);
            rom.Word(0xd00a,88*256+128); rom.Word(0xd00c,220*256+64);
            rom.InitializeLinkGameplay(); rom.InitializeLinkWalkingAnimation();
            StepSomariaMotionRom(rom,9,batch,8);
            FailIf(!database.TryGet(row.Group,row.Room,out var source),"Expected one of the original placed keyhole controllers.");
            // declare a pending outgoing owner after the final object pass.
            // Incoming parsing and scroll coordinates have separate coverage.
            var controller = new KeyholeControllerRoomEntity(source,_saveData,_rooms);
            _entities.AddEntity(controller);
            rom[0xd240] = 1; rom[0xd241] = (byte)source.Id; rom[0xd242] = (byte)source.SubId;
            rom[0xd24b] = (byte)source.Position.Y; rom[0xd24d] = (byte)source.Position.X;
            FailIf(!_rooms.TryGetNeighbor(Vector2I.Right,out int target) || target != 0xa6,
                "Keyhole cancellation must use imported adjacency$4:$a5 -> $4:$a6.");
            _transitions.BeginValidationScroll(_player,Vector2I.Right,target);
            rom.SetOutgoingInteractions(); rom[0xcd00] = 8; rom[0xcc30] = 0xa6;
            var sounds = _sound.AttachPlayRequestAudit(); int update = 0;
            void Step(int count = 1) => Application.StepLogicalUpdates(count,Vector2.Zero,batched:batch,afterUpdate:() => {
                rom.AdvanceInteractions(_entities.FrameCounter);
                if (!_transitions.ScrollActive) rom.ClearOutgoingInteractions();
                bool alive = rom[0xd240] != 0;
                if (alive)
                {
                    var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][2];
                    foreach (var (field, offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[0xd240+offset],
                            $"Outgoing keyhole native {field} differs at visit {update+1}.");
                }
                update++;
                FailIf(_entities.IsOutgoingEntity(controller) != alive ||
                    _transitions.ScrollActive && (controller.Finished == alive ||
                        alive && controller.Initialized != (rom[0xd244] != 0)) || sounds.Requests.Any() || rom.Sounds.Any(),
                    $"Keyhole${source.Id:x2}:${source.SubId:x2} scroll completed={completed}, batch={batch}, update{update}: pending initialization/deletion/slot/cues differ.");
            });
            Step();
            bool crown = source.Id == 0x90 && source.SubId == 0x11;
            FailIf(controller.Initialized != (!crown && !completed) || controller.Finished != (!crown && completed),
                "Only Crown waits at scroll mode$08; other pending keyhole controllers read the destination flag$80 before setting their always-update bit.");
            Step(_transitions.ScrollTotalFrames-1);
            FailIf(_transitions.ScrollActive || _entities.IsOutgoingEntity(controller),
                "Scroll completion must release every outgoing keyhole allocation.");
        }
    }
}
