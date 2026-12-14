namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateHeartPiecePickupRom()
    {
        foreach (byte pieces in new byte[] { 0, 3 })
        {
            InitializeCompletedIntroRoom(1, 0x86, clearEntities: false);
            CompareHeartPiecePickup(this, pieces);
        }
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            foreach (byte pieces in new byte[] { 0, 3 })
            {
                s.Save.SetRoomFlag(0, 0xd8, OracleSaveData.RoomFlagItem, false);
                s.DebugTravel(0, 0xd8);
                CompareHeartPiecePickup(root, pieces);
                s.DebugTravel(4, 0x0a);
                s.DebugTravel(0, 0xd8);
                new ApplicationValidationFixture(root).Step(3, Vector2.Zero);
                FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), "Seasons $0:$d8 must stay collected on re-entry.");
            }
        }
        finally { root.Free(); }
    }

    private static void CompareHeartPiecePickup(GameRoot root, byte pieces)
    {
        var save = root._saveData;
        var inventory = root._inventory;
        var memory = root._entities.RuntimeState;
        var dialogue = root._scene.Dialogue;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        bool ages = save.Game == OracleGame.Ages;
        byte group = (byte)(ages ? 1 : 0), room = (byte)(ages ? 0x86 : 0xd8);
        const byte x = 0x78;
        byte y = (byte)(ages ? 0x28 : 0x18);
        int completion = ages ? 0x0049 : 0x0024;
        int health = ages ? 0xc6aa : 0xc6a2, maxHealth = health + 1, count = health + 2;
        int flags = (ages ? 0xc800 : 0xc700) + room, disabled = ages ? 0xcc8a : 0xcca4;
        int maturity = ages ? 0xc65f : 0xc65c;
        string where = $"{save.Game} ${group:x}:${room:x2} starting with {pieces} pieces";
        save.SetTextSpeed(4);
        dialogue.MessageSpeed = save.TextSpeed;
        save.WriteField("wNumHeartPieces", pieces);
        save.WriteField("wLinkHealth", 4);
        inventory.EquipA(0);
        inventory.EquipB(0);
        link.WarpTo(new(x, y));
        int initialMax = inventory.MaxHealthQuarters;
        var native = new DialogueRom(save);
        native[ages ? 0xcc2d : 0xcc49] = group;
        native[ages ? 0xcc30 : 0xcc4c] = room;
        native[0xd00b] = y;
        native[0xd00d] = x;
        if (ages)
        {
            native.AddNpc(2, 0x58, 2, 0x48, 0x38);
            native.AddNpc(3, 0xdc, 7, x, y);
        }
        else
        {
            native.AddNpc(2, 0x6b, 0x0a, x, y);
            native.AddNpc(3, 0x8a, 4, 0x48, 0x58);
        }
        bool sawPiece = false, sawContainer = false;
        int? text = null;
        for (int update = 1; update <= 600; update++)
        {
            bool tap = sawPiece && update % 4 == 0;
            string[] buttons = tap ? ["attack"] : [];
            // Dictionary lookups reuse wTextIndex. Capture each message at the handoff.
            text = native.AdvanceTalkInteractions(tap ? 1 : 0) ?? text;
            if (!native.Active) text = null;
            else if (!sawContainer && native[maxHealth] > initialMax) text = native.Word(0xcba2) - 0x400;
            app.Step(1, Vector2.Zero, buttons, buttons);
            int? actual = dialogue.IsOpen ? dialogue.SourceTextId : null;
            bool item = (native[flags] & OracleSaveData.RoomFlagItem) != 0;
            bool held = (native[disabled] & 1) != 0;
            bool locked = (memory.ReadField("wDisabledObjects") & 1) != 0;
            FailIf(inventory.HeartPieces != native[count] || inventory.MaxHealthQuarters != native[maxHealth] ||
                save.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem) != item ||
                actual != text || locked != held || inventory.HealthQuarters != native[health] ||
                dialogue.HeartPieceDisplayTimer != native.Text(0xd0ea) || save.GashaMaturity != native.Word(maturity),
                $"{where}, update {update}: " +
                $"pieces {inventory.HeartPieces}/{native[count]}, max {inventory.MaxHealthQuarters}/{native[maxHealth]}, " +
                $"flag {save.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem)}/{item}, " +
                $"text {actual:x4}/{text:x4}, lock {locked}/{held}, health {inventory.HealthQuarters}/{native[health]}, " +
                $"timer {dialogue.HeartPieceDisplayTimer}/{native.Text(0xd0ea)}, maturity {save.GashaMaturity}/{native.Word(maturity)}.");
            sawPiece |= text == 0x0017;
            sawContainer |= text == completion;
            if (sawPiece && !native.Active && !held) break;
        }
        FailIf(!sawPiece || sawContainer != (pieces == 3) || dialogue.IsOpen || link.IsHoldingItemTwoHands ||
            inventory.HeartPieces != (pieces + 1) % 4 || inventory.MaxHealthQuarters != initialMax + (pieces == 3 ? 4 : 0) ||
            !save.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem),
            $"{where} must finish TX_0017, award one container via TX_{completion:x4} only on the fourth piece and release Link.");
    }
}
