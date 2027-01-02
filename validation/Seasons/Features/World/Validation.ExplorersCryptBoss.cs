namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptBoss()
    {
        var root=StartSeasonsAfterImpa(false);
        try
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword,1);s.Inventory.EquipA(TreasureId.Sword);
            s.Inventory.GrantDungeonBossKey(7);
            for(int i=0;i<6;i++)s.Inventory.GiveTreasure(TreasureId.Essence,i);
            s.DebugTravel(5,0x51);
            s.Link.WarpTo(new(24,120));
            for(int i=0;i<160&&s.RoomId==0x51;i++)app.Step(1,Vector2.Left);
            FailIf(s.RoomId!=0x50,$"D7 boss door blocked at {s.Link.Position}.");
            for(int i=0;i<160&&s.Scrolling;i++)app.Step(1,Vector2.Left);
            app.Step(36,Vector2.Left);
            var boss=s.Entities.Entities<GleeokCharacter>().Single(e=>e.IsBody);
            int swings=0;
            for(int tick=0;tick<15000&&!boss.IsDead;tick++)
            {
                s.Inventory.RefillHealth();
                var children=s.Entities.Entities<GleeokCharacter>();
                // Keep both heads close to defeat: a severed native head
                // regenerates while the other still has its health.
                var target=children.Where(e=>e.SubId is 2 or 3&&e.State is <14 or >=16&&e.CollisionEnabled&&e.InvincibilityCounter==0)
                    .OrderByDescending(e=>e.Health).ThenBy(e=>e.Position.DistanceSquaredTo(s.Link.Position)).FirstOrDefault();
                if(target==null&&boss.CollisionEnabled)target=boss;
                if(target==null||target.InvincibilityCounter!=0)
                {app.Step(1,Vector2.Zero);continue;}
                Vector2 at=(target.Position+Vector2.Down*(target.IsBody?18:12))
                    .Clamp(new Vector2(16,16),new Vector2(224,160));
                s.Link.WarpTo(at);
                var delta=target.Position-at;
                var face=Math.Abs(delta.X)>Math.Abs(delta.Y)?new Vector2I(Math.Sign(delta.X),0):new Vector2I(0,Math.Sign(delta.Y));
                s.Link.Face(face==Vector2I.Zero?Vector2I.Up:face);
                app.Step(1,Vector2.Zero,["attack"],["attack"]);app.Step(13,Vector2.Zero);
                swings++;
            }
            s.Link.WarpTo(new(56,88));app.Step(420,Vector2.Zero);
            FailIf(!boss.IsDead||s.Entities.RoomEnemyCount!=0||
                !s.Save.HasRoomFlag(5,0x50,OracleSaveData.RoomFlag80)||
                s.Entities.Entities<GroundTreasurePickup>().Count!=1,
                $"Gleeok did not complete the native two-headed and skeleton defeat: body {boss.State}, flags {boss.HeadFlags:x2}, health {boss.Health}, swings {swings}, count {s.Entities.RoomEnemyCount}; heads {string.Join(";",s.Entities.Entities<GleeokCharacter>().Where(e=>e.SubId is 2 or 3).Select(e=>$"{e.SubId}:{e.State}/{e.Health}"))}.");
            s.Link.WarpTo(new(120,100));app.Step(16,Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(5,0x50,OracleSaveData.RoomFlagItem),"D7 heart container was not collected.");
            if(s.Dialogue.IsOpen)s.Dialogue.Close();
            app.Step(120,Vector2.Zero);
            s.Link.WarpTo(new(24,120));
            for(int i=0;i<140&&s.RoomId==0x50;i++)app.Step(1,Vector2.Left);
            for(int i=0;i<160&&s.Scrolling;i++)app.Step(1,Vector2.Left);
            FailIf(s.RoomId!=0x4f||s.Rooms.CurrentDungeonIndex!=7,$"D7 essence entrance failed: {s.RoomId:x2}, {s.Link.Position}.");
            var essence=s.Entities.Entities<DungeonEssence>().Single();
            FailIf(essence.EssenceIndex!=6||essence.TextId!=0x0014,"D7 source essence must be Seed of Life, TX_0014.");
            // The pedestal approach uses the central clear floor, below the raised platform.
            s.Link.WarpTo(new(152,88));
            for(int i=0;i<36&&Math.Abs(s.Link.Position.X-136)>1;i++)
                app.Step(1,Vector2.Left);
            for(int i=0;i<240&&!s.Dialogue.IsOpen;i++)app.Step(1,Vector2.Up);
            FailIf(s.Inventory.Essences!=0x7f||s.Dialogue.SourceTextId!=0x0014,$"Seed of Life pickup failed: room {s.Rooms.ActiveGroup:x1}:{s.RoomId:x2} Link {s.Link.Position}, essence {essence.Position}, state {essence.NativeMotionState}, held {s.Link.IsHoldingItemTwoHands}, Essences {s.Inventory.Essences:x2}, text {s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
            for(int i=0;i<800&&(s.Rooms.ActiveGroup!=0||s.RoomId!=0xd0||s.Transitions.IsTransitioning);i++)app.Step(1,Vector2.Zero);
            FailIf(s.Rooms.ActiveGroup!=0||s.RoomId!=0xd0||s.Transitions.IsTransitioning||s.Inventory.Essences!=0x7f,
                "D7 essence must complete the original shared exit warp.");
        }
        finally{root.Free();}
    }
}
