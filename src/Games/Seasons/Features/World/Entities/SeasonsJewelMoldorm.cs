namespace Oracles;

// jewelHelper.s:$90:$03 and scripts2.s:jewelHelperScript_jewelMoldorm_body.
internal sealed class SeasonsJewelMoldorm(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData room, byte[] puffs, byte[] spawn, IReadOnlyList<CutsceneCommand> commands)
    : SeasonsJewelScript(session, source, room, commands)
{
    internal const byte SubId = 0x03;
    internal const int Signal = 1;
    private const int JewelRoom = 0xf4, ResetMusic = 0xff;

    internal static void OnHeadDeath(SeasonsGameplaySession game)
    {
        // moldorm.s:@dead overwrites the byte after both ecom_killObjectH calls.
        if (game.Rooms.ActiveGroup == 0 && game.RoomId == JewelRoom)
            game.Memory.SetField("wTmpcfc0", Signal);
    }

    protected override void InitializeScript()
    {
        // two calls in @subid3Init followed by the normal state-one dispatch.
        RunScript();
        RunScript();
        RunScript();
    }

    public override bool MemoryEquals(string binding, int value) => binding == "cfc0bit0"
        ? (Session.Memory.ReadField("wTmpcfc0") & Signal) == value : throw UnsupportedCommand(binding);

    public override void WriteMemory(string binding, int value)
    {
        switch (binding)
        {
            case "$ccab": Input.SetScreenTransitionsDisabled(checked((byte)value)); break;
            case "$cfc0": Session.Memory.SetField("wTmpcfc0", checked((byte)value)); break;
            default: throw UnsupportedCommand(binding);
        }
    }

    public override void SetMenuEnabled(bool enabled) => Input.SetMenuEnabled(Session.Link, enabled);
    public override void SetMusic(int music)
    {
        if (music == ResetMusic) music = Session.Sound.NativeRoomMusic;
        Session.Sound.SetNativeActiveMusic(music);
        PlaySound(music);
    }

    public override void RunNativeHandler(string handler)
    {
        const string puff = "jewelHelper_createPuff, $";
        if (handler == "CreatePuff") Session.Entities.TryCreatePuzzlePuff(Position);
        else if (handler.StartsWith(puff, StringComparison.Ordinal))
        {
            int offset = 2 * Convert.ToByte(handler[puff.Length..], 16);
            if (offset + 1 >= puffs.Length) throw UnsupportedCommand(handler);
            Session.Entities.TryCreatePuzzlePuff(new(puffs[offset + 1], puffs[offset]));
        }
        else if (handler == "jewelHelper_createMoldorm")
        {
            // a full enemy pool leaves the script waiting for a signal with no retry.
            Session.Entities.TrySpawnCountedEnemy(spawn[0], 0, new(spawn[2], spawn[1]), handler);
        }
        else throw UnsupportedCommand(handler);
    }
}
