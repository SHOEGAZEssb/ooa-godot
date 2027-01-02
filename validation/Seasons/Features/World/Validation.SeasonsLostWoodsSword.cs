namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsLostWoodsSwordRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            for(int level=1;level<=2;level++)
            {
                s.Save.SetRoomFlag(0,0xc9,OracleSaveData.RoomFlag40,false);
                s.Inventory.GiveTreasure(TreasureId.Sword,level);
                s.Inventory.EquipA(0);
                s.LoadRoom(0xc9,3,group:0);
                var start=new Vector2(72,59);
                s.Link.WarpTo(start);s.Link.Face(Vector2I.Up);
                var native=new BraceletRom(s.Room,start,ObjectDirection.Up,s.Inventory.ActiveRing,game:OracleGame.Seasons);
                native.LoadSave(s.Save);native.InitializeWalkingAnimation();
                native.SetNativeByte(0xcc49,0);native.SetNativeByte(0xcc4c,0xc9);native.SetNativeByte(0xcd00,1);
                native.ParseObjectAddress(0x6a33);
                for(int tick=0;tick<6;tick++)
                {
                    app.Step(1,Vector2.Zero,batched:batched);
                    native.UpdateLinkItems(s.FrameCounter,0,interactions:true);
                    var actor=s.Entities.EntityAdapters<SeasonsLostWoodsSwordRoomEntity>().SingleOrDefault();
                    FailIf(actor==null||actor.ReadByte(0x42)!=native[0xd242]||actor.ReadByte(0x44)!=native[0xd244],
                        $"Lost Woods sword level {level} update {tick}: native source subtype/state differ.");
                    FailIf(s.Entities.EntityAdapters<SeasonsTempleSparkleRoomEntity>().Count(e=>e.Npc.Record.SubId==4)!=1,
                        "Native sword must create its one persistent sparkle.");
                }
                app.Step(1,Vector2.Zero,["attack"],["attack"],batched);
                var texts=new HashSet<int>();
                for(int guard=0;guard<600&&(!s.Save.HasRoomFlag(0,0xc9,OracleSaveData.RoomFlag40)||s.Entities.EntityAdapters<SeasonsLostWoodsSwordRoomEntity>().Any());guard++)
                {
                    if(s.Dialogue.IsOpen){if(s.Dialogue.SourceTextId is int id)texts.Add(id);s.Dialogue.Close();}
                    app.Step(1,Vector2.Zero,batched:batched);
                }
                FailIf(s.Inventory.SwordLevel!=level+1||!s.Save.HasRoomFlag(0,0xc9,OracleSaveData.RoomFlag40)||
                    !texts.Contains(level==1?0x001d:0x001e),
                    $"Lost Woods reward level {level}: result {s.Inventory.SwordLevel}, texts {string.Join(",",texts.Select(x=>$"{x:x4}"))}.");
                s.LoadRoom(0xc9,3,group:0);app.Step(3,Vector2.Zero,batched:batched);
                FailIf(s.Entities.EntityAdapters<SeasonsLostWoodsSwordRoomEntity>().Any(),
                    "Taken sword must not reappear after room reload.");
            }
        });
    }
}
