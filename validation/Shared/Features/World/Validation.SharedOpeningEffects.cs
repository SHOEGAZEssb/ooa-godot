
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CheckSharedOpeningEffects(FrontendValidationRoot root,bool batched)
    {
        var rooms=root._gameplaySession!.Rooms;
        var entities=root._gameplaySession!.Entities;
        var player=root._scene.Player;
        var memory=rooms.RuntimeState;
        var app=new ApplicationValidationFixture(root);
        try
        {
            player.BeginCutsceneControl();
            foreach(int id in new[]{5,8})
            foreach(string mode in new[]{"normal","text","freeze"})
            foreach(int subid in id==5 ? new[]{0,0x80,1,0x81} : new[]{0})
            {
                entities.Clear();
                var sounds=root._sound.AttachPlayRequestAudit();
                int rng=entities.Random.Calls;
                RoomEntitySpawn request=id==5?new PuzzlePuffSpawn(new(72,64),
                    (subid&0x80)!=0?SoundId.MusNone:SoundId.SndPoof,Flickers:(subid&1)!=0):new KillEnemyPuffSpawn(new(72.75f,64.5f),-3);
                var actor=entities.TryCreateInteractionEntity(request)!;
                var life=(IRoomEntityLifetime)actor;
                int at=0xd040+entities.InteractionSlots.RequireIndex(actor)*256;
                var native=new BraceletRom(rooms.CurrentRoom,player.PrecisePosition,0,player.Inventory.ActiveRing,game:rooms.SaveData.Game);
                native.LoadSave(rooms.SaveData);native[0xcc2d]=(byte)rooms.ActiveGroup;
                native[at]=1;native[at+1]=(byte)id;native[at+2]=(byte)subid;native[at+0xb]=64;native[at+0xd]=72;
                if(id==8) native[at+0xf]=0xfd;
                if(mode=="text") {root._scene.Dialogue.ShowMessage("Common stationary effect eligibility.",104);native[0xcba0]=1;}
                if(mode=="freeze") {memory.SetField("wDisabledObjects",1);native.SetNativeByte(memory.FieldAddress("wDisabledObjects"),1);}
                FailIf(actor.Node.Visible || sounds.Requests.Any(sound=>sound!=SoundId.SndText),
                    "Stationary interaction effects must defer visibility and cue to their physical state-zero visit.");
                void CheckPuffSlot()
                {
                    var slot=TasObjectSlots.Capture(root._gameplaySession!,player,true).Slots["interaction"][(at-0xd040)/256];
                    foreach(var (field,offset) in new (string,int)[]{("enabled",0),("id",1),("subid",2),("state",4),
                        ("visible_flags",0x1a),("anim_counter",0x20),("anim_parameter",0x21)})
                    {
                        // State1 checks the terminal bit before decrementing
                        // the old animation counter, which has no owner then.
                        if(id==8 && field=="anim_counter" && (native[at+0x21]&128)!=0) continue;
                        FailIf(!slot.fields.TryGetValue(field,out var value)||Convert.ToInt32(value)!=native[at+offset],
                            $"Native stationary puff ${subid:x2}: {field} {value}/{native[at+offset]}.");
                    }
                    if((native[at+0x1a]&128)!=0)
                        FailIf(!slot.fields.TryGetValue("oam_flags",out var palette)||Convert.ToInt32(palette)!=native[at+0x1c],
                            $"Native stationary effect ${id:x2}:{subid:x2} actual draw palette differs.");
                    if(id==8)
                        FailIf(Convert.ToInt32(slot.fields["x_fixed"])!=native.Word(at+12) ||
                            Convert.ToInt32(slot.fields["y_fixed"])!=native.Word(at+10) ||
                            Convert.ToInt32(slot.fields["z_fixed"])!=unchecked((short)native.Word(at+14)),
                            "Kill puff must retain the original coordinate high-byte copy.");
                }
                CheckPuffSlot();
                int updates=0;
                while(!life.Finished && updates<64)
                    app.Step(1,Vector2.Zero,batched:batched,afterUpdate:()=>
                    {
                        native.AdvanceInteractions(entities.FrameCounter);updates++;
                        bool alive=!life.Finished;
                        int parameter=actor.Node is KillEnemyPuffEffect kill?kill.AnimationParameter:((StationaryDebrisEffect)actor.Node).CurrentParameter;
                        FailIf(alive!=(native[at]!=0) || alive &&
                            (actor.Node.Visible!=((native[at+0x1a]&128)!=0) || parameter!=native[at+0x21]) ||
                            !sounds.Requests.Where(sound=>sound!=SoundId.SndText).SequenceEqual(native.Sounds) || entities.Random.Calls!=rng ||
                            entities.RoomEnemyCount!=0 || entities.Entities<ItemDropEffect>().Count!=0,
                            $"{rooms.SaveData.Game}/INTERAC${id:x2}/{mode}/batch{batched}/update{updates}: alive{alive}/{native[at]!=0}, visible{(alive?actor.Node.Visible:false)}/{(native[at+0x1a]&128)!=0}, parameter{parameter}/{native[at+0x21]}, cues[{string.Join(',',sounds.Requests)}]/[{string.Join(',',native.Sounds)}], RNG{entities.Random.Calls}/{rng}, enemies{entities.RoomEnemyCount}, drops{entities.Entities<ItemDropEffect>().Count}.");
                        if(alive) CheckPuffSlot();
                        if(id==8 && updates==1)
                        {
                            var row=GeneratedTable.Load(rooms.AssetRoot+"effects/kill_enemy_puff.tsv",
                                new("kill puff native palette",GeneratedTableKeySemantics.Ordered,
                                    ["tile-base","palette","animation"],headerRequired:true)).SingleRow();
                            FailIf(row.UnsignedDecimal(1)!=(native[at+0x1b]&7),
                                "INTERAC $08 palette comes from interactionData's upper nibble, retaining native palette3.");
                        }
                    });
                FailIf(!life.Finished || id==8 && updates!=22,
                    "Stationary effects must delete after their native terminal check; INTERAC $08 lasts22 visits including state0.");
                root._scene.Dialogue.Close();memory.SetField("wDisabledObjects",0);
            }
        }
        finally {player.EndCutsceneControl();root._scene.Dialogue.Close();memory.SetField("wDisabledObjects",0);entities.Clear();}
    }
}
