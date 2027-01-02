namespace Oracles;

// PART $3b tracks the first sister's blade independently of the visible
// enemy OAM. Its collision mode uses the shared native sword recoil rows.
internal sealed class PoeSwordPartRoomEntity(PoeSisterCharacter parent,RoomEntityManager world)
    : IRoomEntity,IFixedRoomEntity,IRoomEntityLifetime,IPostObjectLinkContactRoomEntity,
      ISwordHittableRoomEntity,ILinkSwordStateAwareRoomEntity,IPostObjectMeleeCollisionRoomEntity,
      ISwordAttackerKnockbackRoomEntity,INativePartHealthRoomEntity,IScreenTransitionPreloadRoomEntity
{
    private readonly Node2D _node=new(){Visible=false};
    private Rect2 _bounds;
    private bool _collision;
    private int _invincibility,_swordCollision=ItemCollisionType.L1Sword,_recoil;
    public Node2D Node=>_node;
    public NativeObjectPool NativePool=>NativeObjectPool.Part;
    public bool Finished{get;private set;}
    public bool MeleeReportsContact=>true;
    public SwordContactFlags MeleeContactFlags=>SwordContactFlags.EnemySword;
    public void SetTransitionDrawOffset(Vector2 offset){}
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { UpdateFrame(default,spawns);return ScreenTransitionPresentation.Hidden; }
    public void ClearHealthAndCollision()=>_collision=false;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(!GodotObject.IsInstanceValid(parent)||parent.IsDead){Finished=true;return;}
        if(_invincibility!=0)_invincibility+=_invincibility>0?-1:1;
        _collision=parent.NativeCollisionEnabled&&!parent.WeaponFacesTarget;
        if(parent.Direction is <0 or >5){_collision=false;return;}
        var (offset,radii)=PoeSisterData.Shared.Weapon(parent.Direction);
        _node.Position=parent.Position.Floor()+offset;
        _bounds=new(_node.Position-radii,radii*2);
    }
    public void SetLinkSwordState(SwordActionState state,int level,int? itemCollisionType=null)
        =>_swordCollision=itemCollisionType??SwordCollision.Type(state,level);
    public bool ApplySwordHit(Rect2 hitbox,Vector2 origin,int damage,EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns)
    {
        var data=ObjectCollisionDatabase.For(parent.AssetRoot);
        if(!_collision||_invincibility!=0||!data.PartEnabled(0x3b,_swordCollision)||
            !RoomEntityManager.ObjectCollisionXYOverlaps(_bounds,hitbox))return false;
        int effect=data.Effect(0x67,_swordCollision);
        switch(effect)
        {
            case CollisionEffect.Effect32:case CollisionEffect.Effect33:
                _recoil=effect==CollisionEffect.Effect32?6:8;
                _invincibility=-(_recoil+3);
                break;
            case CollisionEffect.BumpWithClinkHighKnockback:_invincibility=-26;break;
            case CollisionEffect.ShieldBumpWithClink:_invincibility=-16;_recoil=11;break;
            case CollisionEffect.None:return false;
            default:throw new NotSupportedException($"Poe sword native collision {effect:x2}.");
        }
        spawns.Add(new EnemyClinkSpawn(BoomerangCollisionResponse.Midpoint(_node.Position.Floor(),hitbox.GetCenter().Floor())));
        return true;
    }
    public bool TryGetSwordAttackerKnockback(EnemyKnockbackStrength strength,out SwordAttackerKnockback response)
    {
        response=new(_node.Position,_recoil);
        bool hasRecoil=_recoil!=0;_recoil=0;return hasRecoil;
    }
    public void HandleLinkContact(Player player)
    {
        if(!_collision||_invincibility!=0||!player.EnemyContactHeightOverlaps(0))return;
        if(player.IsUsingShield&&player.ShieldCollisionBounds.Intersects(_bounds))
        {
            if(!player.CanAcceptShieldCollision)return;
            bool high=player.Inventory.ShieldLevel==1;
            _invincibility=high?-21:-16;
            player.ApplyShieldCollisionRecoil(_node.Position,high?15:8,high?19:11);
            world.OnSoundRequested(SoundId.SndClink);
        }
        else if(player.OverlapsEnemyCollision(_bounds))
            player.ApplyNativeLinkContactEffect(_node.Position,2,CollisionEffect.DamageLink,nativeContactMask:1);
    }
}

