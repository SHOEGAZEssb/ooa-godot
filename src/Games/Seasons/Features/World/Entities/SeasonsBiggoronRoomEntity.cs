namespace Oracles;

// biggoron.s sets the always-update bit in state zero. The first script visit is in state one.
internal sealed class SeasonsBiggoronRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
    NativeObjectInstruction source, OracleRoomData room) : SeasonsSecretRewardRoomEntity(session, data, source, room),
    IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    public override bool UpdatesDuringDialogue => Initialized;
    public override bool UpdatesDuringRoomEntityFreeze => Initialized;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int enabled = 0x40, alwaysUpdate = 0x80, visible = 0x5a, behindLink = 0x82;
        WriteByte(enabled, ReadByte(enabled) | alwaysUpdate);
        WriteByte(visible, behindLink);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(behindLink));
        // the script sets the hitbox on its first visit, after graphics initialization.
        Npc.SetCollisionRadii(0, 0);
        Npc.SetBlocksLink(false);
        Npc.SetScriptVisible(true);
        SetHighTextIndex(SeasonsTalkNpcDatabase.TradePage);
        Script = new BiggoronScriptHost(this, _session, _data, _data.Program(Npc.Record.Id, Npc.Record.SubId, 0));
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.AdvanceAnimationUpdates(1);
        Script!.AdvanceObjectUpdate(frame.Player);
        return true;
    }

    private sealed class BiggoronScriptHost(SeasonsBiggoronRoomEntity actor, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands)
        : SeasonsUpgradeSecretScriptHost(actor, session, data, commands)
    {
        public override void RunNativeHandler(string handler)
        {
            const string loadAnimation = "asm15 scriptHelp.biggoron_loadAnimationData, $";
            const int soupGiven = 0x7f;
            switch (handler)
            {
                case var load when load.StartsWith(loadAnimation, StringComparison.Ordinal):
                    Session.Room.LoadAnimationData(Convert.ToByte(load[loadAnimation.Length..], 16));
                    return;
                case "asm15 scriptHelp.biggoron_checkSoupGiven":
                    Owner.WriteByte(soupGiven, SeasonsNpcStoryState.BiggoronHealed(Session.Save));
                    return;
                case "asm15 scriptHelp.biggoron_createSparkleAtLink":
                    ((SeasonsBiggoronRoomEntity)Owner).CreateSparkle(Session.Link.Position);
                    return;
                default:
                    base.RunNativeHandler(handler);
                    return;
            }
        }
    }
}
