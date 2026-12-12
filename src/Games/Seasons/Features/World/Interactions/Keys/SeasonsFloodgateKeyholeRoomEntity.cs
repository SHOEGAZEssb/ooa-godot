namespace Oracles;

// miscellaneous1.s: floodgateKeyhole. The child sets bit 7 after ss_end.
internal sealed class SeasonsFloodgateKeyholeRoomEntity(SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, NativeObjectInstruction source) : SeasonsKeyholeRoomEntity(session, source)
{
    internal const int Keyhole = 0x02;
    private const int RefreshShakeTicks = 4;

    protected override IReadOnlyList<CutsceneCommand> InitializeClosed() =>
        data.Program(Placement.Id, Placement.SubId, 0);

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "$d008" || value != CarriedObjectMotion.DirectionIndex(Vector2I.Right))
            throw UnsupportedCommand($"write {binding}=${value:x2}");
        Session.Link.Face(Vector2I.Right);
    }

    public override void RunNativeHandler(string handler)
    {
        const string spawn = "spawninteraction INTERAC_MISCELLANEOUS_1, ";
        if (!handler.StartsWith(spawn, StringComparison.Ordinal))
        {
            base.RunNativeHandler(handler);
            return;
        }
        var args = handler[spawn.Length..].Split(',', StringSplitOptions.TrimEntries);
        if (args.Length != 3 || Convert.ToByte(args[0].TrimStart('$'), 16) != SeasonsDamRoomEntity.Dam)
            throw UnsupportedCommand(handler);
        var position = new Vector2(Convert.ToByte(args[2].TrimStart('$'), 16), Convert.ToByte(args[1].TrimStart('$'), 16));
        Session.Entities.TryAllocateInteraction(() => new SeasonsDamRoomEntity(Session, position));
    }

    protected override void AdvanceOpening()
    {
        Session.Entities.BeginScreenShake(RefreshShakeTicks);
        if ((Session.Memory.ReadField("wTmpcfc0") & SeasonsDamRoomEntity.CompleteSignal) == 0) return;
        SetMusic(Session.Sound.NativeRoomMusic);
        Input.SetMenuDisabled(0);
        Input.SetDisabledObjects(0);
        PlaySound(SoundId.SndCtrlStopSfx);
        PlaySound(SoundId.SndSolvePuzzle);
        Finished = true;
    }
}
