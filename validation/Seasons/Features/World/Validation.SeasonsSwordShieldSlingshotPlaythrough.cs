namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldSlingshotChestPlaythrough()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel,1);
            s.Inventory.GiveTreasure(TreasureId.Slingshot,1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds,0x20);
            s.Inventory.EquipA(TreasureId.Slingshot);s.Inventory.SelectSlingshotSeeds(0);
            s.Save.SetRoomFlag(5,0x7d,OracleSaveData.RoomFlagItem,false);
            s.DebugTravel(5,0x7d);s.Memory.SetField("wDisabledObjects",4);
            app.Step(2,Vector2.Zero,batched:batched);
            var eyes=s.Entities.Entities<SeedShooterEyeStatueRoomEntity>().OrderBy(e=>e.Position.Y).ToArray();
            FailIf(eyes.Length!=3,"D8 ring room must construct the three native eye parts.");
            // Approach the lowest and middle eyes from the open tile on their left;
            // the upper eye's open neighboring floor is on the right.
            int fired=0;
            foreach(var eye in eyes)
            {
                var direction=eye==eyes[0]?Vector2I.Left:Vector2I.Right;
                s.Link.WarpTo(eye.Position-(Vector2)direction*16);s.Link.Face(direction);
                int seedCount=s.Inventory.EmberSeeds;
                app.Step(1,Vector2.Zero,["attack"],["attack"],batched:batched);
                FailIf(s.Inventory.EmberSeeds>=seedCount,"The puzzle must use a real Slingshot parent allocation.");
                fired++;
                for(int tick=0;tick<30&&!eye.Visible;tick++)app.Step(1,Vector2.Zero,batched:batched);
                FailIf(!eye.Visible,$"D8 eye at {eye.Position} did not respond to an actual projectile.");
                app.Step(10,Vector2.Zero,batched:batched);
            }
            app.Step(100,Vector2.Zero,batched:batched);
            FailIf(fired!=3||s.Room.Layout[0x47]!=ChestDatabase.ClosedTile,"Three real Slingshot hits must create the original ring chest.");
            s.Link.WarpTo(new(120,88));s.Link.Face(Vector2I.Up);
            app.Step(16,Vector2.Up,batched:batched);
            app.Step(2,Vector2.Zero,batched:batched);
            FailIf(!s.Link.FacesTileWallForInteraction,$"D8 reward chest target not faced: Link {s.Link.Position}, facing {s.Link.FacingVector}, tile {s.Room.Layout[0x47]:x2}.");
            app.Step(1,Vector2.Zero,["attack"],["attack"],batched:batched);
            app.Step(70,Vector2.Zero,batched:batched);
            FailIf(!s.Save.HasRoomFlag(5,0x7d,OracleSaveData.RoomFlagItem),$"The actual chest must grant its ring once: Link {s.Link.Position}, tile {s.Room.Layout[0x47]:x2}, flag {s.Save.GetRoomFlags(5,0x7d):x2}, TX_{s.Dialogue.SourceTextId:x4}.");
            if(s.Dialogue.IsOpen)s.Dialogue.Close();
            s.DebugTravel(5,0x7d);app.Step(8,Vector2.Zero,batched:batched);
            FailIf(s.Room.Layout[0x47]==ChestDatabase.ClosedTile||!s.Save.HasRoomFlag(5,0x7d,OracleSaveData.RoomFlagItem),
                "Collected D8 chest must not become a fresh reward on re-entry.");
        });
    }
}
