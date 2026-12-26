
namespace Oracles;

/// <summary>
/// Runs the five INTERAC_TOKAY $48:$00-$04 thieves reached directly from the
/// room $1:$a8 raftwreck warp.
/// </summary>
internal sealed class TokayTheftEvent : IRoomEntryEvent
{
    private readonly RoomEventContext _context;
    private readonly TokayTheftEventDatabase _database = new();
    private readonly TokayNativeDatabase _native = new();
    private NativeEventScriptNpcRoomEntity? _wave;
    private readonly List<TokayThiefScriptHost> _thieves = [];
    private bool _active;
    private int _linkFrame;
    private int _linkFrameCounter;

    internal TokayTheftEvent(RoomEventContext context) => _context = context;

    public bool HasState => _active;
    public bool BlocksGameplay => _active;
    public bool MenusDisabled => _active;
    internal TokayTheftEventDatabase Database => _database;
    internal IReadOnlyList<TokayThiefScriptHost> Thieves => _thieves;
    internal TokayThiefScriptHost? UpdatingThief { get; private set; }
    internal int ScriptCounter => _thieves.Find(thief => thief.SubId == _database.Record.MainSubId)?.Runner.Counter ?? 0;
    internal int LinkFrame => _linkFrame;
    internal int LinkFrameCounter => _linkFrameCounter;
    internal int StolenCount => _thieves.Find(thief => thief.SubId == _database.Record.MainSubId)?.StolenCount ?? 0;
    internal int ActiveThiefCount => _thieves.FindAll(thief => thief.Actor.Active).Count;
    internal int AccessoryCount => _thieves.FindAll(thief => thief.Accessory?.Active == true).Count;
    internal Vector2I[] AccessoryTextureSizes
    {
        get
        {
            var sizes = new List<Vector2I>();
            foreach (TokayThiefScriptHost thief in _thieves)
            {
                if (thief.Accessory?.Active == true)
                    sizes.Add(thief.Accessory.CurrentAnimationTextureSize);
            }
            return [.. sizes];
        }
    }

    public bool Matches(int group, OracleRoomData room) =>
        group == _database.Record.Group && room.Id == _database.Record.Room;

    public void Start(OracleRoomData room) => Cancel();

