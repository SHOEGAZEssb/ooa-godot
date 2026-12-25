
namespace Oracles;

/// <summary>PART_LIGHTNING $27 with no related target. The caller owns its part-phase updates.</summary>
internal sealed class LightningEffect
{
    private static GeneratedTableRow ReadData(string assetRoot) => GeneratedTable.Load(
        assetRoot + "effects/lightning_native.tsv",
        new GeneratedTableSchema("PART_LIGHTNING $27", GeneratedTableKeySemantics.Ordered,
            ["z-offsets", "frames", "shake", "debris-offsets"], headerRequired: true)).SingleRow();
    private readonly GeneratedTableRow Data;
    private readonly int[] Heights;
    private readonly int[][] Frames;
    private readonly int[][] Debris;
    private readonly Action? _struck;
    private readonly NpcCharacter _actor;
    private readonly Func<int> _random;
    private readonly Action<int> _sound;
    private readonly Action<int> _shake;
    private readonly Action<Vector2> _debris;
    private int _state, _randomOffset, _frame, _counter;
    private int _parameter;
    internal bool Finished { get; private set; }
    internal int State => _state;
    internal int RandomOffset => _randomOffset;
    internal int AnimationCounter => _counter;
    internal int AnimationParameter => _parameter;
    internal LightningEffect(NpcCharacter actor, Func<int> random, Action<int> sound,
        Action<int> shake, Action<Vector2> debris, string assetRoot, Action? struck = null)
    {
        Data = ReadData(assetRoot); Heights = Bytes(Data.RequiredString(0));
        Frames = Pairs(Data.RequiredString(1)); Debris = Pairs(Data.RequiredString(3));
        _struck = struck;
        _actor = actor; _random = random; _sound = sound; _shake = shake; _debris = debris;
        actor.SetAnimationRate(0); actor.SetScriptVisible(false);
        actor.SetFixedDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex); // objectSetVisible81
        actor.ClearNativeVisibility();
    }
    internal void UpdateFrame()
    {
        if (Finished) return;
        if (_state == 0)
        {
            // partLoadGraphics calls partSetAnimation on the first part visit.
            _counter = Frames[0][0]; _parameter = Frames[0][1];
            _randomOffset = _random() & 6;
            _actor.SetScriptDrawOffset(new Vector2(0, -64)); _state = 1; return;
        }
        if (_state == 1)
        {
            _sound(SoundId.SndLightning); _actor.SetScriptVisible(true); _state = 2; return;
        }
        _actor.AdvanceAnimationUpdates(1);
        if (--_counter == 0)
        {
            _frame++; _counter = Frames[_frame][0]; _parameter = Frames[_frame][1];
            if (_parameter == 0xff) { Cancel(); return; }
        }
        if ((_parameter & 0x80) != 0)
        {
            _parameter &= 0x7f;
            int[] offset = Debris[(_randomOffset + (_parameter & 0x0e) - 2) >> 1];
            _debris(_actor.Position + new Vector2(unchecked((sbyte)offset[1]), unchecked((sbyte)offset[0])));
        }
        _actor.SetScriptDrawOffset(new Vector2(0, unchecked((sbyte)Heights[(_parameter & 0x70) >> 4])));
        if ((_parameter & 1) != 0) { _parameter--; _shake(Data.HexByte(2)); }
        _struck?.Invoke();
    }
    internal void Cancel() { Finished = true; if (GodotObject.IsInstanceValid(_actor)) _actor.SetActive(false); }
    private static int[] Bytes(string text) => text.Split(',').Select(v => Convert.ToInt32(v, 16)).ToArray();
    private static int[][] Pairs(string text) => text.Split(',').Select(p => p.Split(':').Select(v => Convert.ToInt32(v, 16)).ToArray()).ToArray();
}
