namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNativePaletteThreadClockRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                foreach (var (black, outward, speed, delay) in new[] {
                    (false, true, 1, 1), (false, false, 1, 1),
                    (true, true, 1, 1), (true, false, 1, 1),
                    (false, true, 3, 1), (false, false, 3, 1),
                    (false, true, 1, 3), (true, false, 1, 3) })
                {
                    var clock = new NativePaletteThreadClock();
                    var native = new BraceletRom(session.Rooms.CurrentRoom, new Vector2(80, 72), 0, 0xff, game: game);
                    const int mode = 0xc4ab, speedAddress = 0xc4ac, offset = 0xc2ff,
                        counter = 0xc4af, refill = 0xc4b0;
                    byte nativeMode = (byte)((black ? outward ? 3 : 4 : outward ? 1 : 2) | (delay > 1 ? 8 : 0));
                    native.SetNativeByte(mode, nativeMode);
                    native.SetNativeByte(speedAddress, (byte)speed);
                    native.SetNativeByte(offset, outward ? (byte)0 : black ? (byte)0xe0 : (byte)0x20);
                    native.SetNativeByte(counter, 1);
                    native.SetNativeByte(refill, (byte)delay);
                    clock.BeginFade(black, outward, delay, speed);
                    int visits = 0;
                    do
                    {
                        clock.Advance();
                        native.AdvancePaletteThread();
                        visits++;
                        int expected = black ? -((sbyte)native.ReadNativeByte(offset)) : native.ReadNativeByte(offset);
                        FailIf(clock.Mode != native.ReadNativeByte(mode) || clock.Active && clock.Offset != expected,
                            $"{game}: palette mode ${nativeMode:x2}, speed {speed}, delay {delay}, visit {visits} differs.");
                    } while (clock.Active && visits < 128);
                    FailIf(clock.Active || native.ReadNativeByte(mode) != 0, $"{game}: palette thread did not terminate.");
                }
                var mix = new NativePaletteThreadClock();
                var mixNative = new BraceletRom(session.Rooms.CurrentRoom, new Vector2(80, 72), 0, 0xff, game: game);
                mixNative.SetNativeByte(0xc4ab, 8);
                mixNative.SetNativeByte(0xc2ff, 32);
                mix.BeginMix();
                for (int visit = 1; visit <= 32; visit++)
                {
                    mix.Advance();
                    mixNative.AdvancePaletteThread();
                    FailIf(mix.Mode != mixNative.ReadNativeByte(0xc4ab) ||
                        mix.Active && mix.Offset != mixNative.ReadNativeByte(0xc2ff),
                        $"{game}: mode $08 visit {visit} differs.");
                }
                FailIf(mix.Active, $"{game}: palette mix must stop on its 32nd visit.");
            });
    }
}
