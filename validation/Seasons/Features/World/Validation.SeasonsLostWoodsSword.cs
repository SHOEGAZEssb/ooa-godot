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
                native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"),0);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"),0xc9);
                native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"),1);
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0,0xc9));
                var placed=s.Entities.EntityAdapters<SeasonsLostWoodsSwordRoomEntity>().Single();
                int page=Enumerable.Range(1,15).Single(i=>native[0xd041+i*256]==0x59);
                int slot=0xd040+page*256;
                FailIf(s.Entities.InteractionSlots.RequireIndex(placed)!=page,"Lost Woods native slot differs.");
                for(int tick=0;tick<6;tick++)
                {
                    native.AdvanceInteractions(s.FrameCounter);
                    app.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
                    var actor=s.Entities.EntityAdapters<SeasonsLostWoodsSwordRoomEntity>().SingleOrDefault();
                    FailIf(actor==null||actor.ReadByte(0x42)!=native[slot+2]||actor.ReadByte(0x44)!=native[slot+4],
                        $"Lost Woods sword level {level} update {tick}: native source subtype/state {actor?.ReadByte(0x42)}/{actor?.ReadByte(0x44)} vs {native[slot+2]}/{native[slot+4]}.");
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
