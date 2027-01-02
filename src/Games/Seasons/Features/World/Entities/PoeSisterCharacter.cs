namespace Oracles;

// ENEMY $7e (first sister) and $76 (second sister). Their first encounters
// and paired miniboss reuse the original common state dispatch.
internal sealed partial class PoeSisterCharacter : EnemyCharacter
{
    internal const int FirstId=0x7e, SecondId=0x76, FirstFightMode=0x5c, PairMode=0x46;
    private readonly SeasonsGameplaySession _session;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly LightableTorchState _torches;
    private readonly PoeSisterData _data=PoeSisterData.Shared;
    private int _counter, _angle, _direction=0xff, _heightPhase, _speed, _lastHealth, _curve;
    private int _torchCycle, _torchCountdown;
    private byte _torch;
    private Vector2 _torchTarget, _wiggleBase;
    private bool _collision, _hitSinceHide, _extinguished, _deathDialogue, _bossDeath;
    internal int Id { get; }
    internal int SubId { get; }
    internal int State { get; private set; }
    internal int Mode => SubId==0?FirstFightMode:PairMode;
    internal int Counter => _counter;
    internal int Direction => _direction;
    internal int Angle => _angle;
    internal int Speed => _speed;
    internal int ZHigh => State>=8?_data.HoverHeight(_heightPhase):0;
    internal bool First => Id==FirstId;
    internal bool WeaponFacesTarget { get; private set; }
    internal bool FirstFightDefeat => SubId==0;
    internal bool LastPairedDefeat { get; private set; }
    internal int CollisionType=>First&&!WeaponFacesTarget?FirstId:SecondId;
    internal override bool InitializationPending => State==0;
    internal override bool NativeCollisionEnabled => _collision && base.NativeCollisionEnabled;
    internal override bool CollisionEnabled => NativeCollisionEnabled;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset+Vector2.Down*ZHigh;
    protected override void CompleteKnockbackDeath() { }

    internal PoeSisterCharacter(SeasonsGameplaySession session, OracleRoomData room,
        LightableTorchState torches, Vector2 position,int id,int subId)
    {
        if(id is not(FirstId or SecondId)||subId is not(0 or 1))
            throw new ArgumentOutOfRangeException(nameof(id));
        _session=session; _world=session.Entities; _room=room; _torches=torches;
        Id=id;SubId=subId;
        var definition=EnemyDefinitionDatabase.For(room.AssetRoot).Get(id,subId);
        InitializeEnemy(position,EnemyCharacterConfiguration.FromImported(definition),
            positionedOam:true,deferNativeInitialization:true);
        Visible=false;
        ZIndex=ObjectDrawPriority.FromVisible(0x82);
    }

    internal override bool TakeSwordHit(Vector2 origin,int damage)
        =>TakeSpeciesNoKnockbackHit(origin,damage,ref _collision);
    internal override bool TakeDeferredNoKnockbackHit(Vector2 origin,int damage)=>TakeSwordHit(origin,damage);
    internal override bool TakeBurnHit(int damage)=>false;

    private PoeSisterCharacter? Partner => _world.Entities<PoeSisterCharacter>()
        .FirstOrDefault(actor=>actor!=this && actor.SubId==1 && !actor.IsDead);