// PART $3c is left behind by the second sister. Native animation and
// collision radius grow at counters $46 and $28.
internal sealed partial class PoeFlameRoomEntity : DungeonInteractionVisualEntity,IRoomEntity,IFixedRoomEntity,
    IRoomEntityLifetime,IPostObjectLinkContactRoomEntity,INativePartHealthRoomEntity,IObjectCollisionHeightRoomEntity,
    IUpdatesDuringDialogueRoomEntity,IUpdatesDuringRoomEntityFreeze
{
    private readonly int _z;
    private int _counter,_radius=2,_invincibility;
    private readonly RoomEntityManager _world;
    private bool _initialized,_pendingDelete;
    public Node2D Node=>this;
    public NativeObjectPool NativePool=>NativeObjectPool.Part;
    public bool Finished{get;private set;}
    public int CollisionZ=>_z;
    public bool UpdatesDuringDialogue=>!_initialized;
    public bool UpdatesDuringRoomEntityFreeze=>!_initialized;
    internal PoeFlameRoomEntity(PoeFlameSpawn spawn,RoomEntityManager world)
    {
        _z=spawn.ZHigh;_world=world;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(world.AssetRoot,"poe_flame"),spawn.Position,0);
        Visible=false;
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset)=>SetTransitionDrawOffset(offset);
    public void ClearHealthAndCollision()=>_pendingDelete=true;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(_pendingDelete){Finished=true;return;}
        if(!_initialized)
        {
            _initialized=true;_counter=100;Visible=true;
            ZIndex=ObjectDrawPriority.FromVisible(0x83);
            return;
        }
        if(_invincibility!=0)_invincibility+=_invincibility>0?-1:1;
        if(--_counter==0){Finished=true;return;}
        if(_counter==70){_radius=4;SetAnimation(1);}
        else if(_counter==40){_radius=6;SetAnimation(2);}
        else AdvanceAnimation();
    }
    public void HandleLinkContact(Player player)
    {
        if(!_initialized||Finished||_pendingDelete||_invincibility!=0||!player.EnemyContactHeightOverlaps(_z))return;
        var bounds=new Rect2(Position.Floor()-new Vector2(_radius,_radius),new Vector2(_radius*2,_radius*2));
        if(player.Inventory.ShieldLevel==3&&player.CanAcceptShieldCollision&&player.IsUsingShield&&
            RoomEntityManager.ObjectCollisionXYOverlaps(bounds,player.ShieldCollisionBounds))
        {
            _invincibility=-28;
            player.ApplyShieldCollisionRecoil(Position,0,16);
            _world.OnSoundRequested(SoundId.SndBombLand);
            _world.OnSoundRequested(SoundId.SndClink2);
            return;
        }
        if(player.NativeObjectVulnerable&&player.OverlapsEnemyCollision(bounds,_z))
            player.ApplyNativeLinkContactEffect(Position,2,CollisionEffect.DamageLink,nativeContactMask:1);
    }
    public override void _Draw()
    {
        if(Visible&&!Finished)
            DrawTexture(CurrentTexture,CurrentDrawOffset+Vector2.Down*_z+TransitionDrawOffset);
    }
}

internal sealed record PoeSwordPartSpawn(PoeSisterCharacter Parent):PartSlotSpawn;
internal sealed record PoeFlameSpawn(Vector2 Position,int ZHigh):PartSlotSpawn;
internal sealed record PoeDarkRoomSpawn(LightableTorchState State):PartSlotSpawn;
