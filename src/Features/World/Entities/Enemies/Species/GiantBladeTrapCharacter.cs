
namespace Oracles;

// giantBladeTrap.s shares acceleration and wall probes between the clockwise
// ($02) and counterclockwise ($03) traps.
internal sealed partial class GiantBladeTrapCharacter : EnemyCharacter
{
    internal GiantBladeTrapBehaviorProfile Behavior { get; private set; } = null!;
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle { get; private set; }
    internal int Speed { get; private set; }
    internal override bool InitializationPending => State == 0;

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        if (record is not { Id: EnemyId.GiantBladeTrap, SubId: 2 or 3 })
            throw new ArgumentException("giantBladeTrap.s requires imported $2a:$02/$03.", nameof(record));
        Behavior = BladeTrapDatabase.For(AssetRoot).Giant;
        Record = record;
        _room = room;
        _random = random;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        Visible = false;
    }

    internal void UpdateFrame()
    {
        // enemyCode2a returns only for status $01/$02; JUST_HIT and recoil
        // continue its AI. Ordinary collision rows supply no target recoil.
        if (BeginFrame(continueDuringHitAndKnockback: true)) return;
        switch (State)
        {
            case 0:
                ConsumeNativeStandardInit(_random); // enemyStandardUpdate loads health and var3d.
                // rst_jumpTable leaves this routine's low address byte in A
                // for ecom_setSpeedAndState8; the first moving update replaces it.
                Speed = Behavior.InitialSpeed;
                State = 8;
                Visible = true;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                return;
            case 8:
                State = 9;
                Angle = Record.SubId == 2 ? 0 : Behavior.InitialAngle;
                Counter = Record.SubId == 2 ? Behavior.ClockwiseInitialUpdates : Behavior.AccelerationUpdates;
                return;
            case 9:
                if (Counter != 0) Speed = Behavior.Speeds[(--Counter & 0xf0) >> 4].Value;
                if (!Blocked())
                    Position += MovementDelta(Speed, Angle);
                else
                {
                    State = 10;
                    // the source rounds only high bytes; retain fractions.
                    Position = new(RoundHigh(Position.X), RoundHigh(Position.Y));
                    Counter = Behavior.TurnWaitUpdates;
                }
                QueueRedraw();
                return;
            case 10:
                Counter = (Counter - 1) & 0xff;
                if (Counter != 0) return;
                int turn = Record.SubId == 2 ? 8 : -8;
                Angle = (Angle + turn) & 0x1f;
                if (Blocked())
                {
                    Angle ^= 0x10;
                    if (Blocked()) Angle = (Angle - turn) & 0x1f;
                }
                State = 9;
                Counter = Behavior.AccelerationUpdates;
                return;
            default:
                throw new NotSupportedException($"giantBladeTrap.s $2a:${Record.SubId:x2} state ${State:x2} is not represented.");
        }
    }

    private static float RoundHigh(float value)
    {
        int high = Mathf.FloorToInt(value);
        return ((high + 2) & 0xf8) + value - high;
    }

    private bool Blocked()
    {
        // two raw collision bytes ahead, indexed by angle/2, rather than
        // quadrant collision or the small trap's generic adjacent probes.
        for (int probe = 0; probe < 2; probe++)
        {
            int index = (Angle >> 1) + probe * 2;
            int y = (Mathf.FloorToInt(Position.Y) + Behavior.ProbeOffsets[index].Value) & 0xff;
            int x = (Mathf.FloorToInt(Position.X) + Behavior.ProbeOffsets[index + 1].Value) & 0xff;
            if (x >= _room.Width || y >= _room.Height ||
                _room.GetTerrainInfo(new Vector2(x, y)).Collision != 0) return true;
        }
        return false;
    }

    internal override bool TakeSwordHit(Vector2 _, int __) => AcceptArmoredSwordHit(Behavior.SwordInvincibility);
    internal override bool TakeBurnHit(int _) => false;
    internal bool TakeDeflectionHit() => AcceptArmoredSwordHit(20);
}
