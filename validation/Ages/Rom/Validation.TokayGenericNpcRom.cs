
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTokayGenericNpcRom()
    {
        // tokay.s:@textIndices and @initSubid1f; all eight placed generic
        // variants execute the common ROM script and npcFaceLinkAndAnimate.
        foreach (bool batched in new[] { false, true })
        foreach (bool scroll in new[] { false, true })
        foreach (var row in new[] { (0,0xbd,0x12,0x0a64), (0,0xcd,0x13,0x0a65), (0,0xdd,0x14,0x0a66),
            (1,0xad,0x15,0x0a60), (1,0xbd,0x16,0x0a61), (1,0xcd,0x17,0x0a62),
            (1,0xdd,0x18,0x0a63), (1,0xaa,0x1f,0x0a6c) })
        {
            var (group,room,subid,text)=row;
            var save=OracleSaveData.CreateStandardGame(OracleGame.Ages);save.SetLinkName("Link");
            save.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);save.SetGlobalFlag(GlobalFlag.IntroDone);
            save.SetRoomFlag(1,0xaa,0x40);
            InitializeTransientSession(save);_inventory.SetScriptedEquippedItems(0,0);
            LoadValidationRoom(group,room);
            var slot=_entities.EntityAdapters<TokayNpcRoomEntity>().Single(s=>s.Npc.Record.SubId==subid);
            var actor=(TokayCharacter)slot.Npc;
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,120,104);
            int at=0xd040+_entities.InteractionSlot(actor)*256;
            native[at]=1;native[at+1]=0x48;native[at+2]=(byte)subid;
            native[at+11]=(byte)actor.Position.Y;native[at+13]=(byte)actor.Position.X;
            string source=$"Generic Tokay$48:${subid:x2} room${group:x1}:${room:x2}/batched{batched}/scroll{scroll}";
            void Compare()
            {
                // Link's position is an input to this isolated native object
                // pass, sampled after the application's player phase.
                native[0xd00b]=(byte)_player.Position.Y;native[0xd00d]=(byte)_player.Position.X;
                native.AdvanceInteractions(_entities.FrameCounter);
                FailIf(slot.NativeEnabled != native[at] || actor.NativeAngle!=native[at+9] || actor.TextId!=text ||
                    slot.Script!.NativeCounter1!=native[at+6],
                    source+": original facing, retained text or script counter differs.");
                if (actor.NativeFacingCooldownPublished)
                {
                    var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                        .Slots["interaction"][_entities.InteractionSlot(actor)].fields;
                    FailIf(fields["angle"] is not int angle || angle != native[at + 9] ||
                        fields["invincibility_counter"] is not int cooldown || cooldown != native[at + 0x2b],
                        source + ": physical facing angle/cooldown differs from native.");
                    if ((native[at+0x1a]&0x80)!=0)
                        foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c) })
                            FailIf(!fields.TryGetValue(field,out var render) || Convert.ToInt32(render)!=native[at+offset],
                                source+$": actual {field} {render}/{native[at+offset]}.");
                }
                native[0xcba0]=_dialogue.IsOpen?(byte)1:(byte)0;
            }
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:Compare);
            void Approach()
            {
                foreach (int distance in new[] { 40,32,24,20 })
                foreach (var (direction,action) in new[] { (Vector2.Up,"move_up"),(Vector2.Down,"move_down"),
                    (Vector2.Left,"move_left"),(Vector2.Right,"move_right") })
                {
                    Vector2 start=actor.Position-direction*distance;
                    if (!Enumerable.Range(0,distance-12).All(i=>
                    {
                        Vector2 p=start+direction*i;
                        return p.X>=6&&p.Y>=6&&p.X<_currentRoom.Width-6&&p.Y<_currentRoom.Height-6&&
                            !_collision.Collides(p)&&new[] { new Vector2(-5,-2),new Vector2(5,-2),new Vector2(-5,5),new Vector2(5,5) }
                            .All(o=>_currentRoom.GetTerrainInfo(p+o).Hazard==HazardType.None);
                    })) continue;
                    _player.WarpTo(start);
                    StepGameplayUpdates(distance,direction,[action],[action],batched,Compare);
                    FailIf(_collision.Collides(_player.Position)||!actor.CanTalkTo(_player),source+": real room collision approach must reach A range.");
                    return;
                }
                throw new InvalidOperationException(source+": no safe approach declared.");
            }
            if (scroll)
            {
                // The native incoming state-zero visit loads the script, but
                // never executes the state-one facing routine while scrolling.
                native[0xcd00] = 8;
                native.AdvanceInteractions(_entities.FrameCounter);
                slot.PrepareForScreenTransition(_player, new List<RoomEntitySpawn>());
                FailIf(native[at+4] != 1 || actor.NativeFacingCooldownPublished || native[at+0x2b] != 0,
                    source + ": incoming native state zero must not execute facing.");
                native[0xcd00] = 1;
                Step(1);
                FailIf(!actor.NativeFacingCooldownPublished, source + ": first regular visit must dispatch facing after scroll initialization.");
            }
            Step(3);
            FailIf(!actor.NativeFacingCooldownPublished, source + ": actual native facing visit not captured.");
            for (int repeat=0;repeat<2;repeat++)
            {
                Approach();native[at+0x31]=1;
                StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"],batched,Compare);
                FailIf(!_dialogue.IsOpen || native.Word(0xcba2)!=text+0x400 ||
                    _dialogue.CurrentMessage!=DialogueBox.PlainText(new TokayInteractionDatabase().Text(text)),
                    source+": actual A input must present the original text ID.");
                Step(3);
                _dialogue.Close();native[0xcba0]=0;Step(3);
            }
            _entities.Clear();
        }
    }
}
