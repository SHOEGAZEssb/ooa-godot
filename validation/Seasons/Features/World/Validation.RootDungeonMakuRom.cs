namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsRemoteMakuScrollAdmissionRom()
    {
        foreach(bool batched in BothRomHostSchedules)
        foreach(var (essences,alreadyAdvised) in new[]{(0,false),(2,false),(1,false),(1,true)})
        {
            var root=StartSeasonsAfterImpa(batched);
            try
            {
                var s=root._seasonsGameplay!;
                const int room=0x96,slot=0xd240,scroll=8;
                for(int bit=0;bit<8;bit++)
                    if((essences&(1<<bit))!=0)s.Inventory.GiveTreasure(TreasureId.Essence,bit);
                s.Save.SetRoomFlag(0,room,(byte)(alreadyAdvised?0xc0:0x80));
                s.LoadRoom(room,0,group:0);
                s.Link.WarpTo(new(72,88));
                var entities=s.Entities;
                entities.Clear();
                entities.BeginScreenTransition(0,s.Room,Vector2.Right*s.Room.Width,s.Link);
                s.Memory.SetField("wScrollMode",scroll);
                var native=new BraceletRom(s.Room,s.Link.Position,0,s.Inventory.ActiveRing,game:OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.SetNativeByte(0xcc49,0);native.SetNativeByte(0xcc4c,room);native.SetNativeByte(0xcd00,scroll);
                native.ParseObjectAddress(0x675d);
                FailIf(native[slot+1]!=0x22 || entities.InteractionSlots.Resolve(2) is not SeasonsRemoteMakuRoomEntity,
                    "Both parsers must allocate the remote controller in native D240 before its first visit.");
                for(int visit=1;visit<=2;visit++)
                {
                    native.AdvanceInteractions(entities.FrameCounter);
                    entities.DispatchScrollingObjects(s.Link);
                    bool alive=entities.InteractionSlots.Resolve(2) is SeasonsRemoteMakuRoomEntity;
                    FailIf(alive!=(native[slot]!=0) || (s.Memory.ReadWramByte(slot)!=0)!=(native[slot]!=0) ||
                        s.Memory.ReadWramByte(slot+4)!=native[slot+4] ||
                        s.Save.ReadField("wc6e5")!=native.ReadNativeByte(0xc6df) || s.Dialogue.IsOpen,
                        $"Scroll visit {visit}, essence bits {essences:x2}, advised {alreadyAdvised}: alive {alive}/{native[slot]!=0}, enabled {s.Memory.ReadWramByte(slot):x2}/{native[slot]:x2}, state {s.Memory.ReadWramByte(slot+4)}/{native[slot+4]}, growth {s.Save.ReadField("wc6e5")}/{native.ReadNativeByte(0xc6df)}, text {s.Dialogue.IsOpen}.");
                }
            }
            finally{root.Free();}
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsRootDungeonMakuRom() => CompareSeasonsRemoteMaku(0x96, 0x01, false, 0x1704);

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonMakuRom()
    {
        CompareSeasonsRemoteMaku(0x1d, 0x17, false, null);
        CompareSeasonsRemoteMaku(0x1d, 0x0f, false, 0x170b);
        CompareSeasonsRemoteMaku(0x1d, 0x0f, true, 0x1726);
        CompareSeasonsRemoteMaku(0x1d, 0x1f, false, 0x1710);
        CompareSeasonsRemoteMaku(0x1d, 0x1f, true, 0x172b);
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsWinterTempleMakuRom()
    {
        CompareSeasonsRemoteMaku(0x2a, 0x01, false, null, winterTemple: true, winterPower: false);
        CompareSeasonsRemoteMaku(0x2a, 0x01, false, 0x1736, winterTemple: true, winterPower: true);
    }

    private void CompareSeasonsRemoteMaku(int room, int essences, bool linked, int? advice,
        bool winterTemple = false, bool winterPower = false)
    {
        foreach(bool batched in new[]{false,true})
        {
            var root=StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                bool dancingDragon = room == 0x1d;
                int group = winterTemple ? 1 : 0;
                for (int bit = 0; bit < 8; bit++)
                    if ((essences & (1 << bit)) != 0) s.Inventory.GiveTreasure(TreasureId.Essence, bit);
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                if (!dancingDragon && !winterTemple) s.Save.SetRoomFlag(0, room, 0x80);
                if (winterTemple)
                {
                    s.Inventory.GiveTreasure(TreasureId.RodOfSeasons,7);
                    s.Save.WriteField("wObtainedSeasons",winterPower ? (byte)0x88 : (byte)0x80);
                }
                // Stage walkable floor outside the entrance, clear of the warp and walls.
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(winterTemple ? new(120,88) : dancingDragon ? new(0x38, 0x48) : new(72, 88));
                s.Link.Face(Vector2I.Up);
                FailIf(s.Collision.Collides(s.Link.Position),"The isolated Maku comparison must stand on original floor outside the entrance warp.");
                var entities=s.Entities;var maku=entities.EntityAdapters<SeasonsRemoteMakuRoomEntity>().Single();
                int at=((0xd0+entities.InteractionSlots.RequireIndex(maku))<<8)|0x40;
                var native=new BraceletRom(s.Room,s.Link.Position,0,s.Inventory.ActiveRing,game:OracleGame.Seasons);native.LoadSave(s.Save);
                native.LoadPaletteHeader(0x0f); // status strip and standard sprite palettes
                native.LoadPaletteHeader(winterTemple ? 0x59 : dancingDragon ? 0x18 : 0x10);
                native.SetNativeByte(0xcc49, (byte)group);
                native.SetNativeByte(0xcc4c, (byte)room);
                native.SetNativeByte(0xcd00, 1);
                native.SetNativeByte(0xcc01, (byte)(linked ? 1 : 0));
                int roomMusic = winterTemple ? 0x28 : 0x03; // group1Music[$2a] / group0Music[$96,$1d].
                // Direct fixture admission does not run the transition's room music selector.
                FailIf(s.Sound.SelectRoomMusic(group, room, s.Save) != roomMusic, "Remote Maku room music selection differs from the native table.");
                native.SetNativeByte(s.Memory.FieldAddress("wActiveMusic2"), (byte)roomMusic);
                int stream = winterTemple ? 0x6f11 : dancingDragon ? 0x695f : 0x675d; // bank $11 group0Map1d/96ObjectData
                native.ParseObjectAddress(stream);
                FailIf(at != 0xd240 || native[at + 1] != 0x22 || native[at + 2] != (winterTemple ? 8 : dancingDragon ? 3 : 0),
                    $"Seasons ${group:x1}:${room:x2} expected Maku at $d240, got ${at:x4}.");
                native.ClearSounds();s.Sound.AttachPlayRequestAudit();s.Sound.ClearPlayRequestAudit();
                var app=new ApplicationValidationFixture(root);int updates=0;bool sawText=false,sawLeaf=false,sawSparkle=false;
                var leafSlots = new HashSet<int>();
                bool sawLeafDeletion = false;
                bool declaredAudio=false,sawAudioAlias=false,checkAudioAlias=false;
                entities.NativeSoundAllocationAliasWritten+=(address,value)=>
                {
                    if(address!=0xc07b||sawAudioAlias)return;
                    sawAudioAlias=checkAudioAlias=true;
                    FailIf(!declaredAudio||value!=0||s.Sound.ReadNativeAllocationAlias(address)!=0,
                        "makuLeaf's post-playSound alias must decrement the authoritative audio wait $c07b from1 to0.");
                };
                void Compare()
                {
                    updates++;native.AdvancePaletteThread();native.AdvanceInteractions(entities.FrameCounter);
                    string context = $"Seasons ${group:x1}:${room:x2} TX_{advice:x4} update {updates}";
                    FailIf(s.Dialogue.IsOpen != (native.ReadNativeByte(0xcba0) != 0),
                        $"{context} textbox {s.Dialogue.IsOpen}, ROM ${native.ReadNativeByte(0xcba0):x2}.");
                    FailIf(s.Save.HasRoomFlag(group, room, 0x40) != ((native.ReadNativeByte(0xc700 + group * 0x100 + room) & 0x40) != 0),
                        $"{context} flags ${s.Save.GetRoomFlags(group, room):x2}, ROM ${native.ReadNativeByte(0xc700 + group * 0x100 + room):x2}, room {native.ReadNativeByte(0xcc49)}:{native.ReadNativeByte(0xcc4c):x2}, slot ${native[at]:x2}, state ${native[at+4]:x2}.");
                    FailIf(s.Save.ReadWramByte(0xc6df) != native.ReadNativeByte(0xc6df) ||
                        s.Memory.ReadWramByte(0xcc39) != native.ReadNativeByte(0xcc39),
                        $"{context} growth/stage {s.Save.ReadWramByte(0xc6df)}/{s.Memory.ReadWramByte(0xcc39)}, ROM {native.ReadNativeByte(0xc6df)}/{native.ReadNativeByte(0xcc39)}.");
                    FailIf(entities.EntityAdapters<SeasonsRemoteMakuRoomEntity>().Any() != (native[at] != 0) ||
                        (s.Memory.ReadWramByte(at) != 0) != (native[at] != 0),
                        $"{context} slot ${at:x4} enabled ${s.Memory.ReadWramByte(at):x2}, ROM ${native[at]:x2}.");
                    if (native[at] != 0)
                        foreach (int offset in new[] { 1, 2, 4, 0x0b, 0x0d, 0x3e, 0x3f })
                            FailIf(s.Memory.ReadWramByte(at + offset) != native[at + offset],
                                $"{context} Maku +${offset:x2} = ${s.Memory.ReadWramByte(at + offset):x2}, ROM ${native[at + offset]:x2}.");
                    if(checkAudioAlias)
                    {
                        checkAudioAlias=false;
                        FailIf(native.ReadNativeByte(0xc07b)!=0,"The native Maku leaf must perform the same audio wait alias before resetting its sparkle delay.");
                    }
                    FailIf(s.DisabledObjects!=native.ReadNativeByte(s.Memory.FieldAddress("wDisabledObjects"))||
                        s.Memory.ReadField("wMenuDisabled")!=native.ReadNativeByte(s.Memory.FieldAddress("wMenuDisabled"))||
                        s.Save.ReadField("wMakuMapTextPresent")!=native.ReadNativeByte(s.Memory.FieldAddress("wMakuMapTextPresent"))||
                        s.Transitions.NativePaletteThreadMode!=native.ReadNativeByte(s.Memory.FieldAddress("wPaletteThread_mode")),
                        $"Remote Maku update{updates}: input/map/palette thread differs: objects${s.DisabledObjects:x2}/${native.ReadNativeByte(s.Memory.FieldAddress("wDisabledObjects")):x2}, palette${s.Transitions.NativePaletteThreadMode:x2}/${native.ReadNativeByte(s.Memory.FieldAddress("wPaletteThread_mode")):x2}.");
                    foreach(var leaf in entities.EntityAdapters<SeasonsMakuLeafRoomEntity>())
                    {
                        sawLeaf=true;int slot=entities.InteractionSlots.RequireIndex(leaf);int page=(0xd0+slot)<<8;
                        leafSlots.Add(slot);
                        foreach(int offset in new[]{0x42,0x44,0x46,0x49,0x4a,0x4b,0x4c,0x4d,0x50,0x7a,0x7b,0x7c})
                            FailIf(s.Memory.ReadWramByte(page+offset)!=native.ReadNativeByte(page+offset),
                                $"Remote Maku update{updates}/leafslot${slot:x2}/byte${offset:x2}: ${s.Memory.ReadWramByte(page+offset):x2}/${native.ReadNativeByte(page+offset):x2}; native enabled/id/sub/state ${native.ReadNativeByte(page+0x40):x2}/${native.ReadNativeByte(page+0x41):x2}/${native.ReadNativeByte(page+0x42):x2}/${native.ReadNativeByte(page+0x44):x2}, XY{leaf.Position}, counter${s.Memory.ReadWramByte(page+0x46):x2}/${native.ReadNativeByte(page+0x46):x2}.");
                    }
                    foreach (int slot in leafSlots)
                    {
                        int page = ((0xd0 + slot) << 8) | 0x40;
                        if (native.ReadNativeByte(page) != 0 || entities.InteractionSlots.At(slot) is not null) continue;
                        sawLeafDeletion = true;
                        for (int offset = 0; offset < 0x40; offset++)
                            FailIf(s.Memory.ReadWramByte(page + offset) != native.ReadNativeByte(page + offset),
                                $"{context}: retired leaf slot 0x{page:x4} must clear byte 0x{offset:x2} before future interaction allocation.");
                    }
                    foreach(var adapter in entities.EntityAdapters<InteractionSparkleRoomEntity>())
                    {
                        sawSparkle=true;int slot=entities.InteractionSlots.RequireIndex(adapter);int sparkle=((0xd0+slot)<<8)|0x40;
                        FailIf(native.ReadNativeByte(sparkle+1)!=0x84||adapter.Node.Position!=new Vector2(native.Word(sparkle+12)>>8,native.Word(sparkle+10)>>8),
                            $"Remote Maku update{updates}: native $84:$02 component movement differs.");
                    }
                    foreach(int sound in new[]{roomMusic,0x1e,0x83})FailIf(s.Sound.PlayRequestsFor(sound)!=native.Sounds.Count(value=>value==sound),
                        $"Remote Maku update{updates}: native sound${sound:x2} differs.");
                    if(s.Hud.StatusBarHidden&&native.ReadNativeByte(0xc2ff)!=0)
                    {
                        var color=s.Hud.HiddenStatusBarColorForValidation;
                        int packed=Mathf.RoundToInt(color.R*31)|(Mathf.RoundToInt(color.G*31)<<5)|(Mathf.RoundToInt(color.B*31)<<10);
                        FailIf(packed!=(native.FadingBackgroundColor(2)&0x7fff),$"Remote Maku update{updates}: blank status strip must follow the exact native palette fade.");
                    }
                    if(s.Dialogue.IsOpen)
                    {
                        sawText=true;FailIf(s.Dialogue.SourceTextId!=advice||native.ReadNativeByte(0xcba3)!=0x1b||native.ReadNativeByte(0xcba2)!=(advice & 0xff),
                            $"{context} port TX_{s.Dialogue.SourceTextId:x4}, native {native.ReadNativeByte(0xcba3):x2}{native.ReadNativeByte(0xcba2):x2}.");
                    }
                }
                if (winterTemple)
                {
                    s.Memory.SetField("wScrollMode",2); native.SetNativeByte(0xcd00,2);
                    app.StepLogicalUpdates(1,Vector2.Zero,batched:batched,afterUpdate:Compare);
                    s.Memory.SetField("wScrollMode",1); native.SetNativeByte(0xcd00,1);
                    if (winterPower) FailIf(s.DisabledObjects == 0 || native.ReadNativeByte(0xcca4) == 0,
                        "The winter advice must claim input during reveal, before normal room scroll mode.");
                }
                if (advice is null)
                {
                    int previousMapText = s.Save.MakuMapTextPresent;
                    if (winterTemple)
                    {
                        int growth=s.Save.ReadWramByte(0xc6df);
                        app.StepLogicalUpdates(2,Vector2.Zero,batched:batched,afterUpdate:Compare);
                        FailIf(native[at] != 0 || s.DisabledObjects != 0 || s.Save.HasRoomFlag(group,room,0x40) ||
                            s.Save.ReadWramByte(0xc6df) != growth || s.Save.MakuMapTextPresent != previousMapText,
                            "Unpowered Rod must not trigger the winter temple's Maku advice.");
                        continue;
                    }
                    // $17 has four set bits but lacks the fourth Essence. Only growth changes.
                    app.StepLogicalUpdates(2, Vector2.Down, batched: batched, afterUpdate: Compare);
                    FailIf(native[at] != 0 || s.DisabledObjects != 0 || s.Save.HasRoomFlag(group, room, 0x40) ||
                        s.Save.ReadWramByte(0xc6df) != 4 || s.Save.MakuMapTextPresent != previousMapText,
                        "Seasons $0:$1d $22:$03 must store growth 4 and retire for Essence mask $17.");
                    continue;
                }
                for(int tick=0;tick<700&&!s.Dialogue.IsOpen;tick++)
                {
                    if(!declaredAudio&&entities.EntityAdapters<SeasonsMakuLeafRoomEntity>().Any(leaf=>
                        s.Memory.ReadWramByte(((0xd0+entities.InteractionSlots.RequireIndex(leaf))<<8)|0x7c)==1))
                    {
                        // audio updates separately. Declare its live channel
                        // inputs to exercise the clean-US HL alias's zero branch.
                        s.Sound.WriteNativeAllocationAlias(0xc04d,0);s.Sound.WriteNativeAllocationAlias(0xc07b,1);
                        native.SetNativeByte(0xc04d,0);native.SetNativeByte(0xc07b,1);declaredAudio=true;
                    }
                    int stride=batched&&sawAudioAlias?2:1;
                    app.StepLogicalUpdates(stride,Vector2.Zero,batched:batched,afterUpdate:Compare);
                }
                FailIf(!sawText||!sawLeaf||!sawSparkle||!sawAudioAlias,"The remote Maku comparison must cover its live leaves, sparkles, audio alias and dialogue.");
                app.StepLogicalUpdates(8,Vector2.Zero,batched:batched,afterUpdate:Compare);s.Dialogue.Close();native.SetNativeByte(s.Memory.FieldAddress("wTextIsActive"),0);
                app.StepLogicalUpdates(150,Vector2.Zero,batched:batched,afterUpdate:Compare);
                FailIf(s.DisabledObjects!=0||s.Hud.StatusBarHidden||s.Fading||!s.Save.HasRoomFlag(group,room,0x40)||entities.EntityAdapters<SeasonsRemoteMakuRoomEntity>().Any()||native.ReadNativeByte(at)!=0,
                    "Remote Maku must release both native controls, delete and retain its room bit$40 after completion.");
                FailIf(!sawLeafDeletion, "Remote Maku must compare at least one retired native leaf allocation.");
                if (dancingDragon)
                {
                    // reload both object streams with their own completed room flags.
                    s.Save.WriteWramByte(0xc6df, 9);
                    native.SetNativeByte(0xc6df, 9);
                    s.LoadRoom(room, 0);
                    for (int page = 0xd200; page < 0xe000; page += 0x100)
                        for (int offset = 0x40; offset < 0x80; offset++) native[page + offset] = 0;
                    native.ParseObjectAddress(stream);
                    app.StepLogicalUpdates(2, Vector2.Down, batched: batched, afterUpdate: Compare);
                    FailIf(s.DisabledObjects != 0 || native[at] != 0 || entities.EntityAdapters<SeasonsRemoteMakuRoomEntity>().Any(),
                        "Seasons $0:$1d room flag $40 must suppress repeat advice.");
                }
            }
            finally {root.Free();}
        }
    }
}
