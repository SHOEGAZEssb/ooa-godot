namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptPoePlaythrough()
    {
        var root=StartSeasonsAfterImpa(false);
        try
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword,1);s.Inventory.EquipA(TreasureId.Sword);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel,1);
            s.Inventory.GiveTreasure(TreasureId.Slingshot,1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds,0x20);
            s.Inventory.SelectSlingshotSeeds(0);s.Inventory.EquipB(TreasureId.Slingshot);
            // Enter the native east door from 5:43, whose west opening
            // is accessible without pre-solving the pressure button in 5:41.
            s.DebugTravel(5,0x43);s.Link.WarpTo(new(24,136));
            for(int i=0;i<180&&s.RoomId==0x43;i++)app.Step(1,Vector2.Left);
            for(int i=0;i<180&&s.Scrolling;i++)app.Step(1,Vector2.Left);
            FailIf(s.RoomId!=0x42,"The original paired Poe entrance did not lead into 5:42.");
            int swings=0,lights=0;
            bool dialogue=false;
            for(int tick=0;tick<8000 && !s.Save.HasRoomFlag(5,0x42,OracleSaveData.RoomFlag80);tick++)
            {
                if(s.Dialogue.IsOpen){dialogue=true;s.Dialogue.Close();app.Step(1,Vector2.Zero);continue;}
                FailIf(s.RoomId!=0x42,"The paired sisters extinguished every torch and expelled Link.");
                s.Inventory.RefillHealth();
                var actors=s.Entities.Entities<PoeSisterCharacter>();
                var target=actors.Where(e=>!e.IsDead&&e.CollisionEnabled).MinBy(e=>e.Position.DistanceSquaredTo(s.Link.Position));
                // Keep the original four torches usable through actual Ember
                // Seed item collision; the source fight may otherwise eject Link.
                byte? unlit=null;
                for(int index=0;index<4;index++)
                {
                    byte packed=PoeSisterData.Shared.Torch(index);
                    if(s.Room.GetPackedStorageMetatile(packed)==8){unlit=packed;break;}
                }
                if(unlit.HasValue && lights<300)
                {
                    var center=OracleRoomData.MetatileCenter(unlit.Value);
                    s.Inventory.GiveTreasure(TreasureId.EmberSeeds,0x20);
                    s.Link.WarpTo(center+Vector2.Down*24);
                    s.Link.Face(Vector2I.Up);
                    app.Step(1,Vector2.Zero,["item"],["item"]);
                    app.Step(25,Vector2.Zero);
                    lights++;
                    continue;
                }
                if(target==null||target.InvincibilityCounter!=0){app.Step(1,Vector2.Zero);continue;}
                var at=(target.Position+Vector2.Down*12).Clamp(new Vector2(16,16),new Vector2(224,160));
                s.Link.WarpTo(at);s.Link.Face(Vector2I.Up);
                app.Step(1,Vector2.Zero,["attack"],["attack"]);app.Step(13,Vector2.Zero);swings++;
            }
            if(s.Dialogue.IsOpen)s.Dialogue.Close();
            app.Step(420,Vector2.Zero);
            FailIf(s.RoomId!=0x42||s.Entities.RoomEnemyCount!=0||
                !s.Save.HasRoomFlag(5,0x42,OracleSaveData.RoomFlag80)||!dialogue,
                $"The native paired Poe defeat did not clear the room. Swings {swings}; Ember attempts {lights}, enemies {s.Entities.RoomEnemyCount}.");
        }
        finally{root.Free();}
    }
}
