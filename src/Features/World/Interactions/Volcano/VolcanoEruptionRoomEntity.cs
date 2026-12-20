namespace Oracles;

// smallVolcano.s $51 and volcanoHandler.s $b2 share the shake and rock countdown.
internal sealed class VolcanoEruptionRoomEntity : RoomEntityAdapter<Node2D>, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int ShakeMagnitude = 1, RumblePeriod = 16;
    private readonly IReadOnlyList<VolcanoStep> _steps;
    private readonly bool _repeat;
    private readonly OracleRandom _random;
    private readonly Action<int> _sound;
    private readonly Action<int, int, int> _shake;
    private readonly Func<bool> _shaking;
    private readonly Action<int> _magnitude;
    private readonly Func<bool> _freePartSlot;
    private VolcanoStep _step;
    internal VolcanoRockKind Kind { get; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int ScriptIndex { get; private set; }
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;

    internal VolcanoEruptionRoomEntity(Vector2 position, IReadOnlyList<VolcanoStep> steps, VolcanoRockKind kind,
        bool repeat, RoomEntityManager owner)
        : this(position, steps, kind, repeat, owner.Random, owner.OnSoundRequested, owner.SetScreenShake,
            () => owner.ScreenIsShaking, owner.SetScreenShakeMagnitude, () => owner.PartSlotAvailable) { }

    internal VolcanoEruptionRoomEntity(Vector2 position, IReadOnlyList<VolcanoStep> steps, VolcanoRockKind kind,
        bool repeat, OracleRandom random, Action<int> sound, Action<int, int, int> shake,
        Func<bool> shaking, Action<int> magnitude, Func<bool> freePartSlot)
        : base(new Node2D { Name = "VolcanoEruption", Position = position, Visible = false },
            static _ => { }, NativeObjectPool.Interaction)
    {
        _steps = steps;
        Kind = kind;
        _repeat = repeat;
        _random = random;
        _sound = sound;
        _shake = shake;
        _shaking = shaking;
        _magnitude = magnitude;
        _freePartSlot = freePartSlot;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        State = 1;
        _magnitude(ShakeMagnitude);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (State == 0) { Initialize(); return; }
        if (frame.Counter % RumblePeriod == 0) _sound(SoundId.SndRumble);
        if (!_shaking())
        {
            // $51 deletes at $ff before decrementing counter1. Ages restarts immediately.
            if (ScriptIndex == _steps.Count) { Finished = true; return; }
            _step = _steps[ScriptIndex++];
            if (_repeat && ScriptIndex == _steps.Count) ScriptIndex = 0;
            _shake(_step.Y, _step.X, ShakeMagnitude);
            SetRockCounter();
        }
        Counter = (Counter - 1) & 0xff;
        if (Counter != 0) return;
        SetRockCounter();
        int spread = Kind == VolcanoRockKind.Bouncing ? 4 : 8;
        int xOffset = (_random.Next().Value & (spread * 2 - 1)) - spread;
        // getFreePartSlot follows both draws. The part pass has already finished.
        if (_freePartSlot()) spawns.Add(new VolcanoRockSpawn(Entity.Position + new Vector2(xOffset, 0), Kind));
    }

    private void SetRockCounter() => Counter = ((_random.Next().Value & _step.Mask) + _step.Base) & 0xff;
}

internal readonly record struct VolcanoStep(int Y, int X, int Mask, int Base)
{
    internal static IReadOnlyList<VolcanoStep> Load(string path, int expectedCount)
    {
        var steps = new List<VolcanoStep>();
        var table = GeneratedTable.Load(path, new GeneratedTableSchema("volcano eruption", GeneratedTableKeySemantics.Unique,
            ["index", "shake-y", "shake-x", "mask", "base", "source"], ["index"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            if (row.UnsignedDecimal(0) != steps.Count) throw row.Invalid(0, "volcano step source order");
            steps.Add(new(row.Decimal(1, 0, 255), row.Decimal(2, 0, 255), row.Decimal(3, 0, 255), row.Decimal(4, 0, 255)));
            _ = row.RequiredString(5);
        }
        if (steps.Count != expectedCount) throw new InvalidOperationException($"{path}: expected {expectedCount} volcano steps.");
        return steps;
    }
}
