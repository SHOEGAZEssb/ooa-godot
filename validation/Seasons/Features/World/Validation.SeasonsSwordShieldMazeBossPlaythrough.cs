namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldMazeBossPlaythrough()
    {
        var root=StartSeasonsAfterImpa(false);
        try
        {
            var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword,2);s.Inventory.EquipA(TreasureId.Sword);
            s.Inventory.GrantDungeonBossKey(8);
            for(int i=0;i<7;i++)s.Inventory.GiveTreasure(TreasureId.Essence,i);
            s.DebugTravel(5,0x66);s.Link.WarpTo(new(56,24));
            for(int i=0;i<180&&s.RoomId==0x66;i++)app.Step(1,Vector2.Up);
            for(int i=0;i<180&&s.Scrolling;i++)app.Step(1,Vector2.Up);
            FailIf(s.RoomId!=0x64,$"D8 boss door blocked at {s.Link.Position}, room ${s.RoomId:x2}.");
            MedusaHeadCharacter? body=null;
            for(int tick=0;tick<600&&body==null;tick++)
            {
                app.Step(1,Vector2.Zero);
                body=s.Entities.Entities<MedusaHeadCharacter>().FirstOrDefault(e=>e.IsBody);
            }
            FailIf(body==null,"Medusa's native entrance did not allocate its body.");
            int swings=0;
            for(int tick=0;tick<12000&&!body!.IsDead;tick++)
            {
                s.Inventory.RefillHealth();
                if(s.Link.StoneActive||s.Link.CutsceneControlled||s.Link.NativeDispatchState!=1||
                    !body.CollisionEnabled||body.InvincibilityCounter!=0)
                {app.Step(1,Vector2.Zero);continue;}
                var at=(body.Position+Vector2.Down*14).Clamp(new Vector2(16,16),new Vector2(224,160));
                s.Link.WarpTo(at);var delta=body.Position-at;
                var face=Math.Abs(delta.X)>Math.Abs(delta.Y)?new Vector2I(Math.Sign(delta.X),0):new Vector2I(0,Math.Sign(delta.Y));
                s.Link.Face(face==Vector2I.Zero?Vector2I.Up:face);
                app.Step(1,Vector2.Zero,["attack"],["attack"]);app.Step(13,Vector2.Zero);swings++;
            }
            s.Link.WarpTo(new(56,88));app.Step(420,Vector2.Zero);
            FailIf(!body!.IsDead||s.Entities.RoomEnemyCount!=0||!s.Save.HasRoomFlag(5,0x64,OracleSaveData.RoomFlag80)||
                s.Entities.Entities<GroundTreasurePickup>().Count!=1,
                $"Medusa did not complete defeat: state {body.State}, health {body.Health}, swings {swings}, enemies {s.Entities.RoomEnemyCount}.");
            s.Link.WarpTo(new(120,100));app.Step(16,Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(5,0x64,OracleSaveData.RoomFlagItem),"D8 heart container not collected.");
            if(s.Dialogue.IsOpen)s.Dialogue.Close();app.Step(120,Vector2.Zero);
            s.Link.WarpTo(new(120,24));
            for(int i=0;i<160&&s.RoomId==0x64;i++)app.Step(1,Vector2.Up);
            for(int i=0;i<180&&s.Scrolling;i++)app.Step(1,Vector2.Up);
            FailIf(s.RoomId!=0x5f||s.Rooms.CurrentDungeonIndex!=8,"D8 defeated boss did not open its real Essence route.");
            var essence=s.Entities.Entities<DungeonEssence>().Single();
            FailIf(essence.EssenceIndex!=7||essence.TextId!=0x0015,"D8 source Essence must be Changing Seasons.");
            s.Link.WarpTo(new(120,88));
            for(int i=0;i<220&&!s.Dialogue.IsOpen;i++)app.Step(1,Vector2.Up);
            FailIf(s.Inventory.Essences!=0xff||s.Dialogue.SourceTextId!=0x0015,$"Changing Seasons pickup failed at {s.Link.Position}, mask {s.Inventory.Essences:x2}.");
            s.Dialogue.Close();
            for(int i=0;i<800&&(s.Rooms.ActiveGroup!=1||s.RoomId!=0||s.Transitions.IsTransitioning);i++)app.Step(1,Vector2.Zero);
            FailIf(s.Rooms.ActiveGroup!=1||s.RoomId!=0||s.Transitions.IsTransitioning||s.Inventory.Essences!=0xff,
                "Changing Seasons must complete the original shared exit warp to $1:00.");
        }
        finally{root.Free();}
    }
}
