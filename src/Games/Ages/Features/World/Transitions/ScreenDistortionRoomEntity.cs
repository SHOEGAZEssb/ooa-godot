
namespace Oracles;

// Ages INTERAC_SCREEN_DISTORTION $7c. The LCD wave is presented by RoomView;
// bank2's immutable $ff-amplitude sine table is projected from generated data.
// It must not be written into the bank1 object pages at the same $d800 address.
internal sealed class ScreenDistortionRoomEntity(RoomEntityManager owner) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private NativeInteractionState _state = null!;
    private bool _retired;
    public Node2D? PresentationNode => null;
    public bool Finished => _retired || _state is not null && _state[0x40] == 0;
    public bool NativeInitializationPending => !Finished && (_state is null || _state[0x44] == 0);
    public bool UpdatesDuringDialogue => _state is not null && (_state[0x40] & 0x80) != 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    public void BindNativeInteractionSlot(int slot)
    {
        if (_state is not null) throw new InvalidOperationException("INTERAC $7c already owns its native slot.");
        _state = new(owner.RuntimeState, slot);
        _state.InitializeHeader(0x7c, 0);
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (_state is not null && !_retired && _state[0x41] == 0x7c)
            _state.Clear();
        _retired = true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (_state[0x41] != 0x7c)
            throw new NotSupportedException($"screenDistortion.s: slot${_state.SlotAddress:x4} replaced by unsupported ID${_state[0x41]:x2}.");
        // checkInteractionState only distinguishes zero from nonzero.
        if (_state[0x44] == 0)
        {
            _state[0x40] = _state[0x40] | 0x80; _state[0x44] = 1;
            owner.RuntimeState.SetField("wGfxRegs2.LYC", 0x10);
            owner.RequestSound(SoundId.SndWarpStart);
            return;
        }
        int phase = owner.RuntimeState.FrameCounter & 0x7f;
        int buffer = owner.RuntimeState.FieldAddress("wBigBuffer");
        for (int line = 0; line < 0x100; line++)
            owner.RuntimeState.SetWramByte(buffer + line,
                unchecked((byte)ScreenWaveData.Shared.Offset(0xff, phase + line)));
        owner.RequestScreenWave(0xff, phase);
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, Array.Empty<RoomEntitySpawn>());
}
