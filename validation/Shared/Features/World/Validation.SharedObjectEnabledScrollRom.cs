namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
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

        // The native updateInteractions scroll pass continues initialized
        // physical slots only if their enabled byte carries bit 7.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var room = session.Rooms.CurrentRoom;
                var memory = session.Rooms.RuntimeState;
                var player = root._scene.Player;
                foreach (bool always in new[] { false, true })
                {
                    entities.Clear();
                    int visits = 0;
                    var actor = NpcCharacter.CreateLogicOnly(room.Group, room.Id, 0x0f, 0, new(88, 88), room.AssetRoot, 0);
                    var physical = entities.TryAllocateInteraction(() => new NativeEventScriptNpcRoomEntity(
                        actor, memory, player, () => null,
                        a => { a.WriteByte(0x40, always ? 0x81 : 1); return false; },
                        _ => visits++))!;
                    entities.DispatchScrollingObjects(player); // first state-zero visit
                    FailIf(physical.NativeInitializationPending || visits != 0,
                        $"{game}: physical state-zero initialization must not run the script twice.");
                    int address = 0xd000 + entities.InteractionSlot(actor) * 0x100 + 0x40;
                    var native = new LinkCollisionRom(bankedStack: true, game: game);
                    native[memory.FieldAddress("wScrollMode")] = 8;
                    native[address] = always ? (byte)0x81 : (byte)1;
                    native[address + 1] = 0x0f;
                    native[address + 4] = 1;
                    native[address + 0xb] = 88; native[address + 0xd] = 88;
                    native[address + 0x20] = 7;
                    native.Call(game == OracleGame.Ages ? 0x3b36 : 0x3b0a, bank: 0, restoresBank: false);
                    entities.DispatchScrollingObjects(player);
                    FailIf(visits != 7 - native[address + 0x20] || visits != (always ? 1 : 0),
                        $"{game}: native enabled bit 7 must control subsequent scrolling object visits.");
                }
            });
    }
}
