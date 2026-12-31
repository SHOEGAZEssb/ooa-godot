namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedEnemyChestRom()
    {
        int fixture=0;
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
        foreach(bool collected in new[]{false,true})
        foreach(bool batched in RomHostSchedules(fixture++))
        {
            FrontendValidationRoot? frontend=null;
            try
            {
                bool seasons=game==OracleGame.Seasons;
                if(seasons)
                {
                    frontend=StartSeasonsAfterImpa(batched);
                    frontend._seasonsGameplay!.Save.SetRoomFlag(4,0x19,0x20,collected);
                    frontend._seasonsGameplay.DebugTravel(4,0x19);
                }
                else
                {
                    ReinitializeGameplayForValidation();
                    _saveData.SetRoomFlag(4,0x65,0x20,collected);LoadValidationRoom(4,0x65);
                }
                GameRoot host=frontend is null?this:frontend;
                var session=frontend?._seasonsGameplay;
                var rooms=seasons?session!.Rooms:_rooms;
                var entities=seasons?session!.Entities:_entities;
                var player=seasons?session!.Link:_player;
                var save=seasons?session!.Save:_saveData;
                var memory=seasons?session!.Memory:_runtimeState;
                var sound=seasons?session!.Sound:_sound;
                var dialogue=seasons?session!.Dialogue:_dialogue;
                var room=rooms.CurrentRoom;
                int packed=seasons?0x57:0x58;
                var chest=entities.Entities<EnemyClearChestRoomEntity>().Single();
                if(seasons)FailIf(entities.Entities<StalfosCharacter>().Count!=4 || entities.RoomEnemyCount!=4 ||
                    entities.EntityAdapters<DungeonDoorRoomEntity>().Count()!=2 || chest.Position!=new Vector2(120,88),
                    "The $4:19 native root must construct four Stalfos, two shutters and its $57 map-chest watcher.");
                // isolate the chest's source gate inputs after proving root construction.
                // Enemy AI/death timing and door scripts have separate ROM fixtures.
                foreach(var other in entities.EntityAdapters<IRoomEntity>().Where(actor=>!ReferenceEquals(actor,chest)).ToArray())
                    entities.RetireEntity(other);
                player.WarpTo(chest.Position+new Vector2(0,24));player.BeginCutsceneControl();
                FailIf((seasons?session!.Collision:_collision).Collides(player.Position),"Enemy-chest fixture must start on actual floor.");
                entities.SetNativeRoomEnemyCount(1);
                int address=((0xd0+entities.InteractionSlots.RequireIndex(chest))<<8)|0x40;
                var native=new BraceletRom(room,player.PrecisePosition,0,seasons?session!.Inventory.ActiveRing:_inventory.ActiveRing,game:game);
                native.LoadSave(save);
                // room identity belongs to RoomSession; these raw WRAM bytes
                // are inputs for the native reference, not a second port owner.
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"),(byte)rooms.ActiveGroup);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"),(byte)room.Id);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"),(byte)rooms.CurrentDungeonIndex);
                native.SetNativeByte(memory.FieldAddress("wScrollMode"),memory.ReadField("wScrollMode"));
                native.SetNativeByte(memory.FieldAddress("wNumEnemies"),1);
                native.SetNativeByte(address,1);native.SetNativeByte(address+1,0x12);native.SetNativeByte(address+2,2);
                native.SetNativeByte(address+0x0b,(byte)chest.Position.Y);native.SetNativeByte(address+0x0d,(byte)chest.Position.X);
                // refreshObjectGfx scans physical identity even for this invisible
                // script controller, but it never loads a missing header.
                int headers=memory.FieldAddress("wLoadedObjectGfx");
                byte chestHeader=InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.DungeonStuff,2);
                entities.ObjectGraphics.ClearResidentHeaders();
                for(int offset=0;offset<16;offset++) native.SetNativeByte(headers+offset,0);
                native.RefreshObjectGraphics();
                entities.ObjectGraphics.RefreshRoomOwners([chest],scanDeclared:true);
                FailIf(Enumerable.Range(0,16).Any(offset=>memory.ReadWramByte(headers+offset)!=native.ReadNativeByte(headers+offset)),
                    $"{game}: refresh must not load a missing invisible interaction header.");
                native.SetNativeByte(headers+4,chestHeader);memory.SetWramByte(headers+4,chestHeader);
                native.RefreshObjectGraphics();
                entities.ObjectGraphics.RefreshRoomOwners([chest],scanDeclared:true);
                FailIf(native.ReadNativeByte(headers+5)!=1 || memory.ReadWramByte(headers+5)!=1,
                    $"{game}: refresh must re-lease a resident invisible interaction header.");
                native.ClearSounds();sound.AttachPlayRequestAudit();sound.ClearPlayRequestAudit();
                var app=new ApplicationValidationFixture(host);
                int updates=0;
                void Step(int count=1)=>app.Step(count,Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    native.AdvanceInteractions(entities.FrameCounter);updates++;
                    bool deleted=native.ReadNativeByte(address)==0;
                    if(!deleted)
                    {
                        var gameplay=seasons?session!.Engine!:host._gameplaySession!;
                        var captured=TasObjectSlots.Capture(gameplay,player,true).Slots["interaction"][entities.InteractionSlots.RequireIndex(chest)];
                        foreach(var (field,value) in new (string,int)[] {
                            ("enabled",native.ReadNativeByte(address)), ("id",native.ReadNativeByte(address+1)),
                            ("subid",native.ReadNativeByte(address+2)), ("state",native.ReadNativeByte(address+4)),
                            ("counter1",native.ReadNativeByte(address+6)),
                            ("x_fixed",native.Word(address+0x0c)), ("y_fixed",native.Word(address+0x0a)) })
                            FailIf(!captured.fields.TryGetValue(field,out object? actual) || actual is null || Convert.ToInt32(actual)!=value,
                                $"{game}: native enemy chest {field} differs at update {updates}.");
                        if(chest.NativeRadii is not null)
                            FailIf(Convert.ToInt32(captured.fields["collision_radius_y"])!=native.ReadNativeByte(address+0x26) ||
                                Convert.ToInt32(captured.fields["collision_radius_x"])!=native.ReadNativeByte(address+0x27),
                                $"{game}: actual enemy chest pushout radii differ.");
                    }

                    FailIf(chest.Finished!=deleted || !deleted && chest.Counter!=native.ReadNativeByte(address+6) ||
                        room.Layout[packed]!=native.ReadNativeByte(0xcf00+packed),
                        $"{game}/collected{collected}/batch{batched}/update{updates}: enemy chest counter/deletion/tile differs: counter{chest.Counter}/{native.ReadNativeByte(address+6)}, deleted{chest.Finished}/{deleted}, tile${room.Layout[packed]:x2}/${native.ReadNativeByte(0xcf00+packed):x2}.");
                    foreach(int cue in new[]{SoundId.SndSolvePuzzle,SoundId.SndPoof})
                        FailIf(sound.PlayRequestsFor(cue)!=native.Sounds.Count(value=>value==cue),
                            $"{game}/update{updates}: enemy chest cue${cue:x2} differs.");
                });
                Step(3);
                if(collected)
                {
                    FailIf(!chest.Finished,"An opened chest's $12:$02 watcher must delete in its first state-zero update.");
                    continue;
                }
                FailIf(chest.Counter!=0 || sound.PlayRequestsFor(SoundId.SndSolvePuzzle)!=0,
                    "A live enemy count must keep the chest script at checknoenemies.");
                entities.SetNativeRoomEnemyCount(0);native.SetNativeByte(memory.FieldAddress("wNumEnemies"),0);
                Step(4); // checknoenemies, playsound, createpuff, wait30 each yield.
                FailIf(chest.Counter!=30 || sound.PlayRequestsFor(SoundId.SndSolvePuzzle)!=1,
                    "createChestWhenNoEnemiesScript must install wait30 on its fourth enemy-clear update.");
                dialogue.ShowMessage("Chest pause.",player.Position.Y);
                native.SetNativeByte(memory.FieldAddress("wTextIsActive"),1);Step(3);
                dialogue.Close();native.SetNativeByte(memory.FieldAddress("wTextIsActive"),0);
                memory.SetField("wDisabledObjects",2);native.SetNativeByte(memory.FieldAddress("wDisabledObjects"),2);Step(3);
                memory.SetField("wDisabledObjects",0);native.SetNativeByte(memory.FieldAddress("wDisabledObjects"),0);
                Step(29);FailIf(chest.Counter!=1 || room.Layout[packed]==0xf1,"The chest must remain hidden through wait update29.");
                // stage contact while the chest tile is still floor. The
                // final state2 update must separate Link, preserving fractions.
                var contact=chest.Position+new Vector2(0.25f,8.5f);
                player.WarpTo(contact);native.Word(0xd00c,(int)(contact.X*256));native.Word(0xd00a,(int)(contact.Y*256));
                FailIf((seasons?session!.Collision:_collision).Collides(player.Position),"Final chest contact must begin on actual floor before tile creation.");
                Step();FailIf(chest.Finished || room.Layout[packed]!=0xf1,"Wait update30 must write $f1 and yield after incstate.");
                Step();FailIf(!chest.Finished,"State2 must finish its final pushout/scriptend update.");
                FailIf(player.PrecisePosition!=new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) ||
                    player.PrecisePosition==contact,$"{game}: the final chest pushout must match native byte collision and preserve fractions: Link{player.PrecisePosition}, native{native.Word(0xd00c)/256f},{native.Word(0xd00a)/256f}.");
                Step(4);
            }
            finally {frontend?.Free();}
        }
    }
}
