
namespace Oracles;

// boyRunSubid01 and oldLady @runSubid1 run in that object order.
internal sealed class NayruStoneChildVignette : RoomCutsceneCommandHost
{
    private readonly NayruActorRegistry _actors;
    private readonly NayruIntroEventDatabase _database;
    private readonly Action<Vector2, int> _exclamation;
    private readonly CutsceneCommandRunner _boy;
    private readonly CutsceneCommandRunner _lady;
    private int _boyState;
    private int _ladyState;
    private int _ladyCounter;
    private bool _stonePalette;
    private bool _boyEnded;
    private bool _ladyEnded;
    private string _activeActor = "VignetteBoy";

    public NayruStoneChildVignette(RoomEventContext context, NayruActorRegistry actors,
        NayruIntroEventDatabase database, Action<Vector2, int> exclamation)
    {
        Context = context;
        _actors = actors;
        _database = database;
        _exclamation = exclamation;
        _boy = new CutsceneCommandRunner(this);
        _lady = new CutsceneCommandRunner(this);
        _boy.Start(database.VignetteBoyCommands);
        _lady.Start(database.VignetteLadyCommands);
        context.Entities.RuntimeState.SetWramByte(0xcfd1, 0);
    }

    public override RoomEventContext Context { get; }
    public bool Complete { get; private set; }

    internal void InitializeBoy(NpcCharacter actor)
    {
        actor.SetAnimationRate(0);
        actor.SetSourceOamFlags(2); // boy.s @setRedPaletteAndLoadScript.
        actor.SetScriptPaletteOverride(_database.BoySpritePalette);
    }

    internal void InitializeLady(NpcCharacter actor) => actor.SetAnimationRate(0);

    internal NativeNpcObservation CaptureBoy(NpcCharacter actor) => new(1,
        OracleObjectPosition.FromPixels(actor.Position), true, 0, _boy.NativeCounter1, _boyState);

    internal NativeNpcObservation CaptureLady(NpcCharacter actor) => new(1,
        OracleObjectPosition.FromPixels(actor.Position), true, 0,
        _ladyState == 0 ? _lady.NativeCounter1 : _ladyCounter, _ladyState);

    internal void AdvanceBoy(NpcCharacter boy)
    {
        _activeActor = "VignetteBoy";
        _boy.AdvanceFrame();
        int signal = Context.Entities.RuntimeState.ReadWramByte(0xcfd1);
        switch (_boyState)
        {
            case 0:
                if (signal == 1) _boyState = 1;
                else if (_boy.MovementCounter(new CutsceneActorId("VignetteBoy")) > 0)
                    boy.AdvanceAnimationUpdates(2);
                break;
            case 1:
                if (signal == 2)
                {
                    _boyState = 2;
                    _stonePalette = true;
                }
                else if ((Context.Entities.FrameCounter & 7) == 0)
                    _stonePalette = !_stonePalette;
                boy.SetSourceOamFlags(_stonePalette ? 6 : 2);
                boy.SetScriptPaletteOverride(_stonePalette
                    ? _database.StoneSpritePalette : _database.BoySpritePalette);
                break;
            case 2:
                // a live script gate returns carry clear even after scriptend;
                // boyRunSubid01 still animates on an already admitted pass.
                if (!_boyEnded || ScriptExecutionBlocked) boy.AdvanceAnimationUpdates(1);
                break;
        }

    }

    internal void AdvanceLady(NpcCharacter lady)
    {
        if (_ladyState == 0)
        {
            lady.AdvanceAnimationUpdates(1);
            _activeActor = "VignetteLady";
            _lady.AdvanceFrame();
            if (_ladyEnded)
            {
                _ladyCounter = 60;
                _ladyState = 1;
            }
            else if (_lady.MovementCounter(new CutsceneActorId("VignetteLady")) > 0)
                lady.AdvanceAnimationUpdates(2);
        }
        else
        {
            // oldLady substate 3 keeps running during the outgoing fade;
            // the next native byte decrement wraps from 0 to $ff.
            _ladyCounter = (_ladyCounter - 1) & 0xff;
            if (_ladyCounter == 0)
            {
                if (_ladyState == 3)
                {
                    Context.Entities.RuntimeState.SetWramByte(0xcfdf, 0xff);
                    Complete = true;
                }
                else
                {
                    _ladyState++;
                    _ladyCounter = _ladyState == 2 ? 20 : 60;
                }
            }
            else if (_ladyState == 2)
                lady.AdvanceAnimationUpdates(3);
        }
    }

    public override bool HasActorBinding(CutsceneActorId actor) =>
        actor.Value is "VignetteBoy" or "VignetteLady";

    public override void SetActorMovementAnimation(string actor, int angle, string animation) =>
        _actors.SetAnimation(actor, angle / 8);

    public override void MoveActorAtSpeed(string actor, int speed, int angle)
    {
        NpcCharacter npc = _actors[actor];
        npc.Position = NativeObjectMovement.ApplySpeed(Context.Entities.RuntimeState,
            OracleObjectPosition.FromPixels(npc.Position), speed, angle).PrecisePosition;
    }

    public override bool MemoryEquals(string binding, int value) => binding == "VignetteSignal"
        ? Context.Entities.RuntimeState.ReadWramByte(0xcfd1) == value
        : throw UnsupportedCommand($"read '{binding}'");

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "VignetteSignal") throw UnsupportedCommand($"write '{binding}'");
        Context.Entities.RuntimeState.SetWramByte(0xcfd1, (byte)value);
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler != "BoyExclamation") throw UnsupportedCommand(handler);
        _exclamation(_actors["VignetteBoy"].Position + new Vector2(0, -13), 60);
    }

    public override void ScriptEnded()
    {
        if (_activeActor == "VignetteBoy") _boyEnded = true;
        else _ladyEnded = true;
    }
}
