
namespace Oracles;

internal sealed partial class KingMoblinBomb : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => State == 0;
    // visible bit6 enables the common terrain shadow. The explosion handlers
    // and minion escape throw explicitly clear it ($82/$83 and $81).
    int? ITerrainShadowSource.TerrainShadowZHigh => _terrainEffects ? ZFixed >> 8 : null;

    internal KingMoblinBoss Boss { get; private set; } = null!;
    internal KingMoblinMinion? Minion { get; private set; }
    internal int State { get; private set; }
    internal int Fuse { get; private set; }
    internal int Flashes { get; private set; }
    internal int ZFixed => _motion.ZFixed;
    internal int NativePartId => Small ? PartId.Bomb : PartId.KingMoblinBomb;
    internal int NativeAngle => _angle;
    internal int NativeSpeed => _speed;
    internal int SpeedZ => _motion.SpeedZ;
    internal int FlashLimit => _flashLimit;
    internal bool DamagedLink => _damagedLink;
    internal int NativeContactDamage => unchecked((byte)(-2 * Boss.Data.Actor(NativePartId).DamageQuarters));
    // Both handlers select one fixed priority bucket and explicitly control
    // terrain effect bit6. The common outgoing draw rejection clears all bits.
    internal int NativeVisibleFlags => Visible
        ? 0x80 | (_terrainEffects ? 0x40 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex)
        : 0;
    internal int NativePartOamFlags =>
        (State == (Small ? 3 : 5) ? 8 : 0) | Animation.BasePalette;
    internal int Radius { get; private set; }
    // partLoadGraphicsAndProperties installs the descriptor; partCode47 sets bit7 on landing.
    internal int NativeSmallBombCollisionType => Boss.Data.SmallBombCollisionType | (State==3 ? 0x80 : 0);
    internal int NativeSmallBombCollisionMode => Boss.Data.SmallBombCollisionMode;
    internal bool Held => !Small && State==2 && !_released;
    internal bool ReservedBraceletChildActive => _braceletThrow?.Active == true;
    internal NativeBraceletThrow? ReservedThrow => _braceletThrow;
    internal void WriteReservedBraceletAngle(int angle) => _braceletThrow?.SetAngle(angle);
    private CarriedObjectMotion _motion;
    private int _angle, _speed, _flashLimit;
    private bool _released, _damagedLink, _terrainEffects;
    private bool _settled;
    private NativeBraceletThrow? _braceletThrow;
    private Player? _holder;
    private bool Small => Minion is not null;
    internal override bool CollisionEnabled => false;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset+new Vector2(0,_motion.ZFixed>>8);
    internal void Initialize(KingMoblinBoss boss,KingMoblinMinion? minion)
    {
        Boss=boss; Minion=minion;
        if(minion is null) boss.Bomb=this; else minion.Bomb=this;
        // ecom_spawnProjectile copies high XYZ into a freshly cleared PART.
        InitializeEnemy((minion?.Position ?? boss.Position).Floor(),
            EnemyCharacterConfiguration.FromImported(boss.Data.Actor(NativePartId)),positionedOam:true,
            animationNativeCursors:boss.Data.BombCursors(Small));
        CopyPositionHigh(minion?.Position??boss.Position,minion?.ZFixed??boss.ZFixed);
        _angle=minion is null?boss.Angle:0;
        Name=minion is null?"KingMoblinBomb":"KingMoblinMinionBomb";
        if (minion is null)
            _braceletThrow = new(boss.World.Room, 0, () => Held, () => !IsDead && State == 2 && _released && !_settled,
                () => Position, () => ZFixed, (position, zHigh) => CopyPositionHigh(position, zHigh << 8),
                _ => { _released = true; _holder = null; }, () => _settled = true,
                ApplyMovementSpeed, BraceletWeightDatabase.For(AssetRoot), boss.World.Throwing,
                angle => _angle = angle);

    }
    internal void Throw(int angle,int? speedZ,int? speed=null,bool terrainEffects=true)
    {
        State=Small?2:3; _angle=angle;
        _terrainEffects=terrainEffects;
        if(speedZ.HasValue) _motion.SpeedZ=speedZ.Value;
        if(speed.HasValue) _speed=speed.Value;
    }
    internal void GrabByBoss(Vector2 position,int zFixed) {State=1; CopyPositionHigh(position,zFixed);}
    internal void CopyPositionHigh(Vector2 position,int zFixed)
    {
        // objectCopyPosition[WithOffset]/objectTakePosition retain this
        // PART's low bytes rather than transferring the parent's fractions.
        Position=new Vector2(OracleObjectPosition.HighByte(position.X),
            OracleObjectPosition.HighByte(position.Y))+Position-Position.Floor();
        _motion.ZFixed=unchecked((short)((zFixed&0xff00)|(_motion.ZFixed&0xff)));
    }
    internal void UpdateFrame(RoomEntityFrame frame)
    {
        if(IsDead) return;
        if(Small) {UpdateSmall(frame); QueueRedraw(); return;}
        switch(State)
        {
            case 0:
                State=1; _speed=0x55; Position+=new Vector2(0,8);
                ZIndex=ObjectDrawPriority.BehindLinkZIndex; // kingMoblinBomb_state0: visiblec2.
                _terrainEffects=true;
                Fuse=Boss.Data.Bytes("fuses")[Boss.World.Random.Next().Value&3];
                _flashLimit=Boss.Data.Bytes("flashes")[Boss.Health-1]; break;
            case 1: TickFuse(frame.Counter); break;
            case 2:
                // kingMoblinBomb_state2@atRest restores visiblec2 only after
                // the reserved bracelet child finishes its throw and bounces.
                if(_settled) { State=4; ZIndex=ObjectDrawPriority.BehindLinkZIndex; }
                else if(_braceletThrow is { Active: true } child && Position.Y<0x30 && (ZFixed>>8)==0)
                    child.SlowOnPlatform();
                TickFuse(frame.Counter); break;
            case 3:
                if(!TickFuse(frame.Counter)) break;
                if(OracleObjectMath.UpdateSpeedZ(ref _motion.ZFixed,ref _motion.SpeedZ,0x20))
                {
                    Boss.World.Sound(SoundId.SndBombLand);
                    int rebound=(-_motion.SpeedZ)>>1;
                    if(rebound> -0x80) {State=4; _motion.ZFixed=0; TickFuse(frame.Counter); break;}
                    _motion.SpeedZ=rebound;
                }
                Move(); break;
            case 4: TickFuse(frame.Counter); break;
            case 5:
                if(AnimationParameter==255) {Finish(); break;}
                Radius=AnimationParameter;
                if(Radius!=0)
                {
                    DamageLink(frame.Player);
                    Boss.HitByBlast(BlastBounds());
                }
                AdvanceAnimation(); break;
            default: throw new System.NotSupportedException($"PART_KING_MOBLIN_BOMB $3f: unsupported native state ${State:x2}.");
        }
        QueueRedraw();
    }
    private bool TickFuse(int frame)
    {
        if(Fuse!=0 && (frame&1)!=0) return true;
        if(Fuse!=0) Fuse--;
        if(Fuse!=0) return true;
        if((AnimationParameter&1)!=0)
        {
            Animation.ConsumeParameter();
            if(++Flashes>=_flashLimit) {Explode(); return false;}
        }
        AdvanceAnimation(); return true;
    }
    internal void UpdateBraceletChild(Player player, bool frozen = false)
    {
        // PART $47 is a separate ballistic throw. The large bomb uses
        // the common reserved ITEM C, independently of its PART position.
        if (_braceletThrow is not { } child) return;
        if (!child.Active && (IsDead || State != 2 || _settled)) return;
        if (!_released && !frozen)
        {
            if (!player.IsCarryingObject)
                child.Begin(OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector), 0xff, false);
            else
            {
                var offset = CarriedObjectMotion.HeldOffset(player);
                CopyPositionHigh(new((byte)((int)player.PrecisePosition.X + offset.X),
                    (byte)(int)player.PrecisePosition.Y), (player.EnemyContactZ + offset.Y) << 8);
            }
        }
        child.Update(Boss.World.Sound, frozen);
        QueueRedraw();
    }
    private void UpdateSmall(RoomEntityFrame frame)
    {
        if(State==0)
        {
            State=1; _speed=0x50; _motion.SpeedZ=-0x280;
            ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex; // PART $47 state0: visiblec1.
            _terrainEffects=true;
        }
        switch(State)
        {
            case 1:
                CopyPositionHigh(Minion!.Position,Minion.ZFixed);
                break;
            case 2:
                Move();
                if(OracleObjectMath.UpdateSpeedZ(ref _motion.ZFixed,ref _motion.SpeedZ,0x20)) Explode();
                else AdvanceAnimation(); break;
            case 3:
                AdvanceAnimation(); Radius=AnimationParameter;
                if(Radius==255) Finish(); break;
        }
    }
    private void Explode()
    {
        _terrainEffects=false;
        // ITEM C already visited this update. Its next visit detects the
        // related PART state change and retires itself, just like the ROM.
        if(Held) _holder?.EndCarriedObjectPose();
        _holder=null;
        // both native handlers write oamFlags=$0a: bit 3 selects the
        // persistent common-sprites bank, not the common-items bomb sheet.
        var explosion=Boss.World.Throwing;
        var record=Boss.Data.Actor(NativePartId) with {
            Sprites=[explosion.ExplosionSprite],TileBase=explosion.ExplosionTileBase,Palette=explosion.ExplosionPalette};
        InitializeEnemy(Position,EnemyCharacterConfiguration.FromImported(record),initialAnimation:1,positionedOam:true,
            animationNativeCursors:Boss.Data.BombCursors(Small));
        ZIndex=Small?ObjectDrawPriority.FixedLowPriorityZIndex:ObjectDrawPriority.BehindLinkZIndex;
        State=Small?3:5; Radius=0; Boss.World.Sound(SoundId.SndExplosion);
    }
    private Rect2 BlastBounds() => new(Position-new Vector2(Radius,Radius),new Vector2(Radius*2,Radius*2));
    internal void HandleLinkContact(Player player)
    {
        // PART_BOMB $47 uses collisionEffect02 after all objects; $3f
        // explicitly damages Link inside its part handler instead.
        if(!Small || IsDead || State==0 || (NativeSmallBombCollisionType & 0x80)==0) return;
        var collisions=ObjectCollisionDatabase.For(AssetRoot);
        if(collisions.PartEnabled(NativeSmallBombCollisionType,ItemCollisionType.Link) &&
            collisions.Effect(NativeSmallBombCollisionMode,ItemCollisionType.Link)==CollisionEffect.DamageLink)
            DamageLink(player);
    }
    private void DamageLink(Player player)
    {
        if(!Small && Radius==0 || _damagedLink || !player.NativeObjectVulnerable ||
            Small && !RoomEntityManager.ObjectCollisionZOverlaps(ZFixed>>8,player.EnemyContactZ,7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(BlastBounds(),new Rect2(player.EnemyContactPosition-new Vector2(5,5),new Vector2(10,10)))) return;
        _damagedLink=player.ApplyEnemyContactDamage(Position,Boss.Data.Actor(NativePartId).DamageQuarters,
            RingDamageSource.Generic,Small?0x22:20,Small?0x0f:0x10);
    }
    internal bool TryUseBracelet(Player player,Vector2I direction)
    {
        if(Small || IsDead) return false;
        if(Held)
        {
            _braceletThrow!.Begin(OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector),
                direction == Vector2I.Zero ? 0xff : OracleObjectMath.StrictCardinalDirectionIndex(direction) * ObjectAngle.Right,
                RingEffects.UsesStrongThrow(player.Inventory));
            player.EndCarriedObjectPose();
            return true;
        }
        if(State!=4 || player.IsCarryingObject || player.CutsceneControlled) return false;
        Vector2 delta=Position-(player.Position+(Vector2)player.FacingVector*6);
        if(System.Math.Abs(delta.X)>=13 || System.Math.Abs(delta.Y)>=13) return false;
        State=2; _released=false; _settled=false; _holder=player; _motion=new(Position);
        // kingMoblinBomb_state2@justGrabbed: visiblec1, retained on release.
        ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex;
        player.BeginCarriedObjectPose(); return true;
    }
    private void Move() => Position = ApplyMovementSpeed(
        OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;
    public override void _ExitTree() {if(Held) _holder?.EndCarriedObjectPose(); base._ExitTree();}
}
