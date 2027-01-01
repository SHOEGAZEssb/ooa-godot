
namespace Oracles;

// INTERAC_FLOATING_IMAGE $a0:$00/$01. Snore and music-note bodies share native counters and XY.
internal sealed class FloatingMusicNoteRoomEntity : INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly NpcCharacter _actor;
    private readonly OracleRuntimeState _memory;
    private readonly Vector2 _spawnPosition;
    private readonly bool _left;
    private readonly int _duration, _speed, _leftAngle, _rightAngle;
    private readonly int[] _sway;
    private readonly int _subid, _spawnZHigh;
    private NativeInteractionState _state = null!;
    private bool _retired;
    public Node2D Node => _actor;
    public bool Finished => _retired || _state is not null && _state[0x40] == 0;
    public bool NativeInitializationPending => !Finished && (_state is null || _state[0x44] == 0);
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(_actor.AssetRoot).Get(0xa0, _subid) : null;
    // The enabled bit set by state zero admits this effect during palette/scroll visits.
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, Array.Empty<RoomEntitySpawn>());

    public bool UpdatesDuringDialogue => _state is not null && (_state[0x40] & 0x80) != 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    internal Vector2 PrecisePosition => _state is null ? _spawnPosition : new(_state.Word(0x4c)/256f,_state.Word(0x4a)/256f);
    // floatingImage.s calls interactionInitGraphics once and never advances
    // animation. The static presenter owns the selected source frame.
    internal int NativeAnimationCounter => NativeInitializationPending ? 0 : _actor.CurrentAnimationCounter;
    internal int NativeAnimationParameter => NativeInitializationPending ? 0 : _actor.CurrentAnimationParameter;
    // The native graphics loader retains the full flags nibble (VRAM bank and palette).
    // The presenter uses the corresponding imported source sheet and low three palette bits.
    internal int? NativePalette => Finished || NativeInitializationPending ? null :
        InteractionGraphicsHeaders.For(_actor.AssetRoot).GetInitialOamFlags(0xa0, _subid);

    private FloatingMusicNoteRoomEntity(RoomEntityManager owner, Vector2 position, bool left, string name,int subid,int zHigh)
    {
        if(subid is <0 or >1)throw new NotSupportedException($"floatingImage.s: INTERAC$a0:${subid:x2} is not a snore or music note.");
        _subid=subid; _spawnZHigh=zHigh;
        _memory=owner.RuntimeState; _spawnPosition=position; _left=left;
        string[] columns=["tile-base","palette","duration","speed-raw","left-angle","right-angle","sway","animation","source"];
        if(subid==0)columns=[..columns,"sprite"];
        var row=GeneratedTable.Load(owner.AssetRoot+(subid==0?"effects/snore.tsv":"effects/music_note.tsv"),
            new("INTERAC_FLOATING_IMAGE $a0:$01",GeneratedTableKeySemantics.Ordered,
                columns,headerRequired:true)).SingleRow();
        _duration=row.UnsignedDecimal(2); _speed=row.HexByte(3); _leftAngle=row.HexByte(4); _rightAngle=row.HexByte(5);
        _sway=row.RequiredString(6).Split(',').Select(int.Parse).ToArray();
        if (_duration!=70 || _speed!=0x0f || _leftAngle!=0x1d || _rightAngle!=3 ||
            !_sway.SequenceEqual([-1,-2,-1,0,1,2,1,0])) throw row.Invalid(2,"native floating-image movement constants");
        string animation=row.RequiredString(7);
        var record=new NpcRecord(_memory.ReadField("wActiveGroup"),_memory.ReadField("wActiveRoom"),0xa0,subid,(int)position.Y,(int)position.X,left?0:1,0,
            subid==0?row.RequiredString(9):"spr_common_sprites",row.UnsignedDecimal(0),row.UnsignedDecimal(1),0,false,
            animation,animation,animation,animation,string.Empty,NpcImplementationClassification.EventOwned);
        _actor=NpcCharacter.CreateFromRecord(record,owner.AssetRoot);
        _actor.Name=name; _actor.SetAnimationRate(0); _actor.SetBlocksLink(false); _actor.SetScriptAnimation(animation);
        _actor.Hide();
    }

    internal static FloatingMusicNoteRoomEntity? Spawn(RoomEntityManager owner,Vector2 position,bool left,string name="FloatingMusicNote",int subid=1,int zHigh=0)
    {
        if (!owner.InteractionSlotAvailable) return null;
        var note=new FloatingMusicNoteRoomEntity(owner,position,left,name,subid,zHigh);
        owner.AddEntity(note);
        return note;
    }

    public void BindNativeInteractionSlot(int slot)
    {
        if (_state is not null) throw new InvalidOperationException("INTERAC $a0:$01 already owns its native slot.");
        _state = new(_memory, slot);
        _state.InitializeHeader(0xa0, _subid); _state[0x43] = _left?0:1;
        // objectCopyPositionWithOffset writes high bytes, retaining slot fractions.
        _state[0x4b] = OracleObjectPosition.HighByte(_spawnPosition.Y);
        _state[0x4d] = OracleObjectPosition.HighByte(_spawnPosition.X); _state[0x4f] = _spawnZHigh;
    }
    public void ReleaseNativeInteractionSlot()
    {
        if (_state is not null && !_retired && _state[0x41]==0xa0 && _state[0x42]==_subid)
            _state.Clear();
        _retired=true;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (_state[0x41]!=0xa0 || _state[0x42]!=_subid || _state[0x44]>1)
            throw new NotSupportedException($"floatingImage.s: slot${_state.SlotAddress:x4} ID${_state[0x41]:x2}:${_state[0x42]:x2} state${_state[0x44]:x2} has no bound floating-image presentation.");
        if (_state[0x44]==0)
        {
            _state[0x44] = 1; _state[0x40] = _state[0x40]|0x80; _state[0x49] = _state[0x43]==0?_leftAngle:_rightAngle;
            _state[0x50] = _speed; _state[0x46] = _duration; _state[0x5a] = 0x80;
            _actor.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
            _actor.SetScriptDrawOffset(new Vector2(0,unchecked((sbyte)_state[0x4f])));
            _actor.Show(); _actor.Position=OracleObjectMath.ToPixelPosition(PrecisePosition); return;
        }
        _state[0x46] = unchecked((byte)(_state[0x46]-1));
        if (_state[0x46]==0) { ReleaseNativeInteractionSlot(); _actor.SetActive(false); return; }
        Vector2 position=PrecisePosition;
        NativeObjectMovement.ApplySpeed(_memory,ref position,_state[0x50],_state[0x49]);
        _state.SetWord(0x4a, (int)(position.Y*256)); _state.SetWord(0x4c, (int)(position.X*256));
        _state[0x70] = _state[0x4d];
        if ((frame.Counter&7)==0) _state[0x4d] = _state[0x70]+_sway[(frame.Counter>>3)&7];
        _actor.Position=OracleObjectMath.ToPixelPosition(PrecisePosition);
    }
    public void SetTransitionDrawOffset(Vector2 offset)=>_actor.SetTransitionDrawOffset(offset);
}
