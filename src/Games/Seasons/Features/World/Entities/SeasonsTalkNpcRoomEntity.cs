
namespace Oracles;

internal sealed class SeasonsTalkNpcRoomEntity : NativeNpcRoomEntity,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, ISeasonsPaletteUpdate
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private readonly OracleRoomData _room;
    private int _selectedState;
    private const int TalonSleeping = 0x79, TalonLeaving = 0x7a;
    private bool IsGoldenSubrosian => _source is
        { Id: SeasonsInteractionId.Subrosian, SubId: SeasonsTalkNpcDatabase.GoldenSubrosian };
    public override bool UpdatesDuringDialogue => _source.Id is 0x2a or 0xe5;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {if(UpdatesDuringDialogue)UpdateFrame(frame,[]);}
    internal SeasonsTalkNpcRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : this(session, data, source, room, data.Create(source, room, session.World.SpritePalettes,
            source.Id==0x2a?new KnowItAllBirdCharacter():null)) { }
    private SeasonsTalkNpcRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room, NpcCharacter npc)
        : base(npc, session.Memory, session.Link, index => data.Animation(source.Id, index), data.Text)
    {
        _session = session; _data = data; _source = source; _room = room;
        if (IsGoldenSubrosian || source.Id is SeasonsInteractionId.MiscBoy or SeasonsInteractionId.Bird
            or SeasonsInteractionId.FickleOldMan or SeasonsInteractionId.Impa or SeasonsInteractionId.LinkedSecretGivers
            or SeasonsInteractionId.OldManWithJewel or SeasonsInteractionId.Din or 0x4e
            or 0x2e or 0x8a or 0x8b or 0x8d)
            InitializationGraphics = PendingGraphics;
        if(npc is KnowItAllBirdCharacter bird)
        {
            int text=0x3200+source.SubId;
            string[] visual=[data.Animation(0x2a,0),data.Animation(0x2a,1),data.Animation(0x2a,2),data.Animation(0x2a,3)];
            bird.InitializeBirdBody(npc.Record with {TextId=text,Message=data.Text(text)},visual,SeasonsGameContent.AssetRoot,
                session.Random,player=>Script?.AdvanceObjectUpdate(player),()=>{});
            bird.ShowInitializedPresentation();
        }
    }
    private byte? PendingGraphics()
    {
        // din.s and dinDancingEvent.s load graphics even for post-story variants
        // that delete immediately; oldManWithJewel.s loads before script setup.
        // bird.s, fickleOldMan.s and subrosian.s load graphics before evaluating visibility.
        // impa.s first checks FinishedGame, but evaluates subtype gates after loading.
        if (_source.Id == SeasonsInteractionId.Impa && _session.Save.HasGlobalFlag(SeasonsGlobalFlag.FinishedGame))
            return null;
        // Sunken City NPCs and Fickle Girl reject invisible story variants before graphics.
        if (_source.Id is SeasonsInteractionId.MiscBoy or SeasonsInteractionId.LinkedSecretGivers or 0x2e or 0x8a or 0x8b or 0x8d &&
            !_data.ShouldShow(Entity.Record, _session.Save, _session.Memory)) return null;
        // miscBoyNpcs.s saves the selected story subtype and uses var03
        // (the placement's upper nibble) for interactionInitGraphics.
        int subId = _source.Id == SeasonsInteractionId.MiscBoy ? _source.SubId >> 4 : _source.SubId;
        return InteractionGraphicsHeaders.For(AssetRoot).Get(_source.Id, subId);
    }

    private int StorySubId() => _source.Id switch
    {
        SeasonsInteractionId.FickleOldMan => SeasonsNpcStoryState.HoronStage(_session.Save, _session.Memory),
        SeasonsInteractionId.MiscBoy when _source.SubId >> 4 == 3 => SeasonsNpcStoryState.SunkenStage(_session.Save),
        SeasonsInteractionId.MiscBoy => SeasonsNpcStoryState.HoronStage(_session.Save, _session.Memory),
        _ => _source.SubId
    };
    protected override void ObjectByteWritten(int offset, int value)
    {
        if (Entity is not KnowItAllBirdCharacter bird) return;
        if (offset == 0x48) bird.Direction = value;
        if (offset == 0x77) bird.TalkingSignal = value != 0;
    }
    internal bool NativeTalk => _source.Id == SeasonsInteractionId.Goron && _source.SubId >> 4 == 2;
    internal override bool TryNativeTalk(NpcInteractionTarget target)
    {
        if (!NativeTalk) return false;
        WriteByte(0x71, 1); target.Begin(); return true;
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var selected = _data.Select(Entity.Record, _session.Save, _session.Memory);
        if (!selected.Visible) { Delete(); return false; }
        WriteByte(0x44, 1);
        int id=_source.Id;
        bool secretGoron = id == SeasonsInteractionId.Goron && _source.SubId == SeasonsTalkNpcDatabase.SecretGoron;
        if (id == SeasonsInteractionId.FickleOldMan) WriteByte(0x42, StorySubId());
        if (id is 0x3e or 0x3b)
        {
            WriteByte(0x43, _source.SubId >> 4);
            WriteByte(0x42, id == 0x3b ? _source.SubId & 15 : StorySubId());
        }
        if (id == SeasonsInteractionId.Goron)
        {
            const int subId = 0x42, mode = 0x43, goronPage = 0x37, secretPage = 0x53;
            WriteByte(subId, SeasonsTalkNpcDatabase.GoronVariant(_source.SubId));
            WriteByte(mode, _source.SubId >> 4);
            SetHighTextIndex(secretGoron ? secretPage : goronPage);
        }
        if (id is 0x40 or 0x41 or 0xb8)
        {
            const int piratianAndAmbiPage = 0x3a;
            SetHighTextIndex(piratianAndAmbiPage);
        }
        if (id == 0x41)
        {
            WriteByte(0x7a, _session.Save.HasTreasure(TreasureId.Essence) && _session.Inventory.Essences >= 0x20 ? 1 : 0);
            WriteByte(0x7b, !_session.Save.HasTreasure(SeasonsTreasureId.PiratesBell) ? 0 : _session.Save.ReadField("wPirateBellState") == 0 ? 1 : 2);
            if (_session.Save.HasGlobalFlag(SeasonsGlobalFlag.PiratesLeftForShip)) { Delete(); return false; }
        }
        if (id == 0xa4)
        {
            SetHighTextIndex(0x3b);
            WriteByte(0x49, 4);
            WriteByte(0x7f, _session.Save.HasTreasure(SeasonsTreasureId.PiratesBell) && _session.Save.ReadField("wPirateBellState") == 0 ? 1 :
                _session.Save.HasTreasure(SeasonsTreasureId.HardOre) ? 2 : _session.Save.HasGlobalFlag(SeasonsGlobalFlag.FinishedGame) ? 3 : 0);
        }
        if(id is 0x8a or 0x8b or 0x8d)WriteByte(0x49,4);
        if (id == SeasonsInteractionId.OldManWithJewel)
        {
            // oldManWithJewel.s snapshots the essence count in var38 on initialization.
            const int jewelTextPage = 0x36, essenceGate = 0x78, requiredEssences = 5, initialAnimation = 2;
            SetHighTextIndex(jewelTextPage);
            WriteByte(essenceGate, System.Numerics.BitOperations.PopCount((uint)_session.Inventory.Essences) >= requiredEssences ? 1 : 0);
            SetAnimation(initialAnimation);
        }
        if (id == SeasonsInteractionId.OldManWithRupees)
        {
            // oldManWithRupees.s initializes the text page and overrides the placement.
            const int oldManPage = 0x1f, yHigh = 0x4b, xHigh = 0x4d;
            SetHighTextIndex(oldManPage);
            WriteByte(yHigh, 0x38);
            WriteByte(xHigh, 0x80);
        }
        if (_source.Id is SeasonsInteractionId.Subrosian or 0x32 or 0xb1) WriteByte(0x49,0xff);
        // $30:$25 sets var3e before the ordinary Subrosian's two initialization script calls.
        if (IsGoldenSubrosian)
            WriteByte(SeasonsUpgradeSecretScriptHost.SecretIndex,
                GlobalFlag.BeganPlenSecret - SeasonsGlobalFlag.FirstSeasonsBeganSecret);
        _selectedState = _source.Id == 0x3e ? SeasonsNpcStoryState.HoronStage(_session.Save,_session.Memory) : 0;
        Entity.SetScriptVisible(true);
        Entity.ZIndex=id==0xb8?ObjectDrawPriority.FixedHighPriorityZIndex:ObjectDrawPriority.BehindLinkZIndex;
        // shipPiratian.s, holly.s and linkedSecredGivers.s publish objectSetVisiblec2.
        if (id is 0xb1 or SeasonsInteractionId.Holly or SeasonsInteractionId.LinkedSecretGivers)
            Entity.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        bool linkedNpc = id is SeasonsInteractionId.LinkedFountainLady or SeasonsInteractionId.ZeldaVillagerBc
            or SeasonsInteractionId.LinkedSecretGivers;
        Script = linkedNpc || IsGoldenSubrosian || secretGoron || _source is { Id: 0x40, SubId: 7 }
            ? new SeasonsUpgradeSecretScriptHost(this, _session, _data, selected.Script)
            : id is 0x41 or 0xa4 ? new SeasonsPirateScriptHost(this, _session, _data, selected.Script)
            : new SeasonsTalkNpcScriptHost(this, _session, _data, selected.Script);
        // zelda.s @subid9 falls through to @faceLinkAndRunScript on the first visit.
        if (id == SeasonsInteractionId.Zelda) return true;
        if (linkedNpc)
        {
            if (id == SeasonsInteractionId.LinkedSecretGivers)
            {
                WriteByte(SeasonsUpgradeSecretScriptHost.SecretIndex, _data.NativeTable("linked-secrets")[_source.SubId]);
                return false; // $db installs the script before graphics and returns at visiblec2.
            }
            const int fairySecret = 1, pupilSecret = 2, essenceGate = 0x78;
            bool pupil = id == SeasonsInteractionId.ZeldaVillagerBc;
            if (pupil) WriteByte(essenceGate, 1); // bc_bd_be.s:func_78ce succeeded.
            WriteByte(SeasonsUpgradeSecretScriptHost.SecretIndex, pupil ? pupilSecret : fairySecret);
            return true; // Both actors run linkedGameNpcScript on their initialization visit.
        }
        if (id == SeasonsInteractionId.Holly)
        {
            WriteByte(0x5a, 0xc2);
            return false; // Holly runs her selected script on the next slot visit.
        }
        if(_source.Id==0xe5)
        {
            Entity.SetBasePalette(Entity.Record.Palette+_source.SubId);
            Script.InitializeActorCollisionRadii("Self");Script.SetActorButtonSensitive("Self");return false;
        }
        if (id == SeasonsInteractionId.Talon)
        {
            const int sleepingAnimation = 3;
            WriteByte(TalonSleeping, 1);
            SetHighTextIndex(SeasonsTalkNpcDatabase.TradePage);
            SetAnimation(sleepingAnimation);
            Entity.AnimateAsNpcOneUpdate(frame.Player);
            return false;
        }
        if (id is SeasonsInteractionId.Mittens or SeasonsInteractionId.MittensOwner)
        {
            const int state = 0x44, ownerState = 2, calling = 0, resting = 2;
            SetHighTextIndex(SeasonsTalkNpcDatabase.TradePage);
            bool owner = id == SeasonsInteractionId.MittensOwner;
            if (owner) WriteByte(state, ownerState);
            SetAnimation(owner && _source.SubId == 0 ? calling : resting);
            Entity.AnimateAsNpcOneUpdate(frame.Player);
            return false;
        }
        if (_source.Id == 0x2a)
        {
            ((KnowItAllBirdCharacter)Entity).InitializeNative();return false;
        }
        if (_source.Id == 0x2e)
        {
            int direction=_room.Id==0x6d?0:1;WriteByte(0x48,direction);if(direction!=0)SetAnimation(direction);
            var offset=FickleOffset();
            _session.Entities.TryAllocateInteraction(()=>new SeasonsFickleGirlEffectRoomEntity(_session,_data,
                _source with {Id=0x8e,SubId=0,X=(int)offset.Position.X,Y=(int)offset.Position.Y},_room,this));
            UpdateFickleGirl(frame.Player,false);return false;
        }
        if (_source.Id == 0xc8)
        {
            WriteByte(0x78,0x28);_room.SetPackedLayoutWithoutGraphics((byte)_room.GetPackedPosition(Entity.Position),0);
            Entity.SetAnimationCounter(1);Entity.AdvanceAnimationUpdates(1);UpdateBoomerangSubrosian(frame.Player);return false;
        }
        if (_source.Id == 0x42) SetAnimation(2);
        if (_source.Id == SeasonsInteractionId.Din)
        {
            SetAnimation(6);
            _session.Memory.SetField("wInteractionIDToLoadExtraGfx", SeasonsInteractionId.Din);
            _session.Memory.SetField("wLoadedTreeGfxIndex", SeasonsInteractionId.Din);
            return false;
        }
        if (_source.Id == 0x4e)
        {WriteByte(0x45,1);UpdateTroupe(frame.Player);return false;}
        if (_source.Id == 0xb8)
        {SetAnimation(2);Entity.AdvanceAnimationUpdates(1);return false;}
        if (_source.Id is 0x40 or 0x41)
        {
            if (_source.SubId == 9) _room.SetPackedLayoutWithoutGraphics((byte)_room.GetPackedPosition(Entity.Position),0);
            SetAnimation(4);Script.AdvanceObjectUpdate(frame.Player);UpdatePiratian(frame.Player);return false;
        }
        if (id == 0xa4) { Entity.AnimateAsNpcOneUpdate(frame.Player);SetAnimation(2);Script.AdvanceObjectUpdate(frame.Player);return false; }
        if (id == SeasonsInteractionId.Goron) { UpdateGoron(frame.Player); return false; }
        if (_source.Id == 0x3e)
        {
            Script.AdvanceObjectUpdate(frame.Player);
            if (_source.SubId >> 4 == 0)
            {
                _session.Entities.TryAllocateInteraction(() => new SeasonsBoyPlaymateRoomEntity(_session, _data, _room,
                    _source with {Id=0x83,SubId=0,X=(_source.X-3)&255}));
                WriteByte(0x76, (_session.Random.Next().Value & 0x3f) + 0x78);
            }
            else if (IsRunningSpringBoy)
            { WriteByte(0x49,8); WriteByte(0x50,0x28); WriteByte(0x4b,0x62); WriteByte(0x4d,0x28); SetAnimation(6); }
            return false;
        }
        if (_source.Id is 0x80 or 0xc2)
        { Entity.AnimateAsNpcOneUpdate(frame.Player); return false; }
        if (_source.Id is SeasonsInteractionId.Subrosian or 0x32 or 0xb1)
        {
            Script.AdvanceObjectUpdate(frame.Player);
            Script.AdvanceObjectUpdate(frame.Player);
            // subrosianWithBuckets.s ends state zero with the ordinary NPC
            // animation, Link collision and relative terrain-priority helper.
            if (_source.Id == 0x32 && !Finished) Entity.AnimateAsNpcOneUpdate(frame.Player);
        }
        else if (_source.Id != 0x9d) Script.AdvanceObjectUpdate(frame.Player);
        if (_source.Id is SeasonsInteractionId.OldManWithJewel or SeasonsInteractionId.OldManWithRupees)
            Entity.FaceLinkAndAnimateOneUpdate(frame.Player);
        if(_source.Id is 0x8a or 0x8b or 0x8d)Entity.AnimateAsNpcOneUpdate(frame.Player);
        return false;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_source.Id == SeasonsInteractionId.Subrosian &&
            ReadByte(0x44) is SeasonsHeadSmelter.AssistantMove or SeasonsHeadSmelter.AssistantDance)
        {
            bool dancing = ReadByte(0x44) == SeasonsHeadSmelter.AssistantDance;
            Npc.SetBlocksLink(false);
            if (!dancing) AdvanceScriptedJump(0x20);
            Script!.AdvanceObjectUpdate(frame.Player);
            if (dancing) SeasonsHeadSmelter.AdvanceDance(this, _session.Memory, leader: false);
            return true;
        }
        if (Entity is KnowItAllBirdCharacter bird) { bird.UpdateBird(frame.Player); return true; }
        if(_source.Id==0xe5){Script?.AdvanceObjectUpdate(frame.Player);Entity.UpdateDrawPriority(frame.Player,withTerrainEffects:true);return true;}
        if (_source.Id == SeasonsInteractionId.Mittens) { UpdateMittens(frame.Player); return true; }
        if (_source.Id == SeasonsInteractionId.Talon)
        {
            // talon.s checks the global frame before the wake script clears var39.
            const int snorePeriodFrames = 64, offsetXPixels = 10, offsetYPixels = -6;
            if (ReadByte(TalonSleeping) != 0 && frame.Counter % snorePeriodFrames == 0)
                FloatingMusicNoteRoomEntity.Spawn(_session.Entities, Entity.Position + new Vector2(offsetXPixels, offsetYPixels),
                    left: false, name: "TalonSnore", subid: 0);
        }
        if (_source.Id == 0x2e) { UpdateFickleGirl(frame.Player,true);return true; }
        if (_source.Id == 0xc8) { UpdateBoomerangSubrosian(frame.Player);return true; }
        if (_source.Id == 0x4e) {UpdateTroupe(frame.Player);return true;}
        if (_source.Id == SeasonsInteractionId.Din)
        {
            Script?.AdvanceObjectUpdate(frame.Player);
            if(ReadByte(0x78)==0)Entity.AdvanceAnimationUpdates(1);
            Entity.PreventPlayerPassing(frame.Player);Entity.UpdateDrawPriority(frame.Player,withTerrainEffects:true);
            return true;
        }
        if (_source.Id is SeasonsInteractionId.Subrosian or 0x32 or 0xb1)
        {
            if (_source.Id != 0x32)
                AdvanceScriptedJump(0x20);
            if (_source.Id is SeasonsInteractionId.Subrosian or 0x32 && _room.Group == 1)
                _room.SetPackedLayoutWithoutGraphics((byte)_room.GetPackedPosition(Entity.Position), 0);
        }
        if (_source.Id == SeasonsInteractionId.Goron) { UpdateGoron(frame.Player); return true; }
        if (_source.Id == 0x3e && _source.SubId >> 4 == 0)
        {
            if (ReadByte(0x45) == 0)
            {
                WriteByte(0x76, ReadByte(0x76) - 1);
                if (ReadByte(0x76) == 0)
                { Entity.SetAnimationCounter(1); WriteByte(0x45,1); _session.Memory.SetWramByte(0xcceb,1); Entity.AdvanceAnimationUpdates(1); }
            }
            else if (_session.Memory.ReadWramByte(0xcceb) == 2)
            { WriteByte(0x76,(_session.Random.Next().Value&0x3f)+0x78); WriteByte(0x45,0); SetAnimation(8); }
            Script?.AdvanceObjectUpdate(frame.Player); Entity.PushPlayerAwayAndUpdateDrawPriority(frame.Player); return true;
        }
        if (IsRunningSpringBoy)
        { UpdateSpringBoy(frame.Player); return true; }
        if (_source.Id == 0x3e && _source.SubId >> 4 == 1 && _selectedState >= 2)
        {
            if (ReadByte(0x45) == 0) { WriteByte(0x45,1); SetZFixed(0); SetSpeedZ(-0xc0); }
            // bird.s:updateSpeedZ falls through to beginJump on landing.
            // Rearm this repeating hop on its landing visit, rather than
            // leaving the child permanently grounded after the first arc.
            if (AdvanceScriptedJump(0x20)) SetSpeedZ(-0xc0);
        }
        return false;
    }
    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if (_source.Id == SeasonsInteractionId.Talon && ReadByte(TalonLeaving) != 0)
        {
            Entity.SetBlocksLink(false);
            Entity.AnimateAndUpdateDrawPriorityOneUpdate(frame.Player);
            return;
        }
        if (_source.Id == SeasonsInteractionId.Holly)
        {
            // holly.s: interactionRunScript, objectUpdateSpeedZ_paramC, npcFaceLinkAndAnimate.
            AdvanceScriptedJump(0x0e);
        }
        if (_source.Id is 0x40 or 0x41) {UpdatePiratian(frame.Player);return;}
        if (_source.Id == 0x32)
        {
            Vector2 delta=OracleObjectMath.ToPixelPosition(frame.Player.Position)-OracleObjectMath.ToPixelPosition(Entity.Position);
            int direction=System.Math.Abs(delta.X)+System.Math.Abs(delta.Y)>=40?4:
                System.Math.Abs(delta.X)>=System.Math.Abs(delta.Y)?delta.X<0?6:2:delta.Y<0?0:4;
            if(ReadByte(0x49)!=direction){WriteByte(0x49,direction);SetAnimation(direction>>1);}
        }
        if (_source.Id==0xb8 && ReadByte(0x7f)!=0) Entity.AnimateAsNpcOneUpdate(frame.Player);
        else base.AdvanceNpc(frame);
    }
    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (Script is SeasonsPirateScriptHost pirate) pirate.AdvancePalette();
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (Script is SeasonsPirateScriptHost pirate) pirate.CancelPalette();
        base.ReleaseNativeInteractionSlot();
    }

    private void UpdatePiratian(Player player)
    {
        Entity.AdvanceAnimationUpdates(1);
        if(Entity.CurrentAnimationCounter==1)
        {
            int counter=_data.NativeTable("piratian-counters")[_session.Random.Next().Value&0x1f];
            if(counter!=0)Entity.SetAnimationCounter(counter);
        }
        Entity.PushPlayerAwayAndUpdateDrawPriority(player);
    }
    private void UpdateTroupe(Player player)
    {
        Entity.AdvanceAnimationUpdates(1);Script?.AdvanceObjectUpdate(player);
        Entity.PushPlayerAwayAndUpdateDrawPriority(player);
    }
    internal const int MittensSignal = 0xcceb;

    private void UpdateMittens(Player player)
    {
        const int phase = 0x78, counter = 0x79, angle = 0x49, speed = 0x50;
        const int right = 8, horizontalSpeed = 0x28, initialSpeedZ = -0x200, gravity = 0x28;
        const int crouchUpdates = 4, crouch = 7, jump = 8, resting = 2;
        Script?.AdvanceObjectUpdate(player);
        if (_session.Memory.ReadWramByte(MittensSignal) == 0) { Entity.FaceLinkAndAnimateOneUpdate(player); return; }
        switch (ReadByte(phase))
        {
            case 0:
                WriteByte(phase, 1);
                WriteByte(angle, right);
                WriteByte(speed, horizontalSpeed);
                SetSpeedZ(initialSpeedZ);
                WriteByte(counter, crouchUpdates);
                SetAnimation(crouch);
                break;
            case 1:
                WriteByte(counter, ReadByte(counter) - 1);
                if (ReadByte(counter) != 0) break;
                WriteByte(phase, 2);
                SetAnimation(jump);
                _session.Sound.PlaySound(SoundId.SndJump);
                break;
            case 2:
                if (!AdvanceScriptedJump(gravity)) { Move(ReadByte(speed), ReadByte(angle)); break; }
                WriteByte(phase, 3);
                WriteByte(counter, crouchUpdates);
                SetAnimation(crouch);
                _session.Sound.PlaySound(SoundId.SndGainHeart);
                break;
            case 3:
                WriteByte(counter, ReadByte(counter) - 1);
                if (ReadByte(counter) != 0) break;
                _session.Memory.SetWramByte(MittensSignal, 0);
                SetAnimation(resting);
                break;
        }
        Entity.AnimateAsNpcOneUpdate(player);
    }
    private void UpdateBoomerangSubrosian(Player player)
    {
        Script?.AdvanceObjectUpdate(player);Entity.PushPlayerAwayAndUpdateDrawPriority(player);
        if(ReadByte(0x45)==0)
        {
            WriteByte(0x78,ReadByte(0x78)-1);if(ReadByte(0x78)!=0)return;
            WriteByte(0x45,1);
            _session.Entities.TryAllocateInteraction(()=>new SeasonsNpcBoomerangRoomEntity(_session,_data,
                _source with {Id=0xc9,SubId=0,X=(int)Entity.Position.X,Y=(int)Entity.Position.Y},_room,this));
            WriteByte(0x77,1);Entity.SetAnimationCounter(1);Entity.AdvanceAnimationUpdates(1);return;
        }
        if(ReadByte(0x77)!=0)return;
        WriteByte(0x45,0);Entity.SetAnimationCounter(1);Entity.AdvanceAnimationUpdates(1);
        WriteByte(0x78,(_session.Random.Next().Value&0x3f)+0x3c);
    }
    private (Vector2 Position,int Angle) FickleOffset() => (Entity.Position+new Vector2((ReadByte(0x48)&1)==0?-8:10,2),(ReadByte(0x48)&1)==0?0x1c:6);
    private void UpdateFickleGirl(Player player,bool runScript)
    {
        if(runScript)Script?.AdvanceObjectUpdate(player);
        Entity.AdvanceAnimationUpdates(1);
        int mode=ReadByte(0x43),parameter=Entity.CurrentAnimationParameter;
        void SelectMode(){WriteByte(0x76,1);WriteByte(0x43,_session.Random.Next().Value&3);}
        bool CreateBubble(int subid)
        {var offset=FickleOffset();return _session.Entities.TryCreatePart(new SeasonsNpcBubbleSpawn(offset.Position,subid,offset.Angle));}
        if(mode==0)
        {if(parameter==0xff)SelectMode();Entity.PushPlayerAwayAndUpdateDrawPriority(player);return;}
        if(mode==1 && parameter==0 || mode>=2 && parameter!=2)
        {Entity.PushPlayerAwayAndUpdateDrawPriority(player);return;}
        SetAnimation(ReadByte(0x48)&1);SelectMode();
        int count;
        if(mode==1){count=_session.Random.Next().Value&3;if(count==0)count=1;}
        else {CreateBubble(1);count=(_session.Random.Next().Value&3)-2;if(count<0)return;count++;}
        for(int index=0;index<count;index++)if(!CreateBubble(0))return;
    }
    // miscBoyNpcs.s var03_02 uses the generic script's collision radii to
    // pause the runner. Link must be able to walk clear after he lands.
    private bool IsRunningSpringBoy => _source.Id == 0x3e && _source.SubId >> 4 == 2 &&
        _session.Memory.ReadField("wRoomStateModifier") == 0;

    private void UpdateSpringBoy(Player player)
    {
        int state=ReadByte(0x45);
        bool Wait(int address) { WriteByte(address,ReadByte(address)-1); return ReadByte(address)!=0; }
        void Advance() => WriteByte(0x45,state+1);
        void MoveBoy() => Move(ReadByte(0x50),ReadByte(0x49));
        void Run(bool animate)
        { if(animate)Entity.AdvanceAnimationUpdates(1); Script?.AdvanceObjectUpdate(player); Entity.UpdateDrawPriority(player,withTerrainEffects:true); }
        switch(state)
        {
            case 0: case 7: case 9: case 11:
                if(player.OverlapsMinibossPortal(Entity.ObjectCollisionBounds))WriteByte(0x77,12);
                if(ReadByte(0x77)!=0 && Wait(0x77)){Run(false);return;}
                MoveBoy();
                if(state==0 && (byte)Entity.Position.X>=0x4b)
                { Advance();SetSpeedZ(-0x180);WriteByte(0x50,0x14);SetAnimation(9); }
                else if(state==7 && (byte)Entity.Position.Y<0x28)
                { Advance();WriteByte(0x76,6);WriteByte(0x49,0x18); }
                else if(state==9 && (byte)Entity.Position.X<0x18)
                { Advance();WriteByte(0x76,6);WriteByte(0x49,0x10); }
                else if(state==11 && (byte)Entity.Position.Y>=0x62)
                { Advance();WriteByte(0x76,6);WriteByte(0x49,8); }
                Run(true);return;
            case 1:
                if(_session.Memory.ReadWramByte(SeasonsNpcSpringBloomRoomEntity.SignalAddress)!=0)return;
                _session.Memory.SetWramByte(SeasonsNpcSpringBloomRoomEntity.SignalAddress,1);Advance();
                Entity.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex,withTerrainEffects:true);return;
            case 2:
                if(!AdvanceScriptedJump(0x20)){MoveBoy();break;}
                Advance();WriteByte(0x76,0x28);
                Entity.Position=new(((int)Entity.Position.X&0xf0)+8,((int)Entity.Position.Y&0xf0)+3);SetAnimation(6);break;
            case 3:
                if(Wait(0x76))return;Advance();SetAnimation(5);return;
            case 4:
                int high=_session.Memory.ReadWramByte(SeasonsNpcSpringBloomRoomEntity.SignalAddress); SetZHigh(high);
                if(high==0)
                { Advance();SetSpeedZ(-0x2c0);SetZHigh(0xf6);WriteByte(0x50,0x28);WriteByte(0x49,0);_session.Sound.PlaySound(SoundId.SndJump); }
                break;
            case 5:
                if(!AdvanceScriptedJump(0x20)){MoveBoy();break;}
                Advance();WriteByte(0x76,0x10);WriteByte(0x71,0);break;
            case 6:
                if(Wait(0x76))return;Advance();return;
            case 8: case 10:
                if(Wait(0x76))return;SetAnimation((ReadByte(0x49)>>3)+5);Advance();return;
            case 12:
                if(Wait(0x76))return;WriteByte(0x45,0);SetAnimation(6);return;
        }
    }
    private void UpdateGoron(Player player)
    {
        int variant = _source.SubId >> 4, state = ReadByte(0x45);
        if (variant == 0) { Script?.AdvanceObjectUpdate(player); Entity.FaceLinkAndAnimateOneUpdate(player); return; }
        if (variant == 1)
        {
            Script?.AdvanceObjectUpdate(player);
            Vector2 delta = OracleObjectMath.ToPixelPosition(Entity.Position) - OracleObjectMath.ToPixelPosition(player.Position);
            bool near = System.Math.Abs(delta.X) + System.Math.Abs(delta.Y) < 0x28;
            if (state == 0 && near) { WriteByte(0x45, 1); SetAnimation((Entity.Position.X < player.Position.X ? 2 : 0) + 6); }
            else if (state == 1 && Entity.CurrentAnimationParameter == 0xff) { WriteByte(0x45, 2); WriteByte(0x49, 0xff); }
            else if (state == 2)
            {
                if (near) { Entity.FaceLinkAndAnimateOneUpdate(player); return; }
                WriteByte(0x45, 3); SetAnimation((Entity.Position.X < player.Position.X ? 2 : 0) + 7);
            }
            else if (state == 3 && Entity.CurrentAnimationParameter == 0xff) WriteByte(0x45, 0);
            Entity.AnimateAsNpcOneUpdate(player); return;
        }
        Entity.AdvanceAnimationUpdates(2);
        if (state == 0 && ReadByte(0x71) != 0)
        {
            WriteByte(0x71, 0);
            int angle = OracleObjectMovement.Shared.RelativeAngle(Entity.Position, player.Position);
            SetAnimation(((angle + 4) >> 3) & 3);
            _session.Dialogue.ShowGameplayMessage(_data.Text(0x3700), _session.Entities.WorldToScreen(player.Position).Y,sourceTextId:0x3700);
            WriteByte(0x45, 1);
        }
        else if (state != 0) { SetAnimation(ReadByte(0x76)); WriteByte(0x45, 0); }
        Script?.AdvanceObjectUpdate(player);
        Entity.PushPlayerAwayAndUpdateDrawPriority(player);
    }
    public override bool BlocksLink(Vector2 center) =>
        !IsRunningSpringBoy && Entity is not KnowItAllBirdCharacter {Talking:true} && base.BlocksLink(center);
}
