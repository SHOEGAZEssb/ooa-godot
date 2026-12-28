namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private static void ValidateFireKeeseProfileRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var profile = FireKeeseBehaviorProfile.For(OracleAssetPack.ForGame(game));
            var rom = ValidationRom.LoadCleanUs(game).Span;
            int bank = game == OracleGame.Ages ? 0x0e : 0x0d;
            int init = bank * 0x4000 + (game == OracleGame.Ages ? 0x11ab : 0x11d1);
            int offsets = bank * 0x4000 + (game == OracleGame.Ages ? 0x1460 : 0x1486);
            FailIf(profile.OrbitFrames != rom[init + 4] || profile.LitDamage != -unchecked((sbyte)rom[init + 8]) / 2 ||
                profile.InitialZ != unchecked((sbyte)rom[init + 24]) << 8 || profile.OrbitSpeed != rom[init + 28],
                $"{game}: ENEMY $39 state $00 lost its native counter, damage, height or speed.");
            for (int i = 0; i < 6; i++)
                FailIf(profile.ZOffsets[i] != rom[offsets + i], $"{game}: ENEMY $39 dive offset {i} differs from ROM.");
        }
    }
}
