using static Oracles.SeasonsInteractionId;

namespace Oracles;

internal sealed class SeasonsZeldaRescueActor : NativeNpcRoomEntity
{
    private const int MovementCounter = 0x47, Palette = 0x5c, ImpaPause = 0x7d;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsZeldaRescueActor(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        Npc.SetBlocksLink(false);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var actor = Npc.Record;
        string program = (actor.Id, actor.SubId, actor.Var03) switch
        {
            (KingMoblin, 5, _) => "script73d8",
            (Zelda, 6, _) => "script5fee",
            (RescueImpa, 3, _) => "zeldaNPCScript_ba_subid3",
            (Moblin, 6, 0) => "script7443",
            (Moblin, 6, 1) => "script7456",
            (Moblin, 5, 2 or 3) => "script7469",
            _ => throw new NotSupportedException($"zeldaKidnappedRoom.s: child ${actor.Id:x2}:${actor.SubId:x2} var03 ${actor.Var03:x2}.")
        };
        Script = new ActorScript(this, _session, _data, program);
        Npc.SetScriptVisible(true);
        if (actor.Id == Moblin)
        {
            var poses = _data.NativeTable("rescue-poses");
            WriteByte(Palette, poses[actor.Var03 * 2]);
            SetAnimation(poses[actor.Var03 * 2 + 1]);
            Npc.AnimateAsNpcOneUpdate(frame.Player);
            return false;
        }
        if (actor.Id == KingMoblin)
        {
            _session.Memory.SetField("wLoadedTreeGfxIndex", 1);
            _session.Memory.SetField("wInteractionIDToLoadExtraGfx", KingMoblin);
            _session.Memory.SetWramByte(0xcc1e, (byte)actor.SubId);
        }
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(actor.Id == Zelda ? 0x82 : 0x81));
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if (Npc.Record.Id == Moblin) Npc.AnimateAsNpcOneUpdate(frame.Player);
        else if (Npc.Record.Id != RescueImpa || ReadByte(ImpaPause) == 0)
        {
            if (Npc.Record.Id == KingMoblin && ReadByte(MovementCounter) != 0 && (frame.Counter & 15) == 0)
                _session.Sound.PlaySound(SoundId.SndDoorClose);
            Npc.AdvanceAnimationUpdates(1);
        }
    }

    private sealed class ActorScript(NativeNpcRoomEntity actor, SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, string program)
        : SeasonsTalkNpcScriptHost(actor, session, data, data.Program(program))
    {
        public override void RunNativeHandler(string handler)
        {
            (int id, int subId) = handler switch
            {
                "asm15 scriptHelp.moblin_spawnSwordMaskedMoblin" => (EnemyId.SwordMaskedMoblin, 0),
                "asm15 scriptHelp.moblin_spawnMaskedMoblin" => (EnemyId.MaskedMoblin, 1),
                _ => throw UnsupportedCommand(handler)
            };
            Entities.TrySpawnCountedEnemy(id, subId, Owner.Npc.Position, handler);
        }
    }
}
