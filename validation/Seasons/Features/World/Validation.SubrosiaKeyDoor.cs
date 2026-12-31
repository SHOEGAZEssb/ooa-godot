
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSubrosiaKeyDoorCheckpoint() => WithGameplayCheckpoint(OracleGame.Seasons, CheckSubrosiaKeyDoor);

    private static void CheckSubrosiaKeyDoor(FrontendValidationRoot root,bool batched)
    {
        var engine=root._gameplaySession!;
        var rooms=engine.Rooms;
        var entities=root._seasonsGameplay!.Entities;
        var player=root._scene.Player;
        var inventory=player.Inventory;
        var save=rooms.SaveData;
        var memory=rooms.RuntimeState;
        int originalGroup=rooms.ActiveGroup,originalRoom=rooms.CurrentRoom.Id;
        int datingRosa=new GlobalFlagDatabase(rooms.AssetRoot).GetId("GLOBALFLAG_DATING_ROSA");
        bool originalDate=save.HasGlobalFlag(datingRosa);
        byte originalFlags=save.GetRoomFlags(1,0x08);
        byte caveFlags=save.GetRoomFlags(4,0xf9);
        int a=inventory.EquippedA,b=inventory.EquippedB;
        int[] originalKeys=Enumerable.Range(0,16).Select(inventory.GetDungeonSmallKeys).ToArray();
        var app=new ApplicationValidationFixture(root);
        try
        {
            inventory.EquipA(0);inventory.EquipB(0);
            foreach(var fixture in new[]{
                (Dating:false,Full:false,Cancel:false,Cave:false),(Dating:true,Full:false,Cancel:false,Cave:false),
                (Dating:true,Full:true,Cancel:false,Cave:false),(Dating:true,Full:false,Cancel:true,Cave:false),
                (Dating:false,Full:false,Cancel:false,Cave:true),(Dating:true,Full:false,Cancel:false,Cave:true)})
            {
                bool dating=fixture.Dating;
                var (group,id,packed,closed,flag) = fixture.Cave ? (4,0xf9,0xa4,0x72,0x04) : (1,0x08,0x53,0xec,0x40);
                var push = fixture.Cave ? Vector2I.Down : Vector2I.Up;
                save.SetGlobalFlag(datingRosa,dating);
                save.SetRoomFlag(group,id,(byte)flag,false);
                root._seasonsGameplay.DebugTravel(group,id);entities.Clear();
                var room=rooms.CurrentRoom;
                Vector2 center=PackedPosition(packed),start=center-(Vector2)push*16+new Vector2(0.25f,0.5f);
                player.WarpTo(start);player.Face(push);
                FailIf(room.IsSolid(start) || room.GetMetatile(center)!=closed,
                    $"Seasons ${group}:${id:x2}/${packed:x2} must retain a closed door and actual approach floor.");
                app.Step(1,Vector2.Zero,batched:batched);
                var native=new BraceletRom(room,player.PrecisePosition,fixture.Cave?2:0,inventory.ActiveRing,game:OracleGame.Seasons);
                native.LoadSave(save);native.InitializeWalkingAnimation();
                native[0xcc2d]=(byte)group;native[0xcc2e]=(byte)(fixture.Cave?1:0);
                Vector2 camera=-entities.WorldToScreen(Vector2.Zero);
                native.SetNativeByte(0xffa8,unchecked((byte)(int)camera.Y));
                native.SetNativeByte(0xffaa,unchecked((byte)(int)camera.X));
                native[0xd009]=unchecked((byte)player.NativePlanarAngle);native[0xd010]=unchecked((byte)player.NativePlanarSpeed);
                foreach(string field in new[]{"wPushingAgainstTileCounter","wLinkPushingDirection","wInformativeTextsShown","wScrollMode"})
                    native.SetNativeByte(memory.FieldAddress(field),memory.ReadField(field));
                var seed=entities.Random.CaptureState();native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
                var sounds=root._sound.AttachPlayRequestAudit();int updates=0;bool filled=false;
                void Step(int count,Vector2 input=default)=>app.Step(count,input,batched:batched,afterUpdate:()=>
                {
                    native.UpdateLinkItems(entities.FrameCounter,input==Vector2.Up?0x40:input==Vector2.Down?0x80:0,interactions:true);
                    string context=$"Seasons/${group}:${id:x2}/date{dating}/full{fixture.Full}/batch{batched}/update{++updates}";
                    FailIf(player.PrecisePosition!=new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) ||
                        room.GetMetatile(center)!=native[0xcf00+packed] || room.GetTerrainInfo(center).Collision!=native[0xce00+packed] ||
                        save.GetRoomFlags(group,id)!=native[fixture.Cave?0xc9f9:0xc808],context+": native approach, tile or room flag differs.");
                    if (fixture.Cave)
                    {
                        // outside a dungeon, adding $10 to $f9 would corrupt unrelated room $4:09.
                        FailIf(save.GetRoomFlags(4,9)!=native[0xc909] || engine.Keys.Opening!=(native[0xd040]!=0) ||
                            engine.Keys.OpeningCounter!=native[0xd046],context+": non-dungeon flags or door animation differ.");
                        if (engine.Keys.Opening && native[0xd044] != 0)
                        {
                            var physical=TasObjectSlots.Capture(engine,player,true).Slots["interaction"][0];
                            FailIf(!physical.fields.TryGetValue("var3e", out var tile)||Convert.ToInt32(tile)!=native[0xd07e] ||
                                !physical.fields.TryGetValue("related_obj2",out var cursor)||Convert.ToInt32(cursor)!=native.Word(0xd058),
                                context+": reserved key door packed tile/script continuation differs.");
                        }
                    }
                    foreach(string field in new[]{"wPushingAgainstTileCounter","wInformativeTextsShown","wDisabledObjects","wDisableLinkCollisionsAndMenu"})
                        FailIf(memory.ReadField(field)!=native.ReadNativeByte(memory.FieldAddress(field)),context+$": {field} differs.");
                    for(int dungeon=0;dungeon<16;dungeon++)
                        FailIf(inventory.GetDungeonSmallKeys(dungeon)!=originalKeys[dungeon] ||
                            native.ReadNativeByte(memory.FieldAddress("wDungeonSmallKeys",dungeon))!=originalKeys[dungeon],context+": Rosa's door must not debit an inventory key.");
                    CompareSharedKeySprites(engine,player,entities,native,context);
                    var rng=entities.Random.CaptureState();
                    FailIf(rng.Rng1!=native[0xff94] || rng.Rng2!=native[0xff95] || rng.Calls-seed.Calls!=native.RandomCalls ||
                        !sounds.Requests.Where(cue=>cue!=SoundId.SndText).SequenceEqual(native.Sounds),context+": native cues/RNG differ.");
                });
                while(!root._scene.Dialogue.IsOpen && room.GetMetatile(center)==closed && !engine.Keys.Opening && updates<64)
                {
                    if(fixture.Full && !filled && rooms.TilePushCounter==2)
                    {
                        // real muted puffs occupy the pool at the player's checked allocation boundary.
                        while(entities.InteractionSlotAvailable)
                        {
                            var puff=entities.Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(new(24,24),SoundId.MusNone));
                            int slot=0xd040+entities.InteractionSlot(puff)*0x100;
                            native[slot]=1;native[slot+1]=5;native[slot+2]=0x80;
                            native[slot+0xb]=native[slot+0xd]=24;
                        }
                        filled=true;
                    }
                    Step(1,push);
                }
                if (fixture.Cave)
                {
                    if (dating) Step(40);
                    FailIf(root._scene.Dialogue.IsOpen==dating || room.GetMetatile(center)!=(dating?0xa0:closed) ||
                        save.HasRoomFlag(group,id,(byte)flag)!=dating || engine.Keys.Opening,
                        $"Seasons $4:f9 must require Rosa for the cave exit, date={dating}.");
                    root._scene.Dialogue.Close();
                    continue;
                }
                if(!dating)
                {
                    FailIf(!root._scene.Dialogue.IsOpen || !root._scene.Dialogue.CurrentMessage.Contains("keyhole") ||
                        rooms.InformativeTextsShown!=0x20 || save.HasRoomFlag(1,0x08,0x40),
                        "Seasons: no Rosa date must show native TX_5109 and retain the locked door.");
                    Step(3,Vector2.Up);root._scene.Dialogue.Close();native[0xcba0]=0;Step(24,Vector2.Up);
                    FailIf(root._scene.Dialogue.IsOpen || room.GetMetatile(center)!=0xec,
                        "Seasons: repeated missing-Rosa contact must preserve the shared hint suppression bit.");
                }
                else
                {
                    FailIf(room.GetMetatile(center)!=0xe8 || !save.HasRoomFlag(1,0x08,0x40) ||
                        entities.Entities<DungeonKeyUseEffect>().Count!=(fixture.Full?0:1) ||
                        fixture.Full && !filled || !fixture.Full && engine.CanCaptureDebugState,
                        "Seasons: Rosa's door must preserve its flag/tile and checked key-sprite admission.");
                    if(!fixture.Full)
                    {
                        bool rejected=false;
                        try {engine.CaptureDebugState(0);}catch(NotSupportedException){rejected=true;}
                        FailIf(!rejected,"Seasons: direct capture must reject the same live key sprite.");
                    }
                    if(fixture.Cancel)
                    {
                        root._seasonsGameplay.DebugTravel(1,0x08);
                        FailIf(entities.Entities<DungeonKeyUseEffect>().Count!=0 || !engine.CanCaptureDebugState ||
                            rooms.CurrentRoom.GetMetatile(center)!=0xe8 || !save.HasRoomFlag(1,0x08,0x40) ||
                            sounds.Requests.Count(cue=>cue==SoundId.SndOpenChest)!=1,
                            "Seasons: room reconstruction must cancel the live key sprite while retaining the opened door without replaying its cue.");
                        engine.CaptureDebugState(0).ValidateReconstruction(entities);
                        continue;
                    }
                    Step(32);Step(2,Vector2.Up);
                    FailIf(entities.Entities<DungeonKeyUseEffect>().Count!=0 || !engine.CanCaptureDebugState ||
                        sounds.Requests.Count(cue=>cue==SoundId.SndOpenChest)!=1 || !save.HasGlobalFlag(datingRosa),
                        "Seasons: the key sprite must retire, release capture admission and leave Rosa's date flag intact without repeating the door.");
                    engine.CaptureDebugState(0).ValidateReconstruction(entities);
                    root._seasonsGameplay.DebugTravel(1,0x08);
                    FailIf(rooms.CurrentRoom.GetMetatile(center)!=0xe8 || rooms.CurrentRoom.IsSolid(center),
                        "Seasons: re-entry must use the native ordered single-tile room-flag write.");
                }
            }
        }
        finally
        {
            root._scene.Dialogue.Close();save.SetGlobalFlag(datingRosa,originalDate);
            save.SetRoomFlag(1,0x08,0xff,false);save.SetRoomFlag(1,0x08,originalFlags);
            save.SetRoomFlag(4,0xf9,0xff,false);save.SetRoomFlag(4,0xf9,caveFlags);
            inventory.EquipA(a);inventory.EquipB(b);
            root._seasonsGameplay.DebugTravel(originalGroup,originalRoom);
        }
    }
}
