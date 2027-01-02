namespace Oracles;

// Captain and smithy use the shared script/NPC state, with their original
// saved progression byte and a palette thread owned independently of wait.
internal sealed class SeasonsPirateScriptHost : SeasonsTalkNpcScriptHost
{
    private readonly NativePaletteTransitionOwner _palette;
    internal SeasonsPirateScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands) : base(owner, session, data, commands)
        => _palette = new(session.Transitions);

    internal void AdvancePalette() => _palette.Advance();
    internal void CancelPalette() => _palette.Cancel();

    public override void WriteMemory(string binding, int value)
    {
        if (binding == "wTalkedToPirationCaptainState")
        {
            if (Session.Save.WriteField(binding, checked((byte)value))) Session.Save.CommitInventoryChange();
            return;
        }
        base.WriteMemory(binding, value);
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "asm15 fadeoutToWhite": _palette.WhiteFade(true); return;
            case "asm15 fadeinFromWhite": _palette.WhiteFade(false); return;
            case "asm15 scriptHelp.headToPirateShip":
                Session.Save.SetGlobalFlag(SeasonsGlobalFlag.PiratesLeftForShip);
                Session.Transitions.RequestNativeFadeOutWarp(new(Session.Rooms.ActiveGroup, Session.RoomId, 0, 0,
                    0, 1, 0x74, 0x42, 0, 0, DirectFadeOut: true, NativeSource: "scriptHelp.headToPirateShip"));
                Session.Sound.PlayNativeSound(SoundId.SndTeleport);
                return;
        }
        base.RunNativeHandler(handler);
    }
}
