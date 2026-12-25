namespace Oracles;

internal sealed record BossBraceletData(BraceletGrabGeometry Grab, BraceletWeightDatabase Weights,
    BraceletDatabaseRecord Bracelet, BombRecord Bomb)
{
    internal BossBraceletData(string root) : this(new(root), new(root), new BraceletDatabase(root).Data, new BombDatabase(root).Data) { }
}
