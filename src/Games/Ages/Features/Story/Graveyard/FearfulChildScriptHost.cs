namespace Oracles;

// The three boy.s / boy2.s scripts share one interpreter contract and fear/flee
// tail. The physical object handler owns substate, vertical motion and deletion.
internal sealed class FearfulChildScriptHost(
    RoomEventContext context, NativeEventScriptNpcRoomEntity owner) : RoomCutsceneCommandHost
{
    internal const int SignalAddress = 0xcfd1;
    private const string SignalBinding = "GhostKidsSignal";
    private const string ActorName = "Self";
    private const int BaseX = 0x7d;

    public override RoomEventContext Context => context;

    internal CutsceneCommandRunner CreateRunner() =>
        new(this, owner.Npc.NativeState ?? throw new InvalidOperationException("Child script requires a native slot."));

    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == ActorName;
    public override int ReadMemory(string binding) => binding == SignalBinding
        ? Context.Entities.RuntimeState.ReadWramByte(SignalAddress)
        : throw UnsupportedCommand(binding);

    public override void WriteMemory(string binding, int value)
    {
        if (binding != SignalBinding) throw UnsupportedCommand(binding);
        Context.Entities.RuntimeState.SetWramByte(SignalAddress, (byte)value);
    }

    public override void WriteObjectByte(string actor, int address, int value)
    {
        RequireActor(actor);
        owner.WriteByte(address, value);
    }

    public override void ShowText(int textId, string message) =>
        Context.ShowDialogue(message, sourceTextId: textId);

    public override void SetActorAnimation(string actor, int animation, string encodedAnimation)
    {
        RequireActor(actor);
        owner.Npc.SetScriptAnimation(encodedAnimation);
    }

    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) =>
        SetActorAnimation(actor, angle >> 3, encodedAnimation);

    public override void MoveActorAtSpeed(string actor, int speed, int angle)
    {
        RequireActor(actor);
        owner.Move(speed, angle);
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler != "OscillateXRandomly") throw UnsupportedCommand(handler);
        owner.Npc.Position = NativeObjectMovement.OscillateXRandomly(Context.Entities.Random,
            OracleObjectPosition.FromPixels(owner.Npc.Position), owner.ReadByte(BaseX)).PrecisePosition;
    }

    // boyRunSubid03 ignores the script carry and retires only on the source
    // screen-boundary check, independently of other children's scripts.
    public override void ScriptEnded() { }

    private void RequireActor(string actor)
    {
        if (actor != ActorName) throw UnsupportedCommand(actor);
    }
}
