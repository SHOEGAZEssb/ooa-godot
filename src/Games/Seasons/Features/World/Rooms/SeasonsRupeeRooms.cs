namespace Oracles;

internal sealed class SeasonsRupeeRooms
{
    private readonly Dictionary<(int Group,int Room), Grid> _rooms=[];
    internal static SeasonsRupeeRooms Shared {get;}=new();
    private SeasonsRupeeRooms()
    {
        var table=GeneratedTable.Load(SeasonsGameContent.AssetRoot+"objects/rupee_rooms.tsv",new("Seasons rupee rooms",
            GeneratedTableKeySemantics.Unique,["group","room","subid","position","save-address","rewards","source"],["group","room"],headerRequired:true));
        foreach (var row in table.Rows)
        {
            var rewards=row.SplitRequired(5,',').Select(int.Parse).ToArray();
            if (rewards.Length!=16 || rewards.Any(value=>value is <0 or >255)) throw row.Invalid(5,"sixteen native rupee values");
            _rooms.Add((row.Decimal(0,0,7),row.HexByte(1)),new(row.Decimal(2,0,1),row.HexByte(3),row.HexWord(4),rewards));
        }
    }

    internal Grid Get(OracleRoomData room,int subId) =>
        _rooms.TryGetValue((room.Group,room.Id),out var grid) && grid.SubId==subId ? grid :
            throw new InvalidOperationException($"INTERAC $1d:${subId:x2} has no collection grid for {room.Group}:{room.Id:x2}.");

    internal void ApplyLayout(OracleRoomData room,OracleSaveData save,long tick)
    {
        if (!_rooms.TryGetValue((room.Group,room.Id),out var grid)) return;
        for (int y=0;y<8;y++)
        {
            int bits=save.ReadWramByte(grid.Address+y);
            for (int x=0;x<8;x++)
                if ((bits&(1<<x))!=0)
                {
                    int pos=grid.Origin+y*16+x;
                    room.SetPositionTileAndCollision(new((pos&15)*16,(pos>>4)*16),0xa0,null,tick);
                }
        }
    }
    internal sealed record Grid(int SubId,int Origin,int Address,int[] Rewards);
}
