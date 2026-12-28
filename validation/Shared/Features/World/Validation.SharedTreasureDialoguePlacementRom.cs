namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTreasureDialoguePlacementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var dialogue = root._scene.Dialogue;
                // The treasure handler writes a tentative position, but the
                // text thread then runs initTextbox and checkInitialTextCommands.
                // Compare the visible box, not the intermediate handler write.
                var treasures = TreasureDatabase.For(session.Rooms.AssetRoot);
                foreach (string name in new[] { "TREASURE_OBJECT_GASHA_SEED_00", "TREASURE_OBJECT_SEED_SATCHEL_00" })
                foreach (int cameraY in new[] { 0, 0x30 })
                foreach (int relativeY in new[] { 0x47, 0x48, 0x4f, 0x54 })
                {
                    var treasure = treasures.GetObject(name);
                    var native = new DialogueRom(session.Rooms.SaveData);
                    native.Open(treasure.TextId, 4, cameraY + relativeY);
                    native[game == OracleGame.Ages ? 0xffaa : 0xffa8] = (byte)cameraY;
                    native.AdvanceText(0, 0);
                    player.WarpTo(new(80, cameraY + relativeY));
                    session.Transitions.SetCutsceneCameraOrigin(new(0, cameraY));
                    dialogue.ShowGameplayMessageWithFlags(treasure.Message, relativeY, 0,
                        sourceTextId: treasure.TextId);
                    FailIf(!dialogue.IsOpen || dialogue.NativeTextboxPosition != native[0xcbac],
                        $"{game}: {name} text position at LinkY ${cameraY + relativeY:x2}, camera ${cameraY:x2}: " +
                        $"runtime {dialogue.NativeTextboxPosition}, ROM {native[0xcbac]:x2}.");
                    dialogue.Close();
                }
            });
    }
}