    internal void Update(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(State==0)
        {
            ConsumeNativeStandardInit(_world.Random);
            _world.RuntimeState.SetField("wEnemyIDToLoadExtraGfx",(byte)Id);
            if(First && !_world.TryCreatePart(new PoeSwordPartSpawn(this))) return;
            _heightPhase=_world.Random.Next().Value;
            _direction=0xff;
            _speed=First?0x3c:0x46;
            _lastHealth=Health;
            if(SubId==0)
            {
                State=11;_counter=60;
                _world.RuntimeState.SetField("wLoadedTreeGfxIndex",1);
                Visible=true;_collision=false;
                RestartAnimation(2);
            }
            else
            {
                if(!First && !_world.TryCreatePart(new PoeDarkRoomSpawn(_torches))) return;
                Health+=6;_lastHealth=Health;
                State=8;
                _world.InitializeBossRoomWithExtraGraphics(SecondId);
                RestartAnimation(3);
            }
            return;
        }

        bool hit=NativeHitPending;
        AdvanceInvincibilityCounter();
        ConsumeNativeHitStatus();
        if(!hit && Health==0)
        {
            AdvanceDeath(spawns);
            return;
        }
        // poeSister5fc2 returns Z for JUST_HIT without a health change;
        // the species skips its height/AI visit in that case.
        if(hit && Health==_lastHealth)return;
        if(hit)
        {
            _lastHealth=Health;_hitSinceHide=true;
            if(State>=15)
            {
                if(AnimationParameter!=2) _room.WritePackedLayoutWithoutCollision(_torch,9);
                HideAgain();
                if(Health==0)return;
            }
        }
        if(SubId==1)
        {
            if(_torches.LitCount==0)
            {
                if(_torchCountdown==0)_torchCountdown=24;
                if(--_torchCountdown==0 && _world.RuntimeState.ReadField("wLinkDeathTrigger")==0 &&
                    !_session.Transitions.IsTransitioning)
                {
                    _world.OnSoundRequested(SoundId.SndTeleport);
                    _session.Transitions.RequestNativeFadeOutWarp(new(_room.Group,_room.Id,0,0,0,5,0x5b,0x57,0,3,
                        DirectFadeOut:true,NativeSource:"poeSister604b@warpDest"));
                    return;
                }
            }
            else _torchCountdown=0;
        }
        if(State>=8)_heightPhase=(_heightPhase-1)&255;
        Vector2 target=frame.LinkTarget??frame.Player?.EnemyContactPosition??_session.Link.Position;
        switch(State)
        {
            case 8:
                if(_world.RuntimeState.ReadWramByte(0xccad)!=0)break;
                _session.DisabledObjects=1;State=9;_counter=45;break;
            case 9:
                if(--_counter!=0)Visible=!Visible;
                else{State=10;_counter=31;Visible=true;}
                break;
            case 10:
                if(--_counter!=0)
                {
                    if(!First&&_counter==1){_session.DisabledObjects=0;_session.ShowText(0x0a05);}
                    else AdvanceAnimation();
                    break;
                }
                State=11;_counter=45;
                if(!First){_world.SetNativeActiveMusic(0x2d);_world.OnSoundRequested(0x2d);}
                break;
            case 11:
                if(--_counter!=0){Visible=!Visible;break;}
                State=12;_counter=16;
                if(_hitSinceHide){_hitSinceHide=false;_counter+=44;}
                Visible=false;break;
            case 12:
                if(--_counter!=0)break;
                State=13;_counter=First?48:24;
                Relocate(target);
                if(First)Visible=true;
                break;
            case 13:
            case 15:
                if(--_counter==0)
                {
                    State++;_counter=48;_collision=true;
                    if(First)Position=_wiggleBase;
                    else Visible=true;
                    break;
                }
                if(First)
                {
                    int d=(_counter&0x3c)>>2;
                    if((_counter&2)!=0)d=-d;
                    Position=_wiggleBase+((_direction&1)!=0?new Vector2(0,d):new Vector2(d,0));
                }
                else Visible=!Visible;
                break;
            case 14:
                if(--_counter==0){HideAgain();break;}
                if(!First)
                {
                    if((_counter&7)==0){_angle=(_angle+_curve)&31;UpdateDirection();}
                    if((_counter&7)==0)_world.TryCreatePart(new PoeFlameSpawn(Position,ZHigh));
                }
                Move(_angle);AdvanceAnimation();break;
            case 16:
                if(Math.Abs(_torchTarget.X-Position.Floor().X)<=12&&Math.Abs(_torchTarget.Y-Position.Floor().Y)<=7)
                {
                    State=17;_direction=4+((_angle&16)>>4);RestartAnimation(_direction);_extinguished=false;
                }
                else {_angle=Toward(_torchTarget);Move(_angle);AdvanceAnimation();}
                break;
            case 17:
                AdvanceAnimation();
                if(AnimationParameter==0xff){HideAgain();break;}
                if(AnimationParameter==1&&!_extinguished&&_world.TryCreateLightableTorch(_torches,_torch))
                {
                    _extinguished=true;
                    Animation.SetParameter(2);
                    if(_torches.LitCount!=0)_torches.DecrementLitCount();
                    _session.Rooms.TrySetTile(_torch,8);
                    _world.OnRoomTileChanged();
                }
                break;
        }
        if(First&&_direction is >=0 and <=5)
            WeaponFacesTarget=_data.SwordFacesTarget(_direction,Toward(target));
    }

