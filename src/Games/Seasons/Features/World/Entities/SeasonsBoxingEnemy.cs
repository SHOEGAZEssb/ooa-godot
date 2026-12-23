namespace Oracles;

// native enemy slots are authoritative for the fighter and his independently hit-testable glove.
internal abstract partial class SeasonsBoxingEnemy : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    INativeEnemySlotRoomEntity, IRoomEntityLifetime, ISwordHittableRoomEntity, IMeleeItemCollisionRoomEntity,
    IPostObjectMeleeCollisionRoomEntity, IPostObjectLinkContactRoomEntity, IObjectCollisionHeightRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    protected readonly SeasonsGameplaySession Session;
    protected readonly SeasonsTalkNpcDatabase Data;
    private readonly ImportedEnemyDefinition _definition;
    private readonly Vector2 _start;
    internal int Slot { get; private set; }
    private int Address => ((0xd0+Slot)<<8)|0x80;
    internal int Read(int offset)=>Session.Memory.ReadWramByte(Address+offset);
    internal void Write(int offset,int value)=>Session.Memory.SetWramByte(Address+offset,unchecked((byte)value));
    protected int State { get=>Read(4); set=>Write(4,value); }
    protected int Substate { get=>Read(5); set=>Write(5,value); }
    protected int Mode { get=>Read(0x25); set=>Write(0x25,value); }
    protected int Speed { get=>Read(0x10); set=>Write(0x10,value); }
    protected int Angle { get=>Read(9); set=>Write(9,value&31); }
    public int CollisionZ => (sbyte)Read(0x0f);
    public bool Finished=>Read(0)==0;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => !Finished && State == 0
        ? EnemyDefinitionDatabase.For(_definition.AssetRoot).GraphicsHeader(_definition.Id) : null;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    public Node2D Node=>this;
    public bool MeleeReportsContact { get; private set; }
    protected SeasonsBoxingEnemy(SeasonsGameplaySession session,SeasonsTalkNpcDatabase data,int id,Vector2 start)
    {
        Session=session; Data=data; _start=start;
        _definition=EnemyDefinitionDatabase.For(SeasonsGameContent.AssetRoot).Get(id);
        InitializeVisual(new(_definition.AssetRoot,$"blaino-{id:x2}",_definition.Sprites,_definition.TileBase,_definition.Palette,
            _definition.SourceGrayscaleInverted,_definition.Animations),start,positionedOam:true);
        Visible=false;
    }
    public void BindEnemySlot(int slot,Func<int,IRoomEntity?> resolve)
    {
        Slot=slot;
        for(int i=0;i<64;i++) Write(i,0);
        Write(0,1); Write(1,_definition.Id); SetXY(_start); Write(0x24,0x80|_definition.Id);
        Write(0x26,_definition.RadiusY); Write(0x27,_definition.RadiusX); Write(0x28,_definition.RawDamage); Write(0x29,_definition.Health);
        Mode=_definition.Id==0x54 ? 0x3b : 0x40;
    }
    internal void SetXY(Vector2 position)
    {
        var fixedPoint=OracleObjectPosition.FromPixels(position);
        Word(0x0a,fixedPoint.YFixed); Word(0x0c,fixedPoint.XFixed);
        Position=fixedPoint.PixelPosition;
    }
    protected Vector2 Precise=>new(ReadWord(0x0c)/256f,ReadWord(0x0a)/256f);
    protected void Move()=>SetXY(NativeObjectMovement.ApplySpeed(Session.Memory,OracleObjectPosition.FromPixels(Precise),Speed,Angle).PrecisePosition);
    protected bool Gravity(int acceleration)
    {
        int z=(short)ReadWord(0x0e)+(short)ReadWord(0x14);
        if(z>=0) { Word(0x0e,0); return true; }
        Word(0x0e,z); Word(0x14,ReadWord(0x14)+acceleration); return false;
    }
    protected bool Tick(int counter) { Write(counter,Read(counter)-1); return Read(counter)==0; }
    protected void Word(int offset,int value) { Write(offset,value); Write(offset+1,value>>8); }
    protected int ReadWord(int offset)=>Read(offset)|(Read(offset+1)<<8);
    public void Delete() { Write(0,0); Visible=false; }
    public void ReleaseEnemySlot() { for(int i=0;i<64;i++) Write(i,0); }
    internal int NativeAnimationParameter => AnimationParameter;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        UpdateEnemy(frame);
        if (Finished) return;
        // updateEnemies consumes the contact and advances invincibility after each slot runs.
        Write(0x2a, Read(0x2a) & 0x7f);
        int invincibility = (sbyte)Read(0x2b);
        if (invincibility != 0) Write(0x2b, invincibility - Math.Sign(invincibility));
        QueueRedraw();
    }
    protected abstract void UpdateEnemy(RoomEntityFrame frame);
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset)=>SetTransitionDrawOffset(offset);
    protected void DrawFacing(int facing) => ZIndex=ObjectDrawPriority.FromVisible(facing<2 ? 0x82 : 0x81);
    public override void _Draw()
    { if(Visible) DrawTexture(CurrentTexture, CurrentDrawOffset+SourceOamDrawOffset+new Vector2(0,CollisionZ)); }
    private Rect2 Bounds=>new(Position-new Vector2(Read(0x27),Read(0x26)),new Vector2(Read(0x27)*2,Read(0x26)*2));
    public bool ApplySwordHit(Rect2 bounds,Vector2 origin,int damage,EnemyKnockbackStrength strength,ICollection<RoomEntitySpawn> spawns)=>false;
    public bool ApplyMeleeItemCollision(int item,Rect2 bounds,Vector2 origin,int damage,ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact=false;
        if(Finished || (Read(0x24)&0x80)==0 || (Read(0x2a)&0x80)!=0 || Read(0x2b)!=0 || !ObjectCollisionDatabase.For(AssetRoot).EnemyEnabled(_definition.Id,item) || !RoomEntityManager.ObjectCollisionXYOverlaps(Bounds,bounds)) return false;
        int effect=ObjectCollisionDatabase.For(AssetRoot).Effect(Mode,item);
        if(effect==0) return true;
        if(item is not (ItemCollisionType.FistPunch or ItemCollisionType.ExpertPunch)) return false;
        Write(0x2a,0x80|item); MeleeReportsContact=true;
        if(effect is CollisionEffect.BumpLowKnockback or CollisionEffect.BumpHighKnockback)
        {
            Write(0x2c,OracleObjectMovement.Shared.RelativeAngle(origin,Position));
            Write(0x2d,effect==CollisionEffect.BumpLowKnockback ? 8 : 15);
            Write(0x2b,effect==CollisionEffect.BumpLowKnockback ? 0xf0 : 0xe6);
        }
        return true;
    }
    public void HandleLinkContact(Player player)
    {
        if(Finished || (Read(0x24)&0x80)==0 || (Read(0x2a)&0x80)!=0 || Read(0x2e)!=0 || !player.NativeObjectVulnerable ||
            !player.OverlapsEnemyCollision(Bounds,CollisionZ)) return;
        int effect=ObjectCollisionDatabase.For(AssetRoot).Effect(Mode,0);
        switch (effect)
        {
            case 5:
                player.TryApplyHarmlessContactRecoil(Position, 8, 11);
                break;
            case 1 or 2 or 3:
                var (invincibility, knockback) = effect switch { 1 => (0x19, 7), 2 => (0x22, 0x0f), _ => (0x2a, 0x15) };
                player.ApplyEnemyContactDamage(Position, _definition.DamageQuarters, RingDamageSource.Generic,
                    invincibility, knockback, allowZeroDamage: true);
                break;
            default:
                return;
        }
        Write(0x2a,0x80);
    }
}
