namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private static void ValidateSharedRoomFlagGroupsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var save = OracleSaveData.CreateStandardGame(game);
            var rom = new FrontendRom(game);
            int lookup = game == OracleGame.Ages ? 0x197d : 0x1956; // bank0.getThisRoomFlags
            byte[] probe = [0xcd, (byte)lookup, (byte)(lookup >> 8), 0x7c, 0xea, 0x20, 0xc1, 0xc9]; // return H
            for (int i = 0; i < probe.Length; i++) rom[0xc100 + i] = probe[i];
            const int room = 0xb5;
            rom[game == OracleGame.Ages ? 0xcc30 : 0xcc4c] = room;
            for (int group = 0; group < 8; group++)
            {
                rom[game == OracleGame.Ages ? 0xcc2d : 0xcc49] = (byte)group;
                rom.Call(0xc100, 0);
                int address = (rom[0xc120] << 8) | room;
                byte mask = (byte)(1 << group);
                save.WriteWramByte(address, 0);
                save.SetRoomFlag(group, room, mask);
                FailIf(save.ReadWramByte(address) != mask, $"{game} group {group}: ROM uses room flag address ${address:x4}.");
                save.WriteWramByte(address, (byte)~mask);
                FailIf(save.GetRoomFlags(group, room) != (byte)~mask, $"{game} group {group} must read back the ROM flag byte.");
            }
        }
    }
}
