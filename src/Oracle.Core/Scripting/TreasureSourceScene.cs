namespace Oracle.Core;

/// <summary>Source-backed acquisition metadata. Coordinates come from the room's object stream.</summary>
public sealed record TreasureSourceProfile(byte ActorId, byte Subtype, byte TouchRadius, byte RemovedFlag, SceneProgram Program)
{
    internal const byte AlreadyOwnsReward = 0, HasRequiredTradeItem = 1;

    private static readonly TreasureSourceProfile ChevalPickup = new(0x6b, 0x0c, 14, GroundTreasure.ItemObtained, new(
        new(SceneOp.Yield),
        new(SceneOp.ApplyEffect, Value: 0, Effect: SceneEffect.SetTreasureVisible),
        new(SceneOp.WaitFrames, Value: 3),
        new(SceneOp.ApplyEffect, Value: (byte)MovementTreasure.Flippers, Effect: SceneEffect.GrantTreasure),
        new(SceneOp.ApplyEffect, Value: GroundTreasure.ItemObtained, Effect: SceneEffect.SetRoomFlag),
        new(SceneOp.ShowText, Value: 0x0431),
        new(SceneOp.WaitFrames, Value: 31),
        new(SceneOp.End)));

    // Variant zero of masterDiverScript_text1. The native action test runs before
    // this program; an already-owned reward skips directly to the repeat line.
    private static readonly TreasureSourceProfile MasterDiver = new(0x8d, 0, 0, 0, new(
        new(SceneOp.BranchOnCondition, Value: AlreadyOwnsReward, Target: 16),          // 0
        new(SceneOp.WaitFrames, Value: 2),
        new(SceneOp.BranchOnCondition, Value: HasRequiredTradeItem, Target: 6),
        new(SceneOp.ShowText, Value: 0x3400),
        new(SceneOp.ApplyEffect, Value: 0x40, Effect: SceneEffect.SetRoomFlag),
        new(SceneOp.Jump, Target: 18),                                               // 5
        new(SceneOp.BranchOnRoomFlags, Value: 0x40, Target: 10),
        new(SceneOp.ShowText, Value: 0x3400),
        new(SceneOp.ApplyEffect, Value: 0x40, Effect: SceneEffect.SetRoomFlag),
        new(SceneOp.WaitFrames, Value: 31),
        new(SceneOp.ShowText, Value: 0x3401),                                         // 10
        new(SceneOp.WaitFrames, Value: 21),
        new(SceneOp.ApplyEffect, Value: (byte)MovementTreasure.Flippers, Effect: SceneEffect.GrantTreasure),
        new(SceneOp.ShowText, Value: 0x0431),
        new(SceneOp.WaitFrames, Value: 20),
        new(SceneOp.Jump, Target: 17),
        new(SceneOp.Yield),
        new(SceneOp.ShowText, Value: 0x3404),
        new(SceneOp.End)));

    /// <summary>Resolve the active source profile rather than selecting a room or a tile.</summary>
    internal static TreasureSourceProfile? ForFlippers(Game game, byte essenceMask, bool lateStory)
        => game == Game.Ages ? ChevalPickup : !lateStory && (essenceMask & 0x08) == 0 &&
            (essenceMask & 0x80) == 0 && (essenceMask & 0xfc) != 0 ? MasterDiver : null;
}

/// <summary>Run any supported treasure source using the shared event interpreter and award effects.</summary>
public sealed class TreasureSourceScene
{
    private readonly TreasureSourceProfile _profile;
    private readonly Func<byte, bool> _testCondition;
    private readonly Action<MovementTreasure> _grant;
    private readonly Action<byte> _setFlag;
    private SceneScript? _scene;

    internal TreasureSourceScene(TreasureSourceProfile profile, RoomObjectRecord actor, Func<byte, bool> testCondition,
        Action<MovementTreasure> grant, Action<byte> setFlag)
        => (_profile, Actor, _testCondition, _grant, _setFlag) = (profile, actor, testCondition, grant, setFlag);

    public RoomObjectRecord Actor { get; }
    public bool Visible { get; private set; } = true;
    public bool Active => _scene is not null;
    public ushort? Text => _scene?.Text;
    public MovementTreasure? HeldTreasure { get; private set; }
    public bool IsPickup => _profile.TouchRadius != 0;

    internal WalkingPosition Separate(WalkingPosition position)
        => IsPickup || !Visible ? position : ContactGeometry.Separate(new((ushort)(Actor.X << 8), (ushort)(Actor.Y << 8)),
            position, 12, 12);

    internal bool TryStart(WalkingPosition player, byte facing, bool pressedA)
    {
        if (Active || !Visible)
            return false;
        if (_profile.TouchRadius == 0 ? !pressedA || !AButtonReach.Contains(player, facing, Actor.X, Actor.Y, 6, 18)
            : Math.Abs((player.X >> 8) - Actor.X) + Math.Abs((player.Y >> 8) - Actor.Y) >= _profile.TouchRadius)
            return false;
        _scene = new(_profile.Program, ApplyEffect, testCondition: _testCondition);
        return true;
    }

    internal void Tick(WalkingPosition player, byte roomFlags, bool closeText)
    {
        if (_scene is not { } scene)
            return;
        if (closeText)
        {
            scene.CloseText();
            HeldTreasure = null;
        }
        scene.Tick(SceneSignal.PlayerApproached, player, roomFlags: roomFlags);
        if (scene.Complete)
            _scene = null;
    }

    private void ApplyEffect(SceneEffect effect, byte value)
    {
        switch (effect)
        {
            case SceneEffect.SetTreasureVisible: Visible = value != 0; break;
            case SceneEffect.SetRoomFlag: _setFlag(value); break;
            case SceneEffect.GrantTreasure:
                var treasure = (MovementTreasure)value;
                _grant(treasure);
                HeldTreasure = treasure;
                break;
            default: throw new InvalidDataException($"Unsupported treasure source effect {effect}.");
        }
    }
}
