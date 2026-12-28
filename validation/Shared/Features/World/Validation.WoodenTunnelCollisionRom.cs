namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateWoodenTunnelCollisionRom()
    {
        // Synthetic $98 slot in both ROMs. Ages has no known placement. The Seasons
        // room replay separately exercises the factory, live Bracelet and crossing.
        const int slot = 2, tunnel = 0x98, x = 0x68, y = 0x38, collision = 0xce36, itemC = 0xdc00;
        const byte untouched = 0x05, link = 0xd0, companion = 0xd1, wallGrab = 0x41, enabled = 1;
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            int grabState = game == OracleGame.Ages ? 0xcc5a : 0xcc75;
            int objectIndex = game == OracleGame.Ages ? 0xcc2c : 0xcc48;
            var save = OracleSaveData.CreateStandardGame(game);
            foreach (byte subId in new byte[] { 0, 1, 2, 3 })
            {
                string at = $"{game} synthetic $98:${subId:x2}";
                var rom = new DialogueRom(save);
                rom.AddNpc(slot, tunnel, subId, x, y);
                rom[objectIndex] = link;
                rom[collision] = untouched;
                int cursor = game == OracleGame.Ages ? 0xcc06 : 0xcc05;
                int headers = cursor + 2;
                rom[cursor] = 0;
                for (int i = 0; i < 16; i++) rom[headers + i] = 0;
                rom.InitializeNpcInteractions();
                byte header = InteractionGraphicsHeaders.For(OracleAssetPack.ForGame(game)).Get(tunnel, subId);
                FailIf(header == 0 || rom[headers] != header || rom[headers + 1] != 1,
                    $"{at} state zero did not acquire the imported native graphics header.");
                FailIf(rom[collision] != untouched, $"{at} wrote collision during initialization.");

                Check();
                Check(grab: wallGrab);
                Check(index: companion);
                Check(child: enabled);
                Check();

                void Check(byte grab = 0, byte index = link, byte child = 0)
                {
                    rom[grabState] = grab;
                    rom[objectIndex] = index;
                    rom[itemC] = child;
                    rom[collision] = untouched;
                    rom.InitializeNpcInteractions();
                    byte actual = WoodenTunnelCollision.Resolve(subId, grab != 0, index, child != 0);
                    FailIf(actual != rom[collision],
                        $"{at} grab ${grab:x2}, Link object ${index:x2}, ITEM C ${child:x2}, " +
                        $"collision ${actual:x2} / ROM ${rom[collision]:x2}.");
                }
            }
        }
    }
}
