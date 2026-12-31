
namespace Oracles;

internal sealed partial class GopongaFlowerCharacter : EnemyCharacter
{
    internal override bool InitializationPending => State == 0;
    private GopongaFlowerTimers _timers;
    private OracleRandom _random = null!;
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }

    internal void Initialize(ImportedEnemyDefinition record, Vector2 position, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        var row = GeneratedTable.Load(AssetRoot + "metadata/goponga_flower.tsv", new("Goponga Flower timers",
            GeneratedTableKeySemantics.Unique, ["first-wait", "open", "fire-counter", "repeat-wait", "fire-mask", "source"],
            ["source"], headerRequired: true)).SingleRow();
        _timers = new(row.UnsignedDecimal(0), row.UnsignedDecimal(1), row.UnsignedDecimal(2),
            row.UnsignedDecimal(3), row.UnsignedDecimal(4));
        Record = record;
        _random = random;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true,
            animationNativeCursors: EnemyDefinitionDatabase.For(record.AssetRoot).AnimationCursors(record.Id, record.SubId));
        Visible = false;
    }

    internal void PrepareForScreenTransition()
    {
        if (State != 0) return;
        ConsumeNativeStandardInit(_random); // enemyStandardUpdate precedes the flower state zero.
        State = 8;
        Counter = _timers.FirstWait;
        Visible = true;
    }

    internal void UpdateFrame(ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead) return;
        // enemyCode25 ignores living recoil. Animations change only on state
        // entry; the native routine never calls enemyAnimate.
        if (BeginFrame(continueDuringHitAndKnockback: Health > 0)) return;
        if (State == 0) { PrepareForScreenTransition(); return; }
        Counter = (Counter - 1) & 0xff;
        if (State == 8)
        {
            if (Counter != 0) return;
            State = 9;
            Counter = _timers.Open;
            RestartAnimation(1);
        }
        else if (Counter == 0)
        {
            State = 8;
            Counter = _timers.RepeatWait;
            RestartAnimation(0);
        }
        else if (Counter == _timers.FireCounter && (_random.Next().Value & _timers.FireMask) == 0)
            spawns.Add(new ZoraFireSpawn(Position, PartId.GopongaProjectile)); // PART_$31 shares partCode19.
    }
}

internal readonly record struct GopongaFlowerTimers(int FirstWait, int Open, int FireCounter, int RepeatWait, int FireMask);
