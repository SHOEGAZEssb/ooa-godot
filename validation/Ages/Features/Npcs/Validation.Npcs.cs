using System.IO;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private static int CountMarkerPixels(Texture2D texture)
    {
        using Image image = texture.GetImage();
        int count = 0;
        for (int y = 0; y < image.GetHeight(); y++)
        for (int x = 0; x < image.GetWidth(); x++)
            if (image.GetPixel(x, y).A > 0.5f) count++;
        return count;
    }

    [Godot.IgnoreMember]
    private void ValidateSigns()
    {
        var fallbacks = new TileInteractionFallbackDatabase(AgesGameContent.AssetRoot, _treasures);
        FailIf(
            fallbacks.ChestWrongSide is not
                {
                    TextId: 0x510d,
                    Message: "It won't open\nfrom this side!"
                } ||
            fallbacks.SignWrongSide is not
                {
                    TextId: 0x510e,
                    Message: "You can't read\nit from here!"
                } ||
            fallbacks.SignNoMatch is not
                {
                    TextId: 0x0901,
                    Message: "Eternal Spirit\nIt speaks across\ntime to the\nheart!"
                } ||
            fallbacks.ChestNoMatch is not
                {
                    TreasureObject: "TREASURE_OBJECT_RUPEES_00",
                    TreasureId: TreasureId.Rupees,
                    SubId: 0x00,
                    Parameter: 0x01,
                    TextId: 0x0001,
                    Graphic: 0x28,
                    Amount: 1
                } ||
            !fallbacks.ChestWrongSide.Source.Contains(
                "nextToChestTile", StringComparison.Ordinal) ||
            !fallbacks.SignWrongSide.Source.Contains(
                "nextToSignTile", StringComparison.Ordinal) ||
            !fallbacks.SignNoMatch.Source.Contains(
                "nextToSignTile@noMatch", StringComparison.Ordinal) ||
            !fallbacks.ChestNoMatch.Source.Contains(
                "getChestData@chestNotFound", StringComparison.Ordinal),
            "The imported common sign/chest fallback records or source " +
            "identities changed.");

        ValidateGeneratedDialogueControlCoverage();

        LoadSignValidationRoom();
        FailIf(
            _dialogue.MessageSpeed != _saveData.TextSpeed,
            "Gameplay dialogue did not consume the selected save's wTextSpeed value.");
        Color expectedDefaultText = new(0x1f / 31.0f, 0x1a / 31.0f, 0x11 / 31.0f);
        FailIf(
            !DialogueBox.DefaultTextColorForValidation.IsEqualApprox(expectedDefaultText),
            "Default textbox text did not use paletteData48e0's white color 2.");
        FailIf(
            DialogueBox.ContinueMarkerRectForValidation != new Rect2(144, 32, 8, 8) ||
            CountMarkerPixels(_dialogue.ContinueMarkerTexture) != 22,
            "The textbox continue marker did not use gfx_hud tile $03 at its original tile position.");
        FailIf(
            _dialogue.VisibleLinesPerPage != 2 || _dialogue.TextLineSpacing != 16,
            "The textbox does not use the original two 8x16 text rows.");

        _saveData.SetLinkName("Rin");
        string namedDialogue = new NayruIntroEventDatabase()
            .Text(0x2a00).Message;
        FailIf(
            !namedDialogue.Contains("\\Link", StringComparison.Ordinal),
            "Imported TX_2a00 replaced text control $0a:$00 with a literal name.");
        _dialogue.ShowMessage(namedDialogue, _player.Position.Y);
        FailIf(
            !_dialogue.CurrentMessage.Contains(
                "Impa and Rin,\nright?", StringComparison.Ordinal) ||
            _dialogue.CurrentMessage.Contains(
                "Impa and Link,", StringComparison.Ordinal),
            "Text control $0a:$00 did not read OracleSaveData.LinkName when " +
            "TX_2a00 opened.");
        _dialogue.Close();

        FailIf(
            _currentRoom.GetMetatile(new Vector2(88, 58)) != 0xf2,
            "Expected sign metatile $f2 in room 2a at $35.");
        ApproachTileWall();
        FailIf(
            !TryInteract(_player) || !_dialogue.IsOpen,
            "The room 2a test sign did not open its dialogue.");

        _dialogue.RevealCurrentPageForValidation();
        FailIf(
            !_dialogue.IsPageComplete || _dialogue.HasNextMessage || _dialogue.ArrowVisible,
            "The final two-line sign message incorrectly displayed a continuation prompt.");
        _dialogue.Close();

        _player.WarpTo(new Vector2(88, 42), recordSafe: false);
        _player.Face(Vector2I.Down);
        ApproachTileWall();
        FailIf(
            !TryInteract(_player) ||
            _dialogue.CurrentMessage != fallbacks.SignWrongSide.Message,
            "The room 0:2a sign did not use imported TX_510e when read " +
            "from the wrong side.");
        _dialogue.Close();

        const int unmatchedSignPosition = 0x11;
        var signs = new SignDatabase(AgesGameContent.AssetRoot);
        FailIf(
            signs.TryGetMessage(
            0, 0x2a, unmatchedSignPosition, out _),
            "The unmatched-sign fixture unexpectedly exists in signText.s.");
        Vector2 unmatchedSignPoint = new(24, 24);
        _currentRoom.SetPositionTileAndCollision(
            unmatchedSignPoint,
            0xf2,
            collision: null,
            (long)_animationTicks);
        _player.WarpTo(
            unmatchedSignPoint + Vector2.Down * 12.0f,
            recordSafe: false);
        _player.Face(Vector2I.Up);
        ApproachTileWall();
        FailIf(
            !TryInteract(_player) ||
            _dialogue.CurrentMessage != fallbacks.SignNoMatch.Message ||
            _dialogue.CurrentMessage.Contains(
                "Nothing is written", StringComparison.Ordinal),
            "An unmatched sign-table lookup did not use Ages TX_0901.");
        _dialogue.Close();
        _player.WarpTo(new Vector2(88, 70), recordSafe: false);
        _player.Face(Vector2I.Up);

        _dialogue.ShowMessage("First.\nSecond.\nThird.", _player.Position.Y);
        _dialogue.RevealCurrentPageForValidation();
        FailIf(
            !_dialogue.HasNextMessage || _dialogue.ArrowVisible,
            "A multi-line textbox did not begin its continuation prompt on the blank phase.");
        _dialogue.AdvanceArrowClockForValidation(16.0 / 60.0);
        FailIf(!_dialogue.ArrowVisible, "The textbox arrow did not appear after 16 original-engine frames.");
        _dialogue.AdvanceArrowClockForValidation(16.0 / 60.0);
        FailIf(_dialogue.ArrowVisible, "The textbox arrow did not complete its 32-frame blink cycle.");

        int selectedSpeed = _dialogue.MessageSpeed;
        int[] expectedCharacterFrames = { 7, 5, 4, 3, 2 };
        for (int speed = 0; speed < expectedCharacterFrames.Length; speed++)
        {
            _dialogue.MessageSpeed = speed;
            FailIf(
                _dialogue.CharacterDisplayFrameLength != expectedCharacterFrames[speed],
                $"Message speed {speed} did not select {expectedCharacterFrames[speed]} updates per character.");
        }
        _dialogue.MessageSpeed = 0;
        _dialogue.ShowMessage("AB", _player.Position.Y);
        _dialogue.AdvanceNeutralCharacterClockForValidation(6.0 / 60.0);
        FailIf(_dialogue.VisibleGlyphCount != 0, "Message speed 0 displayed a character before update 7.");
        _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
        FailIf(
            _dialogue.VisibleGlyphCount != 1,
            "Message speed 0 did not display its first character on update 7.");
        _dialogue.MessageSpeed = 4;
        _dialogue.ShowMessage("AB", _player.Position.Y);
        _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
        FailIf(_dialogue.VisibleGlyphCount != 0, "Message speed 4 displayed a character before update 2.");
        _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
        FailIf(
            _dialogue.VisibleGlyphCount != 1,
            "Message speed 4 did not display its first character on update 2.");

        int textRequests = _sound.PlayRequestsFor(SoundId.SndText);
        _dialogue.ShowMessage("ABC", _player.Position.Y);
        _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests,
            "SND_TEXT played before the first glyph appeared.");
        _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests + 1,
            "The first visible non-space glyph did not request SND_TEXT $66.");
        _dialogue.AdvanceNeutralCharacterClockForValidation(2.0 / 60.0);
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests + 1,
            "SND_TEXT ignored its four-update cooldown.");
        _dialogue.AdvanceNeutralCharacterClockForValidation(2.0 / 60.0);
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests + 2,
            "SND_TEXT did not become available on the original fourth cooldown update.");

        textRequests = _sound.PlayRequestsFor(SoundId.SndText);
        _dialogue.ShowMessage(" A", _player.Position.Y);
        _dialogue.AdvanceNeutralCharacterClockForValidation(4.0 / 60.0);
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests + 1,
            "Textbox character audio did not suppress spaces or sound the following glyph.");

        const int tokayTextSound = 0xb6;
        textRequests = _sound.PlayRequestsFor(SoundId.SndText);
        int tokayRequests = _sound.PlayRequestsFor(tokayTextSound);
        _dialogue.ShowMessage("\\sfx(0xb6)A", _player.Position.Y);
        _dialogue.AdvanceNeutralCharacterClockForValidation(2.0 / 60.0);
        FailIf(
            _dialogue.CurrentMessage != "A" ||
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests + 1 ||
            _sound.PlayRequestsFor(tokayTextSound) != tokayRequests + 1,
            "Inline \\sfx() did not remain hidden and play beside the next glyph's default cue.");

        textRequests = _sound.PlayRequestsFor(SoundId.SndText);
        tokayRequests = _sound.PlayRequestsFor(tokayTextSound);
        _dialogue.ShowMessage("\\charsfx(0xb6)A", _player.Position.Y);
        _dialogue.AdvanceNeutralCharacterClockForValidation(2.0 / 60.0);
        FailIf(
            _dialogue.CurrentMessage != "A" ||
            _sound.PlayRequestsFor(SoundId.SndText) != textRequests ||
            _sound.PlayRequestsFor(tokayTextSound) != tokayRequests + 1,
            "Inline \\charsfx() did not replace the per-character SND_TEXT cue.");

        int moveRequests = _sound.PlayRequestsFor(SoundId.SndMenuMove);
        int selectRequests = _sound.PlayRequestsFor(SoundId.SndSelectItem);
        _dialogue.ShowChoiceMessage("\\opt()Yes \\opt()No", _player.Position.Y);
        _dialogue.RevealCurrentPageForValidation();
        FailIf(
            DialogueBox.ChoiceCursorTileForValidation != 0x04 ||
            CountMarkerPixels(_dialogue.ChoiceCursorTexture) != 16,
            "The textbox option cursor did not use the 16-pixel triangle from " +
            "clean-US gfx_hud tile $04.");
        _dialogue.MoveChoiceForValidation(1);
        FailIf(
            _dialogue.SelectedChoice != 1 ||
            _sound.PlayRequestsFor(SoundId.SndMenuMove) != moveRequests + 1,
            "Moving the textbox option cursor did not request SND_MENU_MOVE $84.");
        _dialogue.SubmitChoiceForValidation(1);
        FailIf(
            _dialogue.IsOpen ||
            _sound.PlayRequestsFor(SoundId.SndSelectItem) != selectRequests + 1,
            "Confirming a textbox option did not request SND_SELECTITEM $56.");

        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(
            pressed: [], justPressed: [], movement: Vector2.Zero));
        try
        {
            _dialogue.ShowChoiceMessage(
                "\\opt()Yes \\opt()No", _player.Position.Y);
            _dialogue.RevealCurrentPageForValidation();
            // enter option state 0, initialize its speed-$04 cursor delay,
            // then count all $10 updates before accepting B/A input.
            for (int update = 0; update < 18; update++) _dialogue.AdvanceApplicationUpdate();
        }
        finally
        {
            Input.EndOriginalUpdate();
        }

        moveRequests = _sound.PlayRequestsFor(SoundId.SndMenuMove);
        selectRequests = _sound.PlayRequestsFor(SoundId.SndSelectItem);
        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(
            pressed: ["item"], justPressed: ["item"], movement: Vector2.Zero));
        try
        {
            _dialogue.AdvanceApplicationUpdate();
        }
        finally
        {
            Input.EndOriginalUpdate();
        }
        FailIf(
            !_dialogue.IsOpen ||
            !_dialogue.ChoiceActive ||
            _dialogue.SelectedChoice != 1 ||
            _dialogue.TryTakeChoiceResult(out _) ||
            _sound.PlayRequestsFor(SoundId.SndMenuMove) != moveRequests + 1 ||
            _sound.PlayRequestsFor(SoundId.SndSelectItem) != selectRequests,
            "B did not move the textbox cursor to the final option without " +
            "accepting it, as textOptionCode_checkBButton specifies.");

        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(
            pressed: ["attack"], justPressed: ["attack"], movement: Vector2.Zero));
        try
        {
            _dialogue.AdvanceApplicationUpdate();
        }
        finally
        {
            Input.EndOriginalUpdate();
        }
        // confirmation publishes the result but retains text through option
        // state 3, standard state $0f and its separate $10 closing update.
        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(
            pressed: [], justPressed: [], movement: Vector2.Zero));
        try
        {
            for (int update = 0; update < 3; update++) _dialogue.AdvanceApplicationUpdate();
        }
        finally { Input.EndOriginalUpdate(); }
        FailIf(
            _dialogue.IsOpen ||
            !_dialogue.TryTakeChoiceResult(out int bChoice) ||
            bChoice != 1 ||
            _sound.PlayRequestsFor(SoundId.SndSelectItem) != selectRequests + 1,
            "A did not accept the final textbox option selected by B on the " +
            "following original update.");

        _dialogue.ShowMessage(
            "\\col(1)R\\col(3)B\\col(0)N\n\\sym(0x57)♪\\heart\\abtn\\bbtn",
            _player.Position.Y);
        FailIf(
            _dialogue.GlyphColorForValidation(0, 0, 0) != 1 ||
            _dialogue.GlyphColorForValidation(0, 0, 1) != 3 ||
            _dialogue.GlyphColorForValidation(0, 0, 2) != 0 ||
            !_dialogue.GlyphUsesSymbolFontForValidation(0, 1, 0) ||
            _dialogue.GlyphCodeForValidation(0, 1, 0) != 0x57 ||
            !_dialogue.GlyphUsesSymbolFontForValidation(0, 1, 1) ||
            _dialogue.GlyphCodeForValidation(0, 1, 1) != 0x1c ||
            _dialogue.GlyphUsesSymbolFontForValidation(0, 1, 2) ||
            _dialogue.GlyphCodeForValidation(0, 1, 2) != 0x14 ||
            _dialogue.GlyphCodeForValidation(0, 1, 3) != 0xb8 ||
            _dialogue.GlyphCodeForValidation(0, 1, 4) != 0xb9 ||
            _dialogue.GlyphCodeForValidation(0, 1, 5) != 0xba ||
            _dialogue.GlyphCodeForValidation(0, 1, 6) != 0xbb,
            "Textbox color commands or main/symbol-font glyph selection were not preserved.");

        _dialogue.MessageSpeed = 0;
        _dialogue.ShowMessage(
            "\\slow()" + new string('A', 64), _player.Position.Y);
        FailIf(
            _dialogue.TextSlowdownTimerForValidation != 0x78 ||
            _dialogue.CurrentMessage.Contains("\\slow", StringComparison.Ordinal),
            "\\slow() did not install and hide the source $78 slowdown counter.");
        for (int update = 1; update < 0x78; update++)
        {
            bool faceInputBlocked =
                _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
            FailIf(
                !faceInputBlocked ||
                _dialogue.TextSlowdownTimerForValidation != 0x78 - update,
                $"\\slow() did not block A/B on original update {update}.");
        }
        bool blockedAtZero =
            _dialogue.AdvanceNeutralCharacterClockForValidation(1.0 / 60.0);
        FailIf(
            blockedAtZero ||
            _dialogue.TextSlowdownTimerForValidation != 0 ||
            _dialogue.IsPageComplete,
            "\\slow() did not permit A/B on its source decrement-to-zero update.");
        _dialogue.AdvanceOrClose();
        FailIf(
            !_dialogue.IsPageComplete,
            "Dialogue could not fast-forward after the \\slow() counter expired.");

        _dialogue.ShowMessage(
            "\\heartpromised\\heart! A\\x20B", _player.Position.Y);
        FailIf(
            _dialogue.CurrentMessage != "♥promised♥! A B" ||
            _dialogue.GlyphCodeForValidation(0, 0, 0) != 0x14 ||
            _dialogue.GlyphCodeForValidation(0, 0, 9) != 0x14 ||
            _dialogue.GlyphCodeForValidation(0, 0, 13) != 0x20,
            "Adjacent heart text or the generated \\x20 byte escape was tokenized incorrectly.");
        _dialogue.ShowMessage("One.\\nShe's here.", _player.Position.Y);
        FailIf(_dialogue.GlyphCodeForValidation(0, 1, 0) != 'S' ||
            DialogueBox.UnresolvedCommandsForValidation("\\num1").Count != 1,
            "An adjacent newline consumed printable text or hid an unsupported numeric substitution.");
        _dialogue.ShowMessage("\\clubsY", _player.Position.Y);
        FailIf(
            _dialogue.GlyphCodeForValidation(0, 0, 0) != 0x11 ||
            _dialogue.GlyphCodeForValidation(0, 0, 1) != 's' ||
            _dialogue.GlyphCodeForValidation(0, 0, 2) != 'Y',
            "An adjacent linked-secret symbol command consumed following letters.");
        _dialogue.MessageSpeed = selectedSpeed;

        _dialogue.ShowMessage("First.\nSecond.\nThird.\nFourth.", _player.Position.Y);
        _dialogue.RevealCurrentPageForValidation();
        int continuationRequests =
            _sound.PlayRequestsFor(SoundId.SndText2);
        _dialogue.AdvanceOrClose();
        FailIf(
            !_dialogue.IsScrollingText ||
            !Mathf.IsEqualApprox(_dialogue.TextScrollOffset, 8.0f) ||
            _sound.PlayRequestsFor(SoundId.SndText2) !=
                continuationRequests + 1,
            "The button frame did not request SND_TEXT_2 $89 and perform " +
            "standardTextStateb's first 8px shift.");
        _dialogue.AdvanceTextScrollForValidation(1.0 / 60.0);
        FailIf(
            !_dialogue.IsScrollingText ||
            !Mathf.IsEqualApprox(_dialogue.TextScrollOffset, 8.0f),
            "The standard textbox DMA state did not hold the first 8px shift for one frame.");
        _dialogue.AdvanceTextScrollForValidation(1.0 / 60.0);
        FailIf(
            !Mathf.IsEqualApprox(_dialogue.TextScrollOffset, 16.0f),
            "standardTextState7 did not perform the second 8px shift.");
        _dialogue.AdvanceTextScrollForValidation(5.0 / 60.0);
        FailIf(
            _dialogue.IsScrollingText || !Mathf.IsZeroApprox(_dialogue.TextScrollOffset),
            "The two discrete tile-row shifts did not finish the one-line text scroll.");

        _dialogue.ShowMessage("Last line.", _player.Position.Y);
        _dialogue.RevealCurrentPageForValidation();
        _dialogue.AdvanceArrowClockForValidation(32.0 / 60.0);
        FailIf(
            _dialogue.HasNextMessage || _dialogue.ArrowVisible,
            "The final dialogue message displayed a continuation arrow.");
        _dialogue.AdvanceOrClose();
        FailIf(!_dialogue.IsOpen || !_dialogue.BlocksPlayerInput,
            "standardTextStatef cleared wTextIsActive before the following $10 update.");
        StepGameplayUpdates(1, Vector2.Zero, ["attack"]);
        FailIf(
            _dialogue.IsOpen || !_dialogue.BlocksPlayerInput,
            "Closing the final textbox did not consume its button press.");
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(_dialogue.IsOpen, "The final textbox press immediately restarted the interaction.");

        GD.Print("Validated generated dialogue command coverage, live wLinkName substitution, " +
            "source $78 slowdown, " +
            "adjacent heart/byte controls, save-selected 7/5/4/3/2-update dialogue speed, white default " +
            "text, four-update SND_TEXT/inline voice cues, SND_TEXT_2 continuation, " +
            "choice sounds/B-to-final-option input, gfx_hud tile $04 choice cursor, " +
            "colored and symbol-font glyphs, gfx_hud tile $03 continuation " +
            "marker, one-line tile-row scrolling, continuation-only 32-update blink, " +
            "imported TX_510e/TX_0901 sign fallbacks, and final-message input consumption.");
    }

    [Godot.IgnoreMember]
    private static void ValidateGeneratedDialogueControlCoverage()
    {
        // raw storage markers require owner substitution before DialogueBox. Cheval resolves TX_270b
        // calls. Map rows also retain unselected warp and final-battle banks.
        var expectedUnresolved = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["cutscenes/rafton_text.tsv|\\jump(TX_2709)"] = 1,
            ["cutscenes/cheval_text.tsv|\\call(TX_270b)"] = 2,
            // CompanionForestEvent resolves the selected Dimitri substitutions;
            // the shared text bank also retains unselected Ricky/Moosh jumps.
            ["cutscenes/companion_forest_09.tsv|\\call(0xfe)"] = 1,
            ["cutscenes/companion_forest_09.tsv|\\call(0xff)"] = 1,
            ["cutscenes/companion_forest_0a.tsv|\\call(0xfe)"] = 1,
            ["cutscenes/companion_forest_0a.tsv|\\call(0xff)"] = 1,
            ["cutscenes/companion_forest_text.tsv|\\call(0xfe)"] = 1,
            ["cutscenes/companion_forest_text.tsv|\\call(0xff)"] = 3,
            // patch_updateTextSubstitution selects TX_5812/TX_5813 through
            // wTextSubstitutions; ValidatePatchRestoration exercises both.
            ["cutscenes/patch_commands.tsv|\\call(0xff)"] = 10,
            // $83 captures BCD $30/$50 on entry; the gameplay regression checks
            // the substituted reward text and inventory in both capacity routes.
            ["cutscenes/bomb_upgrade_fairy_commands.tsv|\\num1"] = 1,
            ["cutscenes/shooting_gallery_result_script.tsv|\\num1"] = 2,
            ["cutscenes/symmetry_commands.tsv|\\secret1"] = 1,
            ["map/texts.tsv|\\call(0xfd)"] = 1,
            // named map calls/jumps are now resolved by import. Executed-ROM
            // conditional map text verifies their content and control flow.
            ["objects/bipin_blossom_family.tsv|\\Child"] = 41,
            ["objects/bipin_blossom_family_texts.tsv|\\Child"] = 3,
            ["cutscenes/family_npc_texts.tsv|\\Child"] = 36,
            ["cutscenes/family_npc_scripts.tsv|\\Child"] = 33,
            ["objects/business_scrub_texts.tsv|\\num1"] = 1,
            ["objects/linked_game_npcs.tsv|\\secret1"] = 15,
            ["cutscenes/goron_cave_commands.tsv|\\num1"] = 1,
            ["cutscenes/goron_cave_commands.tsv|\\secret1"] = 3,
            ["cutscenes/forest_fairy_secret_commands.tsv|\\secret1"] = 2,
            ["cutscenes/farore_texts.tsv|\\secret1"] = 1,
            ["cutscenes/farore_texts.tsv|\\secret2"] = 1,
            ["cutscenes/farore_scripts.tsv|\\secret1"] = 1,
            ["cutscenes/farore_scripts.tsv|\\secret2"] = 1,
            // King Zora's owner inserts the generated return secret before presentation.
            ["cutscenes/king_zora_present_commands.tsv|\\secret1"] = 2,
            ["cutscenes/library_secret_commands.tsv|\\secret1"] = 2,
            ["cutscenes/goron_cave_data.tsv|\\num1"] = 4,
            ["cutscenes/goron_cave_data.tsv|\\secret1"] = 3,
            ["objects/lynna_shop_texts.tsv|\\num1"] = 10,
            ["objects/npcs.tsv|\\call(TX_270b)"] = 1,
            // The imported Tingle script's TX_1e0f retains the source placeholder;
            // TingleEvent.ShowText substitutes the generated return secret before rendering.
            ["cutscenes/tingle_commands.tsv|\\secret1"] = 1,
            ["objects/tingle_texts.tsv|\\secret1"] = 1,
            ["objects/tokay_interaction_texts.tsv|\\secret1"] = 1,
            ["cutscenes/wild_tokay_present_commands.tsv|\\secret1"] = 1,
            ["objects/troy_house.tsv|\\call(0xff)"] = 16,
            ["objects/vasu_shop_texts.tsv|\\call(0xfd)"] = 1,
            // red Snake substitutes both generated ring-secret lines in TX_301d.
            ["objects/vasu_shop_texts.tsv|\\secret1"] = 1,
            ["objects/vasu_shop_texts.tsv|\\secret2"] = 1
        };
        var actualUnresolved = new Dictionary<string, int>(StringComparer.Ordinal);
        var strictUtf8 = new System.Text.UTF8Encoding(false, true);
        string generatedRoot = ProjectSettings.GlobalizePath(
            AgesGameContent.AssetRoot);
        int slowControls = 0;
        int adjacentHeartControls = 0;
        int byteEscapes = 0;

        foreach (string path in Directory.EnumerateFiles(
                     generatedRoot, "*.tsv", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(generatedRoot, path)
                .Replace('\\', '/');
            foreach (string row in File.ReadLines(path))
            {
                if (row.StartsWith('#') || row.Length == 0)
                    continue;
                foreach (string cell in row.Split('\t'))
                {
                    string message;
                    try
                    {
                        message = strictUtf8.GetString(
                            Convert.FromBase64String(cell));
                    }
                    catch (FormatException)
                    {
                        continue;
                    }
                    catch (System.Text.DecoderFallbackException)
                    {
                        continue;
                    }
                    if (!message.Contains('\\'))
                        continue;

                    slowControls += CountOccurrences(message, "\\slow()");
                    adjacentHeartControls +=
                        CountOccurrences(message, "\\heartpromised");
                    byteEscapes += CountOccurrences(message, "\\x20");
                    // A native textbox-position command may precede the
                    // slowdown (TX_0010); printable text must never do so.
                    bool leadingSlow = message.StartsWith(@"\slow()", StringComparison.Ordinal) ||
                        System.Text.RegularExpressions.Regex.IsMatch(message, @"^\\pos\([0-3]\)\\slow\(\)");
                    FailIf(
                        message.Contains(@"\slow()", StringComparison.Ordinal) && !leadingSlow,
                        $"Generated text in {relative} moved \\slow() away from " +
                        "the source-supported leading control position.");

                    foreach (string command in
                             DialogueBox.UnresolvedCommandsForValidation(message))
                    {
                        string key = $"{relative}|{command}";
                        actualUnresolved[key] =
                            actualUnresolved.TryGetValue(key, out int count)
                                ? count + 1
                                : 1;
                    }
                }
            }
        }

        FailIf(
            slowControls != 24 || adjacentHeartControls != 2 || byteEscapes != 7,
            "The generated dialogue inventory no longer contains the expected " +
            $"eight \\slow() Essence introductions, five Vire messages (TX_2f14..TX_2f18), the possession taunt (TX_2f2a), and ten Farore hints (TX_550f..TX_5518), two adjacent-heart, and seven \\x20 source controls including library TX_3313/TX_3314 and Impa's TX_0130 warning (actual {slowControls}/{adjacentHeartControls}/{byteEscapes}).");
        FailIf(
            actualUnresolved.Count != expectedUnresolved.Count ||
            expectedUnresolved.Any(expected =>
                !actualUnresolved.TryGetValue(expected.Key, out int count) ||
                count != expected.Value),
            "Generated dialogue contains an unclassified command or an owning " +
            "substitution path changed: " +
            string.Join(", ", actualUnresolved
                .OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Key}={pair.Value}")));
    }

    private static int CountOccurrences(string value, string needle)
    {
        int count = 0;
        for (int index = 0;
             (index = value.IndexOf(
                 needle, index, StringComparison.Ordinal)) >= 0;
             index += needle.Length)
        {
            count++;
        }
        return count;
    }

    [Godot.IgnoreMember]
    private static void ValidateNpcImplementationManifest()
    {
        var database = new NpcDatabase(AgesGameContent.AssetRoot);
        IReadOnlyList<NpcRecord> records = database.AllRecords;
        var expectedCounts =
            new Dictionary<NpcImplementationClassification, int>
            {
                [NpcImplementationClassification.OrdinaryGeneric] = 89,
                [NpcImplementationClassification.SpecializedNative] = 243,
                [NpcImplementationClassification.EventOwned] = 132
            };
        Dictionary<NpcImplementationClassification, int> actualCounts =
            records
                .GroupBy(record => record.Implementation)
                .ToDictionary(group => group.Key, group => group.Count());
        FailIf(
            records.Count != 464 ||
            actualCounts.Count != expectedCounts.Count ||
            expectedCounts.Any(expected =>
                !actualCounts.TryGetValue(expected.Key, out int count) ||
                count != expected.Value),
            "The generated NPC implementation manifest did not retain " +
            "89 ordinary, 243 specialized, 132 event-owned, and 0 " +
            $"unsupported records (total={records.Count}; " +
            $"actual={string.Join(", ", actualCounts.OrderBy(pair => pair.Key))}).");

        NpcRecord Find(
            int group,
            int room,
            int id,
            int subId,
            int var03) =>
            records.Single(record =>
                record.Group == group &&
                record.Room == room &&
                record.Id == id &&
                record.SubId == subId &&
                record.Var03 == var03);

        NpcRecord ordinary = Find(0, 0x48, 0x3a, 0x03, 0x00);
        NpcRecord specialized = Find(0, 0x56, 0x65, 0x00, 0x00);
        NpcRecord eventOwned = Find(0, 0x39, 0x37, 0x0d, 0x00);
        NpcRecord libraryCarpenter = Find(5, 0xd0, 0x9a, 0x09, 0x00);
        NpcRecord farore = Find(5, 0xcf, 0x10, 0x00, 0x00);
        NpcRecord unsupported = Find(5, 0xf1, 0xad, 0x00, 0x00);
        FailIf(
            ordinary.Implementation !=
                NpcImplementationClassification.OrdinaryGeneric ||
            specialized.Implementation !=
                NpcImplementationClassification.SpecializedNative ||
            libraryCarpenter.Implementation !=
                NpcImplementationClassification.SpecializedNative ||
            farore.Implementation !=
                NpcImplementationClassification.SpecializedNative ||
            eventOwned.Implementation !=
                NpcImplementationClassification.EventOwned ||
            unsupported.Implementation !=
                NpcImplementationClassification.EventOwned,
            "Representative generated NPC source keys changed " +
            "implementation classification.");

        static NpcCharacter CreateCharacter(NpcRecord record)
        {
            var npc = new NpcCharacter();
            npc.Initialize(record, AgesGameContent.AssetRoot);
            return npc;
        }

        NpcCharacter specializedNpc = CreateCharacter(specialized);
        NpcCharacter eventOwnedNpc = CreateCharacter(eventOwned);
        bool specializedRejected = false;
        bool eventOwnedRejected = false;
        try
        {
            _ = new NpcRoomEntity(specializedNpc);
        }
        catch (InvalidOperationException)
        {
            specializedRejected = true;
        }
        try
        {
            _ = new NpcRoomEntity(eventOwnedNpc);
        }
        catch (InvalidOperationException)
        {
            eventOwnedRejected = true;
        }
        specializedNpc.Free();
        eventOwnedNpc.Free();
        FailIf(
            !specializedRejected || !eventOwnedRejected,
            "A specialized or event-owned NPC was accepted by the " +
            "ordinary generic adapter.");

        GD.Print(
            "Validated all 462 generated NPC records have exactly one " +
            "implementation classification and non-ordinary actors cannot " +
            "enter the ordinary adapter.");
    }

    [Godot.IgnoreMember]
    private void ValidateNpcs()
    {
        LoadNpcValidationRoom();
        NpcCharacter? villager = _npcNodes.Find(npc => npc.Record.Id == 0x3a && npc.Record.SubId == 0x03);
        FailIf(
            villager is null || _npcNodes.Count != 2,
            $"Room 0:48 did not retain its villager and roaming dog (NPCs={_npcNodes.Count}).");
        ValidateNpcInteractionRouting(villager);
        FailIf(
            villager.TextId != 0x1420,
            $"Expected room 0:48 villager to resolve TX_1420, got TX_{villager.TextId:x4}.");
        FailIf(
            villager.Position != new Vector2(0x38, 0x48) ||
            villager.SpriteBounds.GetCenter() != villager.Position,
            "The room 0:48 villager sprite is not centered on its object tile.");
        FailIf(
            villager.ObjectCollisionBounds.Size != new Vector2(12.0f, 12.0f) ||
            villager.ObjectCollisionBounds.GetCenter() != villager.Position,
            "The room 0:48 villager object hitbox does not match the original $06/$06 collision radii.");
        FailIf(
            villager.LinkBlockingBounds.Size != new Vector2(24.0f, 24.0f) ||
            villager.LinkBlockingBounds.GetCenter() != villager.Position,
            "The room 0:48 villager does not combine NPC and Link $06 radii into a 24px blocking region.");
        FailIf(
            !villager.BlocksLinkCenter(villager.Position) ||
            villager.BlocksLinkCenter(villager.Position + new Vector2(0.0f, 12.0f)),
            "The room 0:48 villager's strict radius collision boundary is not centered correctly.");
        FailIf(
            !Collides(villager.Position + new Vector2(0.0f, 11.9f)) ||
            Collides(villager.Position + new Vector2(0.0f, 12.1f)),
            "The room 0:48 villager did not stop Link at the original bottom collision radius.");

        _player.WarpTo(new Vector2(0x28, 0x46));
        _player.Face(Vector2I.Up);
        ApproachTileWall();
        FailIf(
            _entities.FindTalkTarget(_player) is not null ||
            !TryInteract(_player) ||
            _dialogue.CurrentMessage != "Maku Path",
            "Room 0:48's sign $32 did not win after the exact 10px A-button " +
            "probe missed villager $3a:$03 at $48,$38.");
        _dialogue.Close();
        _player.WarpTo(villager.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        // Link approached the sign from the side. Let the original facing
        // cooldown expire before checking the villager's downward animation.
        _entities.AdvanceEntityFrames(30.0 / 60.0, _player);
        FailIf(!SelectOrdinaryNpcAndRunObjectPass(_interactions, _entities, _player) || !_dialogue.IsOpen,
            "The room 0:48 villager did not open dialogue in its object update.");
        int frameBase = villager.Record.TileBase / 4;
        FailIf(
            villager.CurrentFrameColumn != frameBase,
            "The room 0:48 villager did not face down toward Link after talking.");

        int dialogueAnimationFrame = villager.CurrentAnimationFrame;
        _entities.AdvanceEntityFrames(16.0 / 60.0, _player);
        FailIf(
            villager.CurrentAnimationFrame != dialogueAnimationFrame,
            "wTextIsActive did not freeze the ordinary room 0:48 " +
            "villager's interaction animation.");

        villager.UpdateNpc(16.0 / 60.0, _player.Position);
        FailIf(
            villager.CurrentAnimationFrame != 1,
            "The room 0:48 villager did not advance its original 16-frame idle animation.");
        // the real sign approach now dispatches the NPC before the talk test;
        // let that original awareness cooldown expire before changing sides.
        villager.UpdateNpc(30.0 / 60.0, _player.Position);
        villager.UpdateNpc(1.0 / 60.0, villager.Position + Vector2.Left * 20.0f);
        FailIf(
            villager.FacingVector != Vector2I.Left || villager.CurrentAnimationFrame != 0,
            "The room 0:48 villager did not face nearby Link and reset its animation.");
        villager.UpdateNpc(1.0 / 60.0, villager.Position + Vector2.Right * 20.0f);
        FailIf(
            villager.FacingVector != Vector2I.Left,
            "The NPC facing cooldown did not preserve the current direction.");
        villager.UpdateNpc(30.0 / 60.0, villager.Position + Vector2.Right * 20.0f);
        FailIf(
            villager.FacingVector != Vector2I.Right || villager.CurrentFrameColumn != frameBase + 2,
            "The villager did not use the mirrored side OAM after the 30-frame facing delay.");
        villager.UpdateNpc(30.0 / 60.0, villager.Position + Vector2.Right * 80.0f);
        FailIf(
            villager.FacingVector != Vector2I.Down,
            "The villager did not return to facing down when Link left the $28 awareness radius.");

        _dialogue.Close();
        _transitions.BeginValidationScroll(_player, Vector2I.Down, 0x58);
        NpcCharacter destinationNpc = _npcNodes.Find(npc =>
            npc.Record.Room == 0x58 &&
            npc.Record.Id == 0x41 &&
            npc.Record.SubId == 0x04)!;
        FailIf(
            !_entities.ScreenTransitionActive || _currentRoom.Id != 0x58 ||
            _entities.OutgoingEntities<NpcCharacter>().Count != 1 || destinationNpc is null,
            $"The 0:48 -> 0:58 scroll did not retain the ordinary outgoing NPC and preload the destination NPC " +
            $"(active={_entities.ScreenTransitionActive}, room={_currentRoom.Id:x2}, " +
            $"outgoing={_entities.OutgoingEntities<NpcCharacter>().Count}, incoming={_npcNodes.Count}, " +
            $"destinationFound={destinationNpc is not null}).");
        foreach (NpcCharacter outgoingNpc in _entities.OutgoingEntities<NpcCharacter>())
        {
            FailIf(
                outgoingNpc.Record.Room != 0x48 ||
                !outgoingNpc.TransitionDrawOffset.IsEqualApprox(Vector2.Zero),
                "An outgoing room 0:48 NPC was not retained at its initial screen position.");
        }
        FailIf(
            !destinationNpc!.TransitionDrawOffset.IsEqualApprox(
            Vector2.Down * OracleRoomData.ViewportHeight),
            "The room 0:58 NPC was not staged one screen below the outgoing room.");

        ValidateLinkScrollsForOneTransitionFrame();
        foreach (NpcCharacter outgoingNpc in _entities.OutgoingEntities<NpcCharacter>())
        {
            FailIf(
                !outgoingNpc.TransitionDrawOffset.IsEqualApprox(Vector2.Up * 4.0f),
                "An outgoing NPC did not move with its scrolling room.");
        }
        FailIf(
            !destinationNpc.TransitionDrawOffset.IsEqualApprox(
            Vector2.Down * (OracleRoomData.ViewportHeight - 4.0f)),
            "The preloaded destination NPC did not scroll into view with room 0:58.");

        FinishActiveScrollingTransitionForValidation();
        FailIf(
            _entities.ScreenTransitionActive || _entities.OutgoingEntities<NpcCharacter>().Count != 0 ||
            !destinationNpc.TransitionDrawOffset.IsEqualApprox(Vector2.Zero) ||
            destinationNpc.GetParent() != _scene.WorldRoot,
            "The destination NPC did not become the normal room NPC after the scroll completed.");

        _activeGroup = 0;
        _currentRoom = _world.LoadRoom(_activeGroup, 0x66);
        _roomView.SetRoom(_currentRoom);
        RefreshRoomObjects();
        NpcCharacter? woman = _npcNodes.Find(npc =>
            npc.Record.Id == 0x3b && npc.Record.SubId == 0x01);
        FailIf(
            woman is null || woman.Position != new Vector2(0x7a, 0x44),
            "Expected female villager $3b/$01 at 0:66 $44/$7a.");

        woman.UpdateDrawPriority(woman.Position - Vector2.Down * 12.0f);
        FailIf(
            woman.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex,
            "Room 0:66's woman did not cover Link when yh exceeded w1Link.yh+$0b.");
        woman.UpdateDrawPriority(woman.Position - Vector2.Down * 11.0f);
        FailIf(
            woman.ZIndex != ObjectDrawPriority.BehindLinkZIndex,
            "Room 0:66's woman covered Link at the strict w1Link.yh+$0b boundary.");

        Color linkBlack = PlayerSpriteLibrary.RecolorLinkPixel(new Color(0.25f, 0.25f, 0.25f));
        Color linkGreen = PlayerSpriteLibrary.RecolorLinkPixel(new Color(0.75f, 0.75f, 0.75f));
        Color linkSkin = PlayerSpriteLibrary.RecolorLinkPixel(Colors.White);
        FailIf(
            !linkBlack.IsEqualApprox(Colors.Black) ||
            !linkGreen.IsEqualApprox(new Color(0x02 / 31.0f, 0x15 / 31.0f, 0x08 / 31.0f)) ||
            !linkSkin.IsEqualApprox(new Color(0x1f / 31.0f, 0x1a / 31.0f, 0x11 / 31.0f)),
            "Link did not use standardSpritePaletteData palette 0 selected by OAM flags $08.");

        GD.Print("Validated villager idle animation and global textbox freeze, " +
            "$28 Link awareness, 30-frame facing delay, " +
            "TX_1420 dialogue, exact room 0:48 sign/NPC A-button geometry, " +
            "retained/preloaded NPC screen scrolling, room 0:66 Link-relative draw " +
            "priority, and Link sprite palette 0.");
    }

    [Godot.IgnoreMember]
    private void ValidateNpcInteractionRouting(NpcCharacter villager)
    {
        string[] expectedSources =
        [
            "impaInCutscene.s:impaScript_waitForRockToBeMoved",
            "impaInCutscene.s:$31:$07;bird.s:$4c:$04",
            "zelda.s:$ad:$00",
            "goron.s:scriptTable;goronElder.s;shootingGallery.s",
            "plen.s:plenSubid0Script",
            "symmetryNpc.s:scriptTable",
            "patch.s:interactionCode94",
            "carpenter.s:room025Scripts",
            "forestFairy.s:forestFairy_discovered",
            "forestFairy.s:$49:$0b; scripts.s:forestFairyScript_heartContainerSecret",
            "shopkeeper.s:lynnaShop:npc",
            "syrup.s:interactionCode5f",
            "businessScrub.s:interactionCodece",
            "vasu.s+ringHelpBook.s:room2eeActors",
            "shootingGallery.s:shootingGalleryScript",
            "miscCutscenes.s:CUTSCENE_NAYRU_SINGING",
            "hardhatWorker.s:blackTowerEntrance",
            "ralph.s:ralphSubid0c",
            "makuSprout.s:interactionCode88",
            "tingle.s:interactionCodec8; scripts.s:tingleScript",
            "tokay.s:tokayScriptTable; rosa.s:interactionCode68",
            "makuTree.s:interactionCode87Subid02",
            "maskSalesman.s:maskSalesmanScript",
            "oldZora.s:oldZoraScript",
            "oldMan.s/bookOfSealsPodium.s",
            "kingZora.s:interactionCode9c",
            "pirateCaptain.s/pirate.s:$c3/$c4",
            "fakeOctorok.s:greatFairyOctorokCode $32:$02",
            "zora.s:$10-$12",
            "mamamuYan.s:mamamuYanScript",
            "dumbellMan.s:dumbbellManScript",
            "tokkey.s:interactionCode9d",
            "cheval.s:interactionCode6a",
            "rafton.s:interactionCode69",
            "boy.s:boySubid07Script",
            "toiletHand.s:toiletHandScript",
            "poe.s:poeScript",
            "comedian.s:comedianScript",
            "soldier.s:soldierSubid02/07/09",
            "tokay.s:tokayHoldingItemScript/genericNpcScript",
            "sharedNpcScript",
            "knowItAllBirdScript",
            "oldManScript_takesRupees",
            "villagerSubid02Script_part1",
            "hardhatWorkerSubid03Script",
            "linkedGameNpcScript",
            "commonScripts.s:faroreScript",
            "commonScripts.s:faroresMemoryScript",
            "postmanScript",
            "linkInteractWithAButtonSensitiveObjects:ordinaryNpcDialogue",
            "shopkeeper.s:lynnaShop:player",
            "syrup.s:shopItem"
            // Tokay stock now registers in the native physical A-button list.
        ];
        FailIf(
            !_interactions.NpcInteractionHandlerSources.SequenceEqual(
                expectedSources),
            "The registered NPC interaction priority no longer preserves " +
            "family, event, typed-script, ordinary-dialogue, and shop-player " +
            "source order. Actual: " +
            string.Join(" | ", _interactions.NpcInteractionHandlerSources));

        var calls = new List<string>();
        var router = new NpcInteractionRouter(
        [
            NpcInteractionHandler.ForPlayer(
                "test:player",
                _ =>
                {
                    calls.Add("player");
                    return true;
                }),
            NpcInteractionHandler.ForNpc(
                "test:npc-first",
                (_, _) =>
                {
                    calls.Add("npc-first");
                    return false;
                }),
            NpcInteractionHandler.ForNpc(
                "test:npc-second",
                (_, _) =>
                {
                    calls.Add("npc-second");
                    return true;
                }),
            NpcInteractionHandler.ForNpc(
                "test:npc-late",
                (_, _) =>
                {
                    calls.Add("npc-late");
                    return true;
                })
        ]);
        NpcInteractionTarget target =
            _entities.ResolveNpcInteractionTarget(villager);
        FailIf(
            !router.TryBegin(target, _player) ||
            !calls.SequenceEqual(["npc-first", "npc-second"]),
            "NPC interaction routing did not skip player-only handlers or " +
            "stop at the first claiming NPC handler.");

        calls.Clear();
        FailIf(
            !router.TryBegin(target: null, _player) ||
            !calls.SequenceEqual(["player"]),
            "The no-NPC interaction path did not route exclusively through " +
            "the first claiming player handler.");

        GD.Print(
            "Validated one 18-route NPC interaction registry, source/gameplay " +
            "priority, first-claim dispatch, NPC/player target gating, and " +
            "single-resolution begin/end/cancel lifecycle ownership.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom20eNpcInteractions()
    {
        const double frame = 1.0 / 60.0;
        var validationRoot = new Node { Name = "Room20eNpcValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        save.SetGlobalFlag(
            AgesGlobalFlag.SavedNayru, value: false);
        using var managerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = save });
        RoomEntityManager manager = managerFixture.Manager;
        var database = new Room20eNpcDatabase(AgesGameContent.AssetRoot);
        manager.LoadRoom(2, _world.LoadRoom(2, 0x0e));

        List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 2 ||
            actors[0].Record is not { Id: AgesInteractionId.Boy, SubId: 0x0d } ||
            actors[1].Record is not { Id: AgesInteractionId.OldLady, SubId: 0x00 },
            "Room 2:0e did not preserve the source order " +
            "$3c:$0d then $3d:$00.");
        NpcCharacter boy = actors[0];
        NpcCharacter oldLady = actors[1];
        Room20eNpcStateRecord stoneBoy =
            database.State(boy.Record, savedNayru: false);
        Room20eNpcStateRecord waitingLady =
            database.State(oldLady.Record, savedNayru: false);
        FailIf(
            stoneBoy is not
            {
                Y: 0x48,
                X: 0x38,
                PaletteKind: Room20ePaletteKind.PalhA2,
                Palette: 0x06,
                InitialAnimation: 0x0c,
                AnimationMode: Room20eAnimationMode.Fixed,
                Behavior: Room20eNpcBehavior.Push,
                TextId: 0x0000
            } ||
            waitingLady is not
            {
                Y: 0x48,
                X: 0x4a,
                Palette: 0x03,
                InitialAnimation: 0x03,
                Behavior: Room20eNpcBehavior.Animate,
                TextId: 0x3800
            },
            "Room 2:0e imported states do not match the pre-SAVED_NAYRU " +
            "positions, palettes, animations, behaviors, and text.");
        FailIf(
            boy.Position != new Vector2(0x38, 0x48) ||
            boy.TextId != 0 ||
            boy.CurrentScriptAnimationSource != stoneBoy.Animation ||
            oldLady.Position != new Vector2(0x4a, 0x48) ||
            oldLady.TextId != 0x3800 ||
            oldLady.FacingVector != Vector2I.Left ||
            oldLady.CurrentScriptAnimationSource.Length != 0 ||
            !boy.BlocksLinkCenter(boy.Position) ||
            !oldLady.BlocksLinkCenter(oldLady.Position) ||
            !boy.CurrentAnimationUsesColor(database.StonePalette[1]) &&
            !boy.CurrentAnimationUsesColor(database.StonePalette[2]) &&
            !boy.CurrentAnimationUsesColor(database.StonePalette[3]),
            "Room 2:0e did not initialize the non-talkable stone boy with " +
            "PALH_a2 or the left-facing TX_3800 old lady.");

        _player.WarpTo(boy.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        FailIf(
            manager.FindTalkTarget(_player) is not null,
            "Stone boy $3c:$0d incorrectly entered the A-button-sensitive list.");
        _player.WarpTo(oldLady.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        FailIf(
            !ReferenceEquals(manager.FindTalkTarget(_player), oldLady),
            "Old lady $3d:$00 did not expose TX_3800 at the original " +
            "$06/$06 A-button geometry.");

        _player.WarpTo(oldLady.Position + Vector2.Right * 20.0f);
        for (int update = 0; update < 16; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            oldLady.FacingVector != Vector2I.Left ||
            oldLady.CurrentAnimationFrame != 1 ||
            boy.CurrentAnimationFrame != 0,
            "Before SAVED_NAYRU, room 2:0e did not animate the old lady " +
            "without facing Link while leaving animation $0c's stone boy fixed.");

        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        Room20eNpcStateRecord restoredBoy =
            database.State(boy.Record, savedNayru: true);
        Room20eNpcStateRecord relievedLady =
            database.State(oldLady.Record, savedNayru: true);
        Color[] redPalette = OracleOamCompositor.GetStandardSpritePalette(2);
        FailIf(
            restoredBoy is not
            {
                Y: 0x48,
                X: 0x68,
                Palette: 0x02,
                InitialAnimation: 0x02,
                AnimationMode: Room20eAnimationMode.Directional,
                Behavior: Room20eNpcBehavior.FaceAnimate,
                TextId: 0x251c
            } ||
            relievedLady is not
            {
                Y: 0x48,
                X: 0x78,
                Palette: 0x03,
                InitialAnimation: 0x03,
                Behavior: Room20eNpcBehavior.FaceAnimate,
                TextId: 0x3801
            } ||
            boy.Position != new Vector2(0x68, 0x48) ||
            boy.TextId != 0x251c ||
            boy.CurrentScriptAnimationSource.Length != 0 ||
            boy.FacingVector != Vector2I.Down ||
            oldLady.Position != new Vector2(0x78, 0x48) ||
            oldLady.TextId != 0x3801 ||
            oldLady.FacingVector != Vector2I.Left ||
            !boy.CurrentAnimationUsesColor(redPalette[1]) &&
            !boy.CurrentAnimationUsesColor(redPalette[2]) &&
            !boy.CurrentAnimationUsesColor(redPalette[3]),
            "GLOBALFLAG_SAVED_NAYRU $11 did not live-restore room 2:0e's " +
            "boy and move/update both actors to TX_251c/TX_3801.");

        _player.WarpTo(boy.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        FailIf(
            !ReferenceEquals(manager.FindTalkTarget(_player), boy),
            "Restored boy $3c:$0d did not become talkable through " +
            "rungenericnpc TX_251c.");
        _player.WarpTo(oldLady.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        FailIf(
            !ReferenceEquals(manager.FindTalkTarget(_player), oldLady),
            "Restored old lady $3d:$00 did not expose TX_3801 at $48,$78.");

        _player.WarpTo(boy.Position + Vector2.Up * 20.0f);
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            boy.FacingVector != Vector2I.Down,
            "Restored boy $3c:$0d did not preserve the source's independent " +
            "initial DIR_UP angle byte when the visible animation began down.");
        _player.WarpTo(boy.Position + Vector2.Left * 20.0f);
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            boy.FacingVector != Vector2I.Left,
            "Restored boy $3c:$0d did not face nearby Link on his first update.");
        _player.WarpTo(boy.Position + Vector2.Right * 20.0f);
        for (int update = 0; update < 29; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            boy.FacingVector != Vector2I.Left,
            "npcFaceLinkAndAnimate changed the restored boy's direction " +
            "before its $1d-to-$00 cooldown elapsed.");
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            boy.FacingVector != Vector2I.Right,
            "npcFaceLinkAndAnimate did not allow the restored boy's " +
            "direction change on the 30th following update.");

        manager.LoadRoom(2, _world.LoadRoom(2, 0x0e));
        actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 2 ||
            actors[0].Position != new Vector2(0x68, 0x48) ||
            actors[0].TextId != 0x251c ||
            actors[1].Position != new Vector2(0x78, 0x48) ||
            actors[1].TextId != 0x3801,
            "Re-entering room 2:0e lost its post-SAVED_NAYRU NPC state.");
        save.SetGlobalFlag(
            AgesGlobalFlag.SavedNayru, value: false);
        FailIf(
            actors[0].Position != new Vector2(0x38, 0x48) ||
            actors[0].TextId != 0 ||
            actors[1].Position != new Vector2(0x4a, 0x48) ||
            actors[1].TextId != 0x3800,
            "Clearing GLOBALFLAG_SAVED_NAYRU did not restore room 2:0e's " +
            "complete pre-save state during live predicate refresh.");

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();
        GD.Print("Validated room 2:0e's ordered $3c:$0d/$3d:$00 interactions, " +
            "PALH_a2 stone state, SAVED_NAYRU positions/palettes/TX_251c/TX_3800/" +
            "TX_3801 talkability, native animation/facing behavior, 30-update " +
            "direction cooldown, live refresh, and re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateRooms145And3fcNpcInteractions()
    {
        const double frame = 1.0 / 60.0;

        var pastGuyRoot = new Node { Name = "Room145PastGuyValidation" };
        AddChild(pastGuyRoot);
        OracleSaveData pastGuySave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var pastGuyManagerFixture = RoomEntityValidationFixture.ForRoot(
            pastGuyRoot, new() { SaveData = pastGuySave });
        RoomEntityManager pastGuyManager = pastGuyManagerFixture.Manager;
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x45));

        NpcCharacter PastGuy1() =>
            pastGuyManager.Entities<NpcCharacter>().Single(npc =>
                npc.Record is { Id: AgesInteractionId.PastGuy, SubId: 0x01 });
        void SetEssences(byte value)
        {
            if (pastGuySave.WriteWramByte(AgesWramAddress.wEssencesObtained, value))
                pastGuySave.CommitInventoryChange();
        }

        NpcCharacter pastGuy = PastGuy1();
        FailIf(
            pastGuyManager.Entities<NpcCharacter>().Count != 1 ||
            pastGuy.Position != new Vector2(0x18, 0x68) ||
            pastGuy.Record.Palette != 3 ||
            pastGuy.Record.DefaultAnimation != 4 ||
            pastGuy.Active || pastGuy.TextId != 0x1701,
            "Room 1:45 did not load hidden past guy $43:$01 at " +
            "$68/$18 with oamFlags $03, animation $04, and TX_1701.");

        SetEssences(0x02);
        // pastGuy.s checks game progress and chooses the script only at state zero.
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x45));
        pastGuy = PastGuy1();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 1 ||
            !pastGuy.Active || pastGuy.TextId != 0x1701,
            "getGameProgress_2 state $01 did not expose room 1:45's " +
            "$43:$01 with TX_1701.");
        SetEssences(0x08);
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x45));
        pastGuy = PastGuy1();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 2 ||
            !pastGuy.Active || pastGuy.TextId != 0x1702,
            "getGameProgress_2 state $02 did not retain room 1:45's " +
            "$43:$01 with TX_1702.");

        pastGuySave.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x45));
        pastGuy = PastGuy1();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 3 ||
            pastGuy.Active || pastGuy.TextId != 0x1703,
            "getGameProgress_2 state $03 did not hide room 1:45's " +
            "$43:$01 while selecting TX_1703.");

        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x68));
        NpcCharacter PastGuy2() =>
            pastGuyManager.Entities<NpcCharacter>().Single(npc =>
                npc.Record is { Id: AgesInteractionId.PastGuy, SubId: 0x02 });
        pastGuy = PastGuy2();
        FailIf(
            !pastGuy.Active || pastGuy.Position != new Vector2(0x28, 0x68) ||
            pastGuy.Record.Palette != 3 || pastGuy.TextId != 0x1703,
            "Past guy $43:$02 did not replace the room 1:45 actor in " +
            "state $03 at $68/$28 with oamFlags $03 and TX_1703.");

        SetEssences(0x40);
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x68));
        pastGuy = PastGuy2();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 4 ||
            !pastGuy.Active || pastGuy.TextId != 0x1704,
            "getGameProgress_2 state $04 did not retain $43:$02 with TX_1704.");
        pastGuySave.SetGlobalFlag(
            AgesGlobalFlag.SawTwinrovaBeforeEndgame);
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x68));
        pastGuy = PastGuy2();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 5 ||
            pastGuy.Active || pastGuy.TextId != 0x1707,
            "getGameProgress_2 state $05 did not hide $43:$02 while " +
            "selecting TX_1707.");
        pastGuySave.SetLinkedGame(linked: true);
        pastGuySave.SetRoomFlag(
            4, 0xfc, OracleSaveData.RoomFlag80);
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x68));
        pastGuy = PastGuy2();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 6 ||
            pastGuy.Active || pastGuy.TextId != 0x1707,
            "getGameProgress_2 state $06 did not keep $43:$02 hidden " +
            "with TX_1707.");
        pastGuySave.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        pastGuyManager.LoadRoom(1, _world.LoadRoom(1, 0x68));
        pastGuy = PastGuy2();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(pastGuySave) != 7 ||
            !pastGuy.Active || pastGuy.TextId != 0x1707,
            "getGameProgress_2 state $07 did not restore $43:$02 with TX_1707.");
        pastGuyManager.Clear();
        RemoveChild(pastGuyRoot);
        pastGuyRoot.QueueFree();

        var bipinRoot = new Node { Name = "Room3fcBipinValidation" };
        var bipinWorldRoot = new Node { Name = "World" };
        var bipinInterface = new Node { Name = "Interface" };
        var bipinView = new RoomView { Name = "RoomView" };
        var bipinDialogue = new DialogueBox { AssetRoot = AgesGameContent.AssetRoot, Name = "Dialogue" };
        bipinRoot.AddChild(bipinWorldRoot);
        bipinRoot.AddChild(bipinInterface);
        bipinRoot.AddChild(bipinView);
        bipinRoot.AddChild(bipinDialogue);
        AddChild(bipinRoot);
        OracleSaveData bipinSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        long bipinTick = 0;
        var bipinRooms = AgesRoomContent.CreateSession(
            3, 0xfc, () => bipinTick, () => bipinTick = 0, bipinSave);
        var bipinTreasures = new TreasureDatabase(AgesGameContent.AssetRoot);
        var bipinInventory = new InventoryState(
            bipinTreasures, bipinSave, () => bipinRooms.CurrentDungeonIndex);
        var bipinSounds = new List<int>();
        using var bipinManagerFixture = RoomEntityValidationFixture.ForRoot(
            bipinWorldRoot, new()
            {
                SaveData = bipinSave,
                Inventory = bipinInventory,
                Treasures = bipinTreasures
            });
        RoomEntityManager bipinManager = bipinManagerFixture.Manager;
        bipinManager.SoundRequested += bipinSounds.Add;
        var bipinInteractions = AgesInteractionValidation.Create(
            bipinRooms, bipinManager, _player, new SignDatabase(AgesGameContent.AssetRoot), new ChestDatabase(AgesGameContent.AssetRoot),
            bipinTreasures, bipinDialogue, bipinWorldRoot, bipinView,
            static position => position, () => bipinTick, bipinInventory,
            bipinInterface, bipinSounds.Add);
        BipinBlossomFamilyStateResolver family =
            bipinManager.FamilyStateResolver;
        bipinManager.LoadRoom(3, bipinRooms.CurrentRoom);
        NpcCharacter bipin = bipinManager.Entities<NpcCharacter>().Single();
        FailIf(
            bipin.Record is not { Id: InteractionId.Bipin, SubId: 0x0a } ||
            bipin.Position != new Vector2(0x50, 0x40) ||
            bipin.Record.DefaultAnimation != 9 ||
            !bipin.Active || bipin.TextId != 0x4311 ||
            bipin.CurrentAnimationOpaquePixels == 0,
            "Room 3:fc did not load past Bipin $28:$0a at $40/$50 " +
            "with animation $09 and the TX_4311 script entry.");
        _player.WarpTo(bipin.Position + Vector2.Down * 12);
        _player.Face(Vector2I.Up);
        void VisitBipin() => bipinManager.AdvanceEntityFrames(frame, _player);
        VisitBipin(); // state zero selects animation and script
        VisitBipin(); // state one registers the A-button target
        var bipinTrace = new ValidationCutsceneTrace();
        bipinInteractions.AgesScripts().TraceSink = bipinTrace;
        FailIf(
            !bipinManager.BlocksLink(bipin.Position) ||
            bipin.ZIndex != ObjectDrawPriority.BehindLinkZIndex ||
            !bipinInteractions.TryInteract(_player),
            "Past Bipin did not register the native A-button target.");
        VisitBipin();
        FailIf(
            DialogueBox.PlainText(bipinDialogue.CurrentMessage) !=
                DialogueBox.PlainText(
                    family.Text(0x4311, bipinSave).Message),
            "Past Bipin did not run objectPreventLinkFromPassing, update " +
            "priority, and open TX_4311 from his A-button script.");

        bipinDialogue.Close();
        VisitBipin();
        GroundTreasurePickup? heldSeed =
            bipinManager.Entities<GroundTreasurePickup>().SingleOrDefault();
        TreasureObjectRecord seed =
            bipinTreasures.GetObject("TREASURE_OBJECT_GASHA_SEED_08");
        AdvanceRewardToHeldForValidation(heldSeed!, bipinManager);
        InitializeGetItemStateForValidation();
        FailIf(
            bipinInventory.GashaSeeds != 1 ||
            !bipinSave.HasRoomFlag(
                3, 0xfc, OracleSaveData.RoomFlagItem) ||
            heldSeed is null || !heldSeed.Held || heldSeed.PixelHash == 0 ||
            !bipinManager.Entities<GroundTreasurePickup>().Contains(heldSeed) ||
            heldSeed.Record is not
            {
                SpawnMode: TreasureSpawnMode.Instant,
                GrabMode: TreasureGrabMode.TwoHands,
                InventoryWrite: GroundTreasureInventoryWrite.TreasureObject,
                RoomFlagTiming: GroundTreasureRoomFlagTiming.OnActivation,
                SoundOrder: GroundTreasureSoundOrder.BehaviourThenGrab,
                DialogueTiming: GroundTreasureDialogueTiming.BeforeGrab,
                CompletionOwner: GroundTreasureCompletionOwner.SharedInteraction
            } ||
            heldSeed.Position != _player.Position + Vector2.Up * 14 ||
            !_player.IsHoldingItemTwoHands ||
            !bipinSounds.SequenceEqual(
                [SoundId.SndGetSeed, SoundId.SndGetItem]) ||
            DialogueBox.PlainText(bipinDialogue.CurrentMessage) !=
                DialogueBox.PlainText(seed.Message),
            "bipinScript3 did not grant TREASURE_GASHA_SEED $08, set " +
            "room flag $20, enter manager ownership, play ordered " +
            "SND_GETSEED/SND_GETITEM, and hold its grab-mode-$02 visual " +
            "for TX_004b.");

        bipinDialogue.Close();
        _player.AdvanceApplicationUpdate();
        for (int visit = 0; visit < 3; visit++) VisitBipin();
        FailIf(
            bipinManager.Entities<GroundTreasurePickup>().Count != 0 ||
            _player.IsHoldingItemTwoHands ||
            bipinDialogue.IsOpen,
            "bipinScript3's wait 1 did not remove the held seed and " +
            "install counter 1 on the first update after TX_004b.");
        // the first three text-free visits spend the giveitem counter,
        // install wait 1, and yield at checktext. The fourth opens TX_4312.
        VisitBipin();
        FailIf(
            DialogueBox.PlainText(bipinDialogue.CurrentMessage) !=
                DialogueBox.PlainText(
                    family.Text(0x4312, bipinSave).Message),
            "bipinScript3 did not open TX_4312 after wait 1 and checktext yielded.");

        bipinDialogue.Close();
        VisitBipin();
        FailIf(!bipinInteractions.DialogueOpen,
            "bipinScript3's relocated scriptjump must retain input ownership for its yield visit.");
        VisitBipin(); // the next source visit executes enableinput and checkabutton
        int soundsAfterGrant = bipinSounds.Count;
        FailIf(!bipinInteractions.TryInteract(_player), "Past Bipin did not register the repeat-talk input.");
        VisitBipin();
        FailIf(
            DialogueBox.PlainText(bipinDialogue.CurrentMessage) !=
                DialogueBox.PlainText(
                    family.Text(0x4313, bipinSave).Message),
            "Past Bipin's room-flag-$20 repeat branch did not open TX_4313.");
        bipinDialogue.Close();
        VisitBipin();
        VisitBipin();
        FailIf(
            bipinInventory.GashaSeeds != 1 ||
            bipinSounds.Count != soundsAfterGrant ||
            bipinInteractions.DialogueOpen,
            "Past Bipin's TX_4313 repeat branch replayed the seed grant " +
            "or failed to return to its A-button loop.");
        CutsceneCommandTraceEntry[] bipinStarts = bipinTrace.Entries
            .Where(entry =>
                entry.Source.Script == "bipinScript3" &&
                entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        FailIf(
            bipinStarts.Count(entry => entry.Source.CommandIndex == 4) != 2 ||
            bipinStarts.Count(entry => entry.Source.CommandIndex == 5) != 1 ||
            bipinStarts.Count(entry => entry.Source.CommandIndex == 6) != 1 ||
            bipinStarts.Count(entry => entry.Source.CommandIndex == 8) != 1 ||
            bipinStarts.Count(entry => entry.Source.CommandIndex == 9) != 1 ||
            bipinStarts.Count(entry => entry.Source.CommandIndex == 11) != 1 ||
            bipinTrace.Entries.Count(entry =>
                entry.Source.Script == "bipinScript3" &&
                entry.Source.CommandIndex == 7 &&
                entry.Phase == CutsceneCommandTracePhase.Updated &&
                entry.Counter == 1) != 1 ||
            bipinTrace.Entries.Count(entry =>
                entry.Source.Script == "bipinScript3" &&
                entry.Source.CommandIndex == 7 &&
                entry.Phase == CutsceneCommandTracePhase.Completed &&
                entry.Counter == 0) != 1,
            "bipinScript3's typed trace lost its one-time/repeat branches, " +
            "giveitem/checktext order, or exact wait-1 counter boundary.");
        bipinInteractions.AgesScripts().TraceSink = null;

        bipinManager.Clear();
        RemoveChild(bipinRoot);
        bipinRoot.QueueFree();
        GD.Print("Validated room 1:45's complete past-guy game-progress " +
            "visibility/dialogue table and room 3:fc's collision, priority, " +
            "animation $09, one-time Gasha Seed grant, exact held-item/text " +
            "boundary, room flag $20, and TX_4311/TX_4312/TX_4313 loop.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom148NpcInteractions()
    {
        const double frame = 1.0 / 60.0;
        var validationRoot = new Node { Name = "Room148NpcValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var managerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = save });
        RoomEntityManager manager = managerFixture.Manager;
        var pickaxe = new PickaxeWorkerDatabase();
        var sounds = new List<int>();
        manager.SoundRequested += sounds.Add;
        OracleRoomData room148 = _world.LoadRoom(1, 0x48);
        manager.LoadRoom(1, room148);
        manager.RuntimeState.SetField("wScrollMode", 1);

        NpcCharacter Worker() => manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.PickaxeWorker, SubId: 0x00 });
        NpcCharacter Villager() => manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.MaleVillager, SubId: 0x06 });
        NpcCharacter Girl() => manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.PastGirl, SubId: 0x00 });
        void SetEssences(byte value)
        {
            if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, value))
                save.CommitInventoryChange();
        }

        NpcCharacter worker = Worker();
        NpcCharacter villager = Villager();
        NpcCharacter girl = Girl();
        FailIf(
            pickaxe.Record.DebrisSpriteName != "spr_common_sprites" ||
            pickaxe.Record.DebrisTileBase != 0x02 ||
            manager.Entities<NpcCharacter>().Count != 3 ||
            worker.Position != new Vector2(0x38, 0x58) ||
            villager.Position != new Vector2(0x88, 0x58) ||
            girl.Position != new Vector2(0x78, 0x38) ||
            worker.TextId != 0 || worker.Visible || villager.TextId != 0x1400 ||
            girl.TextId != 0x1a00 ||
            worker.CurrentScriptAnimationSource != pickaxe.Record.WorkAnimation ||
            worker.CurrentAnimationParameter != 0 ||
            worker.CurrentAnimationOpaquePixels == 0 ||
            !worker.Active || !villager.Active || !girl.Active,
            "Room 1:48 did not load ordered worker $57:$00, villager " +
            "$3a:$06, and girl $38:$00 with their imported positions, " +
            "work animation, and TX_1b00/TX_1400/TX_1a00 dialogue.");

        _player.WarpTo(new Vector2(0x18, 0x70));
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(worker.TextId != 0x1b00 || !worker.Visible || worker.CurrentAnimationCounter != 25,
            "The original $57 state-zero visit must select work animation and install TX_1b00 before ticking it once.");
        for (int update = 0; update < 24; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            sounds.Count != 0 ||
            manager.Entities<PickaxeDirtChip>().Count != 0 ||
            worker.CurrentAnimationFrame != 0 ||
            worker.CurrentAnimationParameter != 0,
            "Pickaxe worker $57:$00 struck before animation $02's initial 26-update frame.");

        manager.AdvanceEntityFrames(frame, _player);
        List<PickaxeDirtChip> debris =
            manager.Entities<PickaxeDirtChip>();
        FailIf(
            sounds.Count != 1 || sounds[0] != SoundId.SndClink ||
            worker.CurrentAnimationFrame != 1 ||
            worker.CurrentAnimationParameter != 1 || debris.Count != 2 ||
            debris[0].Position != new Vector2(0x2a, 0x5c) ||
            debris[1].Position != new Vector2(0x2a, 0x5c) ||
            debris[0].Angle != 0x18 || debris[1].Angle != 0x08 ||
            debris.Any(chip => chip.Palette != 3 || chip.ZFixed != 0 ||
                chip.SpeedZ != -0xc0 || !chip.StateInitialized),
            "Animation $02's first parameter-$01 strike did not play " +
            "SND_CLINK and create two same-update $92:$06 chips at " +
            "$5c/$2a with angles $18/$08 and Z speed -$00c0.");

        AnimationFrameDefinition debrisFrame =
            OracleGraphicsCache.GetAnimationDefinition(
                pickaxe.Record.DebrisAnimation).Frames[0];
        Image debrisSource = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + $"gfx/{pickaxe.Record.DebrisSpriteName}.png");
        using Texture2D debrisTexture = OracleOamCompositor.BuildOamTextureUncachedForValidation(
            debrisSource,
            debrisFrame.EncodedOam,
            pickaxe.Record.DebrisTileBase,
            3);
        Image debrisImage = debrisTexture.GetImage();
        int debrisOpaquePixels = 0;
        for (int y = 0; y < debrisImage.GetHeight(); y++)
        for (int x = 0; x < debrisImage.GetWidth(); x++)
        {
            if (debrisImage.GetPixel(x, y).A > 0.1f)
                debrisOpaquePixels++;
        }
        FailIf(
            debrisOpaquePixels != 52 ||
            debrisImage.GetPixel(12, 8).A > 0.1f ||
            debrisImage.GetPixel(14, 12).A <= 0.1f,
            "INTERAC_FALLING_ROCK $92:$06 did not render fixed bank-1 " +
            "spr_common_sprites tile $02 as the 8x8 dirt chip.");

        manager.AdvanceEntityFrames(frame, _player);
        debris = manager.Entities<PickaxeDirtChip>();
        FailIf(
            debris.Count != 2 ||
            debris[0].PrecisePosition != new Vector2(0x29 + 0.5f, 0x5c) ||
            debris[1].PrecisePosition != new Vector2(0x2a + 0.5f, 0x5c) ||
            debris[0].Position != new Vector2(0x29, 0x5c) ||
            debris[1].Position != new Vector2(0x2a, 0x5c) ||
            debris.Any(chip => chip.ZFixed != -0xc0 || chip.SpeedZ != -0xa8),
            "Pickaxe dirt chips did not begin their SPEED_80 cardinal " +
            "movement and -$00c0/$18 fixed-point Z flight one update after creation.");
        for (int update = 0;
            update < 30 && manager.Entities<PickaxeDirtChip>().Count != 0;
            update++)
        {
            manager.AdvanceEntityFrames(frame, _player);
        }
        FailIf(
            manager.Entities<PickaxeDirtChip>().Count != 0,
            "Pickaxe dirt chips were not deleted on their first Z=0 landing update.");

        manager.LoadRoom(1, room148);
        manager.RuntimeState.SetField("wScrollMode", 1);
        sounds.Clear();
        worker = Worker();
        for (int update = 0; update < 130; update++)
            manager.AdvanceEntityFrames(frame, _player);
        debris = manager.Entities<PickaxeDirtChip>();
        FailIf(
            sounds.Count != 3 || sounds.Any(sound =>
                sound != SoundId.SndClink) ||
            worker.CurrentAnimationParameter != 2 || debris.Count != 2 ||
            debris.Any(chip => chip.Palette != 3 ||
                chip.Position != new Vector2(0x46, 0x5c)),
            "Pickaxe animation $02 did not strike on updates 26/78/130 " +
            "or move its parameter-$02 dirt-chip origin to $5c/$46.");

        manager.LoadRoom(1, room148);
        manager.RuntimeState.SetField("wScrollMode", 1);
        sounds.Clear();
        worker = Worker();
        manager.AdvanceEntityFrames(frame, _player);
        NpcInteractionTarget workerTalk =
            manager.ResolveNpcInteractionTarget(worker);
        _dialogue.Close();
        FailIf(workerTalk.Owner?.TryRunTalkScript(workerTalk, _player, _dialogue) != true,
            "The native pickaxe script must accept the registered A button.");
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            worker.CurrentScriptAnimationSource != pickaxe.Record.TalkAnimation,
            "Talking to worker $57:$00 did not select static animation $03.");
        for (int update = 0; update < 100; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            sounds.Count != 0 ||
            manager.Entities<PickaxeDirtChip>().Count != 0,
            "Worker $57:$00 continued striking while TX_1b00 was active.");
        _dialogue.Close();
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            worker.CurrentScriptAnimationSource != pickaxe.Record.WorkAnimation ||
            worker.CurrentAnimationFrame != 0 ||
            worker.CurrentAnimationParameter != 0,
            "Closing TX_1b00 did not jump back to work animation $02 " +
            "and run its same-update interactionAnimateAsNpc call.");
        for (int update = 0; update < 24; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(sounds.Count != 0, "Worker $57:$00 struck too early after closing TX_1b00.");
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            sounds.Count != 1 || worker.CurrentAnimationParameter != 1,
            "Worker $57:$00 did not restart its 26-update strike cycle at the script boundary.");

        SetEssences(0x02);
        manager.LoadRoom(1, room148);
        manager.RuntimeState.SetField("wScrollMode", 1);
        villager = Villager();
        girl = Girl();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 1 ||
            !villager.Active || villager.TextId != 0x1401 || girl.Active,
            "getGameProgress_2 state $01 did not keep $3a:$06 with TX_1401 and delete $38:$00.");
        SetEssences(0x08);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 2 ||
            !villager.Active || villager.TextId != 0x1402 || girl.Active,
            "getGameProgress_2 state $02 did not keep $3a:$06 with TX_1402 and delete $38:$00.");
        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 3 ||
            villager.Active || !girl.Active || girl.TextId != 0x1a03,
            "getGameProgress_2 state $03 did not replace $3a:$06 with $38:$00/TX_1a03.");
        SetEssences(0x40);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 4 ||
            villager.Active || !girl.Active || girl.TextId != 0x1a04,
            "getGameProgress_2 state $04 did not select $38:$00/TX_1a04 after D7.");
        save.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            villager.Active || !girl.Active || girl.TextId != 0x1a05,
            "GLOBALFLAG_SAW_TWINROVA_BEFORE_ENDGAME did not take precedence as state $05.");
        save.SetLinkedGame(linked: true);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            girl.TextId != 0x1a08,
            "Linked getGameProgress_2 state $05 did not select the TX_1a08 branch.");
        save.SetRoomFlag(4, 0xfb, OracleSaveData.RoomFlag80);
        save.SetRoomFlag(5, 0xfc, OracleSaveData.RoomFlag80);
        save.SetRoomFlag(4, 0xfc, 0x7f);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            girl.TextId != 0x1a08,
            "Unrelated room/group flags or room 4:fc bits $01-$40 changed getGameProgress_2.");
        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 6 ||
            villager.Active || !girl.Active || girl.TextId != 0x1a09,
            "Linked room 4:fc flag $80 did not take precedence as state $06/TX_1a09.");
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 7 ||
            villager.Active || !girl.Active || girl.TextId != 0x1a07,
            "GLOBALFLAG_FINISHEDGAME did not take precedence as state $07/TX_1a07.");
        manager.LoadRoom(1, room148);
        manager.RuntimeState.SetField("wScrollMode", 1);
        FailIf(
            Villager().Active || !Girl().Active || Girl().TextId != 0x1a07,
            "Room 1:48 re-entry did not retain getGameProgress_2 state $07.");

        OracleSaveData state3Save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        if (state3Save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x08))
            state3Save.CommitInventoryChange();
        state3Save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        using var state3ManagerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = state3Save });
        RoomEntityManager state3Manager = state3ManagerFixture.Manager;
        state3Manager.LoadRoom(1, _world.LoadRoom(1, 0x47));
        NpcCharacter state3Villager = state3Manager.Entities<NpcCharacter>().Single(
            npc => npc.Record is { Id: AgesInteractionId.MaleVillager, SubId: 0x07 });
        FailIf(
            !state3Villager.Active || state3Villager.TextId != 0x1403,
            "Villager $3a:$07 did not use unlinked state-$03 TX_1403.");
        state3Save.SetLinkedGame(linked: true);
        FailIf(
            !state3Villager.Active || state3Villager.TextId != 0x1403,
            "Villager $3a:$07 repeated its state-zero linked script choice during the visit.");
        state3Manager.LoadRoom(1, _world.LoadRoom(1, 0x47));
        state3Villager = state3Manager.Entities<NpcCharacter>().Single(
            npc => npc.Record is { Id: AgesInteractionId.MaleVillager, SubId: 0x07 });
        FailIf(
            !state3Villager.Active || state3Villager.TextId != 0x1408,
            "Villager $3a:$07 did not select linked state-$03 TX_1408 on re-entry.");
        state3Manager.Clear();

        manager.LoadRoom(1, room148);
        manager.RuntimeState.SetField("wScrollMode", 1);
        sounds.Clear();
        worker = Worker();
        for (int update = 0; update < 10; update++)
            manager.AdvanceEntityFrames(frame, _player);
        manager.BeginScreenTransition(
            1, _world.LoadRoom(1, 0x47), new Vector2(160, 0));
        manager.RuntimeState.SetField("wScrollMode", 8);
        for (int update = 0; update < 120; update++)
            manager.AdvanceEntityFrames(frame, _player);
        // pickaxeWorker.s sets enabled bit 7 and keeps running the work
        // animation. Its three natural strikes still play sound, but the
        // scroll-mode bit-zero gate must suppress their chip allocations.
        FailIf(
            worker.CurrentAnimationParameter != 2 || sounds.Count != 3 ||
            sounds.Any(sound => sound != SoundId.SndClink) ||
            manager.Entities<PickaxeDirtChip>().Count != 0,
            "The outgoing $57:$00 worker must retain its strike cadence and sound while scrolling, without spawning chips.");

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();
        GD.Print("Validated room 1:48's $57:$00 pickaxe strike/talk cycle, " +
            "$92:$06 dirt-chip spawn order and 8.8 flight, SND_CLINK, " +
            "scroll-mode strike admission, and all eight getGameProgress_2 visibility/" +
            "dialogue states including linked branches and flag precedence.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom149FamilyInteractions()
    {
        const double frame = 1.0 / 60.0;
        var validationRoot = new Node { Name = "Room149FamilyValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var managerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = save });
        RoomEntityManager manager = managerFixture.Manager;
        var database = new Room149FamilyDatabase();
        manager.LoadRoom(1, _world.LoadRoom(1, 0x49));
        FailIf(manager.Entities<Room149Ball>().Count != 0, "Room $1:$49 allocated $95 before its boy ran state zero.");
        manager.AdvanceEntityFrames(frame, _player);

        NpcCharacter? boy = manager.Entities<NpcCharacter>().Find(npc =>
            npc.Record.Id == 0x3c && npc.Record.SubId == 0x0e);
        NpcCharacter? father = manager.Entities<NpcCharacter>().Find(npc =>
            npc.Record.Id == 0x3a && npc.Record.SubId == 0x0c);
        NpcCharacter? observer = manager.Entities<NpcCharacter>().Find(npc =>
            npc.Record.Id == 0x43 && npc.Record.SubId == 0x06);
        Room149Ball? ball = manager.Entities<Room149Ball>().SingleOrDefault();
        FailIf(
            manager.Entities<NpcCharacter>().Count != 3 ||
            boy is null || father is null || observer is null || ball is null ||
            boy.Position != new Vector2(0x78, 0x48) || boy.TextId != 0x251d ||
            boy.TextPosition != 0 || father.Position != new Vector2(0x38, 0x48) ||
            father.TextId != 0x1442 || observer.Position != new Vector2(0x78, 0x28) ||
            observer.TextId != 0x1712 || !ball.Active || !ball.Idle ||
            ball.Position != new Vector2(0x75, 0x4a) ||
            boy.CurrentScriptAnimationSource != database.Visual("boy").Animation ||
            father.CurrentScriptAnimationSource !=
                database.Visual("father-default").Animation ||
            observer.CurrentScriptAnimationSource !=
                database.Visual("observer").Animation,
            "Room 1:49 did not load the pre-D7 father/son catch interaction, " +
            "observer, imported animations, and TX_251d/TX_1442/TX_1712.");

        ulong normalFatherHash = father.CurrentAnimationPixelHash;
        ulong normalObserverHash = observer.CurrentAnimationPixelHash;
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0xbf))
            save.CommitInventoryChange();
        save.SetRoomFlag(4, 0xfc, 0x7f);
        save.SetRoomFlag(4, 0xfb, OracleSaveData.RoomFlag80);
        save.SetRoomFlag(5, 0xfc, OracleSaveData.RoomFlag80);
        FailIf(
            boy.Position != new Vector2(0x78, 0x48) || boy.TextId != 0x251d ||
            father.TextId != 0x1442 || observer.TextId != 0x1712 ||
            !ball.Active || !ball.Idle ||
            father.CurrentAnimationPixelHash != normalFatherHash ||
            observer.CurrentAnimationPixelHash != normalObserverHash,
            "Unrelated wEssencesObtained bits, room 4:fc bits $01-$40, " +
            "room 4:fb bit $80, or group-5 room fc bit $80 changed room " +
            "1:49's pre-D7 family state.");

        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0xff))
            save.CommitInventoryChange();
        FailIf(
            boy.Position != new Vector2(0x48, 0x48) ||
            boy.TextId != 0x251b || boy.TextPosition != 2 ||
            father.TextId != 0 || observer.TextId != 0 || ball.Active ||
            father.CurrentScriptAnimationSource !=
                database.Visual("father-stone").Animation ||
            father.CurrentAnimationPixelHash == normalFatherHash ||
            observer.CurrentAnimationPixelHash == normalObserverHash ||
            !father.CurrentAnimationUsesColor(database.StonePalette[1]) &&
            !father.CurrentAnimationUsesColor(database.StonePalette[2]) &&
            !father.CurrentAnimationUsesColor(database.StonePalette[3]),
            "D7 essence bit 6 did not move the room 1:49 boy to $48/$48, " +
            "select TX_251b with \\pos(2), petrify the father/observer with " +
            "PALH_a2, suppress their dialogue, and remove INTERAC_BALL $95.");

        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        FailIf(
            boy.Position != new Vector2(0x78, 0x48) || boy.TextId != 0x251e ||
            boy.TextPosition != 0 || father.TextId != 0x1443 ||
            observer.TextId != 0x1712 || !ball.Active || !ball.Idle ||
            ball.Position != new Vector2(0x75, 0x4a) ||
            father.CurrentScriptAnimationSource !=
                database.Visual("father-default").Animation ||
            father.CurrentAnimationPixelHash != normalFatherHash ||
            observer.CurrentAnimationPixelHash != normalObserverHash,
            "Room 4:fc flag $80 did not restore room 1:49's family, ball, " +
            "normal palettes, positions, and TX_251e/TX_1443/TX_1712 live.");

        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0xbf))
            save.CommitInventoryChange();
        FailIf(
            boy.TextId != 0x251e || father.TextId != 0x1443 ||
            observer.TextId != 0x1712 || !ball.Active,
            "Room 4:fc flag $80 did not take precedence after D7 essence " +
            "bit 6 was cleared live.");

        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80, value: false);
        FailIf(
            boy.TextId != 0x251d || father.TextId != 0x1442 ||
            observer.TextId != 0x1712 || !ball.Active,
            "Clearing room 4:fc flag $80 with D7 essence bit 6 clear did " +
            "not restore room 1:49's pre-D7 state live.");

        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0xff))
            save.CommitInventoryChange();
        FailIf(
            boy.TextId != 0x251b || father.TextId != 0 || observer.TextId != 0 ||
            ball.Active,
            "D7 essence bit 6 did not reselect room 1:49's stone state " +
            "after the Veran flag was cleared live.");

        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        FailIf(
            boy.TextId != 0x251e || father.TextId != 0x1443 ||
            observer.TextId != 0x1712 || !ball.Active || !ball.Idle ||
            ball.Position != new Vector2(0x75, 0x4a),
            "Reapplying room 4:fc flag $80 did not restore and reset room " +
            "1:49's post-Veran catch interaction live.");

        _player.WarpTo(new Vector2(0x18, 0x70));
        for (int update = 0; update < 30; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            !ball.Idle || ball.Position != new Vector2(0x75, 0x4a) ||
            boy.CurrentAnimationFrame != 0,
            "The room 1:49 boy threw the ball before the initial wait opcode and 30 decrements.");

        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            ball.Idle || ball.SubId != 1 || ball.Position != new Vector2(0x75, 0x4a) ||
            ball.ZFixed != 0 || ball.SpeedZ != -0x1c0 ||
            boy.CurrentAnimationFrame != 1,
            "The boy's cfd3=$02 update did not force his throw frame and launch " +
            "INTERAC_BALL $95 left from $4a/$75 at Z speed -$01c0.");

        for (int update = 0; update < 29; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            !ball.Idle || ball.Position != new Vector2(0x3c, 0x4a) ||
            // ball.s leaves the $01c0 impact speed after the 29-update
            // -$01c0/$20 flight; the next launch overwrites it.
            ball.ZFixed != 0 || ball.SpeedZ != 0x1c0,
            "The boy's ball did not land at the father's original $4a/$3c " +
            "position after the exact SPEED_200/-$01c0/$20 flight.");

        for (int update = 0; update < 31; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(!ball.Idle, "The father threw before his initial wait60, setanimation yield, and wait30.");
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            ball.Idle || ball.SubId != 0 ||
            ball.Position != new Vector2(0x3c, 0x4a) ||
            ball.SpeedZ != -0x1c0 || father.CurrentAnimationFrame != 1,
            "The father's cfd3=$01 update did not force his throw frame and " +
            "launch INTERAC_BALL $95 right on script visit 92.");

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();
        GD.Print("Validated room 1:49's exact D7/Veran flag truth table and precedence, " +
            "six imported texts, PALH_a2 stone palette, exact actor positions, " +
            "30/60/90-update synchronized throw scripts, and INTERAC_BALL $95 " +
            "SPEED_200 8.8 parabolic flights.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom149FamilyScreenTransition()
    {
        foreach (bool batched in new[] { false, true })
        foreach (var state in new[] {
            (Essences: (byte)0x00, Veran: false, Visible: true),
            (Essences: (byte)0x40, Veran: false, Visible: false),
            (Essences: (byte)0x40, Veran: true, Visible: true) })
        {
            ReinitializeGameplayForValidation();
            _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, state.Essences);
            _saveData.SetRoomFlag(4, 0xfc, 0x80, state.Veran);
            void Step(int updates, Action? observe = null) =>
                StepGameplayUpdates(updates, Vector2.Zero, batched: batched, afterUpdate: observe);

            // admit the real scroll directly; boundary-input geometry is not
            // under test. boy.s:@initSubid0e skips ball creation only with D7
            // bit 6 set and Veran's room 4:$fc bit 7 clear. Otherwise $95's
            // state0 sets visible80 and returns without running its flight.
            for (int entry = 0; entry < 2; entry++)
            {
                LoadValidationRoom(1, 0x48);
                _player.WarpTo(new Vector2(0x98, 0x68));
                _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x49);
                Step(1);
                Room149Ball? ball = _entities.Entities<Room149Ball>().SingleOrDefault();
                FailIf((ball is not null) != state.Visible, "The stone branch must skip allocation of INTERAC_BALL $95.");
                NpcCharacter boy = _entities.Entities<NpcCharacter>().Single(npc => npc.Record.Id == 0x3c);
                int boyFrame = boy.CurrentAnimationFrame;
                void CheckFrozen()
                {
                    FailIf(ball is not null && (!ball.Visible || !ball.Active ||
                        !ball.Idle || ball.Stopped || ball.SubId != 0 ||
                        ball.Position != new Vector2(0x75, 0x4a) ||
                        ball.ZFixed != 0 || ball.SpeedZ != 0) ||
                        boy.CurrentAnimationFrame != boyFrame,
                        $"Room 1:49 $95 preload/scroll changed its resolved presentation or advanced catch " +
                        $"(D7=${state.Essences:x2}, Veran={state.Veran}, batched={batched}, entry={entry}).");
                }
                CheckFrozen();
                int total = _transitions.ScrollTotalFrames;
                Step(total - 2, CheckFrozen);
                FailIf(!_transitions.ScrollActive, "Room 1:49 scroll finished before its cleanup update.");
                Step(1, CheckFrozen);
                FailIf(_transitions.ScrollActive || ball is not null && ball.TransitionDrawOffset != Vector2.Zero,
                    "Room 1:49 scroll did not finish and clear the ball's presentation offset.");

                // neither preload nor scrolling may spend the boy's initial
                // wait 30. Launch installs -$01c0; movement starts next update.
                Step(30);
                FailIf(ball is not null && (!ball.Idle || !ball.Visible),
                    "Room 1:49 $95 launched early or popped in after scrolling.");
                Step(1);
                FailIf(_entities.Entities<Room149Ball>().Count != (state.Visible ? 1 : 0) ||
                    ball is not null && (!ball.Visible || ball.Idle || ball.Position != new Vector2(0x75, 0x4a) ||
                    ball.SpeedZ != -0x1c0),
                    "Room 1:49 $95 lost the boy's first throw boundary after scrolling.");
            }

            LoadValidationRoom(1, 0x48);
            _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x49);
            Step(5);
            // session teardown cancels the transition and owns actor cleanup.
            ReinitializeGameplayForValidation();
            LoadValidationRoom(1, 0x48);
            Step(2);
            FailIf(_transitions.ScrollActive || _entities.Entities<Room149Ball>().Count != 0 ||
                _entities.OutgoingEntities<Room149Ball>().Count != 0,
                "Cancelling room 1:49's scroll retained an incoming/outgoing $95 ball.");
        }
        GD.Print("Validated room 1:49 ball preload in pre-D7, stone and post-Veran states, " +
            "scroll freeze/completion, first throw, repeated entry and cancellation in split/batched gameplay.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom157NpcInteractions()
    {
        const double frame = 1.0 / 60.0;
        var validationRoot = new Node { Name = "Room157NpcValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var managerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = save });
        RoomEntityManager manager = managerFixture.Manager;
        manager.LoadRoom(1, _world.LoadRoom(1, 0x57));

        List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 1 ||
            actors[0].Record is not { Id: AgesInteractionId.FemaleVillager, SubId: 0x05 },
            "Room 1:57 did not preserve its sole female villager $3b:$05.");

        NpcCharacter villager = actors[0];
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 0 ||
            !villager.Active || villager.Position != new Vector2(0x48, 0x38) ||
            villager.Record.Palette != 1 || villager.Record.DefaultAnimation != 2 ||
            !villager.Record.CanFace || villager.TextId != 0x1510 ||
            string.IsNullOrEmpty(villager.Message),
            "Room 1:57 state $00 did not create the palette-$01, down-facing " +
            "female villager at $38,$48 with TX_1510.");

        bool CanTalkToVillager()
        {
            _player.WarpTo(villager.Position + Vector2.Down * 12.0f);
            _player.Face(Vector2I.Up);
            return villager.CanTalkTo(_player);
        }
        void SetEssences(byte value)
        {
            if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, value))
                save.CommitInventoryChange();
        }
        void SetLinked(bool value)
        {
            save.SetLinkedGame(value);
        }

        FailIf(!CanTalkToVillager(), "Room 1:57's state-$00 female villager was not talkable.");

        manager.AdvanceEntityFrames(frame, _player); // state $00 selects the script
        ulong downHash = villager.CurrentAnimationPixelHash;
        _player.WarpTo(new Vector2(0x21, 0x38));
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            villager.CurrentAnimationPixelHash == downHash,
            "Room 1:57's female villager did not use npcFaceLinkAndAnimate " +
            "inside the original $28 facing radius.");

        SetEssences(0x02);
        FailIf(villager.TextId != 0x1510, "A loaded $97 conversation must retain TX_1510 until re-entry.");
        manager.LoadRoom(1, _world.LoadRoom(1, 0x57));
        villager = manager.Entities<NpcCharacter>().Single();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 1 ||
            !villager.Active || villager.TextId != 0x1511,
            "Room 1:57 state $01 did not select TX_1511.");

        SetEssences(0x08);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 2 ||
            !villager.Active || villager.TextId != 0x1512,
            "Room 1:57 state $02 did not select TX_1512.");

        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 3 ||
            !villager.Active || villager.TextId != 0x1513,
            "Room 1:57 state $03 did not select TX_1513.");

        SetEssences(0x40);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 4 ||
            villager.Active || villager.TextId != 0x1515,
            "Room 1:57's female villager was not deleted in state $04.");

        save.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            !villager.Active || villager.TextId != 0x1515,
            "Room 1:57 state $05 did not restore the villager with TX_1515.");

        SetLinked(value: true);
        save.SetRoomFlag(4, 0xfc, 0x7f);
        save.SetRoomFlag(5, 0xfc, OracleSaveData.RoomFlag80);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            !villager.Active || villager.TextId != 0x1515,
            "Unrelated room 4:fc bits or group-5 room fc bit $80 " +
            "incorrectly selected room 1:57 state $06.");

        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 6 ||
            !villager.Active || villager.TextId != 0x1518,
            "Linked room 4:fc flag $80 did not select room 1:57 " +
            "state $06/TX_1518.");

        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 7 ||
            villager.Active || villager.TextId != 0x1518,
            "Finished-game state $07 did not take precedence and delete " +
            "room 1:57's female villager.");

        manager.LoadRoom(1, _world.LoadRoom(1, 0x57));
        villager = manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.FemaleVillager, SubId: 0x05 });
        FailIf(
            villager.Active || villager.Position != new Vector2(0x48, 0x38) ||
            villager.Record.Palette != 1 || villager.TextId != 0x1518,
            "Room 1:57 finished-game re-entry did not retain the deleted " +
            "palette-$01 state-$07 actor record.");

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();
        GD.Print("Validated room 1:57's sole female villager, palette-$01 " +
            "override, six-state existence set, all eight getGameProgress_2 " +
            "dialogue entries, facing, exact flag precedence, negative " +
            "room-table cases, live refresh, and re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom158NpcInteractions()
    {
        const double frame = 1.0 / 60.0;
        var validationRoot = new Node { Name = "Room158NpcValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var managerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = save });
        RoomEntityManager manager = managerFixture.Manager;
        manager.LoadRoom(1, _world.LoadRoom(1, 0x58));

        List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 3 ||
            actors[0].Record is not { Id: AgesInteractionId.MiscMan2, SubId: 0x04 } ||
            actors[1].Record is not { Id: AgesInteractionId.ImpaNpc, SubId: 0x02 } ||
            actors[2].Record is not { Id: AgesInteractionId.Nayru, SubId: 0x0d },
            "Room 1:58 did not preserve hobo, Impa, and Nayru object-data order.");

        NpcCharacter hobo = actors[0];
        NpcCharacter impa = actors[1];
        NpcCharacter nayru = actors[2];
        // miscMan2.s and the two women's handlers choose their story branch
        // only in state zero. Re-enter after changing the staged save.
        void ReloadActors()
        {
            manager.LoadRoom(1, _world.LoadRoom(1, 0x58));
            actors = manager.Entities<NpcCharacter>();
            (hobo, impa, nayru) = (actors[0], actors[1], actors[2]);
        }
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 0 ||
            !hobo.Active || hobo.Position != new Vector2(0x48, 0x48) ||
            hobo.TextId != 0x1600 || string.IsNullOrEmpty(hobo.Message) ||
            hobo.Record.CanFace || impa.Active || nayru.Active,
            "Room 1:58 state $00 did not contain only the static hobo " +
            "at $48,$48 with TX_1600.");

        void SetEssences(byte value)
        {
            if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, value))
                save.CommitInventoryChange();
        }
        void SetLinked(bool value)
        {
            save.SetLinkedGame(value);
        }
        void SetTreasure(int treasure, bool value)
        {
            int address = 0xc69a + treasure / 8;
            byte mask = (byte)(1 << (treasure & 7));
            byte current = save.ReadWramByte(address);
            byte next = value ? (byte)(current | mask) : (byte)(current & ~mask);
            if (save.WriteWramByte(address, next))
                save.CommitInventoryChange();
        }
        bool CanTalkTo(NpcCharacter npc)
        {
            _player.WarpTo(npc.Position + Vector2.Down * 12.0f);
            _player.Face(Vector2I.Up);
            return npc.CanTalkTo(_player);
        }

        SetEssences(0x02);
        FailIf(hobo.TextId != 0x1600, "The initialized hobo must retain its state-zero script selection until re-entry.");
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 1 ||
            !hobo.Active || hobo.TextId != 0x1601 || !CanTalkTo(hobo),
            "Room 1:58 state $01 did not select unlinked TX_1601.");
        SetLinked(value: true);
        ReloadActors();
        FailIf(
            hobo.TextId != 0x1608 || !CanTalkTo(hobo),
            "Room 1:58 linked state $01 did not select TX_1608 on entry.");
        SetLinked(value: false);

        SetEssences(0x08);
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 2 ||
            !hobo.Active || hobo.TextId != 0x1602,
            "Room 1:58 state $02 did not select TX_1602.");

        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 3 || hobo.Active,
            "Room 1:58's hobo was not deleted only in saved-Nayru state $03.");

        SetEssences(0x40);
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 4 ||
            !hobo.Active || hobo.Position != new Vector2(0x48, 0x48) ||
            hobo.TextId != 0x1604,
            "Room 1:58 state $04 did not restore the hobo at $48,$48 with TX_1604.");

        save.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame);
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            hobo.TextId != 0x1605,
            "Room 1:58 state $05 did not select TX_1605.");

        SetLinked(value: true);
        save.SetRoomFlag(4, 0xfc, 0x7f);
        save.SetRoomFlag(5, 0xfc, OracleSaveData.RoomFlag80);
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 5 ||
            hobo.Position != new Vector2(0x48, 0x48) || hobo.TextId != 0x1605,
            "Unrelated room 4:fc bits or group-5 room fc bit $80 " +
            "incorrectly selected room 1:58 state $06.");

        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        ReloadActors();
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 6 ||
            !hobo.Active || hobo.Position != new Vector2(0x78, 0x58) ||
            hobo.TextId != 0x1609 || impa.Active || nayru.Active,
            "Linked room 4:fc flag $80 did not move the hobo to $58,$78, " +
            "select TX_1609, and retain the pre-flame actor set.");

        save.SetGlobalFlag(AgesGlobalFlag.FlameOfDespairLit);
        ReloadActors();
        FailIf(
            !nayru.Active || nayru.TextId != 0x1d17 || impa.Active ||
            !nayru.Record.CanFace || !CanTalkTo(nayru),
            "GLOBALFLAG_FLAME_OF_DESPAIR_LIT did not reveal talkable " +
            "Nayru $36:$0d/TX_1d17 while retaining Impa's compound gate.");

        SetTreasure(TreasureId.Harp, value: true);
        SetTreasure(TreasureId.MakuSeed, value: true);
        save.SetGlobalFlag(AgesGlobalFlag.PreBlackTowerCutsceneDone);
        save.SetRoomFlag(1, 0x83, OracleSaveData.RoomFlag80);
        ReloadActors();
        FailIf(
            impa.Active,
            "Group-1 room 83 flag $80 incorrectly satisfied Impa's " +
            "wPresentRoomFlags+$83 predicate.");
        save.SetRoomFlag(0, 0x83, OracleSaveData.RoomFlag80);
        ReloadActors();
        FailIf(
            !impa.Active || impa.TextId != 0x012f || !impa.Record.CanFace ||
            !CanTalkTo(impa),
            "getImpaNpcState $08 did not reveal talkable Impa " +
            "$4f:$02/TX_012f after every exact prerequisite was met.");

        manager.AdvanceEntityFrames(frame, _player); // newly active Impa and Nayru enter state $01
        ulong impaDownHash = impa.CurrentAnimationPixelHash;
        ulong nayruDownHash = nayru.CurrentAnimationPixelHash;
        _player.WarpTo(new Vector2(0x21, 0x48));
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            impa.CurrentAnimationPixelHash == impaDownHash ||
            nayru.CurrentAnimationPixelHash == nayruDownHash,
            "Room 1:58 Impa or Nayru did not use the imported directional " +
            "animation when Link entered the original $28 facing radius.");

        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        manager.LoadRoom(1, _world.LoadRoom(1, 0x58));
        actors = manager.Entities<NpcCharacter>();
        (hobo, impa, nayru) = (actors[0], actors[1], actors[2]);
        FailIf(
            AgesNpcStoryState.GetGameProgress2(save) != 7 ||
            !hobo.Active || hobo.Position != new Vector2(0x48, 0x48) ||
            hobo.TextId != 0x160a || impa.Active || nayru.Active,
            "Finished-game state $07 did not override linked state $06, " +
            "restore the hobo position, select linked TX_160a, and remove " +
            "the Flame of Despair actors.");
        SetLinked(value: false);
        FailIf(hobo.TextId != 0x160a, "An initialized hobo changed its state-zero linked script selection.");

        manager.LoadRoom(1, _world.LoadRoom(1, 0x58));
        hobo = manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.MiscMan2, SubId: 0x04 });
        FailIf(
            !hobo.Active || hobo.Position != new Vector2(0x48, 0x48) ||
            hobo.TextId != 0x1607,
            "Room 1:58 re-entry did not retain unlinked state-$07 hobo state.");

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();
        GD.Print("Validated room 1:58's ordered hobo/Impa/Nayru composition, " +
            "all eight getGameProgress_2 hobo states and linked texts, exact " +
            "state-$06 relocation, Flame of Despair predicates, directional " +
            "facing, flag precedence, negative room-table cases, and re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom175NpcInteractions()
    {
        var validationRoot = new Node { Name = "Room175NpcValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var managerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = save });
        RoomEntityManager manager = managerFixture.Manager;

        void SetTreasure(OracleSaveData target, int treasure, bool value)
        {
            int address = 0xc69a + treasure / 8;
            byte mask = (byte)(1 << (treasure & 7));
            byte current = target.ReadWramByte(address);
            byte next = value ? (byte)(current | mask) : (byte)(current & ~mask);
            if (target.WriteWramByte(address, next))
                target.CommitInventoryChange();
        }

        void SetLinked(OracleSaveData target, bool value)
        {
            target.SetLinkedGame(value);
        }

        manager.LoadRoom(1, _world.LoadRoom(1, 0x75));
        List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 7 ||
            actors[0].Record is not { Id: AgesInteractionId.Ralph, SubId: 0x0a } ||
            actors[1].Record is not { Id: AgesInteractionId.ImpaInCutscene, SubId: 0x04 } ||
            actors[2].Record is not { Id: AgesInteractionId.ImpaInCutscene, SubId: 0x05 } ||
            actors[3].Record is not { Id: AgesInteractionId.Nayru, SubId: 0x0a } ||
            actors[4].Record is not { Id: AgesInteractionId.Zelda, SubId: 0x04 } ||
            actors[5].Record is not { Id: AgesInteractionId.HardhatWorker, SubId: 0x01, Var03: 0x00 } ||
            actors[6].Record is not { Id: AgesInteractionId.HardhatWorker, SubId: 0x01, Var03: 0x01 },
            "Room 1:75 did not preserve its seven pre-Black Tower placements in object order.");

        NpcCharacter ralph = actors[0];
        NpcCharacter impaUnlinked = actors[1];
        NpcCharacter impaLinked = actors[2];
        NpcCharacter nayru = actors[3];
        NpcCharacter zelda = actors[4];
        NpcCharacter earlyWorker = actors[5];
        NpcCharacter lateWorker = actors[6];
        FailIf(
            ralph.Active || impaUnlinked.Active || impaLinked.Active ||
            nayru.Active || zelda.Active || !earlyWorker.Active || lateWorker.Active ||
            earlyWorker.TextId != 0x1007 || lateWorker.TextId != 0x1008 ||
            !earlyWorker.Record.CanFace || !lateWorker.Record.CanFace,
            "Room 1:75's initial hardhat/story actor selection or TX_1007/TX_1008 records were wrong.");

        save.SetRoomFlag(0, 0xba, OracleSaveData.RoomFlag40);
        FailIf(
            earlyWorker.Active || !lateWorker.Active,
            "getBlackTowerProgress $01 did not swap room 1:75 to hardhat var03 $01.");

        save.SetRoomFlag(5, 0x90, OracleSaveData.RoomFlag40);
        save.SetRoomFlag(1, 0x90, OracleSaveData.RoomFlag40);
        FailIf(
            earlyWorker.Active || !lateWorker.Active,
            "Non-present room-table $90 bits incorrectly changed room 1:75's hardhat phase.");

        save.SetRoomFlag(0, 0x90, OracleSaveData.RoomFlag40);
        FailIf(
            earlyWorker.Active || lateWorker.Active,
            "Room 0:90 flag $40 did not take precedence as getBlackTowerProgress $02.");

        save.SetRoomFlag(0, 0x90, OracleSaveData.RoomFlag40, value: false);
        save.SetRoomFlag(0, 0xba, OracleSaveData.RoomFlag40, value: false);
        FailIf(
            !earlyWorker.Active || lateWorker.Active,
            "Clearing both Black Tower progress bits did not restore hardhat var03 $00 live.");

        SetTreasure(save, TreasureId.MakuSeed, value: true);
        FailIf(
            !ralph.Active || !impaUnlinked.Active || impaLinked.Active ||
            nayru.Active || zelda.Active,
            "Unlinked Maku Seed state did not reveal only Ralph and Impa $31:$04 in room 1:75.");
        save.SetGlobalFlag(AgesGlobalFlag.RalphEnteredBlackTower);
        FailIf(
            ralph.Active || !impaUnlinked.Active,
            "GLOBALFLAG_RALPH_ENTERED_BLACK_TOWER did not remove only Ralph before Impa's scene.");
        save.SetGlobalFlag(AgesGlobalFlag.PreBlackTowerCutsceneDone);
        FailIf(impaUnlinked.Active, "GLOBALFLAG_PRE_BLACK_TOWER_CUTSCENE_DONE did not remove unlinked Impa.");

        save.SetGlobalFlag(
            AgesGlobalFlag.PreBlackTowerCutsceneDone, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.RalphEnteredBlackTower, value: false);
        SetLinked(save, value: true);
        FailIf(
            !ralph.Active || impaUnlinked.Active || !impaLinked.Active ||
            !nayru.Active || !zelda.Active ||
            impaLinked.Record.DefaultAnimation != 3 ||
            nayru.Record.DefaultAnimation != 1,
            "Linked room 1:75 did not reveal Ralph/Impa $05/Nayru/Zelda with animations $03/$01.");

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();

        PreBlackTowerEvent roomEvent = _roomEvents.Get<PreBlackTowerEvent>();
        ValidationCutsceneTrace trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        SetTreasure(_saveData, TreasureId.MakuSeed, value: true);
        SetLinked(_saveData, value: false);
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.PreBlackTowerCutsceneDone, value: false);
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.RalphEnteredBlackTower, value: false);
        _player.WarpTo(new Vector2(0x50, 0x10));
        LoadValidationRoom(1, 0x75);
        _player.WarpTo(new Vector2(0x50, 0x10));
        FailIf(
            roomEvent.Stage != PreBlackTowerEventStage.RalphUnlinkedNative ||
            !_player.CutsceneControlled,
            "Unlinked room 1:75 did not begin Ralph's native entrance choreography.");

        for (int frame = 0; frame < 1600 && roomEvent.HasState; frame++)
        {
            StepRoomEventFrames(1);
            if (_dialogue.IsOpen)
                _dialogue.Close();
        }
        int[] unlinkedTexts = trace.Observations
            .Where(entry => entry.Observation == "Dialogue")
            .Select(entry => entry.Value)
            .ToArray();
        int[] expectedUnlinked = [0x2a19, 0x0124, 0x0125, 0x1d12, 0x0126, 0x1d13];
        FailIf(
            roomEvent.HasState || _player.CutsceneControlled ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.RalphEnteredBlackTower) ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.PreBlackTowerCutsceneDone) ||
            !unlinkedTexts.SequenceEqual(expectedUnlinked),
            "Unlinked room 1:75 did not complete its exact Ralph/Impa/Nayru dialogue and flag sequence. " +
            $"Stage={roomEvent.Stage}, controlled={_player.CutsceneControlled}, " +
            $"position={_player.Position}, texts={string.Join(',', unlinkedTexts.Select(value => value.ToString("x4")))}.");

        trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        SetLinked(_saveData, value: true);
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.PreBlackTowerCutsceneDone, value: false);
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.RalphEnteredBlackTower, value: false);
        LoadValidationRoom(1, 0x75);
        _player.WarpTo(new Vector2(0x50, 0x20));
        FailIf(
            roomEvent.Stage != PreBlackTowerEventStage.Linked ||
            !_player.CutsceneControlled || roomEvent.SharedSignal != 0,
            "Linked room 1:75 did not start its four ordered actor lanes at signal $00.");
        for (int frame = 0; frame < 1600 && roomEvent.HasState; frame++)
        {
            StepRoomEventFrames(1);
            if (_dialogue.IsOpen)
                _dialogue.Close();
        }
        int[] linkedTexts = trace.Observations
            .Where(entry => entry.Observation == "Dialogue")
            .Select(entry => entry.Value)
            .ToArray();
        int[] expectedLinked = [0x2a19, 0x0125, 0x1d12, 0x0607];
        FailIf(
            roomEvent.HasState || _player.CutsceneControlled ||
            roomEvent.SharedSignal != 0x08 ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.PreBlackTowerCutsceneDone) ||
            _saveData.HasGlobalFlag(AgesGlobalFlag.RalphEnteredBlackTower) ||
            !linkedTexts.SequenceEqual(expectedLinked),
            "Linked room 1:75 did not complete its ordered $cfd0 actor lanes and dialogue sequence.");
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 1:75's ordered ensemble, exact hardhat getBlackTowerProgress " +
            "predicates/texts, linked/unlinked actor gates, forced movement, shared signals, " +
            "spawned Nayru, gravity, dialogue order, and completion flags.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom176NpcInteractions()
    {
        const int group = 1;
        const int roomId = 0x76;
        BlackTowerDoorwayEventDatabaseRecord record = new BlackTowerDoorwayEventDatabase().Data;
        FailIf(
            record is not
            { InteractionId: AgesInteractionId.Miscellaneous2, SubId: 0x10, Y: 0x42, X: 0x50,
              ClearPositionA: 0x44, ClearPositionB: 0x45,
              ObjectRadiusY: 0x04, ObjectRadiusX: 0x10,
              LinkRadiusY: 0x06, LinkRadiusX: 0x06,
              RoomFlagMask: OracleSaveData.RoomFlagLayoutSwap,
              ClearDestinationGroup: 4, ClearDestinationRoom: 0xe7,
              SetDestinationGroup: 4, SetDestinationRoom: 0xf3,
              WarpTransition: 0x93, DestinationPosition: 0xff,
              WarpTransition2: 0x01, Sound: SoundId.SndEnterCave },
            "Room 1:76 did not import the exact $dc:$10 doorway record.");

        Vector2 firstDoorTile = new(0x48, 0x48);
        Vector2 secondDoorTile = new(0x58, 0x48);
        (bool FlagSet, int FirstTile, int SecondTile, int Destination)[] branches =
        [
            (false, 0xdf, 0xed, 0xe7),
            (true, 0xee, 0xef, 0xf3)
        ];

        foreach ((bool flagSet, int firstTile, int secondTile, int destination) in branches)
        {
            _saveData.SetRoomFlag(
                group, roomId, OracleSaveData.RoomFlagLayoutSwap, flagSet);
            LoadValidationRoom(group, roomId);
            var doorway = _entities.EntityAdapters<ContactWarpRoomEntity>().Single();
            int doorwaySlot = _entities.InteractionSlots.RequireIndex(doorway);
            FailIf(
                _currentRoom.GetOriginalMetatile(firstDoorTile) != firstTile ||
                _currentRoom.GetOriginalMetatile(secondDoorTile) != secondTile ||
                doorway.State != 0,
                $"Room 1:76 flag ${record.RoomFlagMask:x2}={flagSet} did not load its expected entrance layout or $dc:$10 initializer.");
            var doorwayPixelsBefore = new Color[0x20 * 0x10];
            for (int pixelY = 0x40; pixelY < 0x50; pixelY++)
            for (int pixelX = 0x40; pixelX < 0x60; pixelX++)
            {
                doorwayPixelsBefore[(pixelY - 0x40) * 0x20 + pixelX - 0x40] =
                    _currentRoom.GetRenderedPixelForValidation(
                        new Vector2I(pixelX, pixelY));
            }

            _player.WarpTo(new Vector2(record.X, record.Y));
            _sound.ClearPlayRequestAudit();
            var native = new BraceletRom(_currentRoom, _player.Position, ObjectDirection.Up, _inventory.ActiveRing);
            native.LoadSave(_saveData);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveGroup"), group);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveRoom"), roomId);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(group, roomId));
            int nativeAt = 0xd040 + (doorwaySlot << 8);
            FailIf(native[nativeAt + 1] != record.InteractionId || native[nativeAt + 2] != record.SubId,
                "The doorway must be allocated at its actual source stream slot.");
            void Visit(bool text = false, bool compareNativeLink = false)
            {
                native.Word(0xd00c, (int)(_player.PrecisePosition.X * 256));
                native.Word(0xd00a, (int)(_player.PrecisePosition.Y * 256));
                native[0xcba0] = text ? (byte)1 : (byte)0;
                if (compareNativeLink)
                {
                    // The debug room fixture places Link without an admitted
                    // state00 visit. Initialize the same actual OAM/radii on
                    // both sides before running the live normal handler.
                    _player.InitializeNativeLinkCollisionProperties();
                    native.InitializeLinkOamVariables();
                    native.InitializeWalkingAnimation();
                    native[0xcd00] = 1;
                    native.UpdateLinkItems(_entities.FrameCounter + 1, 0);
                }
                native.AdvanceInteractions(_entities.FrameCounter);
                StepGameplayUpdates(1, Vector2.Zero);
                FailIf((native[nativeAt] == 0) != doorway.Finished ||
                    !doorway.Finished && (native[nativeAt + 4] != doorway.State ||
                        !ReferenceEquals(_entities.InteractionSlots.At(doorwaySlot), doorway)),
                    "Black Tower doorway physical slot and contact state must match the original interaction visit.");
            }
            byte firstCollision = native[0xce44], secondCollision = native[0xce45];
            Visit();
            FailIf(
                _currentRoom.GetMetatile(firstDoorTile) != 0x00 ||
                _currentRoom.GetMetatile(secondDoorTile) != 0x00 ||
                native[0xcf44] != 0 || native[0xcf45] != 0 ||
                native[0xce44] != firstCollision || native[0xce45] != secondCollision ||
                _currentRoom.GetTerrainInfo(firstDoorTile).Collision != firstCollision ||
                _currentRoom.GetTerrainInfo(secondDoorTile).Collision != secondCollision ||
                doorway.State != 1 || !ReferenceEquals(_entities.InteractionSlots.At(doorwaySlot), doorway) ||
                _transitions.IsTransitioning,
                "Room 1:76 state 0 must clear layout $44/$45 only, retain their original collision bytes and retain overlapping Link in state 1.");
            // The cleared logical tile continues to block the actual upper
            // wall probes. Run the independent original bank5 probe at the
            // doorway's lower edge, not the clone's collision calculator.
            var probe = new Vector2(record.X, 0x48);
            native.Word(0xd00c, (int)probe.X * 256);
            native.Word(0xd00a, (int)probe.Y * 256);
            native.Probe();
            FailIf(_player.World.GetAdjacentWallsBitset(probe) != native[0xd033],
                $"Room 1:76 flag={flagSet}: layout-only doorway clear must preserve the native adjacent-wall byte.");
            for (int pixelY = 0x40; pixelY < 0x50; pixelY++)
            for (int pixelX = 0x40; pixelX < 0x60; pixelX++)
            {
                Color clearedPixel = _currentRoom.GetRenderedPixelForValidation(
                    new Vector2I(pixelX, pixelY));
                Color pixelBefore = doorwayPixelsBefore[
                    (pixelY - 0x40) * 0x20 + pixelX - 0x40];
                FailIf(
                    clearedPixel != pixelBefore,
                    $"Room 1:76 logical doorway clear redrew pixel ({pixelX:x2},{pixelY:x2}).");
            }

            Visit();
            FailIf(
                doorway.State != 1 ||
                _transitions.IsTransitioning,
                "Room 1:76 state 1 warped before Link left the entrance rectangle.");

            // combined X radius is $10+$06=$16 and collision is strict. At
            // exactly +$16 the interaction arms without triggering.
            _player.WarpTo(new Vector2(
                record.X + record.ObjectRadiusX + record.LinkRadiusX,
                record.Y));
            Visit();
            FailIf(
                doorway.State != 2 ||
                _transitions.IsTransitioning,
                "Room 1:76 did not use the original strict combined collision-radius boundary.");

            _player.WarpTo(new Vector2(
                record.X + record.ObjectRadiusX + record.LinkRadiusX - 1,
                record.Y));
            _dialogue.ShowMessage("Doorway vulnerability gate", record.Y);
            Visit(text: true);
            FailIf(
                doorway.State != 2 ||
                _transitions.IsTransitioning,
                "Room 1:76 ignored checkLinkVulnerable's active-text gate.");
            _dialogue.Close();
            var contact = _player.PrecisePosition;
            Visit(compareNativeLink: true);
            FailIf(
                _activeGroup != group || _currentRoom.Id != roomId ||
                native.ReadNativeByte(_runtimeState.FieldAddress("wWarpDestRoom")) != destination ||
                native.ReadNativeByte(_runtimeState.FieldAddress("wWarpTransition2")) != 1 ||
                !_transitions.NativeRoomLoadPending || !doorway.Finished ||
                _player.PrecisePosition != contact ||
                _sound.PlayRequestsFor(SoundId.SndEnterCave) != 1,
                "The $01 request must retire the doorway but leave Link in the source room until loadingRoom.");
            native.ApplyRequestedWarp();
            FailIf(native.ReadNativeByte(0xc2ee) /* wGameState */ != 1,
                "Native applyWarpTransition2 must select loadingRoom.");
            var pendingSource= TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields;
            foreach (var (field,offset) in new (string,int)[] {
                ("state",4),("substate",5),("angle",9),("speed",0x10),("var33",0x33),
                ("visible_flags",0x1a),("oam_flags",0x1c),("collision_radius_y",0x26),("collision_radius_x",0x27) })
                FailIf(!pendingSource.TryGetValue(field,out var value) || value is null || Convert.ToInt32(value)!=native[0xd000+offset],
                    $"Black Tower's actual direct loadingRoom request must retain source {field}: {value}/{native[0xd000+offset]:x2}.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_activeGroup != 4 || _currentRoom.Id != destination ||
                !_transitions.IsTransitioning || _player.PrecisePosition != new Vector2(0xf8, 0xf8),
                "loadingRoom must publish the original packed $ff position before Link's arrival visit.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_player.Position != new Vector2(0x78, _currentRoom.Height) ||
                _player.FacingVector != Vector2I.Up,
                "The following Link visit must initialize the native middle-bottom entrance.");
            for (int visit = 0; _transitions.IsTransitioning && visit < 90; visit++)
                StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_transitions.IsTransitioning ||
                _player.Position != new Vector2(0x78, _currentRoom.Height - 27) ||
                _player.FacingVector != Vector2I.Up,
                "The destination must finish column reveal before its native 28-update entrance walk.");
        }

        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagLayoutSwap, value: false);
        GD.Print("Validated room 1:76 INTERAC_MISCELLANEOUS_2 $dc:$10 nonvisual layout clears, " +
            "initial-overlap exit latch, strict $04/$10+$06/$06 collision, current-room " +
            "flag $01 destinations 4:e7/4:f3, $93/$ff/$01 entrance, and SND_ENTERCAVE.");
    }

    [Godot.IgnoreMember]
    private void ValidateLynnaShopInteractions()
    {
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--profile-native-construction") >= 0)
        {
            if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--preload-native-script") >= 0)
            {
                var loadTimer = System.Diagnostics.Stopwatch.StartNew();
                var script = ResourceLoader.Load<CSharpScript>("res://src/Features/World/Interactions/Shops/ShopItem.cs");
                loadTimer.Stop();
                GD.Print($"NATIVE_SCRIPT_LOAD ms={loadTimer.Elapsed.TotalMilliseconds:F3} valid={script is not null}");
            }
            for (int pass = 1; pass <= 2; pass++)
            {
                var constructorTimer = System.Diagnostics.Stopwatch.StartNew();
                var dormant = new ShopItem();
                constructorTimer.Stop();
                GD.Print($"NATIVE_CONSTRUCTOR type=ShopItem pass={pass} ms={constructorTimer.Elapsed.TotalMilliseconds:F3}");
                dormant.Free();
            }
        }
        const int group = 2;
        const int roomId = 0x5e;
        var database = new LynnaShopDatabase();

        static void SetTreasure(OracleSaveData save, int treasure, bool value)
        {
            int address = 0xc69a + treasure / 8;
            byte mask = (byte)(1 << (treasure & 7));
            byte previous = save.ReadWramByte(address);
            byte next = value ? (byte)(previous | mask) : (byte)(previous & ~mask);
            if (save.WriteWramByte(address, next))
                save.CommitInventoryChange();
        }

        // exercise each stock predicate independently of accumulated gameplay
        // validation state.
        OracleSaveData predicateSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        SetTreasure(predicateSave, TreasureId.Bombs, value: false);
        SetTreasure(predicateSave, TreasureId.SwitchHookChain, value: false);
        SetTreasure(predicateSave, TreasureId.Flute, value: false);
        predicateSave.SetGlobalFlag(database.GlobalCanBuyFlute, value: false);
        predicateSave.SetLinkedGame(false);
        predicateSave.WriteWramByte(database.BoughtItems1Address, 0);
        predicateSave.WriteWramByte(database.BoughtItems2Address, 0);
        predicateSave.WriteWramByte(AgesWramAddress.wShieldLevel, 0);
        IReadOnlyList<StockRecord> stock =
            database.ResolveStock(predicateSave);
        FailIf(
            stock.Count != 2 || stock[0].Item.SubId != 0x01 ||
            stock[1].Item.SubId != 0x03 ||
            (predicateSave.ReadWramByte(database.BoughtItems2Address) &
                database.BombchuMissingMask) == 0,
            "Room 2:5e base stock did not hide bombs or record missing Bombchus.");

        SetTreasure(predicateSave, TreasureId.Bombs, value: true);
        stock = database.ResolveStock(predicateSave);
        FailIf(
            stock.Count != 3 || stock[2].Item.SubId != 0x04,
            "Owning TREASURE_BOMBS did not reveal $47:$04 in room 2:5e.");

        predicateSave.SetGlobalFlag(database.GlobalCanBuyFlute);
        stock = database.ResolveStock(predicateSave);
        FailIf(
            stock[0].Item.SubId != 0x0d || stock[0].X != 0x84 || stock[0].Item.PriceTile != 0x6f ||
            (predicateSave.ReadWramByte(database.BoughtItems2Address) &
                database.FluteStockMask) == 0,
            "GLOBALFLAG_CAN_BUY_FLUTE did not replace hearts with the X+4 Strange Flute.");
        SetTreasure(predicateSave, TreasureId.Flute, value: true);
        stock = database.ResolveStock(predicateSave);
        FailIf(
            stock[0].Item.SubId != 0x01 ||
            (predicateSave.ReadWramByte(database.BoughtItems2Address) &
                database.FluteStockMask) != 0,
            "Obtaining TREASURE_FLUTE did not restore the recurring heart stock.");

        predicateSave.SetLinkedGame(true);
        stock = database.ResolveStock(predicateSave);
        FailIf(
            stock[1].Item.SubId != 0x13,
            "Linked-game state did not replace the normal shield with Gasha Seed $13.");
        predicateSave.WriteWramByte(
            database.BoughtItems1Address, (byte)database.NormalGashaBoughtMask);
        stock = database.ResolveStock(predicateSave);
        FailIf(stock[1].Item.SubId != 0x03, "Bought normal-shop Gasha bit $20 did not restore shield stock.");

        predicateSave.SetLinkedGame(false);
        predicateSave.WriteWramByte(AgesWramAddress.wShieldLevel, 0x02);
        stock = database.ResolveStock(predicateSave);
        FailIf(stock[1].Item.SubId != 0x11 || stock[1].Item.PriceTile != 0x6c,
            "wShieldLevel bit 1 did not replace L1 with the L2 shield and retain price tile $6c.");
        predicateSave.WriteWramByte(AgesWramAddress.wShieldLevel, 0x03);
        stock = database.ResolveStock(predicateSave);
        FailIf(stock[1].Item.SubId != 0x12, "wShieldLevel bits 1+0 did not follow the L1 -> L2 -> L3 chain.");

        // instantiate the real room and drive the native lift, theft, reject,
        // and successful recurring-heart purchase paths.
        bool linkedBefore = _saveData.IsLinkedGame;
        bool fluteFlagBefore = _saveData.HasGlobalFlag(database.GlobalCanBuyFlute);
        byte bought1Before = _saveData.ReadWramByte(database.BoughtItems1Address);
        byte bought2Before = _saveData.ReadWramByte(database.BoughtItems2Address);
        byte dimitriBefore = _saveData.ReadWramByte(database.DimitriStateAddress);
        byte shieldBefore = _saveData.ReadWramByte(AgesWramAddress.wShieldLevel);
        int bombsFlagAddress = 0xc69a + TreasureId.Bombs / 8;
        byte bombsFlagsBefore = _saveData.ReadWramByte(bombsFlagAddress);

        _saveData.SetLinkedGame(false);
        _saveData.SetGlobalFlag(database.GlobalCanBuyFlute, value: false);
        _saveData.WriteWramByte(database.BoughtItems1Address, 0);
        _saveData.WriteWramByte(database.BoughtItems2Address, 0);
        _saveData.WriteWramByte(database.DimitriStateAddress, 0);
        _saveData.WriteWramByte(AgesWramAddress.wShieldLevel, 0);
        SetTreasure(_saveData, TreasureId.Bombs, value: false);
        LoadValidationRoom(group, roomId);
        StepGameplayUpdates(1, Vector2.Zero);

        LynnaShopEvent shop = _roomEvents.Get<LynnaShopEvent>();
        List<ShopItem> products = _entities.Entities<ShopItem>();
        const System.Reflection.BindingFlags digitFlags =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var digitField = typeof(ShopItem).GetField("_digitTextures", digitFlags)!;
        FailIf(products.Count == 0 || products.Any(item =>
                !ReferenceEquals(digitField.GetValue(products[0]), digitField.GetValue(item))),
            "Room 2:5e stock did not share one room-entry BG price digit set.");
        NpcCharacter shopkeeper = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: InteractionId.Shopkeeper, SubId: 0x00 });
        FailIf(
            products.Count != 2 ||
            products[0].Record.SubId != 0x01 || products[0].Position != new Vector2(0x80, 0x28) ||
            products[0].PricePosition != new Vector2(0x78, 0x18) ||
            products[1].Record.SubId != 0x03 || products[1].Position != new Vector2(0x68, 0x28) ||
            products[1].PricePosition != new Vector2(0x60, 0x18) ||
            products.Any(item => item.CurrentPixelHash == 0 ||
                item.DigitPixelHash == 0 || item.DigitColorCount != 2) ||
            shopkeeper.CurrentScriptAnimationSource != database.Animation(InteractionId.Shopkeeper, 3) ||
            shopkeeper.TextId != 0 || !_entities.PlayerItemUsageDisabled ||
            !_entities.PlayerRingTransformationsDisabled ||
            _entities.PlayerSwordDisabled,
            "Room 2:5e did not instantiate its surviving $47 stock, BG prices, " +
            "$46:$00 shopkeeper, or retail shop input restrictions in source order.");
        StepRoomEventFrames(130);
        FailIf(
            products.Any(item => item.AnimationFrame != 0),
            "INTERAC_SHOP_ITEM advanced its initialized graphics even though states 1/2 " +
            "never call interactionAnimate.");

        FailIf(
            !shop.TryInteractNpc(shopkeeper) ||
            shop.Stage != LynnaShopEventStage.ShopkeeperText ||
            !_dialogue.CurrentMessage.StartsWith("Welcome, sir!", StringComparison.Ordinal),
            "Lynna shopkeeper did not run the empty-handed TX_0e00 welcome script.");
        _dialogue.Close();
        StepRoomEventFrames(1);

        ShopItem hearts = products[0];
        _player.WarpTo(hearts.ShelfPosition + Vector2.Down * 20, recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(
            shop.TryInteractPlayer(_player),
            "$07+$06 shop-item collision accepted the first point beyond its source boundary.");
        _player.WarpTo(hearts.ShelfPosition + Vector2.Down * 19, recordSafe: false);
        FailIf(
            !_playerWorld.TryInteract(_player),
            "AgesPlayerWorld's normal A-button interaction route did not accept shop stock.");
        FailIf(
            shop.Stage != LynnaShopEventStage.Holding ||
            !hearts.Held || !_player.IsCarryingObject ||
            _player.IsHoldingItemTwoHands ||
            hearts.Position != _player.Position + new Vector2(0, -13),
            "Normal A-button input did not lift $47:$01 with wLinkGrabState=$83, " +
            "wLinkGrabState2=$08, and the held-walk pose at the source boundary.");
        _player.Face(Vector2I.Right);
        hearts.UpdateFrame(_player);
        FailIf(
            hearts.Position != _player.Position + new Vector2(0, -14),
            "Held shop stock did not use the source's side-facing walk-phase-2 Z=-$0e.");
        _player.Face(Vector2I.Up);
        hearts.UpdateFrame(_player);

        Vector2 shopkeeperStart = shopkeeper.Position;
        _player.WarpTo(new Vector2(_player.Position.X, database.TheftLinkY + 1),
            recordSafe: false);
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != LynnaShopEventStage.TheftDown ||
            _player.Position.Y != database.TheftLinkY || _player.CutsceneControlled ||
            _runtimeState.ReadField("wDisabledObjects") != 0x81 ||
            _runtimeState.ReadField("wMenuDisabled") != 0 ||
            _player.NativeDispatchId != SpecialObjectId.Link || _player.NativeDispatchState != 1 ||
            _runtimeState.ReadField("wLinkGrabState") != 0x83 ||
            _sound.PlayRequestsFor(SoundId.SndClink) == 0,
            "Crossing shop Y=$69 with held stock did not clamp Link and start theft prevention.");
        StepRoomEventFrames(4 + 12);
        FailIf(
            shop.Stage != LynnaShopEventStage.TheftText ||
            shopkeeper.Position != shopkeeperStart + new Vector2(-24, 8) ||
            !_dialogue.CurrentMessage.StartsWith("Hey! Don't just", StringComparison.Ordinal),
            "Shopkeeper did not complete the SPEED_200 down-8/left-24 theft approach.");
        _dialogue.Close();
        StepRoomEventFrames(1 + 12 + 4);
        FailIf(
            shop.Stage != LynnaShopEventStage.Holding ||
            shopkeeper.Position != shopkeeperStart || _player.CutsceneControlled || !hearts.Held ||
            _runtimeState.ReadField("wDisabledObjects") != 0 || _runtimeState.ReadField("wLinkGrabState") != 0x83,
            "Shopkeeper theft script did not return right-24/up-8 and restore Link's held item.");

        _player.WarpTo(hearts.ShelfPosition + Vector2.Down * 16, recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(
            !_playerWorld.TrySecondaryInteract(_player),
            "AgesPlayerWorld's normal B-button interaction route did not return shop stock.");
        FailIf(
            shop.HasState || hearts.Held ||
            _player.IsCarryingObject || _player.IsHoldingItemTwoHands,
            "Normal B-button input did not return held shop stock at the strict " +
            "Y<$3d/X+-$0d/up-facing boundary.");

        // full health maps to shopkeeperCantBuy/TX_0e05 and returns the item.
        int rupeesBefore = _inventory.Rupees;
        _inventory.AddRupees(20);
        _inventory.RefillHealth();
        FailIf(
            !shop.TryInteractPlayer(_player) || !shop.TryInteractNpc(shopkeeper),
            "Could not lift and present the heart stock.");
        StepRoomEventFrames(4);
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(3);
        FailIf(
            shop.Stage != LynnaShopEventStage.PurchaseRejected ||
            !_dialogue.CurrentMessage.StartsWith("You have it.", StringComparison.Ordinal),
            "Full-health 3-Hearts purchase did not select shopkeeperCantBuy TX_0e05.");
        _dialogue.Close();
        StepRoomEventFrames(2);
        FailIf(
            shop.HasState || hearts.Held || _player.IsCarryingObject,
            "Rejected shop stock did not return to its shelf.");

        _inventory.AddRupees(180);
        _inventory.ApplyDamage(12);
        int damagedHealth = _inventory.HealthQuarters;
        _player.WarpTo(hearts.ShelfPosition + Vector2.Down * 16, recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(
            !shop.TryInteractPlayer(_player) || !shop.TryInteractNpc(shopkeeper),
            "Could not retry the heart purchase.");
        StepRoomEventFrames(4);
        FailIf(
            !_dialogue.CurrentMessage.Contains("10 Rupees", StringComparison.Ordinal) ||
            _dialogue.CurrentMessage.Contains("\\num1", StringComparison.Ordinal),
            "TX_0e02 did not substitute the imported 10-Rupee price.");
        int purchaseRupees = _inventory.Rupees;
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(5);
        FailIf(_inventory.Rupees != purchaseRupees || _inventory.HealthQuarters != damagedHealth,
            "$46:$00 must leave the wallet and health unchanged until $47:$01 runs state 3.");
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != LynnaShopEventStage.ItemText ||
            _inventory.Rupees != purchaseRupees - 10 ||
            _inventory.HealthQuarters != Math.Min(
                _inventory.MaxHealthQuarters, damagedHealth + 12) ||
            !_dialogue.CurrentMessage.StartsWith("You got three", StringComparison.Ordinal),
            "Successful $47:$01 purchase did not deduct 10, heal 12 quarters, and show TX_004c.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            shop.HasState || !hearts.Removed || hearts.Visible ||
            _player.IsCarryingObject || _player.IsHoldingItemTwoHands,
            "Purchased shop stock did not delete after its item textbox closed.");

        object initialDigits = digitField.GetValue(products[0])!;
        LoadValidationRoom(0, 0x68);
        LoadValidationRoom(group, roomId);
        StepGameplayUpdates(1, Vector2.Zero);
        List<ShopItem> returnedProducts = _entities.Entities<ShopItem>();
        FailIf(returnedProducts.Count == 0 || returnedProducts.Any(item =>
                ReferenceEquals(initialDigits, digitField.GetValue(item)) ||
                !ReferenceEquals(digitField.GetValue(returnedProducts[0]), digitField.GetValue(item))),
            "Shop re-entry reused an old palette snapshot or rebuilt BG prices separately for each item.");

        _inventory.AddRupees(rupeesBefore - _inventory.Rupees);
        _saveData.SetLinkedGame(linkedBefore);
        _saveData.SetGlobalFlag(database.GlobalCanBuyFlute, fluteFlagBefore);
        _saveData.WriteWramByte(database.BoughtItems1Address, bought1Before);
        _saveData.WriteWramByte(database.BoughtItems2Address, bought2Before);
        _saveData.WriteWramByte(database.DimitriStateAddress, dimitriBefore);
        _saveData.WriteWramByte(AgesWramAddress.wShieldLevel, shieldBefore);
        _saveData.WriteWramByte(bombsFlagAddress, bombsFlagsBefore);
        _saveData.CommitInventoryChange();

        GD.Print("Validated room 2:5e exact stock predicates/replacements, Dimitri $20->$60 " +
            "entry helper, source OAM/TREE_GFXH_03 BG prices, static stock graphics, " +
            "$5c-$5f/$88-$8b held-walk pose, A/B lift/return, full-item denial, " +
            "10-Rupee heart purchase, and SPEED_200 theft-prevention route.");
        CheckRetailShopItemGetBoundary();
    }

    [Godot.IgnoreMember]
    private void ValidateVasuShopInteractions()
    {
        const int group = 2;
        const int roomId = 0xee;
        VasuShopEvent shop = _roomEvents.Get<VasuShopEvent>();
        VasuShopDatabase database = shop.Database;
        bool TalkToVasu(NpcCharacter npc)
        {
            if (!shop.TryInteractNpc(npc)) return false;
            FailIf(_dialogue.IsOpen || shop.Stage != EventStage.Inactive,
                "Vasu must queue A without executing its script before the physical interaction.");
            StepRoomEventFrames(1);
            return true;
        }

        _saveData.SetGlobalFlag(database.GlobalObtainedRingBox, value: false);
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        _saveData.SetLinkedGame(false);
        if (_saveData.WriteWramByte(database.ObtainedRingBoxAddress, 0))
            _saveData.CommitInventoryChange();
        LoadValidationRoom(group, roomId);

        List<NpcCharacter> actors = _entities.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 5 ||
            actors[0].Record is not { Id: InteractionId.Vasu, SubId: 0x00, Y: 0x28, X: 0x50 } ||
            actors[1].Record is not { Id: InteractionId.Vasu, SubId: 0x01, Y: 0x38, X: 0x38 } ||
            actors[2].Record is not { Id: InteractionId.Vasu, SubId: 0x06, Y: 0x38, X: 0x68 } ||
            actors[3].Record is not { Id: InteractionId.RingHelpBook, SubId: 0x00, Y: 0x48, X: 0x28,
                Palette: 1 } ||
            actors[4].Record is not { Id: InteractionId.RingHelpBook, SubId: 0x01, Y: 0x48, X: 0x78,
                Palette: 2 } ||
            actors.Any(actor => actor.TextId != 0 || actor.TextPosition != 2 ||
                actor.CurrentAnimationOpaquePixels == 0),
            "Room 2:ee did not instantiate Vasu, both snakes, and both palette-distinct " +
            "ring-help books in original object order.");

        NpcCharacter vasu = actors[0];
        NpcCharacter blue = actors[1];
        NpcCharacter red = actors[2];
        NpcCharacter basicsBook = actors[3];
        NpcCharacter secretsBook = actors[4];
        FailIf(
            vasu.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 0) ||
            blue.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 1) ||
            red.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 6) ||
            basicsBook.CurrentScriptAnimationSource != database.Animation(InteractionId.RingHelpBook, 0) ||
            secretsBook.CurrentScriptAnimationSource != database.Animation(InteractionId.RingHelpBook, 0) ||
            database.Text(0x3000).Contains("\\jump", StringComparison.Ordinal) ||
            database.Text(0x300b).Contains("\\jump", StringComparison.Ordinal) ||
            !database.Text(0x300b).Contains("Do you want\nto hear more?", StringComparison.Ordinal),
            "Room 2:ee animations or assembler-time TX_30XX call/jump expansion diverged.");

        // Vasu is behind the counter. The generic sprite-grown talk box ends
        // too early here; the retail A-sensitive path probes ten pixels ahead
        // and tests his strict $12/$06 collision radii.
        _player.WarpTo(new Vector2(vasu.Position.X, vasu.Position.Y + 27), recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(!TryInteract(_player) || _dialogue.IsOpen,
            "Vasu's A-button must be queued before his interaction visit.");
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.VasuFirstExplanation,
            "Vasu could not be talked to across his counter at the final valid $12 boundary.");
        shop.Cancel();
        _dialogue.Close();
        _player.WarpTo(new Vector2(vasu.Position.X, vasu.Position.Y + 28), recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(
            _entities.FindTalkTarget(_player) is not null,
            "Vasu's strict $12 A-sensitive boundary accepted the first outside point.");

        // the snake's state-1 NC branch resets its idle animation every update
        // outside the strict $18 Manhattan radius, then permits it to emerge
        // and animate when Link enters that radius.
        _player.WarpTo(new Vector2(0x78, 0x70), recordSafe: false);
        StepRoomEventFrames(20);
        FailIf(
            blue.CurrentAnimationFrame != 0,
            "Blue Snake was not pinned to its hidden first frame outside distance $18.");
        _player.WarpTo(blue.Position + new Vector2(0, 0x10), recordSafe: false);
        StepRoomEventFrames(18);
        FailIf(blue.CurrentAnimationFrame == 0, "Blue Snake did not emerge and animate inside distance $18.");

        // both books retain their source loops and choices. Subid $00 can
        // revisit either topic; subid $01 is a single read/don't-read prompt.
        FailIf(
            !shop.TryInteractNpc(basicsBook) ||
            shop.Stage != EventStage.BookBasicsInitial ||
            !_dialogue.CurrentMessage.Contains("Ring Link\nBasics", StringComparison.Ordinal),
            "The blue-snake help book did not open TX_3020.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.BookBasicsFortune ||
            !_dialogue.CurrentMessage.Contains("Ring Fortunes", StringComparison.Ordinal),
            "The Ring Link Basics book did not select its Fortune topic.");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(1);
        FailIf(shop.HasState, "The Ring Link Basics book did not reset on Don't.");

        FailIf(!shop.TryInteractNpc(secretsBook), "The ring-secret help book was not button-sensitive.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.BookSecretsText ||
            !_dialogue.CurrentMessage.Contains("Red\nSnake", StringComparison.Ordinal),
            "The ring-secret help book did not show TX_301a after Read.");
        _dialogue.Close();
        StepRoomEventFrames(1);

        // red Snake's nonlinked tutorial waits exactly 30 updates between the
        // outer and inner choices, expands the TX_3016 jump, and uses its talk
        // and parameter-terminated retreat animations.
        FailIf(
            !shop.TryInteractNpc(red) ||
            shop.Stage != EventStage.RedInitial ||
            red.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 7),
            "Red Snake did not select the prelinked TX_3009/talk-animation path.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        StepRoomEventFrames(database.RedSnakeWait - 1);
        FailIf(_dialogue.IsOpen || shop.Counter != 1, "Red Snake's wait completed before update 30.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen || shop.Stage != EventStage.RedTopic,
            "Red Snake did not open TX_300a on update 30.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.CurrentMessage.Contains("Do you want\nto hear more?", StringComparison.Ordinal),
            "Red Snake did not jump from TX_300b to TX_3016.");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.SnakeRetreat ||
            red.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 8),
            "Red Snake did not begin animation $08 cleanup.");
        StepRoomEventFrames(16);
        FailIf(
            shop.HasState || red.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 6),
            "Red Snake did not return to idle when animation $08 set animParameter.");

        // without a Ring Box, FINISHEDGAME alone must not select the linked
        // snake table. The blue fortune then performs the original 16-bit
        // $0200 counter before reporting the absent cable.
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        FailIf(
            !shop.TryInteractNpc(blue) ||
            shop.Stage != EventStage.BlueInitial,
            "FINISHEDGAME incorrectly selected Blue Snake's linked script without a Ring Box.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        StepRoomEventFrames(database.BlueSnakeCableTimeout - 1);
        FailIf(
            _dialogue.IsOpen || shop.Counter != 1,
            "Blue Snake reported a missing cable before 512 serial-wait updates.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen ||
            !_dialogue.CurrentMessage.Contains("Is your cable\nconnected?", StringComparison.Ordinal),
            "Blue Snake did not show TX_300f on the 512th no-cable update.");
        _dialogue.Close();
        StepRoomEventFrames(1 + 16);
        FailIf(
            shop.HasState || blue.CurrentScriptAnimationSource != database.Animation(InteractionId.Vasu, 1),
            "Blue Snake did not complete animation $03 cleanup.");
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);

        // exercise the ordinary first-time Vasu reward chain through both
        // mandatory ring menus, including the free appraisal and box move.
        foreach (var actor in _entities.EntityAdapters<VasuShopNpcRoomEntity>())
            _ = _entities.ObjectGraphics.ResidentTileBase(
                InteractionGraphicsHeaders.For(actor.Npc.AssetRoot).Get(actor.Npc.Record.Id, actor.Npc.Record.SubId));
        int unappraisedBefore = _inventory.UnappraisedRingCount;
        _saveData.SetRoomFlag(database.Group, database.Room, OracleSaveData.RoomFlagItem, value: false);
        _sound.ClearPlayRequestAudit();
        FailIf(
            !TalkToVasu(vasu) ||
            shop.Stage != EventStage.VasuFirstExplanation ||
            !_dialogue.CurrentMessage.Contains("Understood?", StringComparison.Ordinal),
            "Vasu did not open expanded TX_3000/TX_303a.");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.VasuFirstExplanation ||
            !_dialogue.CurrentMessage.StartsWith("Rings made from", StringComparison.Ordinal),
            "Vasu's No answer did not repeat TX_303a.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        _dialogue.Close();
        StepRoomEventFrames(1);
        GroundTreasurePickup vasuRingBox =
            _entities.Entities<GroundTreasurePickup>()
                .Single(treasure => !treasure.Finished);
        FailIf(vasuRingBox.State != PickupState.Spawning || _dialogue.IsOpen || _inventory.RingBoxLevel != 0,
            "Vasu must allocate and initialize the native reward before granting its contents.");
        StepRoomEventFrames(2);
        InitializeGetItemStateForValidation();
        FailIf(
            shop.Stage != EventStage.VasuRingBoxReward ||
            _saveData.HasRoomFlag(database.Group, database.Room, OracleSaveData.RoomFlagItem) ||
            _inventory.RingBoxLevel != 1 || !_player.IsHoldingItemTwoHands ||
            vasuRingBox.Record is not
            {
                GrabMode: TreasureGrabMode.TwoHands,
                InventoryWrite: GroundTreasureInventoryWrite.TreasureObject,
                RoomFlagTiming: GroundTreasureRoomFlagTiming.Never,
                SoundOrder: GroundTreasureSoundOrder.BehaviourThenGrab,
                DialogueTiming: GroundTreasureDialogueTiming.BeforeGrab,
                CompletionOwner: GroundTreasureCompletionOwner.SharedInteraction,
                TextboxPosition: 2
            } ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 2,
            "vasu_giveRingBox did not use the native child-owned " +
            "L-1 Ring Box grant with two-hand audio.");
        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        StepRoomEventFrames(2);
        _dialogue.Close();
        StepRoomEventFrames(1);
        GroundTreasurePickup vasuRing =
            _entities.Entities<GroundTreasurePickup>()
                .Single(treasure => !treasure.Finished);
        FailIf(vasuRing.State != PickupState.Spawning || _dialogue.IsOpen || _inventory.UnappraisedRingCount != unappraisedBefore,
            "Vasu must allocate the friendship-ring interaction before granting it.");
        var ringFields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][_entities.InteractionSlot(vasuRing)].fields;
        FailIf(!ringFields.TryGetValue("var34", out var ringParameter) || Convert.ToInt32(ringParameter) != 0x40,
            "Vasu's explicit Friendship Ring child must consume the native encoded parameter $40.");
        StepRoomEventFrames(2);
        InitializeGetItemStateForValidation();
        FailIf(
            shop.Stage != EventStage.VasuFriendshipReward ||
            !_saveData.HasRoomFlag(database.Group, database.Room, OracleSaveData.RoomFlagItem) ||
            _inventory.UnappraisedRingCount != unappraisedBefore + 1 ||
            _inventory.UnappraisedRingAt(unappraisedBefore) != 0x40 ||
            !_player.IsHoldingItemOneHand ||
            vasuRing.Record is not
            {
                GrabMode: TreasureGrabMode.OneHand,
                InventoryWrite: GroundTreasureInventoryWrite.UnappraisedRing,
                InventoryParameter: 0,
                RoomFlagTiming: GroundTreasureRoomFlagTiming.OnActivation,
                DialogueTiming: GroundTreasureDialogueTiming.BeforeGrab,
                CompletionOwner: GroundTreasureCompletionOwner.SharedInteraction
            } ||
            _sound.PlayRequestsFor(SoundId.SndGetSeed) != 1,
            "vasu_giveFriendshipRing did not perform its concrete ring-$00 " +
            "inventory write through one-hand TREASURE_RING.");
        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        StepRoomEventFrames(2);
        FailIf(
            shop.Stage != EventStage.VasuAppraisalHandoff ||
            !_dialogue.CurrentMessage.Contains("Let's appraise", StringComparison.Ordinal),
            "Vasu did not reach the forced appraisal prompt TX_3033.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.VasuFirstAppraisalMenu ||
            !_ringMenu.IsActive,
            "Vasu did not open the mandatory first appraisal menu.");
        _ringMenu.Update(22.0 / 60.0);
        FailIf(
            !_ringMenuScreen.Visible ||
            _ringMenuScreen.Mode != RingMenuMode.Appraisal ||
            _ringMenuScreen.BackgroundHashForValidation == 0 ||
            !_inventory.TryBeginRingAppraisal(unappraisedBefore, 0, out int friendship) ||
            friendship != database.RingFriendship,
            "The mandatory appraisal menu did not render or begin the free Friendship Ring appraisal.");
        RingAppraisalResult firstResult =
            _inventory.CompleteRingAppraisal(
                unappraisedBefore, database.DuplicateRefund);
        FailIf(
            firstResult.Duplicate ||
            !_inventory.HasAppraisedRing(database.RingFriendship) ||
            _inventory.RingsAppraised != 1,
            "The free Friendship Ring appraisal did not update c616/c6ce.");
        _ringMenu.CloseImmediatelyForValidation();
        StepRoomEventFrames(database.MenuCloseWait);
        FailIf(
            shop.Stage != EventStage.VasuFirstListIntroduction ||
            !_dialogue.CurrentMessage.Contains("Now, the List!", StringComparison.OrdinalIgnoreCase),
            $"Vasu did not resume at TX_3013 ten updates after appraisal close " +
            $"(stage {shop.Stage}, counter {shop.Counter}, text '{_dialogue.CurrentMessage}').");
        _dialogue.Close();
        StepRoomEventFrames(1);
        _ringMenu.Update(22.0 / 60.0);
        FailIf(
            shop.Stage != EventStage.VasuFirstListMenu ||
            _ringMenuScreen.Mode != RingMenuMode.List ||
            _ringMenuScreen.BackgroundHashForValidation == 0 ||
            !_inventory.SetRingBoxSlotFromList(0, database.RingFriendship),
            "Vasu's mandatory ring list did not render or accept the Friendship Ring into slot 0.");
        _ringMenu.CloseImmediatelyForValidation();
        StepRoomEventFrames(database.MenuCloseWait);
        FailIf(
            shop.Stage != EventStage.VasuFirstFinalText ||
            !_dialogue.CurrentMessage.Contains("do nothing", StringComparison.OrdinalIgnoreCase),
            "Vasu did not resume at TX_3008 ten updates after ring-list close.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            shop.HasState ||
            !_saveData.HasGlobalFlag(database.GlobalObtainedRingBox) ||
            (_saveData.ReadWramByte(database.ObtainedRingBoxAddress) &
                database.LinkedFirstMask) == 0 ||
            _inventory.RingAt(0) != database.RingFriendship,
            "The completed mandatory ring menus did not commit Vasu's flag, bit, and box contents.");

        // re-entry recreates Vasu. A linked save with bit 0 clear uses the
        // short TX_303e branch, skips the Friendship Ring, then commits both
        // redundant completion indicators after its Ring Box check.
        _saveData.SetGlobalFlag(database.GlobalObtainedRingBox, value: false);
        _saveData.WriteWramByte(database.ObtainedRingBoxAddress, 0);
        _saveData.SetLinkedGame(true);
        LoadValidationRoom(group, roomId);
        vasu = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: InteractionId.Vasu, SubId: 0x00 });
        FailIf(
            !TalkToVasu(vasu) ||
            shop.Stage != EventStage.VasuLinkedGreeting ||
            !_dialogue.CurrentMessage.StartsWith("Good to see you", StringComparison.Ordinal),
            "Linked wObtainedRingBox bit-$01-clear state did not select TX_303e.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            shop.HasState ||
            !_saveData.HasGlobalFlag(database.GlobalObtainedRingBox) ||
            (_saveData.ReadWramByte(database.ObtainedRingBoxAddress) &
                database.LinkedFirstMask) == 0 ||
            _inventory.UnappraisedRingCount != unappraisedBefore,
            "Vasu's linked first-time branch did not commit its flag/bit without another ring.");

        // ring Box plus linked/completed state selects the linked snake table;
        // removing both linked predicates returns to the tutorial table.
        blue = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: InteractionId.Vasu, SubId: 0x01 });
        FailIf(
            !shop.TryInteractNpc(blue) ||
            shop.Stage != EventStage.BlueLinkedMenu,
            "Ring Box + linked save did not select Blue Snake's TX_3024 table.");
        shop.Cancel();
        _dialogue.Close();
        _saveData.SetLinkedGame(false);
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        FailIf(
            !shop.TryInteractNpc(blue) ||
            shop.Stage != EventStage.BlueInitial,
            "Clearing both linked predicates did not restore Blue Snake's prelinked script.");
        shop.Cancel();
        _dialogue.Close();

        // with Vasu initialized and no unappraised rings, Appraise reaches
        // TX_3014; earned special-ring flags are claimed in source priority and grant
        // the concrete ring index before returning to the NPC loop.
        FailIf(!TalkToVasu(vasu), "Initialized Vasu was no longer talkable.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        FailIf(
            shop.Stage != EventStage.VasuFinalText ||
            !_dialogue.CurrentMessage.Contains("have been\nappraised", StringComparison.OrdinalIgnoreCase),
            "Vasu's empty unappraised-ring list did not select TX_3014.");
        _dialogue.Close();
        StepRoomEventFrames(1);

        _saveData.SetGlobalFlag(database.GlobalEarnedSlayer);
        _saveData.SetGlobalFlag(database.GlobalGotSlayer, value: false);
        int ringsBeforeSpecial = _inventory.UnappraisedRingCount;
        FailIf(
            !TalkToVasu(vasu) ||
            shop.Stage != EventStage.VasuSpecialText ||
            !_saveData.HasGlobalFlag(database.GlobalGotSlayer),
            "Vasu did not claim the first earned unreceived special ring before TX_3036.");
        _dialogue.Close();
        StepRoomEventFrames(3);
        InitializeGetItemStateForValidation();
        FailIf(
            _inventory.UnappraisedRingCount != ringsBeforeSpecial + 1 ||
            _inventory.UnappraisedRingAt(ringsBeforeSpecial) !=
                (database.RingSlayer | 0x40),
            "Vasu did not pass SLAYERS_RING $34 through giveRingToLink.");
        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        StepRoomEventFrames(2);
        FailIf(shop.HasState, "Vasu's special-ring reward did not return to idle.");

        GD.Print("Validated room 2:ee's five ordered actors, exact book palettes/visuals, " +
            "snake $18 proximity/talk/retreat animations, 30-update red tutorial loop, " +
            "512-update blue no-cable result, Vasu first/linked introductions, Ring Box/" +
            "Friendship/special-ring rewards, forced appraisal/list UI, and Ring Box + " +
            "finished/linked predicates; only Game Link remains a deferred boundary.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom186NpcInteractions()
    {
        const int group = 1;
        const int roomId = 0x86;
        var groundDatabase = new GroundTreasureDatabase(AgesGameContent.AssetRoot);
        IReadOnlyList<GroundTreasureDatabaseRecord> groundRecords =
            groundDatabase.GetRoomRecords(group, roomId);
        FailIf(
            groundRecords.Count != 1 ||
            groundRecords[0] is not
            { Order: 1, Y: 0x28, X: 0x78,
              TreasureObject: "TREASURE_OBJECT_HEART_PIECE_00",
              Sprite: "spr_quest_items_5", TileBase: 0x10,
              Palette: 0x02, CompletionTextId: 0x0049 } ||
            string.IsNullOrWhiteSpace(groundRecords[0].CompletionMessage),
            "Room 1:86 did not import ordered $dc:$07 Heart Piece data.");

        var completionInventory = new InventoryState(_treasures);
        TreasureObjectRecord heartPieceObject =
            _treasures.GetObject("TREASURE_OBJECT_HEART_PIECE_00");
        for (int piece = 0; piece < 4; piece++)
            completionInventory.GiveTreasure(heartPieceObject);
        int maxHealthBeforeCompletion = completionInventory.MaxHealthQuarters;
        completionInventory.CompleteHeartPieceSet(
            _treasures.GetObject("TREASURE_OBJECT_HEART_CONTAINER_00"));
        FailIf(
            completionInventory.HeartPieces != 0 ||
            completionInventory.MaxHealthQuarters != maxHealthBeforeCompletion + 4 ||
            completionInventory.HealthQuarters !=
                completionInventory.MaxHealthQuarters,
            "The fourth Heart Piece did not clear its counter and grant/refill a four-quarter Heart Container.");

        var heartDialogue = new DialogueBox { AssetRoot = AgesGameContent.AssetRoot, Name = "HeartPieceTextboxValidation" };
        AddChild(heartDialogue);
        var heartDialogueInventory = new InventoryState(_treasures);
        for (int piece = 0; piece < 4; piece++)
            heartDialogueInventory.GiveTreasure(heartPieceObject);
        var heartDialogueSounds = new List<int>();
        int heartFilledEvents = 0;
        int heartAcceptedEvents = 0;
        heartDialogue.SetSoundPlayer(heartDialogueSounds.Add);
        heartDialogue.SetHeartPieceCountProvider(
            () => heartDialogueInventory.HeartPieces);
        heartDialogue.HeartPieceSetFilled += () =>
        {
            heartFilledEvents++;
            heartDialogueInventory.ResetCompletedHeartPieceSet();
        };
        heartDialogue.HeartPieceSetAccepted += () =>
        {
            heartAcceptedEvents++;
            heartDialogueInventory.GiveCompletedHeartContainer(
                _treasures.GetObject("TREASURE_OBJECT_HEART_CONTAINER_00"));
            heartDialogueSounds.Add(SoundId.SndFilledHeartContainer);
            heartDialogue.ShowMessage(groundRecords[0].CompletionMessage, 0x48);
        };
        heartDialogue.ShowMessage("Heart!\\heartpiece\nAfter", 0x48);
        heartDialogue.RevealCurrentPageForValidation();
        using Image threeQuarterHeart = heartDialogue.HeartPieceTexture.GetImage();
        FailIf(
            !heartDialogue.HeartPieceDisplayActive ||
            heartDialogue.HeartPieceDisplayCount != 3 ||
            heartDialogue.HeartPieceDisplayTimer != 30 || threeQuarterHeart.IsEmpty(),
            "The inline Heart Piece control did not begin with its previous three-quarter graphic.");
        heartDialogue.AdvanceHeartPieceClockForValidation(29.0 / 60.0);
        FailIf(
            heartDialogue.HeartPieceDisplayTimer != 1 ||
            heartDialogueInventory.HeartPieces != 4 || heartFilledEvents != 0,
            "The inline Heart Piece control completed before its 30th update.");
        heartDialogue.AdvanceHeartPieceClockForValidation(1.0 / 60.0);
        using Image fullHeart = heartDialogue.HeartPieceTexture.GetImage();
        FailIf(
            heartDialogue.HeartPieceDisplayTimer != 0 ||
            heartDialogue.HeartPieceDisplayCount != 4 ||
            fullHeart.IsEmpty() || fullHeart.GetData().AsSpan().SequenceEqual(threeQuarterHeart.GetData()) ||
            heartDialogueInventory.HeartPieces != 0 || heartFilledEvents != 1 ||
            heartDialogueSounds.Count(sound => sound == SoundId.SndText2) != 1,
            "The inline Heart Piece control did not fill/reset/sound on update 30.");
        heartDialogue.AdvanceOrClose();
        FailIf(heartAcceptedEvents != 0, "The inline heart must not skip the following text.");
        heartDialogue.RevealCurrentPageForValidation();
        heartDialogue.AdvanceOrClose();
        FailIf(
            heartAcceptedEvents != 1 ||
            heartDialogueInventory.MaxHealthQuarters != maxHealthBeforeCompletion + 4 ||
            heartDialogueInventory.HealthQuarters !=
                heartDialogueInventory.MaxHealthQuarters ||
            heartDialogue.CurrentMessage !=
                DialogueBox.PlainText(groundRecords[0].CompletionMessage) ||
            heartDialogueSounds.Count(sound =>
                sound == SoundId.SndFilledHeartContainer) != 1,
            "Accepting the full inline Heart did not grant/refill and hand off to TX_0049.");
        heartDialogue.Close();
        RemoveChild(heartDialogue);
        heartDialogue.QueueFree();

        var validationRoot = new Node { Name = "Room186PredicateValidation" };
        AddChild(validationRoot);
        OracleSaveData isolatedSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var isolatedManagerFixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { SaveData = isolatedSave });
        RoomEntityManager isolatedManager = isolatedManagerFixture.Manager;
        OracleRoomData isolatedHeartRoom = _world.LoadRoom(group, roomId);
        isolatedManager.LoadRoom(0, _world.LoadRoom(0, 0x00));
        Vector2 isolatedHeartIncomingOffset =
            Vector2.Left * isolatedHeartRoom.Width;
        isolatedManager.BeginScreenTransition(
            group, isolatedHeartRoom, isolatedHeartIncomingOffset);
        isolatedManager.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        NpcCharacter isolatedGuard = isolatedManager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 });
        GroundTreasurePickup isolatedHeart =
            isolatedManager.Entities<GroundTreasurePickup>().Single();
        FailIf(
            !isolatedGuard.Active || isolatedGuard.TextId != 0x1003 ||
            isolatedGuard.Position != new Vector2(0x48, 0x38) ||
            isolatedHeart.Position != new Vector2(0x78, 0x28) ||
            isolatedHeart.PixelHash == 0 ||
            isolatedHeart.State != PickupState.Spawning ||
            !isolatedHeart.Visible ||
            !isolatedHeart.TransitionDrawOffset.IsEqualApprox(
                isolatedHeartIncomingOffset),
            "Room 1:86 did not preload its static Heart Piece at the incoming scroll offset.");
        isolatedManager.AdvanceEntityFrames(1.0, _player);
        FailIf(
            isolatedHeart.State != PickupState.Spawning ||
            !isolatedHeart.Visible ||
            !isolatedHeart.TransitionDrawOffset.IsEqualApprox(
                isolatedHeartIncomingOffset),
            "The destination Heart Piece advanced while scrolling was active.");
        isolatedManager.FinishScreenTransition();

        isolatedSave.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlag80);
        FailIf(
            isolatedGuard.TextId != 0x1004 ||
            isolatedGuard.Position != new Vector2(0x48, 0x38),
            "Room flag $80 must select TX_1004 live without replaying hardhatWorker.s state-zero positioning.");
        isolatedSave.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagItem);
        isolatedManager.LoadRoom(group, _world.LoadRoom(group, roomId));
        FailIf(isolatedManager.Entities<NpcCharacter>().Single(npc =>
                npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 }).Position != new Vector2(0x58, 0x38),
            "Re-entry must select the guard's state-zero room-flag $80 position.");
        var collectedProducer = isolatedManager.EntityAdapters<StaticTreasureProducerRoomEntity>().Single();
        int collectedSlot = isolatedManager.InteractionSlots.RequireIndex(collectedProducer);
        isolatedManager.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        FailIf(isolatedManager.Entities<GroundTreasurePickup>().Count != 0 ||
            !collectedProducer.Finished || ReferenceEquals(isolatedManager.InteractionSlots.At(collectedSlot), collectedProducer),
            "Room flag $20 must delete the allocated $dc:$07 producer without a child on its first visit.");
        isolatedSave.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x08);
        isolatedSave.CommitInventoryChange();
        NpcCharacter essenceGuard = isolatedManager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 });
        FailIf(
            essenceGuard.Active || essenceGuard.Visible,
            "Essence bit $08 did not delete hardhat worker $58:$02.");
        isolatedManager.Clear();
        isolatedManager.Dispose();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();

        // exercise the reusable ground-treasure interaction before setting
        // the story bits. State 0/1 make it collectible on the second update.
        _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x00);
        _saveData.CommitInventoryChange();
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagItem, value: false);
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlag80, value: false);
        LoadValidationRoom(group, roomId);
        FailIf(_entities.Entities<GroundTreasurePickup>().Any(),
            "Heart Piece must wait for the placed $dc:$07 producer's first slot visit.");
        int heartPiecesBefore = _inventory.HeartPieces;
        _sound.ClearPlayRequestAudit();
        _player.WarpTo(new Vector2(0x78, 0x28));
        _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        GroundTreasurePickup heart = _entities.Entities<GroundTreasurePickup>().Single();
        FailIf(
            heart.State != PickupState.Spawning,
            "Ground Heart Piece did not retain its state-0 initialization update.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _interactions.GroundTreasures.Active != heart ||
            heart.State != PickupState.Collected ||
            _inventory.HeartPieces != (heartPiecesBefore + 1) % 4 ||
            !_saveData.HasRoomFlag(
                group, roomId, OracleSaveData.RoomFlagItem) ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 1 ||
            !_dialogue.IsOpen ||
            _dialogue.CurrentMessage.Contains("\\heartpiece", StringComparison.Ordinal),
            "Ground Heart Piece contact did not give the treasure, set $20, play SND_GETITEM, and open TX_0017.");
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !heart.Held || _player.IsHoldingItemTwoHands ||
            heart.Position != _player.Position + new Vector2(0, -14) ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 2,
            "Ground Heart Piece did not enter its held-item update with the second SND_GETITEM.");
        InitializeGetItemStateForValidation();
        FailIf(!_player.IsHoldingItemTwoHands, "State04 initialization must select the Heart Piece pose.");
        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _player.IsHoldingItemTwoHands ||
            _entities.Entities<GroundTreasurePickup>().Count != 0,
            "Closing TX_0017 did not clear Link's two-hand pose and delete the ground treasure.");
        LoadValidationRoom(group, roomId);
        _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        FailIf(
            _entities.Entities<GroundTreasurePickup>().Count != 0,
            "Collected room 1:86 Heart Piece respawned despite room flag $20.");

        // run the guard's first lane, imported tower scene, same-room return,
        // and aftermath lane as one continuous flow.
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlag80, value: false);
        LoadValidationRoom(group, roomId);
        BlackTowerEntranceEvent roomEvent = _roomEvents.Get<BlackTowerEntranceEvent>();
        ValidationCutsceneTrace trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        NpcCharacter guard = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 });
        _player.WarpTo(new Vector2(0x54, 0x38));
        _player.Face(Vector2I.Left);
        _sound.ClearPlayRequestAudit();
        FailIf(
            !_interactions.TryInteract(_player) ||
            roomEvent.Stage != BlackTowerEntranceEventStage.FirstScript,
            "A-button contact did not start hardhatWorkerSubid02Script's first lane.");

        bool sawExplanation = false;
        int explanationStart = -1;
        int explanationTextHold = 0;
        FrontendRom? explanationEffects = null;
        bool sawExplanationText = false;
        bool sawAftermath = false;
        bool sawReturnWhiteout = false;
        for (int frame = 0; frame < 1200 &&
            (roomEvent.HasState || _transitions.IsTransitioning); frame++)
        {
            _transitions.Update(1.0 / 60.0);
            if (!_transitions.TimeWarpActive)
                _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            _roomEvents.Update(1.0 / 60.0);
            _interactions.Update(1.0 / 60.0, _player);
            _sound.Tick();

            if (roomEvent.Screen is { } screen)
            {
                if (!sawExplanation)
                {
                    explanationStart = frame;
                    var seed = _random.CaptureState();
                    explanationEffects = new FrontendRom();
                    explanationEffects[0xff94] = seed.Rng1;
                    explanationEffects[0xff95] = seed.Rng2;
                    var nativeClear = new FrontendRom();
                    const int bank1 = 0xd000, clearScreenAndBank1 = 0x35a3;
                    for (int address = bank1; address <= OracleRuntimeState.WramEnd; address++)
                        nativeClear[address] = 0x5a;
                    nativeClear.Call(clearScreenAndBank1, 0);
                    FailIf(Enumerable.Range(bank1, OracleRuntimeState.WramEnd - bank1 + 1)
                        .Any(address => nativeClear[address] != _runtimeState.ReadWramByte(address)),
                        "The Black Tower explanation must execute the ROM's bank-one clear at screen entry.");
                }
                else
                {
                    explanationEffects![0xcc00] = _runtimeState.FrameCounter;
                    explanationEffects.Call(0x6ef7, 3); // native func_6ef7 lightning state
                    var current = _random.CaptureState();
                    FailIf(current.Rng1 != explanationEffects[0xff94] || current.Rng2 != explanationEffects[0xff95],
                        "Black Tower cutscene must preserve native global-frame RNG draws even while text is active.");
                }
                sawExplanation = true;
                FailIf(_player.NativeObjectSlotAllocated || _player.PrecisePosition != Vector2.Zero ||
                    _entities.InteractionSlots.OccupiedSlots().Any() ||
                    _entities.PartSlots.OccupiedSlots().Any() || _entities.EnemySlots.OccupiedSlots().Any(),
                    "The native fullscreen explanation must have no live room objects or Link.");
                using Image background = screen.Background.GetImage();
                FailIf(
                    OracleGraphicsCache.PixelHash(background) !=
                        0x353a5833802cb82dUL ||
                    _hud.Visible ||
                    _sound.ActiveMusic != SoundId.MusDisaster ||
                    _warpFade.Position != Vector2.Zero ||
                    _warpFade.Size != new Vector2(
                        OracleRoomData.ViewportWidth, OracleRoomData.ScreenHeight) ||
                    screen.Size != new Vector2(
                        OracleRoomData.ViewportWidth, OracleRoomData.ScreenHeight) ||
                    _warpFade.ZIndex <= _hud.ZIndex,
                    "Black Tower stage-0 screen, full-screen fade priority, hidden HUD, or MUS_DISASTER presentation was missing.");
            }
            if (roomEvent.Stage ==
                    BlackTowerEntranceEventStage.ExplanationDialogue &&
                _dialogue.IsOpen)
            {
                if (!sawExplanationText)
                {
                    var nativeText = new DialogueRom(_saveData);
                    nativeText.Open(0x1005, _saveData.TextSpeed, 0, flags: 1);
                    nativeText.AdvanceText(0, 0);
                    FailIf(_dialogue.NativeTextboxPosition != nativeText[_runtimeState.FieldAddress("wTextboxPosition")] ||
                        _dialogue.SourceTextId != 0x1005 || _dialogue.TextboxFlagsForValidation != 1 ||
                        frame - explanationStart != 92,
                        "Black Tower TX_1005 must preserve native top positioning, flags and palette-gated intro countdown.");
                }
                sawExplanationText =
                    _dialogue.CurrentMessage == DialogueBox.PlainText(
                        roomEvent.Database.Record.ExplanationText);
            }
            if (roomEvent.Stage == BlackTowerEntranceEventStage.Returning &&
                _transitions.PhaseName == "LoadFadedRoom")
            {
                sawReturnWhiteout = true;
                FailIf(_player.NativeObjectSlotAllocated || _entities.InteractionSlots.OccupiedSlots().Any() ||
                    _hud.Visible,
                    "The native terminal palette visit must keep the fullscreen layout until rebuilding the destination room.");
            }
            if (roomEvent.Stage == BlackTowerEntranceEventStage.Aftermath)
            {
                FailIf(
                    !sawAftermath &&
                    (_sound.ActiveMusic != SoundId.MusBlackTowerEntrance || !_hud.Visible),
                    "Room 1:86 did not restore the HUD and MUS_BLACK_TOWER_ENTRANCE on its same-room return.");
                sawAftermath = true;
            }
            if (_dialogue.IsOpen &&
                (roomEvent.Stage != BlackTowerEntranceEventStage.ExplanationDialogue || explanationTextHold++ >= 64))
                _dialogue.Close();
        }

        guard = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 });
        int[] scriptTexts = trace.Observations
            .Where(entry => entry.Observation == "Dialogue")
            .Select(entry => entry.Value)
            .ToArray();
        FailIf(
            roomEvent.HasState || _transitions.IsTransitioning ||
            !sawExplanation || !sawExplanationText || !sawAftermath || !sawReturnWhiteout ||
            !_saveData.HasRoomFlag(group, roomId, OracleSaveData.RoomFlag40) ||
            !_saveData.HasRoomFlag(group, roomId, OracleSaveData.RoomFlag80) ||
            guard.Position != new Vector2(0x58, 0x38) ||
            guard.TextId != 0x1004 || _player.CutsceneControlled || !_player.NativeObjectSlotAllocated ||
            _warpFade.Position !=
                new Vector2(0, OracleRoomData.GameplayScreenTop) ||
            _warpFade.Size != new Vector2(
                OracleRoomData.ViewportWidth, OracleRoomData.ViewportHeight) ||
            _warpFade.ZIndex != 15 ||
            !scriptTexts.SequenceEqual(new[] { 0x1003, 0x1006 }) ||
            _sound.PlayRequestsFor(SoundId.SndCtrlMediumFadeOut) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusBlackTowerEntrance) != 1 ||
            _sound.ActiveMusic != SoundId.MusBlackTowerEntrance,
            "Room 1:86 did not complete its $40 explanation/$0c return/$80 aftermath sequence exactly.");

        _player.WarpTo(new Vector2(0x58, 0x44));
        _player.Face(Vector2I.Up);
        FailIf(
            !_interactions.TryInteract(_player) ||
            _dialogue.CurrentMessage != DialogueBox.PlainText(guard.Message),
            "Completed hardhat worker did not enter the ordinary TX_1004 A-button loop.");
        _dialogue.Close();
        _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x08);
        _saveData.CommitInventoryChange();
        LoadValidationRoom(group, roomId);
        guard = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 });
        FailIf(
            guard.Active || guard.Visible || roomEvent.HasState,
            "Essence bit $08 did not suppress the guard and its entry event after completion.");
        _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x00);
        _saveData.CommitInventoryChange();
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 1:86's $58:$02 guard, essence $08 and room $40/$80 " +
            "predicates, typed first/aftermath lanes, full-screen fade above the HUD, stage-0 " +
            "Black Tower screen and same-room $0c return with restored room-fade bounds, plus " +
            "reusable $dc:$07 Heart Piece collection and room flag $20.");
    }

    [Godot.IgnoreMember]
    private void ValidateLowerBlackTowerInteractions()
    {
        const double frame = 1.0 / 60.0;
        var data = new BlackTowerWorkerDatabase();
        var dungeonEntries = new DungeonEntranceInteractionDatabase(AgesGameContent.AssetRoot);
        var strike = new PickaxeWorkerDatabase();
        FailIf(
            !Enumerable.Range(0, 8)
                .Select(data.PickaxeAnimation)
                .SequenceEqual(new[] { 0, 1, 0, 1, 0, 1, 1, 1 }) ||
            !Enumerable.Range(0, 8)
                .Select(data.PickaxeText)
                .SequenceEqual(new[]
                {
                    0x1b01, 0x1b02, 0x1b03, 0x1b04,
                    0x1b05, 0x1b01, 0x1b02, 0x1b03
                }) ||
            !Enumerable.Range(0, 5)
                .Select(data.HardhatText)
                .SequenceEqual(new[]
                {
                    0x100a, 0x100b, 0x100c, 0x100c, 0x100d
                }) ||
            !Enumerable.Range(0, 4)
                .Select(data.SoldierText)
                .SequenceEqual(new[]
                {
                    0x590d, 0x590e, 0x590f, 0x590d
                }),
            "Black Tower generated animation/text selectors lost their " +
            "scriptHelper.s source order.");

        (int Room, (int Id, int SubId, int Var03, int Y, int X)[] Actors,
            int InitialRandomCalls)[] rooms =
        {
            (0xe0, new[] { (0x3a, 0x02, 0, 0x98, 0x38) }, 256),
            (0xe1, new[]
            {
                (0x58, 0x00, 0, 0x98, 0x48),
                (0x40, 0x0c, 0, 0x68, 0x58),
                (0x57, 0x03, 0, 0x38, 0x48),
                (0x57, 0x03, 1, 0x58, 0x88)
            }, 256),
            (0xe2, new[]
            {
                (0x40, 0x0c, 0, 0x98, 0xd8),
                (0x58, 0x00, 1, 0x58, 0x88),
                (0x58, 0x03, 3, 0x68, 0x28),
                (0x57, 0x03, 2, 0x48, 0x78),
                (0x57, 0x03, 3, 0x58, 0x98)
            }, 256),
            (0xe7, new[]
            {
                (0x40, 0x0c, 0, 0x78, 0xa8),
                (0x58, 0x03, 0, 0x58, 0x28),
                (0x58, 0x03, 1, 0x48, 0x38),
                (0x57, 0x03, 4, 0x38, 0x28),
                (0x57, 0x03, 5, 0x88, 0xc8)
            }, 256),
            (0xe8, new[]
            {
                (0x58, 0x03, 2, 0x48, 0x28),
                (0x57, 0x03, 6, 0x68, 0x78),
                (0x57, 0x03, 7, 0x58, 0x98)
            }, 256)
        };

        foreach (var expectedRoom in rooms)
        {
            var root = new Node { Name = $"BlackTower{expectedRoom.Room:x2}Validation" };
            AddChild(root);
            OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
            using var managerFixture = RoomEntityValidationFixture.ForRoot(
                root, new() { SaveData = save });
            RoomEntityManager manager = managerFixture.Manager;
            manager.LoadRoom(4, _world.LoadRoom(4, expectedRoom.Room));
            List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
            FailIf(
                actors.Count != expectedRoom.Actors.Length ||
                manager.RandomCalls != expectedRoom.InitialRandomCalls,
                $"Room 4:{expectedRoom.Room:x2} did not preserve its actor count or " +
                "initialization-only RNG consumption.");
            for (int index = 0; index < actors.Count; index++)
            {
                var expected = expectedRoom.Actors[index];
                NpcCharacter actor = actors[index];
                FailIf(
                    actor.Record.Id != expected.Id ||
                    actor.Record.SubId != expected.SubId ||
                    actor.Record.Var03 != expected.Var03 ||
                    actor.Position != new Vector2(expected.X, expected.Y) ||
                    actor.CurrentAnimationOpaquePixels == 0,
                    $"Room 4:{expectedRoom.Room:x2} actor {index} did not match " +
                    "the ordered mainData.s stream and imported visual.");
            }
            manager.Clear();
            RemoveChild(root);
            root.QueueFree();
        }

        // $40:$0c enters soldierSubid0c directly. The deletion predicates in
        // soldierSubid00/01 must never leak onto these placed construction guards.
        var predicateRoot = new Node { Name = "BlackTowerSoldierPredicateValidation" };
        AddChild(predicateRoot);
        OracleSaveData predicateSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var predicateManagerFixture = RoomEntityValidationFixture.ForRoot(
            predicateRoot, new() { SaveData = predicateSave });
        RoomEntityManager predicateManager = predicateManagerFixture.Manager;
        predicateManager.LoadRoom(4, _world.LoadRoom(4, 0xe1));
        predicateManager.RuntimeState.SetField("wScrollMode", 1);
        NpcCharacter soldier = predicateManager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.Soldier, SubId: 0x0c });
        // A diagonal approach reaches both collision axes on the same visit.
        // The native NPC helper resolves the tie horizontally after Link moves,
        // retaining both fractional bytes rather than vetoing the displacement.
        var contactStart = soldier.Position + new Vector2(2808 / 256f, 3080 / 256f);
        var contactRom = new LinkCollisionRom(bankedStack: true);
        contactRom[0xd000] = 3;
        contactRom[0xd240] = 1;
        contactRom.Word(0xd00c, (int)(contactStart.X * 256));
        contactRom.Word(0xd00a, (int)(contactStart.Y * 256));
        contactRom[0xd026] = contactRom[0xd027] = contactRom[0xd266] = contactRom[0xd267] = 6;
        contactRom[0xd24b] = (byte)soldier.Position.Y;
        contactRom[0xd24d] = (byte)soldier.Position.X;
        contactRom.Call(LinkCollisionRom.Move, speed: 0x28, angle: 4);
        var contactMoved = new Vector2(contactRom.Word(0xd00c), contactRom.Word(0xd00a)) / 256;
        FailIf(!predicateManager.BlocksLink(contactMoved) || predicateManager.BlocksLink(contactMoved, beforeInteractions: true),
            "Tower NPCs must admit native Link movement and separate him during their own visits.");
        contactRom[0xffae] = 0x40; contactRom[0xffaf] = 0xd2;
        contactRom.Call(0x2680, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
        _player.WarpTo(contactMoved);
        var soldierSlot = predicateManager.EntityAdapters<BlackTowerSoldierRoomEntity>().Single();
        soldierSlot.UpdateFrame(new RoomEntityFrame(_player, 0, false), []);
        FailIf(_player.PrecisePosition != new Vector2(contactRom.Word(0xd00c), contactRom.Word(0xd00a)) / 256,
            "Tower soldier's native post-movement clamp lost Link's subpixels.");
        _player.WarpTo(new Vector2(0x18, 0x18));
        predicateSave.SetGlobalFlag(AgesGlobalFlag.Flag0b);
        predicateSave.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        FailIf(
            !soldier.Active || !soldier.Visible,
            "GLOBALFLAG_0b/FINISHEDGAME incorrectly hid soldier $40:$0c.");

        var referenceRandom = new OracleRandom();
        referenceRandom.BeginRoomParse();
        int expectedSoldierText =
            data.SoldierText(referenceRandom.Next().Value & 3);
        NpcInteractionTarget soldierTalk =
            predicateManager.ResolveNpcInteractionTarget(soldier);
        soldierTalk.Begin();
        FailIf(
            soldier.TextId != expectedSoldierText ||
            predicateManager.RandomCalls != 257,
            "Soldier $40:$0c did not consume one global RNG value and choose its per-talk text.");
        soldierTalk.End();
        NpcCharacter pickaxe = predicateManager.Entities<NpcCharacter>().First(npc =>
            npc.Record is { Id: AgesInteractionId.PickaxeWorker, SubId: 0x03 });
        int expectedPickaxeText =
            data.PickaxeText(referenceRandom.Next().Value & 7);
        NpcInteractionTarget pickaxeTalk =
            predicateManager.ResolveNpcInteractionTarget(pickaxe);
        predicateManager.AdvanceEntityFrames(frame, _player);
        _dialogue.Close();
        FailIf(pickaxeTalk.Owner?.TryRunTalkScript(pickaxeTalk, _player, _dialogue) != true,
            "The native $57:$03 script must accept the registered A button.");
        predicateManager.AdvanceEntityFrames(frame, _player);
        FailIf(
            pickaxe.TextId != expectedPickaxeText ||
            predicateManager.RandomCalls != 258,
            "Pickaxe worker $57:$03 did not consume one global RNG value and choose its per-talk text.");
        _dialogue.Close();
        predicateManager.AdvanceEntityFrames(frame, _player);

        var sounds = new List<int>();
        predicateManager.SoundRequested += sounds.Add;
        _player.WarpTo(new Vector2(0x18, 0x18));
        for (int update = 0; update < 26 && sounds.Count < 2; update++)
            predicateManager.AdvanceEntityFrames(frame, _player);
        List<PickaxeDirtChip> chips =
            predicateManager.Entities<PickaxeDirtChip>();
        FailIf(
            sounds.Count != 2 || sounds.Any(sound => sound != strike.Record.Sound) ||
            chips.Count != 4 ||
            chips.Count(chip => chip.Palette == 3 &&
                chip.Position == new Vector2(0x3a, 0x3c)) != 2 ||
            chips.Count(chip => chip.Palette == 3 &&
                chip.Position == new Vector2(0x96, 0x5c)) != 2,
            "Black Tower pickaxe animations $00/$01 did not strike left/right with exact dirt-chip origins.");
        predicateManager.Clear();
        RemoveChild(predicateRoot);
        predicateRoot.QueueFree();

        // patrol initialization, all five source patterns, counters and motion
        // are compared in the full native loop by ValidateBlackTowerPatrolPublicationRom.

        // blocker lifecycle, shared masks and reachable reversal are compared
        // against the full native loop in ValidateBlackTowerBlockerPublicationRom.

        // dungeon-stuff $12:$00 exists only for the $ff screen-entry warp. It
        // shows TX_020f once and records the live position as the checkpoint.
        var entranceRoot = new Node { Name = "BlackTowerEntranceValidation" };
        AddChild(entranceRoot);
        OracleSaveData entranceSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        long entranceTick = 0;
        var entranceRooms = AgesRoomContent.CreateSession(
            4, 0xe7, () => entranceTick, () => entranceTick = 0, entranceSave);
        using var entranceManagerFixture = RoomEntityValidationFixture.ForRoot(
            entranceRoot, new() { SaveData = entranceSave });
        RoomEntityManager entranceManager = entranceManagerFixture.Manager;
        // keep the real placed population/slot counts while supplying the
        // entity-owned script lanes now required by its patrolling workers.
        _ = new AgesNpcInteractionScripts(entranceRooms, entranceManager,
            _dialogue, _treasures,
            new InventoryState(_treasures, entranceSave), static () => false,
            static () => { });
        var respawn = new DeathRespawnPointController(entranceRooms, _player);
        int entranceText = 0;
        string entranceMessage = string.Empty;
        entranceManager.DungeonEntranceTriggered += (textId, message) =>
        {
            entranceText = textId;
            entranceMessage = message;
            respawn.RecordCurrentPoint();
        };
        _player.WarpTo(new Vector2(0x78, 0x88));
        entranceManager.RuntimeState.SetField("wScrollMode", 2);
        entranceManager.LoadRoom(
            4, entranceRooms.CurrentRoom,
            EnemyPlacementContext.FromWarpDestination(0xff));
        FailIf(
            entranceManager.Entities<Node2D>().Count != 6,
            "Room 4:e7's screen warp did not insert dungeon-stuff second in its object stream.");
        entranceManager.AdvanceEntityFrames(frame, _player);
        FailIf(
            entranceText != 0x020f ||
            entranceMessage != dungeonEntries.Entry(15).Message ||
            entranceManager.Entities<Node2D>().Count != 5 ||
            entranceSave.RespawnGroup != 4 || entranceSave.RespawnRoom != 0xe7 ||
            entranceSave.RespawnY != 0x88 || entranceSave.RespawnX != 0x78,
            "Dungeon-stuff $12:$00 did not show TX_020f, delete, and record the 4:e7 checkpoint.");
        entranceManager.RuntimeState.SetField("wScrollMode", 1);
        entranceManager.LoadRoom(4, entranceRooms.CurrentRoom);
        FailIf(
            entranceManager.Entities<Node2D>().Count != 6,
            "Direct room 4:e7 load did not preserve dungeon-stuff's source interaction slot.");
        entranceManager.AdvanceEntityFrames(frame, _player);
        FailIf(
            entranceManager.Entities<Node2D>().Count != 5,
            "Direct room 4:e7 load did not delete dungeon-stuff on its first non-whiteout update.");
        entranceText = 0;
        _player.WarpTo(new Vector2(0x78, 0x77));
        entranceManager.RuntimeState.SetField("wScrollMode", 2);
        entranceManager.LoadRoom(
            4, entranceRooms.CurrentRoom,
            EnemyPlacementContext.FromWarpDestination(0xff));
        entranceManager.AdvanceEntityFrames(frame, _player);
        FailIf(
            entranceText != 0 || entranceManager.Entities<Node2D>().Count != 5,
            "Dungeon-stuff $12:$00 did not delete below the strict entry-side Y=$78 gate.");
        entranceManager.Clear();
        RemoveChild(entranceRoot);
        entranceRoot.QueueFree();

        // run hardhatWorkerSubid00Script through a completely isolated room,
        // inventory, textbox, and sound sink so the grant cannot affect later scenarios.
        var shovelRoot = new Node { Name = "BlackTowerShovelValidation" };
        var shovelWorldRoot = new Node { Name = "World" };
        var shovelInterface = new Node { Name = "Interface" };
        var shovelView = new RoomView { Name = "RoomView" };
        var shovelDialogue = new DialogueBox { AssetRoot = AgesGameContent.AssetRoot, Name = "Dialogue" };
        shovelRoot.AddChild(shovelWorldRoot);
        shovelRoot.AddChild(shovelInterface);
        shovelRoot.AddChild(shovelView);
        shovelRoot.AddChild(shovelDialogue);
        AddChild(shovelRoot);
        OracleSaveData shovelSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        long shovelTick = 0;
        var shovelRooms = AgesRoomContent.CreateSession(
            4, 0xe1, () => shovelTick, () => shovelTick = 0, shovelSave);
        var shovelTreasures = new TreasureDatabase(AgesGameContent.AssetRoot);
        var shovelInventory = new InventoryState(
            shovelTreasures, shovelSave, () => shovelRooms.CurrentDungeonIndex);
        var shovelSounds = new List<int>();
        using var shovelManagerFixture = RoomEntityValidationFixture.ForRoot(
            shovelWorldRoot, new()
            {
                SaveData = shovelSave,
                Inventory = shovelInventory,
                Treasures = shovelTreasures
            });
        RoomEntityManager shovelManager = shovelManagerFixture.Manager;
        shovelManager.SoundRequested += shovelSounds.Add;
        var shovelInteractions = AgesInteractionValidation.Create(
            shovelRooms, shovelManager, _player, new SignDatabase(AgesGameContent.AssetRoot), new ChestDatabase(AgesGameContent.AssetRoot),
            shovelTreasures, shovelDialogue, shovelWorldRoot, shovelView,
            static position => position, () => shovelTick, shovelInventory,
            shovelInterface, shovelSounds.Add);
        shovelManager.LoadRoom(4, shovelRooms.CurrentRoom);
        NpcCharacter shovelWorker = shovelManager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x00 });
        _player.WarpTo(shovelWorker.Position + Vector2.Down * 12);
        _player.Face(Vector2I.Up);
        var shovelTrace = new ValidationCutsceneTrace();
        var shovelSlot = shovelManager.EntityAdapters<BlackTowerShovelWorkerRoomEntity>().Single();
        foreach (var actor in shovelManager.EntityAdapters<IRoomEntity>().Where(actor => !ReferenceEquals(actor, shovelSlot)).ToArray())
            shovelManager.RetireEntity(actor);
        shovelSlot.SetTraceSink(shovelTrace);
        void Visit()
        {
            shovelInteractions.Update(frame, _player);
            shovelManager.AdvanceEntityFrames(frame, _player);
        }
        Visit(); // source state zero registers this physical slot for A presses.
        var hardhatHost = (HardhatShovelScriptHost)shovelSlot.Script!;
        FailIf(!shovelInteractions.TryInteract(_player) || shovelDialogue.IsOpen,
            "Hardhat interaction must queue A without executing its native script early.");
        Visit();
        FailIf(shovelDialogue.IsOpen, "Native jumptable_objectbyte must yield before the selected text branch.");
        Visit();
        FailIf(
            DialogueBox.PlainText(shovelDialogue.CurrentMessage) !=
                DialogueBox.PlainText(data.Text(0x1001)),
            "Hardhat var03=$00 did not begin the uncollected TX_1001 shovel branch.");
        shovelDialogue.Close();
        Visit();
        for (int update = 0; update < 30 - 1; update++)
            Visit();
        FailIf(
            shovelInventory.HasTreasure(TreasureId.Shovel) ||
            shovelSave.HasRoomFlag(4, 0xe1, OracleSaveData.RoomFlagItem),
            "Hardhat giveitem ran before the exact first 30-update wait.");
        Visit();
        GroundTreasurePickup heldShovel = shovelWorldRoot.GetChildren()
            .OfType<GroundTreasurePickup>().Single();
        BlackTowerWorkerDatabaseVisualRecord shovelVisual =
            data.Visual("shovel");
        AdvanceRewardToHeldForValidation(heldShovel, shovelManager);
        InitializeGetItemStateForValidation();
        FailIf(
            !shovelInventory.HasTreasure(TreasureId.Shovel) ||
            !shovelSave.HasRoomFlag(4, 0xe1, OracleSaveData.RoomFlagItem) ||
            !heldShovel.Held || heldShovel.PixelHash == 0 ||
            !shovelManager.Entities<GroundTreasurePickup>().Contains(heldShovel) ||
            heldShovel.Record is not
            {
                SpawnMode: TreasureSpawnMode.Instant,
                GrabMode: TreasureGrabMode.TwoHands,
                InventoryWrite: GroundTreasureInventoryWrite.TreasureObject,
                RoomFlagTiming: GroundTreasureRoomFlagTiming.OnActivation,
                SoundOrder: GroundTreasureSoundOrder.BehaviourThenGrab,
                DialogueTiming: GroundTreasureDialogueTiming.BeforeGrab,
                CompletionOwner: GroundTreasureCompletionOwner.SharedInteraction
            } ||
            heldShovel.Record.Sprite != shovelVisual.Sprite ||
            heldShovel.Record.TileBase != shovelVisual.TileBase ||
            heldShovel.Record.Palette != shovelVisual.Palette ||
            heldShovel.Record.Animation != shovelVisual.Animation ||
            heldShovel.Position != _player.Position + Vector2.Up * 14 ||
            !_player.IsHoldingItemTwoHands ||
            !shovelSounds.SequenceEqual(
                [SoundId.SndGetItem, SoundId.SndGetItem]) ||
            DialogueBox.PlainText(shovelDialogue.CurrentMessage) !=
                DialogueBox.PlainText(data.Text(0x0025)),
            "Hardhat giveitem did not grant/set $20 through manager ownership, " +
            "play both ordered SND_GETITEM calls, and apply the exact Shovel " +
            $"visual override for TX_0025. Obtained={shovelInventory.HasTreasure(TreasureId.Shovel)}, flag={shovelSave.HasRoomFlag(4, 0xe1, OracleSaveData.RoomFlagItem)}, " +
            $"held={heldShovel.Held}/{_player.IsHoldingItemTwoHands}, position={heldShovel.Position}/{_player.Position + Vector2.Up * 14}, " +
            $"sounds={string.Join(',', shovelSounds)}, text={shovelDialogue.SourceTextId}.");
        shovelDialogue.Close();
        _player.AdvanceApplicationUpdate();
        // Unlike the legacy global host, the native actor already visits during
        // reward allocation and can consume part of giveitem's three-visit delay.
        bool SecondWaitStarted() => shovelTrace.Entries.Any(entry => entry.Source.CommandIndex == 9 &&
            entry.Phase == CutsceneCommandTracePhase.Updated && entry.Counter == 30);
        for (int visit = 0; visit < CutsceneGiveItemCommand.SuccessDelay && !SecondWaitStarted(); visit++)
            Visit();
        int remaining = hardhatHost.NativeCounter1;
        FailIf(hardhatHost.CurrentCommandIndex != 9 || remaining is < 1 or > 30 || !SecondWaitStarted(),
            $"Hardhat second wait must load native counter1=30, now command={hardhatHost.CurrentCommandIndex}, counter={remaining}.");
        for (int update = remaining - 1; update > 0; update--)
        {
            Visit();
            FailIf(hardhatHost.NativeCounter1 != update || shovelDialogue.IsOpen,
                $"Hardhat second wait counter must decrement exactly to {update} before TX_1002.");
        }
        FailIf(shovelManager.Entities<GroundTreasurePickup>().Count != 0 || _player.IsHoldingItemTwoHands,
            $"Hardhat's completed Shovel still held={_player.IsHoldingItemTwoHands}, pickups={shovelManager.Entities<GroundTreasurePickup>().Count} before the last wait visit.");
        Visit();
        FailIf(
            DialogueBox.PlainText(shovelDialogue.CurrentMessage) !=
            DialogueBox.PlainText(data.Text(0x1002)),
            "Hardhat shovel branch did not finish with TX_1002 after the second exact wait.");
        shovelDialogue.Close();
        Visit();
        FailIf(
            hardhatHost.CurrentCommandIndex != 14 ||
            !hardhatHost.InputDisabled,
            "Hardhat setanimation $04 did not yield for one update before " +
            "the script's enableinput command.");
        Visit();
        FailIf(
            hardhatHost.CurrentCommandIndex != 1 ||
            hardhatHost.InputDisabled,
            "Hardhat typed script did not return to its enabled command-1 " +
            "A-button loop after TX_1002 closed: command " +
            $"{hardhatHost.CurrentCommandIndex}, counter {hardhatHost.Counter}, " +
            $"input disabled {hardhatHost.InputDisabled}.");
        int soundsAfterGrant = shovelSounds.Count;
        FailIf(!shovelInteractions.TryInteract(_player) || shovelDialogue.IsOpen,
            "Repeat Hardhat interaction must queue A until the actor pass.");
        Visit();
        FailIf(shovelDialogue.IsOpen, "Native jumptable_objectbyte must yield before the selected text branch.");
        Visit();
        FailIf(
            DialogueBox.PlainText(shovelDialogue.CurrentMessage) !=
                DialogueBox.PlainText(data.Text(0x1002)),
            "Room flag $20 did not select hardhat worker's already-gave TX_1002 branch.");
        shovelDialogue.Close();
        Visit();
        FailIf(
            hardhatHost.CurrentCommandIndex != 14 ||
            !hardhatHost.InputDisabled,
            "Hardhat's already-gave branch lost the setanimation yield.");
        Visit();
        FailIf(
            shovelSounds.Count != soundsAfterGrant ||
            hardhatHost.CurrentCommandIndex != 1 ||
            hardhatHost.InputDisabled,
            "Hardhat worker replayed giveitem after room flag $20 was set.");

        shovelRooms.Load(4, 0xe2);
        shovelManager.LoadRoom(4, shovelRooms.CurrentRoom);
        NpcCharacter genericHardhat = shovelManager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x00 });
        _player.WarpTo(genericHardhat.Position + Vector2.Down * 12);
        _player.Face(Vector2I.Up);
        var genericSlot = shovelManager.EntityAdapters<BlackTowerShovelWorkerRoomEntity>().Single();
        foreach (var actor in shovelManager.EntityAdapters<IRoomEntity>().Where(actor => !ReferenceEquals(actor, genericSlot)).ToArray())
            shovelManager.RetireEntity(actor);
        genericSlot.SetTraceSink(shovelTrace);
        Visit();
        FailIf(!shovelInteractions.TryInteract(_player) || shovelDialogue.IsOpen,
            "Generic Hardhat must queue A until its object visit.");
        Visit();
        FailIf(shovelDialogue.IsOpen, "Native jumptable_objectbyte must yield before the selected text branch.");
        Visit();
        FailIf(
            DialogueBox.PlainText(shovelDialogue.CurrentMessage) !=
                DialogueBox.PlainText(data.Text(0x1000)),
            "Hardhat var03=$01 did not take its unconditional generic TX_1000 branch.");
        shovelDialogue.Close();
        Visit();
        FailIf(
            shovelSave.HasRoomFlag(4, 0xe2, OracleSaveData.RoomFlagItem) ||
            genericSlot.Script!.CurrentCommandIndex != 14,
            "Hardhat var03=$01 incorrectly set the shovel room flag in 4:e2.");
        Visit();
        int[] shovelJumpTargets = shovelTrace.Entries
            .Where(entry =>
                entry.Source.Script == "hardhatWorkerSubid00Script" &&
                entry.Source.CommandIndex == 4 &&
                entry.Phase == CutsceneCommandTracePhase.Completed)
            .Select(entry => entry.NextCommandIndex)
            .ToArray();
        int shovelGiveStarts = shovelTrace.Entries.Count(entry =>
            entry.Source.Script == "hardhatWorkerSubid00Script" &&
            entry.Source.CommandIndex == 8 &&
            entry.Phase == CutsceneCommandTracePhase.Started);
        int shovelWaitUpdates = shovelTrace.Entries.Count(entry =>
            entry.Source.Script == "hardhatWorkerSubid00Script" &&
            entry.Source.CommandIndex is 7 or 9 &&
            entry.Phase == CutsceneCommandTracePhase.Updated);
        int shovelWaitCompletions = shovelTrace.Entries.Count(entry =>
            entry.Source.Script == "hardhatWorkerSubid00Script" &&
            entry.Source.CommandIndex is 7 or 9 &&
            entry.Phase == CutsceneCommandTracePhase.Completed &&
            entry.Counter == 0);
        FailIf(
            !shovelJumpTargets.SequenceEqual([5, 5, 12]) ||
            shovelGiveStarts != 1 ||
            shovelWaitUpdates != 2 || // native counter1 visits freeze script dispatch until zero.
            shovelWaitCompletions != 2,
            "hardhatWorkerSubid00Script's typed trace lost its var03/room-" +
            "flag branches, one giveitem, or either exact 30-update wait: " +
            $"targets [{string.Join(",", shovelJumpTargets)}], " +
            $"give starts {shovelGiveStarts}, wait updates " +
            $"{shovelWaitUpdates}, completions {shovelWaitCompletions}.");
        genericSlot.SetTraceSink(null);
        shovelManager.Clear();
        RemoveChild(shovelRoot);
        shovelRoot.QueueFree();

        GD.Print("Validated rooms 4:e0/e1/e2/e7/e8 ordered construction actors, unconditional " +
            "$40:$0c flag truth table, per-talk and initialization RNG, pickaxe debris, " +
            "SPEED_80 patrols, path blocker, exact Shovel giveitem sequence, and TX_020f checkpoint entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateNpcFlagVisibility()
    {
        var validationRoot = new Node { Name = "NpcFlagVisibilityValidation" };
        AddChild(validationRoot);
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var npcs = new NpcDatabase(AgesGameContent.AssetRoot);
        using var fixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { Npcs = npcs, SaveData = save });
        RoomEntityManager manager = fixture.Manager;
        RunningBipinRecord runningBipin =
            manager.FamilyActors.RunningBipin;
        FailIf(
            runningBipin is not
            {
                SpeedRaw: ObjectSpeed.Speed100,
                InitialAngle: 0x18,
                MinimumX: 0x28,
                SpanX: 0x30,
                ReverseAngleXor: 0x10,
                InitialAnimation: 0x04,
                AnimationToggleXor: 0x01
            } ||
            string.IsNullOrEmpty(runningBipin.InitialAnimationData) ||
            string.IsNullOrEmpty(runningBipin.AlternateAnimationData) ||
            runningBipin.InitialAnimationData ==
                runningBipin.AlternateAnimationData,
            "Running Bipin $28:$00 lost its imported @bipin0/@updateSpeed " +
            "movement or animation-toggle contract.");

        FailIf(
            new NpcVisibilityRuleDatabase(AgesGameContent.AssetRoot).RuleCount != 408 ||
            new NpcDialogueRuleDatabase(AgesGameContent.AssetRoot).RuleCount != 195 ||
            new NpcPositionRuleDatabase(AgesGameContent.AssetRoot).RuleCount != 2,
            "Expected 408 NPC visibility, 195 NPC dialogue, and two NPC " +
            "position state predicates.");

        // rosa_subid01Script branches to stubScript on CPU_ZFLAG from
        // checkIsLinkedGameForScript. There is no essence gate for $68:$01.
        foreach (bool linked in new[] { false, true, false })
        {
            save.SetLinkedGame(linked);
            foreach (byte essences in new byte[] { 0x00, 0x04, 0xff })
            {
                if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, essences))
                    save.CommitInventoryChange();
                manager.LoadRoom(2, _world.LoadRoom(2, 0xfd));
                NpcCharacter rosa = manager.Entities<NpcCharacter>().Single(npc =>
                    npc.Record is { Id: AgesInteractionId.Rosa, SubId: 0x01 });
                FailIf(rosa.Active != linked || rosa.Visible != linked ||
                    rosa.TextId != 0x1c13,
                    $"Room 2:fd Rosa $68:$01 visibility differs from linked={linked} " +
                    $"with essences ${essences:x2}, or lost TX_1c13.");
                manager.LoadRoom(0, _world.LoadRoom(0, 0x58));
            }
        }
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();

        manager.LoadRoom(1, _world.LoadRoom(1, 0x86));
        NpcCharacter towerEntranceGuard = manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x02 });
        NpcRecord towerEntranceBase = towerEntranceGuard.BaseRecord;
        FailIf(
            towerEntranceBase is not
            {
                Group: 1,
                Room: 0x86,
                Var03: 0x00,
                TextId: 0x1003,
                CanFace: true
            } ||
            towerEntranceGuard.TextId != towerEntranceBase.TextId ||
            towerEntranceGuard.Message != towerEntranceBase.Message,
            "Room 1:86 hardhat worker $58:$02 did not retain base TX_1003 " +
            "and its original facing mode.");

        towerEntranceGuard.SetDialogue(
            0x7fff, "transient validation dialogue", canFace: false);
        FailIf(
            towerEntranceGuard.BaseRecord != towerEntranceBase,
            "A live NPC dialogue override mutated hardhat worker $58:$02's base record.");

        save.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlag80);
        FailIf(
            towerEntranceGuard.TextId != 0x1004 ||
            towerEntranceGuard.Message == towerEntranceBase.Message ||
            !towerEntranceGuard.Record.CanFace ||
            towerEntranceGuard.BaseRecord != towerEntranceBase,
            "Room 1:86 flag $80 did not select hardhat worker $58:$02 TX_1004 " +
            "from the immutable base facing state.");

        string ambiguousDialogueError = string.Empty;
        try
        {
            NpcDialogueRuleDatabase.ResolveApplicable(
                towerEntranceBase,
                save,
                [
                    new NpcDialogueRuleDatabaseRule(
                        -1, NpcStorySelector.CurrentRoomFlag,
                        OracleSaveData.RoomFlag80, -1, 0x1004,
                        "wildcard", "hardhatWorkerSubid02Script:@alreadySawCutscene"),
                    new NpcDialogueRuleDatabaseRule(
                        0x00, NpcStorySelector.CurrentRoomFlag,
                        OracleSaveData.RoomFlag80, -1, 0x1004,
                        "specific", "validation:overlapping-specific-rule")
                ]);
        }
        catch (InvalidOperationException exception)
        {
            ambiguousDialogueError = exception.Message;
        }
        FailIf(
            !ambiguousDialogueError.Contains(
                "hardhatWorkerSubid02Script:@alreadySawCutscene",
                StringComparison.Ordinal) ||
            !ambiguousDialogueError.Contains(
                "validation:overlapping-specific-rule",
                StringComparison.Ordinal),
            "Ambiguous NPC dialogue diagnostics did not report every matching source.");

        save.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlag80, value: false);
        FailIf(
            towerEntranceGuard.TextId != towerEntranceBase.TextId ||
            towerEntranceGuard.Message != towerEntranceBase.Message ||
            towerEntranceGuard.Record.CanFace != towerEntranceBase.CanFace ||
            towerEntranceGuard.BaseRecord != towerEntranceBase,
            "Clearing room 1:86 flag $80 did not restore hardhat worker " +
            "$58:$02 base TX_1003 and facing mode.");

        manager.LoadRoom(0, _world.LoadRoom(0, 0x5a));
        List<NpcCharacter> introMonkeys = manager.Entities<NpcCharacter>().Where(npc =>
            npc.Record.Id == 0x39 && npc.Record.SubId is 0x02 or 0x03).ToList();
        FailIf(
            introMonkeys.Count != 2 ||
            introMonkeys[0].TextId != 0x5700 || introMonkeys[1].TextId != 0x5701 ||
            introMonkeys[0].Record.DefaultAnimation != 0x06 ||
            introMonkeys[1].Record.DefaultAnimation != 0x07 ||
            introMonkeys.Any(monkey => !monkey.Active || string.IsNullOrEmpty(monkey.Message)),
            "Room 0:5a did not load its two active intro monkeys with TX_5700/TX_5701 and animations $06/$07.");
        foreach (NpcCharacter monkey in introMonkeys)
        {
            _player.WarpTo(monkey.Position + Vector2.Down * 12.0f);
            _player.Face(Vector2I.Up);
            FailIf(
                !monkey.CanTalkTo(_player),
                $"Room 0:5a monkey ${monkey.Record.Id:x2}:${monkey.Record.SubId:x2} was not talkable from below.");
        }
        ulong upperMonkeyFirstFrame = introMonkeys[0].CurrentAnimationPixelHash;
        ulong lowerMonkeyFirstFrame = introMonkeys[1].CurrentAnimationPixelHash;
        foreach (NpcCharacter monkey in introMonkeys)
            monkey.UpdateNpc(31.0 / 60.0, _player.Position);
        FailIf(
            introMonkeys.Any(monkey => monkey.CurrentAnimationFrame != 0),
            "A room 0:5a monkey advanced before animation $06/$07's original $20-frame duration.");
        foreach (NpcCharacter monkey in introMonkeys)
            monkey.UpdateNpc(1.0 / 60.0, _player.Position);
        FailIf(
            introMonkeys.Any(monkey => monkey.CurrentAnimationFrame != 1) ||
            introMonkeys[0].CurrentAnimationPixelHash != lowerMonkeyFirstFrame ||
            introMonkeys[1].CurrentAnimationPixelHash != upperMonkeyFirstFrame,
            "Room 0:5a's animation $06/$07 monkeys did not swap their two original poses after $20 frames.");
        foreach (NpcCharacter monkey in introMonkeys)
            monkey.UpdateNpc(32.0 / 60.0, _player.Position);
        FailIf(
            introMonkeys.Any(monkey => monkey.CurrentAnimationFrame != 0),
            "Room 0:5a's two-pose monkey animation did not loop after another $20 frames.");
        save.SetGlobalFlag(GlobalFlag.IntroDone);
        FailIf(
            introMonkeys.Any(monkey => !monkey.Active || !monkey.Visible),
            "monkeyMain.s checks GLOBALFLAG_INTRO_DONE $0a only at initialization; live intro monkeys must retain their state.");
        save.SetGlobalFlag(GlobalFlag.IntroDone, value: false);
        FailIf(
            introMonkeys.Any(monkey => !monkey.Active || !monkey.Visible),
            "Clearing GLOBALFLAG_INTRO_DONE $0a must retain live intro monkeys.");

        save.SetGlobalFlag(GlobalFlag.IntroDone);
        manager.LoadRoom(0, _world.LoadRoom(0, 0x5a));
        FailIf(manager.Entities<NpcCharacter>().Any(npc => npc.Record.Id == 0x39 && npc.Record.SubId is 2 or 3 && npc.Active),
            "Re-entering room 0:5a after GLOBALFLAG_INTRO_DONE must suppress both intro monkeys.");
        manager.LoadRoom(2, _world.LoadRoom(2, 0xea));
        List<NpcCharacter> newbornLeftFamily = manager.Entities<NpcCharacter>();
        NpcCharacter? newbornBipin = newbornLeftFamily.Find(npc =>
            npc.Record.Id == 0x28 && npc.Record.SubId == 0x00);
        NpcCharacter? newbornBlossom = newbornLeftFamily.Find(npc =>
            npc.Record.Id == 0x2b && npc.Record.SubId == 0x00);
        FailIf(
            newbornLeftFamily.Count != 2 ||
            newbornBipin is not { TextId: 0x4300 } ||
            newbornBipin.Position != new Vector2(0x48, 0x48) ||
            newbornBipin.Record.DefaultAnimation != 0x04 ||
            !CanTalkTo(newbornBipin) ||
            newbornBlossom is not { TextId: 0x4400 } ||
            newbornBlossom.Position != new Vector2(0x78, 0x38) ||
            !CanTalkTo(newbornBlossom),
            "Room 2:ea did not expand family stage $00 into talkable Bipin/Blossom actors.");

        string bipinRunningLeft = newbornBipin.Record.DownAnimation;
        string bipinRunningRight = newbornBipin.Record.RightAnimation;
        FailIf(
            string.IsNullOrEmpty(bipinRunningLeft) ||
            string.IsNullOrEmpty(bipinRunningRight) ||
            bipinRunningLeft == bipinRunningRight ||
            bipinRunningLeft != runningBipin.InitialAnimationData ||
            bipinRunningRight != runningBipin.AlternateAnimationData,
            "Bipin $28:$00 did not import distinct animation $04/$05 running records.");
        for (int frame = 0; frame < 32; frame++)
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            newbornBipin.Position != new Vector2(0x28, 0x48),
            "Bipin $28:$00 did not move left at SPEED_100 to X=$28 after 32 updates.");
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            newbornBipin.Position != new Vector2(0x27, 0x48) ||
            newbornBipin.CurrentScriptAnimationSource != bipinRunningRight,
            "Bipin $28:$00 did not reverse and toggle animation $04->$05 after leaving X=$28.");
        for (int frame = 0; frame < 49; frame++)
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            newbornBipin.Position != new Vector2(0x58, 0x48) ||
            newbornBipin.CurrentScriptAnimationSource != bipinRunningLeft,
            "Bipin $28:$00 did not reverse and toggle animation $05->$04 at X=$58.");

        // Link begins exactly at the legal left edge of Bipin's collision box.
        // Bipin's next leftward update creates a one-pixel overlap, which the
        // original objectPreventLinkFromPassing immediately resolves leftward.
        _player.WarpTo(new Vector2(0x4c, 0x48));
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            newbornBipin.Position != new Vector2(0x57, 0x48) ||
            _player.Position != new Vector2(0x4b, 0x48),
            "Running Bipin entered Link from the side without resolving their collision.");
        manager.LoadRoom(2, _world.LoadRoom(2, 0xeb));
        FailIf(
            manager.Entities<NpcCharacter>().Count != 0,
            "Room 2:eb was not empty during family stage $00.");

        bool familySaveChanged = save.WriteWramByte(
            AgesWramAddress.wChildStage, 0x04);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wChildPersonality, 0x01);
        if (familySaveChanged)
            save.CommitInventoryChange();
        manager.LoadRoom(2, _world.LoadRoom(2, 0xea));
        List<NpcCharacter> shyStage4Left = manager.Entities<NpcCharacter>();
        FailIf(
            shyStage4Left.Count != 2 ||
            shyStage4Left.Find(npc => npc.Record.Id == 0x2b) is not
                { Record.SubId: 0x04, TextId: 0x4417 } ||
            shyStage4Left.Find(npc => npc.Record.Id == 0x35) is not
                { Record.SubId: 0x01, Record.Var03: 0x02, TextId: 0x4200 },
            "Room 2:ea did not select the shy family stage-$04 actors and dialogue.");
        manager.LoadRoom(2, _world.LoadRoom(2, 0xeb));
        List<NpcCharacter> shyStage4Right = manager.Entities<NpcCharacter>();
        FailIf(
            shyStage4Right.Count != 1 ||
            shyStage4Right[0].Record is not { Id: InteractionId.Bipin, SubId: 0x04 } ||
            shyStage4Right[0].TextId != 0x4304,
            "Room 2:eb did not select Bipin for shy family stage $04.");

        familySaveChanged = save.WriteWramByte(
            AgesWramAddress.wChildStage, 0x06);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wNextChildStage, 0x07);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wChildPersonality, 0x02);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wChildStatus, 0x0e);
        familySaveChanged |= SetFamilyEssences(save, 0x01);
        if (familySaveChanged)
            save.CommitInventoryChange();
        manager.RuntimeState.SetWramByte(
            AgesWramAddress.wSeedTreeRefilledBitset, 0x02);

        IReadOnlyList<NpcRecord> rawPlaced =
            npcs.GetRoomNpcs(2, 0xeb);
        bool foundRawFamily = npcs.TryGetFamilyRoomNpcs(
            2, 0xeb, out IReadOnlyList<FamilyNpcRecord> rawFamily);
        FailIf(
            rawPlaced.Count != 0 ||
            !foundRawFamily ||
            rawFamily.Count != 34 ||
            save.ReadWramByte(AgesWramAddress.wChildStage) != 0x06 ||
            save.ReadWramByte(AgesWramAddress.wChildPersonality) != 0x02 ||
            manager.RuntimeState.ReadWramByte(
                AgesWramAddress.wSeedTreeRefilledBitset) != 0x02,
            "Reading NpcDatabase for room 2:eb mutated family stage, " +
            "personality, or seed-tree refill state instead of returning its " +
            "34 generated rows unchanged.");

        int familySaveNotifications = 0;
        void CountFamilySaveNotification() => familySaveNotifications++;
        save.Changed += CountFamilySaveNotification;
        manager.LoadRoom(2, _world.LoadRoom(2, 0xeb));
        List<NpcCharacter> gatedStage6Right =
            manager.Entities<NpcCharacter>();
        FailIf(
            save.ReadWramByte(AgesWramAddress.wChildStage) != 0x06 ||
            save.ReadWramByte(AgesWramAddress.wChildPersonality) != 0x02 ||
            manager.RuntimeState.ReadWramByte(
                AgesWramAddress.wSeedTreeRefilledBitset) != 0 ||
            familySaveNotifications != 0 ||
            gatedStage6Right.Count != 2 ||
            gatedStage6Right.Find(npc => npc.Record.Id == 0x2b) is not
                { Record.SubId: 0x06, Record.Var03: 0x02 } ||
            gatedStage6Right.Find(npc => npc.Record.Id == 0x28) is not
                { Record.SubId: 0x06 },
            "The family spawner did not reject stage $07 with one Essence " +
            "while still clearing Ages seed-tree refill bit 1.");

        familySaveChanged = SetFamilyEssences(save, 0x03);
        if (familySaveChanged)
            save.CommitInventoryChange();
        familySaveNotifications = 0;
        manager.RuntimeState.SetWramByte(
            AgesWramAddress.wSeedTreeRefilledBitset, 0x02);
        manager.LoadRoom(2, _world.LoadRoom(2, 0xeb));
        List<NpcCharacter> warriorStage7Right = manager.Entities<NpcCharacter>();
        FailIf(
            save.ReadWramByte(AgesWramAddress.wChildStage) != 0x07 ||
            save.ReadWramByte(AgesWramAddress.wChildPersonality) != 0x01 ||
            manager.RuntimeState.ReadWramByte(
                AgesWramAddress.wSeedTreeRefilledBitset) != 0 ||
            familySaveNotifications != 1 ||
            warriorStage7Right.Count != 2 ||
            warriorStage7Right.Find(npc => npc.Record.Id == 0x2b) is not
                { Record.SubId: 0x07, Record.Var03: 0x01, TextId: 0x4426 } ||
            warriorStage7Right.Find(npc => npc.Record.Id == 0x28) is not
                { Record.SubId: 0x07, TextId: 0x4307 },
            "The family spawner did not advance curious stage $06 to warrior stage $07 " +
            "with one save notification after two Essences and seed-tree refill bit 1.");
        save.Changed -= CountFamilySaveNotification;
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        manager.LoadRoom(2, _world.LoadRoom(2, 0xea));
        FailIf(
            manager.Entities<NpcCharacter>().Count != 0,
            "GLOBALFLAG_FINISHEDGAME $14 did not delete the Bipin/Blossom family spawner.");
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        familySaveChanged = save.WriteWramByte(
            AgesWramAddress.wChildStage, 0x00);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wNextChildStage, 0x00);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wChildPersonality, 0x00);
        familySaveChanged |= save.WriteWramByte(
            AgesWramAddress.wChildStatus, 0x00);
        familySaveChanged |= SetFamilyEssences(save, 0x00);
        if (familySaveChanged)
            save.CommitInventoryChange();

        manager.LoadRoom(0, _world.LoadRoom(0, 0x3a));
        FailIf(
            manager.Entities<NpcCharacter>().Count != 5 ||
            manager.Entities<NpcCharacter>().Any(npc => npc.Active || npc.Record.Implementation != NpcImplementationClassification.SpecializedNative),
            "Room 0:3a must retain five specialized postgame records with state-zero FINISHEDGAME deletion before completion.");

        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.SawTwinrovaBeforeEndgame, value: false);
        // $0:$7b is now owned by three native event scripts, not the
        // ordinary live visibility resolver. See ValidateGraveyardGhostKidsCutscene
        // for state-zero admission, completion and permanent retirement.
        manager.LoadRoom(0, _world.LoadRoom(0, 0x82));
        FailIf(
            manager.EntityAdapters<ForestNpcRoomEntity>().Count() != 7 ||
            manager.Entities<NpcCharacter>().Any(npc => npc.Record.Id != 0x49 || npc.Record.Implementation != NpcImplementationClassification.SpecializedNative),
            "Room 0:82 must retain four native phase records and three companion-search hints, all using the source shared initializer.");

        manager.LoadRoom(2, _world.LoadRoom(2, 0xe7));
        FailIf(
            manager.EntityAdapters<MamamuRoomEntity>().Count() != 1 ||
            manager.EntityAdapters<MamamuDogRoomEntity>().Count() != 1,
            "Room 2:e7 did not instantiate Mamamu and her indoor dog through their script owners.");

        void SetTreasure(int treasure, bool value)
        {
            int address = 0xc69a + treasure / 8;
            byte mask = (byte)(1 << (treasure & 7));
            byte current = save.ReadWramByte(address);
            byte next = value ? (byte)(current | mask) : (byte)(current & ~mask);
            if (save.WriteWramByte(address, next))
                save.CommitInventoryChange();
        }

        // restore a coherent immediate-post-intro state before checking all
        // placed members of the Impa/Nayru/Zelda story-state family.
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru, value: false);
        save.SetGlobalFlag(AgesGlobalFlag.PreBlackTowerCutsceneDone, value: false);
        save.SetGlobalFlag(AgesGlobalFlag.GotRingFromZelda, value: false);
        save.SetGlobalFlag(AgesGlobalFlag.FlameOfDespairLit, value: false);
        save.SetGlobalFlag(AgesGlobalFlag.ReturnedDog, value: false);
        save.SetGlobalFlag(GlobalFlag.IntroDone);
        save.SetRoomFlag(0, 0x83, OracleSaveData.RoomFlag80, value: false);
        save.SetRoomFlag(0, 0xe7, OracleSaveData.RoomFlag80, value: false);
        SetTreasure(TreasureId.Harp, value: false);
        SetTreasure(TreasureId.MakuSeed, value: false);
        save.SetLinkedGame(linked: false);
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();

        manager.RuntimeState.SetWramByte(
            AgesGameContent.MamamuDogLocationAddress, 0x03);
        manager.LoadRoom(0, _world.LoadRoom(0, 0x48));
        FailIf(
            manager.EntityAdapters<MamamuRoamingDogRoomEntity>().Count()!=1,
            "Room 0:48 did not allocate roaming dog $54:$01 before state-zero visibility dispatch.");

        manager.LoadRoom(0, _world.LoadRoom(0, 0x55));
        FailIf(
            manager.EntityAdapters<MamamuRoamingDogRoomEntity>().Count()!=1,
            "Room 0:55 did not allocate roaming dog $54:$01 before state-zero visibility dispatch.");
        manager.RuntimeState.SetWramByte(
            AgesGameContent.MamamuDogLocationAddress, 0x00);

        manager.LoadRoom(0, _world.LoadRoom(0, 0x57));
        NpcCharacter? earlyLynnaOldMan = manager.Entities<NpcCharacter>().Find(npc =>
            npc.Record.Id == 0x41 && npc.Record.SubId == 0x01);
        FailIf(
            earlyLynnaOldMan is not { Active: true } ||
            earlyLynnaOldMan.TextId != 0x2600 || !CanTalkTo(earlyLynnaOldMan),
            "Room 0:57 did not load its talkable state-$00 old man with TX_2600.");
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x04))
            save.CommitInventoryChange();
        FailIf(
            earlyLynnaOldMan.Active,
            "Room 0:57's $41:$01 old man remained after getGameProgress_1 state $00.");
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();

        manager.LoadRoom(0, _world.LoadRoom(0, 0x58));
        NpcCharacter? rollingRidgeMan = manager.Entities<NpcCharacter>().Find(npc =>
            npc.Record.Id == 0x41 && npc.Record.SubId == 0x04);
        FailIf(
            rollingRidgeMan is not { Active: false },
            "Room 0:58's $41:$04 man appeared before getGameProgress_1 state $03.");
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x40))
            save.CommitInventoryChange();
        FailIf(
            !rollingRidgeMan.Active || rollingRidgeMan.TextId != 0x2603 ||
            !CanTalkTo(rollingRidgeMan),
            "Beating D7 did not reveal room 0:58's talkable TX_2603 state-$03 man.");
        save.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame);
        FailIf(
            rollingRidgeMan.Active,
            "The Maku-seed/Twinrova phase did not retire room 0:58's state-$03 man.");
        save.SetGlobalFlag(
            AgesGlobalFlag.SawTwinrovaBeforeEndgame, value: false);
        FailIf(
            !rollingRidgeMan.Active,
            "Clearing the later-phase flag did not restore room 0:58's D7-phase man.");
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        FailIf(rollingRidgeMan.Active, "Finished-game state did not retire room 0:58's state-$03 man.");
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();

        var rescueVisibility = new NpcVisibilityRuleDatabase(AgesGameContent.AssetRoot);
        var rescueRecords = npcs.GetRoomNpcs(0, 0x65);
        FailIf(
            rescueRecords.Count != 2 || rescueRecords.Any(record =>
                record.Implementation != NpcImplementationClassification.EventOwned ||
                rescueVisibility.ShouldShow(record, save, manager.RuntimeState)),
            "Room 0:65 must retain native-owned kidnapped-Zelda actors and their imported unlinked deletion gate.");

        (NpcCharacter, NpcCharacter, NpcCharacter, NpcCharacter) EnterVillage()
        {
            manager.LoadRoom(0, _world.LoadRoom(0, 0x68));
            var residents = manager.Entities<NpcCharacter>();
            return (residents.Single(npc => npc.Record is { Id: 0x44, SubId: 2 }),
                residents.Single(npc => npc.Record is { Id: 0x3b, SubId: 2 }),
                residents.Single(npc => npc.Record is { Id: 0x3a, SubId: 5 }),
                residents.Single(npc => npc.Record is { Id: 0x3c, SubId: 2 }));
        }
        var (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            earlyLynnaMan is not { Active: true } ||
            earlyLynnaMan.TextId != 0x1610 ||
            lateLynnaWoman is not { Active: false } ||
            makuSeedVillager is not { Active: false } ||
            seedSatchelBoy is not { Active: false },
            "Room 0:68 did not select its talkable TX_1610 pre-D3 man after the intro.");

        bool CanTalkTo(NpcCharacter npc)
        {
            _player.WarpTo(npc.Position + Vector2.Down * 12.0f);
            _player.Face(Vector2I.Up);
            if (npc.Record.Implementation == NpcImplementationClassification.OrdinaryGeneric && !npc.ScriptButtonSensitive)
                manager.AdvanceEntityFrames(3.0 / 60.0, _player);
            return manager.FindTalkTarget(_player) == npc;
        }
        FailIf(
            !CanTalkTo(earlyLynnaMan),
            "Room 0:68's $44:$02 man was visible with TX_1610 but not talkable.");

        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x04))
            save.CommitInventoryChange();
        (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            !earlyLynnaMan.Active || earlyLynnaMan.TextId != 0x1611 ||
            !CanTalkTo(earlyLynnaMan),
            "Room 0:68's $44:$02 man did not initialize with D3 dialogue TX_1611.");
        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            !earlyLynnaMan.Active || earlyLynnaMan.TextId != 0x1612 ||
            !CanTalkTo(earlyLynnaMan),
            "Room 0:68's $44:$02 man did not initialize with saved-Nayru dialogue TX_1612.");

        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x40))
            save.CommitInventoryChange();
        (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            earlyLynnaMan.Active || !lateLynnaWoman.Active ||
            lateLynnaWoman.TextId != 0x1523 ||
            makuSeedVillager.Active || !seedSatchelBoy.Active ||
            seedSatchelBoy.TextId != 0x2503 ||
            !CanTalkTo(lateLynnaWoman) || !CanTalkTo(seedSatchelBoy),
            "Room 0:68 did not switch to talkable TX_1523/TX_2503 actors in state $03.");

        save.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame);
        (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            earlyLynnaMan.Active || !lateLynnaWoman.Active ||
            lateLynnaWoman.TextId != 0x1524 ||
            !makuSeedVillager.Active || makuSeedVillager.TextId != 0x1434 ||
            !seedSatchelBoy.Active || seedSatchelBoy.TextId != 0x2504 ||
            !CanTalkTo(makuSeedVillager),
            "Room 0:68 did not select its state-$04 dialogue and talkable villager cast.");

        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            earlyLynnaMan.Active || !lateLynnaWoman.Active ||
            lateLynnaWoman.TextId != 0x1525 ||
            makuSeedVillager.Active || !seedSatchelBoy.Active ||
            seedSatchelBoy.TextId != 0x2505,
            "Room 0:68 did not select finished-game dialogue and retire its state-$04 villager.");

        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.SawTwinrovaBeforeEndgame, value: false);
        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru, value: false);
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();
        (earlyLynnaMan, lateLynnaWoman, makuSeedVillager, seedSatchelBoy) = EnterVillage();
        FailIf(
            !earlyLynnaMan.Active || earlyLynnaMan.TextId != 0x1610 ||
            lateLynnaWoman.Active || makuSeedVillager.Active ||
            seedSatchelBoy.Active,
            "Reversing room 0:68 from finished-game progress to state $00 " +
            "did not restore TX_1610 and the original state-$00 cast.");

        foreach ((int Group, int Room) in new[]
        {
            (0, 0x78),
            (3, 0xf8),
            (0, 0x25),
            (0, 0xaa),
            (1, 0x65),
            (1, 0x68),
            (1, 0x75),
            (1, 0x47),
            (1, 0x58),
            (1, 0xcb),
            (2, 0xa0),
            (2, 0xd7)
        })
        {
            manager.LoadRoom(Group, _world.LoadRoom(Group, Room));
            FailIf(
                manager.Entities<NpcCharacter>().Any(npc =>
                npc.Record.Implementation ==
                    NpcImplementationClassification.DeliberatelyUnsupported),
                $"Room {Group}:{Room:x2} instantiated an unsupported " +
                "native interaction through the generic NPC path.");
        }

        manager.Clear();
        RemoveChild(validationRoot);
        validationRoot.QueueFree();

        // Room 1:46 contains Ralph's event-owned native script. It must
        // use the actual session/factory rather than an ownerless NPC sweep.
        ReinitializeGameplayForValidation();
        LoadValidationRoom(1, 0x46);
        FailIf(_entities.Entities<NpcCharacter>().Any(npc =>
                npc.Record.Implementation == NpcImplementationClassification.DeliberatelyUnsupported),
            "Room 1:46 instantiated an unsupported native interaction through the generic NPC path.");
        FailIf(!_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Any(actor =>
                actor.Npc.Record is { Id: AgesInteractionId.Ralph, SubId: 0x09 }),
            "Room 1:46 must instantiate Ralph through his native palace event owner.");

        GD.Print("Validated room 0:5a's TX_5700/TX_5701 intro monkeys, opposing $06/$07 " +
            "$20-frame animation loops, rooms 2:ea/2:eb's read-only 72-record family " +
            "table, one-Essence gate, two-Essence stage/personality save write, refill-bit clear, " +
            "Bipin $28:$00's SPEED_100 X=$28/$58 patrol, $04/$05 animation reversal, " +
            "and moving objectPreventLinkFromPassing collision, " +
            "351 imported visibility, 122 dialogue, and two position predicates, " +
            "room 0:68's phased talkable cast, lifecycle-safe event hiding, and deliberate " +
            "suppression of unsupported native handlers.");
    }
}
