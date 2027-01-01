namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMoblinBoomerangContactRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
        foreach(int contact in new[]{0,1,4})
            WithGameplayCheckpoint(game, root =>
            {
                var session=root._gameplaySession!;
                var world=session.Entities;
                var rooms=session.Rooms;
                var player=root._scene.Player;
                if(game==OracleGame.Ages)root.LoadDebugRoom(4,0x17);
                else root._seasonsGameplay!.DebugTravel(4,0x14);
                world.Clear();player.ClearNativeItemParents();
                var room=rooms.CurrentRoom;
                for(int y=2;y<=6;y++)
                for(int x=2;x<=8;x++) room.SetPositionTileAndCollision(new(x*16+8,y*16+8),0xa0,0,0);
                var body=contact==0;
                var shield=contact==1;
                var point=new Vector2(80,72);
                player.WarpTo(body?point:shield?point-Vector2.Right*6:new Vector2(40,72));
                player.Face(Vector2I.Right);
                player.Inventory.SetScriptedEquippedItems(0,0);
                if(shield)
                {
                    player.Inventory.GiveTreasure(TreasureId.Shield,1);
                    player.Inventory.EquipA(TreasureId.Shield);
                    player.UpdateShieldForValidation(true,false);
                }
                var data=BoomerangMoblinDatabase.For(rooms.AssetRoot);
                var owner=new BoomerangMoblinCharacter();
                owner.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.BoomerangMoblin,0),room,new(120,72),world.Random);
                root.AddChild(owner);
                var actor=new MoblinBoomerangProjectile(owner,room,point,ObjectAngle.Up,data.Visual,rooms.RuntimeState);
                var adapter=new MoblinBoomerangRoomEntity(actor);
                world.PartSlots.Bind(adapter,0);world.AddEntity(adapter);
                var native=new BraceletRom(room,player.PrecisePosition,ObjectDirection.Right,player.Inventory.ActiveRing,game:game);
                native.LoadSave(rooms.SaveData);
                native[0xcbca]=0;native[0xcd00]=native[0xcdd1]=1;native[0xd008]=ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                if(shield) native.SetNativeByte(rooms.RuntimeState.FieldAddress("wUsingShield"),1);
                const int part=0xd0c0,ownerAt=0xd180,item=0xd600;
                native[ownerAt]=1;native[ownerAt+1]=EnemyId.BoomerangMoblin;native[ownerAt+4]=10;
                native.Word(ownerAt+10,72*256);native.Word(ownerAt+12,120*256);native[ownerAt+0x29]=3;
                native[part]=1;native[part+1]=PartId.MoblinBoomerang;native[part+9]=ObjectAngle.Up;
                native.Word(part+0x16,ownerAt);native.Word(part+10,72*256);native.Word(part+12,80*256);
                actor.UpdateFrame(player,1);native[0xcc00]=1;native.AdvanceParts();
                var captured = TasObjectSlots.CaptureSlot(session,player,true, "part", 0);
                foreach(var (field,offset) in new (string,int)[]
                {
                    ("collision_radius_y",0x26),("collision_radius_x",0x27),("damage",0x28),("var3e",0x3e),("visible_flags",0x1a)
                })
                    FailIf(!captured.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[part+offset],
                        $"{game}: actual boomerang {field} differs.");
                var collision=ObjectCollisionDatabase.For(rooms.AssetRoot);
                FailIf(!collision.PartEnabled(PartId.MoblinBoomerang,0)||!collision.PartEnabled(PartId.MoblinBoomerang,1)||
                    collision.PartEnabled(PartId.MoblinBoomerang,ItemCollisionType.L1Sword)||collision.Effect(6,0)!=2||collision.Effect(6,1)!=0x1f,
                    $"{game}: native PART$21 collision mask or mode differs.");
                if(contact==4)
                {
                    native[item]=3;native[item+1]=ItemId.Sword;native[item+0xb]=72;native[item+0xd]=80;
                    native[item+0x24]=0x80|ItemCollisionType.L1Sword;native[item+0x26]=native[item+0x27]=6;
                    FailIf(world.ApplySwordHit(actor.CollisionBounds,player.Position),"native Moblin boomerang cannot receive sword contact.");
                }
                else adapter.HandleLinkContact(player);
                native.CheckEnemyAndPartCollisions();
                if (body)
                    FailIf(player.NativeContactMask != native[0xd02a],
                        $"{game}: shared boomerang actual source mask {player.NativeContactMask}/{native[0xd02a]}.");
                FailIf(actor.NativeHitPending!=((native[part+0x2a]&0x80)!=0)||
                    actor.NativeHitPending!=(body||shield)||actor.Returning||native[part+4]!=1||
                    unchecked((byte)actor.NativeInvincibility)!=native[part+0x2b],
                    $"{game} contact {contact}: native PART$21 must publish pending hit without premature return.");
                actor.UpdateFrame(player,2);native[0xcc00]=2;native.AdvanceParts();
                FailIf(world.PartSlots.ReadPublishedEnabled(adapter) != native[part] ||
                    actor.Returning!=shield||actor.NativeState!=native[part+4]||
                    actor.Counter!=native[part+6]||actor.SpeedRaw!=native[part+0x10]||
                    actor.Position!=new Vector2(native.Word(part+12)/256f,native.Word(part+10)/256f)||
                    unchecked((byte)actor.NativeInvincibility)!=native[part+0x2b]||
                    actor.NativeHitPending!=((native[part+0x2a]&0x80)!=0),
                    $"{game} contact {contact}: native PART$21 following visit must continue outbound except for shield; state {actor.NativeState}/{native[part+4]}, position {actor.Position}/{new Vector2(native.Word(part+12)/256f,native.Word(part+10)/256f)}.");
                world.Clear();owner.Free();
            });
    }
}