    internal void EnterGale(){State=5;_collision=false;}
    private void HideAgain(){State=11;_counter=24;_collision=false;}
    private int Toward(Vector2 target)=>OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),target.Floor());
    private void UpdateDirection()
    {
        _direction=((_angle+4)&0x18)>>3;SetAnimation(_direction);
    }
    private void Move(int angle)=>Position=NativeObjectMovement.ApplySpeed(_world.RuntimeState,
        OracleObjectPosition.FromPixels(Position),_speed,angle).PrecisePosition;

    // func_5ea3 writes yh/xh only; existing fractional coordinates survive relocation.
    private void SetHighPosition(Vector2 position) => Position=position+(Position-Position.Floor());

    private void Relocate(Vector2 target)
    {
        int index=0;
        if(SubId==1)
        {
            _torchCycle=(_torchCycle+1)&15;
            if(_data.TriesTorch(_torchCycle))
            {
                int slot=_world.Random.Next().Value&3;
                for(int visit=0;visit<4;visit++)
                {
                    slot=(slot+1)&3;byte packed=_data.Torch(slot);
                    if(_room.GetPackedStorageMetatile(packed)!=9)continue;
                    _torch=packed;_room.WritePackedLayoutWithoutCollision(packed,8);
                    _torchTarget=OracleRoomData.MetatileCenter(packed);
                    SetHighPosition(_torchTarget+_data.Offset(First,packed&6));
                    State=15;_angle=Toward(_torchTarget);_wiggleBase=Position;UpdateDirection();
                    return;
                }
            }
        }
        do
        {
            index=_world.Random.Next().Value&6;
            SetHighPosition(target.Floor()+_data.Offset(First,index));
        }while(Position.Y<0||Position.Y>=176||Position.X<0||Position.X>=240||Math.Abs(Position.X-target.X)>=64);
        _wiggleBase=Position;
        if(First)_angle=(index*4)^16;
        else
        {
            bool below=target.Y>=88;_curve=below?2:-2;_angle=_data.CurveAngle(index+(below?1:0));
        }
        UpdateDirection();
    }

    private void AdvanceDeath(ICollection<RoomEntitySpawn> spawns)
    {
        if(!_deathDialogue)
        {
            if(_session.Dialogue.IsOpen)return;
            _deathDialogue=true;_collision=false;
            _session.ShowText(SubId==0?(First?0x0a02:0x0a04):(First?0x0a06:0x0a07));
            if(SubId==1)Visible=false;
            return;
        }
        if(_session.Dialogue.IsOpen)return;
        if(SubId==0)
        {
            _world.TryCreatePuzzlePuff(Position);
            Finish();return;
        }
        if(Partner!=null)
        {
            spawns.Add(new EnemyDeathPuffSpawn(Position,EnemyId:Id,DecrementsRoomCount:true,
                DropsItem:false,ZHigh:ZHigh,SourceEnemy:this));
            Finish();return;
        }
        LastPairedDefeat=true;
        _counter=AdvanceBossDeath(_world,Id,ref _bossDeath,_counter,spawns,ZHigh);
    }
}