    internal IRoomEntity CreateThief(NpcRecord record)
    {
        var actor = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
        actor.SetBlocksLink(false);
        actor.SetAnimationRate(0);
        return new NativeEventScriptNpcRoomEntity(actor, _context.Entities.RuntimeState, _context.Player,
            () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id, record.SubId),
            InitializeThief, slot => AdvanceThief(_thieves.Single(thief => ReferenceEquals(thief.Entity, slot))));
    }

    private bool InitializeThief(NativeEventScriptNpcRoomEntity entity)
    {
        TokayTheftEventRecord record = _database.Record;
        if (_context.Rooms.SaveData.HasRoomFlag(record.Group, record.Room, record.RoomFlag))
        {
            entity.Delete(); return false;
        }
        int subId = entity.Npc.Record.SubId;
        entity.SetHighTextIndex(0x0a);
        entity.Npc.SetScriptAnimation(_database.Animation(record.InitialAnimations[subId]));
        entity.Npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        entity.Npc.SetScriptVisible(true);
        entity.WriteByte(0x5a, 0xc2);
        var thief = new TokayThiefScriptHost(_context, _database, entity, subId, MakeLinkJump);
        _thieves.Add(thief);
        thief.PublishAnimation();
        if (subId == record.MainSubId)
        {
            _active = true;
            thief.StealCounter = record.StealFirstWait;
            _context.Player.BeginCutsceneControl(owner: this);
            _context.Player.RequestNativeLinkId(SpecialObjectId.LinkCutscene);
            _context.Entities.RuntimeState.SetWramByte(0xd002, 7);
            _context.Sound.PlaySound(SoundId.SndCtrlStopMusic);
        }
        return false;
    }

    internal IRoomEntity CreateWave(OracleRoomData room, NativeObjectInstruction source) =>
        new NativeEventScriptNpcRoomEntity(NpcCharacter.CreateLogicOnly(room, source), _context.Entities.RuntimeState,
            _context.Player, () => null, actor =>
            {
                if (_context.Rooms.SaveData.HasRoomFlag(room.Group, room.Id, _database.Record.RoomFlag)) actor.Delete();
                else _wave = actor;
                return false;
            }, AdvanceWave);

    private void AdvanceWave(NativeEventScriptNpcRoomEntity actor)
    {
        if (_context.Entities.RuntimeState.ReadWramByte(0xcfd1) != 0) { actor.Delete(); return; }
        int counter = actor.ReadByte(0x46);
        if (counter != 0) actor.WriteByte(0x46, counter - 1);
        else
        {
            _context.Sound.PlaySound(SoundId.SndWave);
            actor.WriteByte(0x46, _native.Constant($"wave-{_context.Entities.NextRandomValue() & 3}"));
        }
    }

    public bool RequiresRoomEventUpdate => false;
    public void UpdateFrame() { }

    public void UpdateSpecialObjectFrame()
    {
        if (!_active) return;
        var memory = _context.Entities.RuntimeState;
        int requested = memory.ReadField("wLinkIDOverride");
        if (requested == (0x80 | SpecialObjectId.LinkCutscene))
        {
            memory.SetField("wLinkIDOverride", 0);
            memory.SetWramByte(0xd001, SpecialObjectId.LinkCutscene);
            memory.SetWramByte(0xd004, 1);
            memory.SetWramByte(0xd01a, 0xc1);
            memory.SetWramByte(0xd006, (byte)_database.Record.LinkWait);
            _context.Player.SetNativeCutsceneAnimation(0x14);
            PublishWashedUpAnimation();
            return;
        }
        if (requested == 0x80)
        {
            _context.Player.SetCutsceneSpriteFrame(null);
            memory.SetField("wLinkIDOverride", 0);
            memory.SetWramByte(0xd001, SpecialObjectId.Link);
            memory.SetWramByte(0xd004, 1);
            _context.Player.RestoreNativeLinkAfterCutscene(this);
            _context.Player.BeginSimulatedInputControl(this);
            // linkState00 returns after initializing the adopted normal ID.
            return;
        }
        if (memory.ReadWramByte(0xd001) == SpecialObjectId.LinkCutscene)
        {
            _context.Player.AnimateNativeCutsceneAnimation();
            PublishWashedUpAnimation();
            byte remaining = unchecked((byte)(memory.ReadWramByte(0xd006) - 1));
            memory.SetWramByte(0xd006, remaining);
            if (remaining == 0)
            {
                _context.Player.RequestNativeLinkId(SpecialObjectId.Link);
                _context.SimulatedInput.EnableClearedCursor(this);
                _context.Player.Face(Vector2I.Down);
                memory.SetWramByte(AgesWramAddress.wMenuDisabled, 1);
            }
            return;
        }
        // normal linkState01 rejects scroll-mode bits$0e before its air path.
        if ((memory.ReadWramByte(0xcd00) & 0x0e) == 0)
            _context.Player.AdvanceControlledTopDownAir(this);
    }

    public void Cancel()
    {
        bool releaseControl = _active;
        foreach (TokayThiefScriptHost thief in _thieves)
        {
            if (thief.Accessory is { } accessory && GodotObject.IsInstanceValid(accessory)) accessory.SetActive(false);
            _context.Entities.RetireEntity(thief.Entity);
        }
        _thieves.Clear();
        if (_wave is not null) _context.Entities.RetireEntity(_wave);
        _wave = null;
        _active = false;
        _linkFrame = 0;
        _linkFrameCounter = 0;
        if (releaseControl)
        {
            _context.Player.SetCutsceneDrawZFixed(0);
            _context.Player.SetCutsceneSpriteFrame(null);
            _context.Player.CancelControlledTopDownAir(this);
            var memory = _context.Entities.RuntimeState;
            memory.SetField("wLinkIDOverride", 0);
            _context.SimulatedInput.Cancel(this);
            memory.SetWramByte(0xd001, SpecialObjectId.Link);
            memory.SetWramByte(0xd002, 0);
            memory.SetWramByte(0xd004, 1);
            _context.Player.EndCutsceneControl(this);
            _context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled,0);
        }
    }

    private void AdvanceTheft(TokayThiefScriptHost thief)
    {
        if (--thief.StealCounter != 0)
            return;
        thief.StealCounter = _database.Record.StealRepeatWait;
        if (thief.StolenCount >= _database.Record.StolenItems.Length)
            return;

        int treasure = _database.Record.StolenItems[thief.StolenCount++];
        _context.Inventory.LoseTreasure(treasure);
        if (treasure == TreasureId.SeedSatchel)
        {
            _context.Inventory.LoseTreasure(TreasureId.EmberSeeds);
            _context.Inventory.LoseTreasure(TreasureId.EmberSeeds + 4);
        }
        _context.Sound.PlaySound(SoundId.SndUnknown5);
    }

    private void FinishScript(TokayThiefScriptHost thief)
    {
        thief.Stage = 1;
        thief.Counter = _database.Record.ItemWait;
        thief.Actor.SetScriptAnimation(_database.Animation(5));
        if (thief.SubId == 0) _context.Sound.PlaySound(SoundId.SndGetItem);
        if (_context.Entities.InteractionSlotAvailable) thief.Accessory = SpawnAccessory(thief);
    }

    private NpcCharacter SpawnAccessory(TokayThiefScriptHost thief)
    {
        TokayAccessoryRecord visual = _database.Accessory(thief.SubId);
        Vector2 position = thief.Actor.Position + new Vector2(0, -12);
        var npc = new NpcRecord(
            _database.Record.Group, _database.Record.Room, AgesInteractionId.Accessory, visual.SubId,
            Mathf.FloorToInt(position.Y), Mathf.FloorToInt(position.X), 0, 0,
            visual.Sprite, visual.TileBase, visual.Palette, 0, false,
            visual.Animation, visual.Animation, visual.Animation, visual.Animation,
            string.Empty, NpcImplementationClassification.EventOwned);
        NpcCharacter accessory = _context.Entities.Spawn<NpcCharacter>(
            new CutsceneNpcSpawn(npc, $"TokayTheftAccessory{thief.SubId}"));
        accessory.Position = position;
        accessory.SetScriptAnimation(visual.Animation);
        accessory.SetAnimationRate(0.0f);
        accessory.SetBlocksLink(false);
        accessory.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex); // accessory.s state 0: objectSetVisible80
        return accessory;
    }

    private void AdvanceThief(TokayThiefScriptHost thief)
    {
        bool completed = false;
        UpdatingThief=thief;
        switch (thief.Stage)
        {
            case 0:
                if (thief.SubId == _database.Record.MainSubId) AdvanceTheft(thief);
                thief.AdvanceScript();
                if (!thief.Runner.Active) FinishScript(thief);
                break;
            case 1:
                if (--thief.Counter == 0)
                {
                    thief.Counter = (thief.SubId << 4) + 0x14;
                    thief.Stage = 2;
                }
                break;
            case 2:
                thief.Actor.AdvanceAnimationUpdates(3);
                if (--thief.Counter == 0)
                    BeginThiefJump(thief, 3);
                break;
            case 3:
                if (!AdvanceThiefJump(thief, moveWhileAirborne: true))
                    break;
                thief.Actor.SetScriptAnimation(_database.Animation(5));
                thief.Counter = 6;
                thief.Stage = 4;
                break;
            case 4:
                if (--thief.Counter == 0)
                    BeginThiefJump(thief, 5);
                break;
            case 5:
                Move(thief, _database.Record.JumpSpeed, _database.Record.JumpAngle);
                if (!OracleObjectMath.IsInsideOriginalScreenBoundary(thief.Position))
                {
                    RetireThief(thief);
                    break;
                }
                AdvanceThiefZ(thief);
                break;
            case 6:
                if (--thief.Counter == 0)
                {
                    Complete();
                    thief.Delete();
                    thief.Accessory?.SetActive(false);
                    completed = true;
                }
                break;
        }
        if (thief.Actor.Active)
        {
            thief.PublishAnimation();
            if (thief.Accessory?.Active == true)
                thief.Accessory.Position = thief.Actor.Position + thief.Actor.ScriptDrawOffset + new Vector2(0, -12);
        }
        UpdatingThief=null;
        if (completed)
        {
            // every placed thief and related accessory has been retired by
            // this boundary. Release their room-owned nodes before
            // RoomEntityManager frees them so a later room 1:aa Start cannot
            // touch disposed actors.
            _thieves.Clear();
        }
    }

    private void BeginThiefJump(TokayThiefScriptHost thief, int stage)
    {
        thief.Stage = stage;
        if (stage == 3)
        {
            thief.Entity.WriteByte(0x49, _database.Record.JumpAngle);
            thief.Entity.WriteByte(0x50, _database.Record.JumpSpeed);
        }
        thief.SpeedZ = _database.Record.JumpZFixed;
        // the source calls the SPECIALOBJECT animation ABI with an
        // INTERACTION page. Its actual Interaction.animCounter is forced to
        // one; specialObjectAnimate then touches the page prefix instead.
        thief.ApplyJumpAnimationAbi(_database.JumpAnimation);
        _context.Sound.PlaySound(SoundId.SndJump);
    }

    private bool AdvanceThiefJump(TokayThiefScriptHost thief, bool moveWhileAirborne)
    {
        bool landed = AdvanceThiefZ(thief);
        if (!landed && moveWhileAirborne)
            Move(thief, _database.Record.JumpSpeed, _database.Record.JumpAngle);
        return landed;
    }

    private bool AdvanceThiefZ(TokayThiefScriptHost thief)
    {
        int z = thief.ZFixed, speed = thief.SpeedZ;
        bool landed = OracleObjectMath.UpdateSpeedZ(ref z, ref speed, _database.Record.JumpGravityFixed);
        thief.ZFixed = z; thief.SpeedZ = speed;
        thief.Actor.SetScriptDrawOffset(
            landed ? Vector2.Zero : new Vector2(0, thief.ZFixed / 256.0f));
        return landed;
    }

    private void RetireThief(TokayThiefScriptHost thief)
    {
        if (thief.SubId == 3)
        {
            thief.Stage = 6;
            thief.Counter = _database.Record.FinalWait;
        }
        else
        {
            thief.Delete();
            thief.Accessory?.SetActive(false);
        }
    }

    private void Complete()
    {
        TokayTheftEventRecord record = _database.Record;
        _context.Rooms.SaveData.SetRoomFlag(
            record.Group, record.Room, record.RoomFlag);
        _context.Sound.PlayRoomMusic(record.Group, record.Room);
        _context.Player.SetLocalRespawnPosition(_context.Player.Position);
        _context.Rooms.SaveData.SetDeathRespawnPoint(
            record.Group, record.Room, 0, 2,
            Mathf.Clamp(Mathf.FloorToInt(_context.Player.Position.Y), 0, 0xff),
            Mathf.Clamp(Mathf.FloorToInt(_context.Player.Position.X), 0, 0xff));
        _context.Player.SetCutsceneDrawZFixed(0);
        _context.Player.EndCutsceneControl(this);
        _context.SimulatedInput.Cancel(this);
        _context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects,0);
        _context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled,0);
        _active = false;
    }

    private void MakeLinkJump()
    {
        _context.Player.BeginControlledTopDownJump(this,-0x200);
        _context.Sound.PlaySound(SoundId.SndJump);
    }

    private void PublishWashedUpAnimation()
    {
        var memory = _context.Entities.RuntimeState;
        _linkFrameCounter = memory.ReadWramByte(0xd020);
        _linkFrame = LinkNativeAnimationDatabase.For(AgesGameContent.AssetRoot).SpecialObjectFrameIndex(
            memory, SpecialObjectId.LinkCutscene, 0x14, _database.LinkFrames.Length);
        _context.Player.PublishNativeCutsceneSprite(_database.LinkFrames);
    }

    private static void Move(TokayThiefScriptHost thief,int speed,int angle) => thief.Move(speed,angle);
}
