namespace Oracles;

// bank1.screenTransitionLostWoods: both original four-step sequences share
// the two native transition counters. Preview is pure; only a committed scroll
// mutates either byte. Correct north exit has precedence over the sword path.
internal sealed class SeasonsLostWoodsTransitions
{
    internal static readonly SeasonsLostWoodsTransitions Shared=new();
    private const int Group=0, Woods=0x40, SwordUpgrade=0xc9, NorthExit=0x30;
    private readonly (int Direction,int Season)[,] _steps=new (int,int)[2,4];
    private SeasonsLostWoodsTransitions()
    {
        var table=GeneratedTable.Load(SeasonsGameContent.AssetRoot+"objects/lost_woods_sequences.tsv",
            new("Lost Woods transition sequences",GeneratedTableKeySemantics.Unique,
                ["sequence","step","direction","season","source"],["sequence","step"],headerRequired:true));
        if(table.Rows.Count!=8)throw new InvalidOperationException("Lost Woods requires two native four-step paths.");
        foreach(var row in table.Rows)
        {
            _steps[row.Decimal(0,0,1),row.Decimal(1,0,3)]=(row.Decimal(2,0,3),row.Decimal(3,0,3));
            _=row.RequiredString(4);
        }
    }

    private int Next(int count,int sequence,int direction,int season)
        =>_steps[sequence,count]==(direction,season)?count+1:0;

    private (int? Target,int First,int Second) Preview(OracleRuntimeState state,int group,int room,Vector2I direction)
    {
        if(group!=Group||room is not(Woods or SwordUpgrade))return(null,0,0);
        if(room==SwordUpgrade)return(Woods,0,0);
        int firstCount=state.ReadField("wLostWoodsTransitionCounter1");
        int secondCount=state.ReadField("wLostWoodsTransitionCounter2");
        int native=OracleObjectMath.StrictCardinalDirectionIndex(direction);
        int season=state.ReadField("wRoomStateModifier");
        int first=Next(firstCount,0,native,season);
        // The last-step CP $04 leaves carry set on a wrong direction.
        // screenTransitionLostWoods returns early, retaining the current room
        // and skipping the second sequence entirely if the north check failed.
        if(firstCount==3)return(first==4?NorthExit:Woods,0,secondCount);
        int second=Next(secondCount,1,native,season);
        if(secondCount==3)return(second==4?SwordUpgrade:Woods,first,0);
        if(native==1&&first!=3)return(null,0,0);
        return(Woods,first,second);
    }
    internal bool TryResolve(OracleRuntimeState state,int group,int room,Vector2I direction,out int target)
    {
        var choice=Preview(state,group,room,direction);
        target=choice.Target??room;
        return choice.Target.HasValue;
    }
    internal void Commit(OracleRuntimeState state,int group,int room,Vector2I direction)
    {
        var choice=Preview(state,group,room,direction);
        state.SetField("wLostWoodsTransitionCounter1",(byte)choice.First);
        state.SetField("wLostWoodsTransitionCounter2",(byte)choice.Second);
    }
}
