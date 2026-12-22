namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedEssenceDialogueRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                session.Entities.Clear();
                var dialogue = root._scene.Dialogue;
                var player = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                const int essenceText = 0x000e, speed = 4;
                string message = game == OracleGame.Ages
                    ? new SpiritsGraveDatabase().EssenceMessage
                    : new SeasonsDungeonEssenceDatabase().Essence(0, session.Rooms.CurrentRoom).Message;
                dialogue.MessageSpeed = speed;
                dialogue.ShowGameplayMessage(message, player.Position.Y, sourceTextId: essenceText);
                var reference = new DialogueRom(session.Rooms.SaveData);
                reference.Open(essenceText, speed, (int)player.Position.Y);
                // The published Seasons run alternates A and B on each poll
                // after the initial neutral Essence text creation update.
                // Apply the same control pattern to both games' own imported text.
                for (int visit = 0; visit < 512; visit++)
                {
                    int mask = visit == 0 ? 0 : (visit & 1) != 0 ? 2 : 1;
                    string[] keys = mask == 0 ? [] : mask == 1 ? ["attack"] : ["item"];
                    app.StepLogicalUpdates(1, Vector2.Zero, held: keys, pressed: keys, batched: batched);
                    reference.AdvanceText(mask, mask);
                    string context = $"{game} TX_000e alternating face keys visit {visit}, native state ${reference.State:x2}";
                    FailIf(dialogue.IsOpen != reference.Active,
                        $"{context}: text open runtime={dialogue.IsOpen}, ROM={reference.Active}.");
                    if (!reference.Active) return;
                    if (reference.State == 0x10) continue;
                    int glyphs = dialogue.VisibleGlyphCount;
                    if (dialogue.IsScrollingText)
                    {
                        var segment = DialoguePrivate<List<TextSegment>>(dialogue, "_segments")[DialoguePrivate<int>(dialogue, "_segmentIndex")];
                        glyphs -= segment.Lines[DialoguePrivate<int>(dialogue, "_firstLineIndex")].Glyphs.Count;
                    }
                    FailIf(glyphs != reference.GlyphCount,
                        $"{context}: displayed glyphs runtime={glyphs}, ROM={reference.GlyphCount}.");
                    if (reference.State >= 2)
                        FailIf(dialogue.TextSlowdownTimerForValidation != reference.Text(0xd0d7),
                            $"{context}: slowdown runtime={dialogue.TextSlowdownTimerForValidation}, ROM={reference.Text(0xd0d7)}.");
                    CompareDialogueLineRom(dialogue, reference, context);
                }
                throw new InvalidOperationException($"{game}: native Essence text never closed.");
            });
    }
}
