namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateLinkedSecretOfferRom()
    {
        const int room = 0x83, fairy = 0xd5, fairyX = 0x58, fairyY = 0x28, linkY = fairyY + 12;
        const int templeFlag = 0x56, templeIndex = 0x26, flagByte = 0xc6da, flagMask = 0x40;
        const int shortIndex = 0xc6fb, secretGlyphs = 0xd460, symbolCount = 5, secretText = 0x4d21;
        const int textMode = 0xcba1, textSpeed = 4, talkUpdate = 48, limit = 1200;
        int[] prompts = [0x4d1e, 0x4d20, secretText, 0x4d22];
        ReinitializeGameplayForValidation();
        _saveData.SetLinkedGame(true);
        _saveData.WriteField("wEssencesObtained", 0x02);
        _saveData.WriteField("wGameID", 0x34);
        _saveData.WriteField("wGameID", 0x12, 1);
        _saveData.SetGlobalFlag(templeFlag, false);
        _saveData.WriteField("wShortSecretIndex", 0);
        _saveData.SetTextSpeed(textSpeed);
        _dialogue.MessageSpeed = textSpeed;
        LoadValidationRoom(0, room);
        _player.WarpTo(new(fairyX, linkY), recordSafe: false);
        _player.Face(Vector2I.Up);

        // Run greatFairySubid0Script from state zero. Link starts in A-button
        // range and the unrelated $dc:$02 rock is outside the ROM fixture.
        var rom = new DialogueRom(_saveData);
        rom.InitializeGameplay(_currentRoom, _random.CaptureState(), fairyX, linkY);
        rom[0xcc01] = 1; // wIsLinkedGame
        rom[0xcc2c] = 0xd0; // wLinkObjectIndex
        rom.AddNpc(2, fairy, 0, fairyX, fairyY);
        int prompt = 0;
        for (int tick = 1; tick <= limit; tick++)
        {
            // Let the ROM request page advances and accept the default Yes at each choice.
            bool talk = tick == talkUpdate;
            bool press = talk || rom.WaitingForInput;
            string[] actions = press ? ["attack"] : [];
            StepGameplayUpdates(1, Vector2.Zero, actions, actions);
            int? opened = rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
            bool began = _saveData.HasGlobalFlag(templeFlag);
            bool nativeBegan = (rom[flagByte] & flagMask) != 0;
            int index = _saveData.ReadField("wShortSecretIndex");
            string at = $"Ages $0:$83 $d5:$00 update {tick}";
            FailIf(began != nativeBegan || index != rom[shortIndex],
                $"{at} flag $56 {began}/{nativeBegan}, wShortSecretIndex ${index:x2}/${rom[shortIndex]:x2}.");
            FailIf(_dialogue.IsOpen != rom.Active || opened.HasValue && _dialogue.SourceTextId != opened,
                $"{at} dialogue {_dialogue.IsOpen}/{rom.Active}, TX_{_dialogue.SourceTextId:x4}/{opened:x4}.");
            if (opened is int id)
            {
                FailIf(prompt >= prompts.Length || id != prompts[prompt],
                    $"{at} unexpected TX_{id:x4} for prompt {prompt}.");
                prompt++;
                if (id == secretText)
                {
                    FailIf(!nativeBegan || index != templeIndex, $"{at} TX_4d21 expected flag $56 and index $26.");
                    // TX_4d21 has a separate page for w7SecretText1 between two stop commands.
                    const int secretPage = 1;
                    for (int i = 0; i < symbolCount; i++)
                    {
                        int actual = _dialogue.GlyphCodeForValidation(secretPage, 0, i);
                        int expected = rom.Text(secretGlyphs + i);
                        FailIf(actual != expected, $"{at} TX_4d21 symbol {i} ${actual:x2}/${expected:x2}.");
                    }
                }
            }
            if (prompt == prompts.Length && !rom.Active) return;
        }
        throw new InvalidOperationException($"Ages $0:$83 Temple secret stalled after {prompt} prompts, ROM text ${rom[textMode]:x2}/${rom.State:x2}.");
    }
}
