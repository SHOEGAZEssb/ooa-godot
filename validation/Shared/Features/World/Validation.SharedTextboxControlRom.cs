namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTextboxControlHandoffRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var dialogue = root._scene.Dialogue;
                session.Entities.Clear();
                var room = rooms.CurrentRoom;
                var dry = Enumerable.Range(2, 4)
                    .SelectMany(y => Enumerable.Range(2, 6).Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
                    .First(point => !player.World.Collides(point) && !player.World.Collides(point + Vector2.Up * 4) &&
                        room.GetTerrainInfo(point).Hazard == HazardType.None &&
                        room.GetTerrainInfo(point + Vector2.Up * 4).Hazard == HazardType.None);

                foreach (bool keepClosingButtonHeld in new[] { false, true })
                {
                    app.Step(1, Vector2.Zero, batched: batched);
                    player.WarpTo(dry);
                    player.Face(Vector2I.Up);
                    var native = new BraceletRom(room, dry, ObjectDirection.Up, session.Inventory.ActiveRing, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    native.InitializeWalkingAnimation();
                    int clock = rooms.RuntimeState.FrameCounter;

                    // stage the last page, then use real gameplay updates to accept and close it.
                    dialogue.ShowMessage("Ready.", dry.Y);
                    dialogue.RevealCurrentPageForValidation();
                    native.SetNativeByte(0xcba0, 1);
                    app.Step(1, Vector2.Up, held:["attack"], pressed:["attack"], batched:batched);
                    native.UpdateLinkItems(++clock & 0xff, 0x41);
                    app.Step(1, Vector2.Up, held:["attack"], batched:batched);
                    native.UpdateLinkItems(++clock & 0xff, 0x41);
                    FailIf(dialogue.IsOpen || !dialogue.BlocksPlayerInput ||
                        player.PrecisePosition != dry || native.Word(0xd00a) != (int)(dry.Y * 256),
                        $"{game}: closing text must finish before Link gets another movement visit.");

                    // the original only gates gameplay while text is active, not while A remains held.
                    native.SetNativeByte(0xcba0, 0);
                    native.UpdateLinkItems(++clock & 0xff, keepClosingButtonHeld ? 0x41 : 0x40);
                    app.Step(1, Vector2.Up, held:keepClosingButtonHeld ? ["attack"] : [], batched:batched);
                    int expectedY = native.Word(0xd00a), expectedX = native.Word(0xd00c);
                    FailIf(expectedY >= (int)(dry.Y * 256) || expectedY != (int)(player.PrecisePosition.Y * 256) ||
                        expectedX != (int)(player.PrecisePosition.X * 256) ||
                        (rooms.RuntimeState.ReadField("wGameKeysJustPressed") & 1) != 0,
                        $"{game}: first text-free visit with A held={keepClosingButtonHeld} must reuse no closing edge " +
                        $"and match native XY {expectedX:x4}/{expectedY:x4}, observed {player.PrecisePosition}.");
                }
            });
    }
}
