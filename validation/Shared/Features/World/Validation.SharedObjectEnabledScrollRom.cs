namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedObjectEnabledScrollRom()
    {
        // Exercise every possible enabled byte at every physical slot address,
        // including the reserved parent-item pages the native routine skips.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int high in new[] { 0, 0x40, 0x80, 0xc0 })
        foreach (int low in Enumerable.Range(0, 64))
        {
            var memory = new OracleRuntimeState(game);
            var native = new LinkCollisionRom(bankedStack: true, game: game);
            for (int slot = 0; slot < 64; slot++)
            {
                int address = 0xd000 + slot * 0x40;
                byte enabled = (byte)(high | ((low + slot) & 0x3f));
                memory.SetWramByte(address, enabled); native[address] = enabled;
                memory.SetWramByte(address + 1, 0x5a); native[address + 1] = 0x5a;
            }
            native.Call(game == OracleGame.Ages ? 0x49d7 : 0x4964, bank: 1);
            NativeObjectEnabledState.MarkRoomObjectsForDeletion(memory);
            for (int slot = 0; slot < 64; slot++)
            {
                int address = 0xd000 + slot * 0x40;
                FailIf(memory.ReadWramByte(address) != native[address] ||
                    memory.ReadWramByte(address + 1) != native[address + 1] ||
                    NativeObjectEnabledState.IsRetained(memory.ReadWramByte(address)) != ((native[address] & 3) == 3),
                    $"{game}: native outgoing slot ${address:x4} enabled {memory.ReadWramByte(address):x2}/{native[address]:x2}.");
            }
        }
    }
}
