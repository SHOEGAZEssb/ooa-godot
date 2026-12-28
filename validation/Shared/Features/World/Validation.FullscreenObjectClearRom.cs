namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedFullscreenObjectClearRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var root = new FrontendValidationRoot();
            AddChild(root);
            try
            {
                EnterGameplayCheckpoint(root, game, false);
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                if (game == OracleGame.Ages) root.LoadDebugRoom(1, 0x86);
                else root._seasonsGameplay!.LoadRoom(0xd8, 0, group: 0);
                player.WarpTo(new(80, 60));
                var memory = session.Entities.RuntimeState;
                int screen = memory.FieldAddress("wScreenVariables");
                var native = new FrontendRom(game);
                for (int address = 0xd000; address <= OracleRuntimeState.WramEnd; address++)
                    native[address] = memory.ReadWramByte(address);
                for (int address = screen; address < screen + 0x30; address++)
                    native[address] = memory.ReadWramByte(address);
                native.Call(game == OracleGame.Ages ? 0x35a3 : 0x3525, 0);
                FailIf(!player.NativeObjectSlotAllocated || !session.Entities.InteractionSlots.OccupiedSlots().Any(),
                    $"{game} source clear fixture must begin with live native objects.");
                session.Entities.ClearFullscreenCutsceneObjects(session.Rooms, player);
                FailIf(player.NativeObjectSlotAllocated || player.PrecisePosition != Vector2.Zero ||
                    session.Entities.InteractionSlots.OccupiedSlots().Any() ||
                    Enumerable.Range(0xd000, 0x1000).Any(address => native[address] != memory.ReadWramByte(address)) ||
                    Enumerable.Range(screen, 0x30).Any(address => native[address] != memory.ReadWramByte(address)),
                    $"{game} fullscreen clear differs from native clearScreenVariablesAndWramBank1.");
            }
            finally { root.Free(); }
        }
    }
}
