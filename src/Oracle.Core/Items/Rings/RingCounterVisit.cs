namespace Oracle.Core;

/// <summary>A native ring counter cast. The common event interpreter owns conversation and service handoffs.</summary>
public sealed class RingCounterVisit
{
    internal const byte IntroducedFlag = 8;
    private const byte HasPendingRings = 0, HasAppraisedRings = 1, HundredthDue = 2;
    private const byte AppraisalService = 0, ListService = 1, FirstAppraisalService = 2, GiveBox = 3,
        GiveFriendship = 4, GiveHundredth = 5;

    // Normal, unlinked Vasu branches from commonScripts.s. Choices and menu
    // sessions yield to their hosts exactly like other shared event operations.
    private static readonly SceneProgram Introduction = new(
        new(SceneOp.ShowChoice, Value: 0x3000),                                       // 0
        new(SceneOp.BranchOnChoice, Value: 0, Target: 5),
        new(SceneOp.ShowChoice, Value: 0x303a),
        new(SceneOp.BranchOnChoice, Value: 0, Target: 5),
        new(SceneOp.Jump, Target: 2),
        new(SceneOp.ShowText, Value: 0x303b),                                         // 5
        new(SceneOp.RunService, Value: GiveBox),
        new(SceneOp.ShowText, Value: 0x0457),
        new(SceneOp.ShowText, Value: 0x303f),
        new(SceneOp.RunService, Value: GiveFriendship),
        new(SceneOp.ShowText, Value: 0x0454),
        new(SceneOp.ShowText, Value: 0x3033),
        new(SceneOp.RunService, Value: FirstAppraisalService),
        new(SceneOp.WaitFrames, Value: 10),
        new(SceneOp.ShowText, Value: 0x3013),
        new(SceneOp.RunService, Value: ListService),
        new(SceneOp.WaitFrames, Value: 10),
        new(SceneOp.ShowText, Value: 0x3008),
        new(SceneOp.ApplyEffect, Value: IntroducedFlag, Effect: SceneEffect.SetStoryFlag),
        new(SceneOp.End));

    private static readonly SceneProgram Returning = new(
        new(SceneOp.ShowChoice, Value: 0x3003),                                       // 0
        new(SceneOp.BranchOnChoice, Value: 0, Target: 4),
        new(SceneOp.BranchOnChoice, Value: 1, Target: 8),
        new(SceneOp.Jump, Target: 16),
        new(SceneOp.BranchOnCondition, Value: HasPendingRings, Target: 7),
        new(SceneOp.ShowText, Value: 0x3014),                                         // 5
        new(SceneOp.Jump, Target: 20),
        new(SceneOp.RunService, Value: AppraisalService),
        new(SceneOp.BranchOnChoice, Value: 0, Target: 13),
        new(SceneOp.BranchOnCondition, Value: HasAppraisedRings, Target: 12),
        new(SceneOp.ShowText, Value: 0x3015),                                         // 10
        new(SceneOp.Jump, Target: 20),
        new(SceneOp.RunService, Value: ListService),
        new(SceneOp.WaitFrames, Value: 10),
        new(SceneOp.BranchOnCondition, Value: HundredthDue, Target: 18),
        new(SceneOp.Jump, Target: 16),                                                // 15
        new(SceneOp.ShowText, Value: 0x3008),
        new(SceneOp.Jump, Target: 20),
        new(SceneOp.ShowText, Value: 0x3038),
        new(SceneOp.RunService, Value: GiveHundredth),
        new(SceneOp.End));                                                          // 20

    private readonly UnappraisedRings _pouch;
    private readonly RingCollection _collection;
    private readonly RingBox _box;
    private readonly RupeeWallet _wallet;
    private readonly Action<byte> _setFlag;
    private SceneScript? _scene;
    private bool _hundredthDue;

    private RingCounterVisit(RoomObjectRecord[] actors, UnappraisedRings pouch, RingCollection collection,
        RingBox box, RupeeWallet wallet, Action<byte> setFlag)
        => (Actors, _pouch, _collection, _box, _wallet, _setFlag) = (actors, pouch, collection, box, wallet, setFlag);

    public IReadOnlyList<RoomObjectRecord> Actors { get; }
    public ushort? Text => _scene?.Text;
    public ushort? Choice => _scene?.Choice;
    public RingAppraisal? Appraisal { get; private set; }
    public RingList? List { get; private set; }
    public bool Active => _scene is not null;

    internal static RingCounterVisit? Admit(IEnumerable<RoomObjectRecord> records, UnappraisedRings pouch,
        RingCollection collection, RingBox box, RupeeWallet wallet, Action<byte> setFlag)
    {
        var actors = records.Where(record => record is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x89 }).ToArray();
        return actors.Count(record => record.Subtype == 0) == 1 ? new(actors, pouch, collection, box, wallet, setFlag) : null;
    }

    internal bool TryTalk(WalkingPosition player, byte facing, bool introduced)
    {
        if (Active)
            return false;
        var counter = Actors.Single(actor => actor.Subtype == 0);
        if (!AButtonReach.Contains(player, facing, counter.X, counter.Y, 6, 18))
            return false;
        _scene = new(introduced ? Returning : Introduction,
            applyEffect: (effect, value) =>
            {
                if (effect == SceneEffect.SetStoryFlag)
                    _setFlag(value);
            },
            runService: RunService, testCondition: TestCondition);
        Tick(player);
        return true;
    }

    public void Choose(byte option)
    {
        if (Choice is ushort prompt && option < (prompt == 0x3003 ? 3 : 2))
            _scene!.Choose(option);
    }

    internal void Tick(WalkingPosition player, bool textClosed = false)
    {
        if (_scene is not { } scene)
            return;
        if (Appraisal is { } menu)
            menu.Tick(textClosed);
        else if (textClosed)
            scene.CloseText();
        scene.Tick(SceneSignal.None, player);
        if (scene.Complete)
            _scene = null;
    }

    private bool TestCondition(byte condition) => condition switch
    {
        HasPendingRings => _pouch.Rings.Count > 0,
        HasAppraisedRings => _collection.Any,
        HundredthDue => _hundredthDue,
        _ => throw new InvalidDataException("Unknown ring-counter script condition."),
    };

    private bool RunService(byte service)
    {
        switch (service)
        {
            case AppraisalService or FirstAppraisalService:
                if (Appraisal is null)
                {
                    Appraisal = new(_pouch, _collection, _wallet, tutorial: service == FirstAppraisalService);
                    return false;
                }
                if (Appraisal.Stage != RingAppraisalStage.Closed)
                    return false;
                _hundredthDue = Appraisal.HundredthAppraisal;
                Appraisal = null;
                return true;
            case ListService:
                _box.Grant();
                List ??= new(_collection, _box);
                if (!List.Closed)
                    return false;
                List = null;
                return true;
            case GiveBox:
                _box.Grant();
                return true;
            case GiveFriendship:
                _pouch.Grant(0);
                return true;
            case GiveHundredth:
                _pouch.Grant(0x38);
                _hundredthDue = false;
                return true;
            default:
                throw new InvalidDataException("Unknown ring-counter service.");
        }
    }
}
