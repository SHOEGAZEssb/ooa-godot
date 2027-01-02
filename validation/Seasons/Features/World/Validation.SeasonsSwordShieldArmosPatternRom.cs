namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldArmosPatternRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
            s.Save.SetRoomFlag(5,0x7f,OracleSaveData.RoomFlagItem,false);
            s.DebugTravel(5,0x7f);s.Link.WarpTo(new(120,88));
            s.Memory.SetField("wDisabledObjects",4);
            var slot=s.Entities.InteractionSlots.OccupiedSlots().Single(e=>e.Entity is SeasonsArmosPatternPuzzle);
            var actor=(SeasonsArmosPatternPuzzle)slot.Entity;
            var native=new BraceletRom(s.Room,s.Link.Position,0,s.Inventory.ActiveRing,game:OracleGame.Seasons);
            native.LoadSave(s.Save);native.LoadDungeon(8);
            native[0xcc49]=5;native[0xcc4c]=0x7f;native[0xcd00]=1;
            native[0xd026]=native[0xd027]=6;
            // Parse the actual room's object root independently, then remove unrelated
            // enemies and the fire-keese producer from both fixtures before seeding RNG.
            native[0xcd00]=0;native.GeneratePlacementBuffer();native.ParseObjectAddress(0x7b2b);native[0xcd00]=1;
            int at=Enumerable.Range(0,16).Select(i=>0xd040+i*256)
                .Single(p=>native[p]!=0&&native[p+1]==0x67&&native[p+2]==0);
            foreach(var e in s.Entities.EntityAdapters<IRoomEntity>().Where(e=>e!=actor).ToArray())s.Entities.RetireEntity(e);
            for(int page=0;page<16;page++)
            {
                int p=0xd040+page*256;if(p!=at)native[p]=0;
                native[0xd080+page*256]=0;native[0xd0c0+page*256]=0;
            }
            native.SetNativeByte(s.Memory.FieldAddress("wDisabledObjects"),4);
            var seed=s.Entities.Random.CaptureState();native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
            var paths=GeneratedTable.Load(SeasonsGameContent.AssetRoot+"objects/d8_armos_paths.tsv",
                new("D8 reference paths",GeneratedTableKeySemantics.Unique,["pattern","positions","source"],["pattern"],headerRequired:true));
            for(int tick=0;tick<850;tick++)
            {
                if(tick==2)s.Link.WarpTo(new(211,152));
                native[0xd00b]=(byte)s.Link.Position.Y;native[0xd00d]=(byte)s.Link.Position.X;
                native.AdvanceInteractions(s.FrameCounter+1);
                app.Step(1,Vector2.Zero,batched:batched);
                FailIf(actor.ReadByte(0x44)!=native[at+4] || actor.ReadByte(0x43)!=native[at+3] ||
                    actor.Npc.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f),
                    $"D8 Armos demonstration update {tick}: state {actor.ReadByte(0x44)}/{native[at+4]}, pattern {actor.ReadByte(0x43)}/{native[at+3]}, XY {actor.Npc.Position}/{new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)}.");
                if(native[at+4]==3)break;
            }
            FailIf(actor.ReadByte(0x44)!=3,"Armos demonstration did not release Link.");
            var path=Convert.FromHexString(paths.Rows.Single(r=>r.UnsignedDecimal(0)==actor.ReadByte(0x43)).RequiredString(1));
            // Visit each source-ordered tile by its center, matching both interpreter lanes.
            // Link approached the initial statue from adjacent tile $9d.
            foreach(byte position in path)
            {
                s.Link.WarpTo(OracleRoomData.MetatileCenter(position)-Vector2.Down*4);
                native[0xd00b]=(byte)s.Link.Position.Y;native[0xd00d]=(byte)s.Link.Position.X;
                native.AdvanceInteractions(s.FrameCounter+1);app.Step(1,Vector2.Zero,batched:batched);
                native.AdvanceChangedTiles();
                FailIf(actor.Finished || actor.ReadByte(0x44)!=native[at+4] || s.Room.Layout[position]!=native[0xcf00+position],
                    $"D8 Armos tile {position:x2}: state {actor.ReadByte(0x44)}/{native[at+4]}, tile {s.Room.Layout[position]:x2}/{native[0xcf00+position]:x2}.");
            }
            FailIf(actor.ReadByte(0x44)!=4,"The native path must unlock its reward script.");
        });
    }
}
