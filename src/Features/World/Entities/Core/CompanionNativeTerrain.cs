
namespace Oracles;

internal static class CompanionNativeTerrain
{
    private const int Visible = 0xd11a, ZHigh = 0xd10f;
    private const byte TerrainEffects = 0x40;

    internal static int? ShadowZHigh(OracleRuntimeState memory, int zFixed) =>
        (memory.ReadWramByte(Visible) & TerrainEffects) != 0 ? zFixed >> 8 : null;

    internal static void Update(OracleRuntimeState memory, OracleRoomData room)
    {
        // commonCode.s: companionCheckEnableTerrainEffects follows the species call.
        if (!CompanionRuntimeState.AnyActive(memory)) return;
        memory.SetField("wWarpsDisabled", memory.ReadWramByte(0xd13c));
        bool enabled = (memory.ReadWramByte(ZHigh) & 0x80) != 0;
        if (!enabled)
        {
            var feet = new Vector2(memory.ReadWramByte(0xd10d), unchecked((byte)(memory.ReadWramByte(0xd10b) + 5)));
            enabled = !LinkTerrainEffectDatabase.For(room.AssetRoot).IsPuddle(room.GetMetatile(feet));
            if (enabled) memory.SetWramByte(ZHigh, 0);
        }
        int visible = memory.ReadWramByte(Visible);
        memory.SetWramByte(Visible, (byte)(enabled ? visible | TerrainEffects : visible & ~TerrainEffects));
    }
}
