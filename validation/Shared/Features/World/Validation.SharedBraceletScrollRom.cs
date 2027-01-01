namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBraceletScrollRom()
    {
        foreach (var game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game,(root,batched)=>
            {
                var session=root._gameplaySession!;
                var rooms=session.Rooms;
                var entities=session.Entities;
                var player=root._scene.Player;
                var controller=((PlayerWorld)player.World).Bracelet;
                var app=new ApplicationValidationFixture(root);
                byte tile=game==OracleGame.Ages?(byte)0xc3:(byte)0xe5;
                byte floor=game==OracleGame.Ages?(byte)0x3a:(byte)0x04;
                foreach(bool carried in new[]{true,false})
                {
                    entities.Clear();
                    player.WarpTo(new(88,82));player.Face(Vector2I.Up);
                    player.Inventory.GiveTreasure(TreasureId.Bracelet,1);
                    player.Inventory.EquipA(TreasureId.Bracelet);player.Inventory.EquipB(0);
                    var room=rooms.CurrentRoom;
                    for(int y=16;y<112;y+=16)
                    for(int x=16;x<144;x+=16)
                        room.SetPositionTileAndCollision(new(x+8,y+8),floor,0,0);
                    room.SetPositionTileAndCollision(new(88,56),tile,0x0f,0);
                    room.SetUnderlyingMetatile(new(88,56),floor);
                    app.Step(24,Vector2.Up,batched:batched);
                    app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);
                    app.Step(11,Vector2.Down,held:["attack"],batched:batched);
                    app.Step(20,Vector2.Zero,batched:batched);
                    FailIf(!controller.HoldingTile,"The original Bracelet must be held before scroll.");
                    if(!carried)
                        app.Step(1,Vector2.Down,held:["attack"],pressed:["attack"],batched:batched);
                    var child=controller.LiftedObject??throw new InvalidOperationException("Expected a physical Bracelet child.");
                    int enabled=rooms.RuntimeState.ReadWramByte(0xdc00);
                    FailIf(enabled!=(carried?3:1),$"{game}: unexpected pre-scroll Bracelet enabled {enabled:x2}.");
                    var native=new BraceletRom(room,player.Position,0,0xff,game:game);
                    native[0xdc00]=(byte)enabled;native[0xdc01]=0x16;
                    native.BeginScroll();
                    entities.BeginScreenTransition(rooms.ActiveGroup,room,Vector2.Right*room.Width,player);
                    FailIf(rooms.RuntimeState.ReadWramByte(0xdc00)!=native[0xdc00]||
                        controller.LiftedObject!=child,$"{game}: scroll must keep the marked child until cleanup.");
                    native.FinishScroll();
                    entities.FinishScreenTransition();
                    FailIf(rooms.RuntimeState.ReadWramByte(0xdc00)!=native[0xdc00]||
                        (controller.LiftedObject!=null)!=native.ChildActive||
                        (carried?child.IsQueuedForDeletion():!child.IsQueuedForDeletion()),
                        $"{game}: scroll completion must retire only the enabled-2 reserved Bracelet child.");
                    player.WarpTo(new(88,82));
                    entities.Clear();
                }
            });
    }
}
