namespace Oracles;

internal sealed record BossBraceletData(BraceletGrabGeometry Grab, BraceletWeightDatabase Weights,
    BraceletDatabaseRecord Bracelet, BombRecord Bomb)
{
    internal BossBraceletData(string root) : this(new(root), new(root), BraceletDatabase.For(root).Data, BombDatabase.For(root).Data) { }
}
