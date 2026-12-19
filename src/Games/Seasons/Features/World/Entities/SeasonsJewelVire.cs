namespace Oracles;

// vire.s: INTERAC $e3 flies out of the chest and hands the pickup back to $90:$07.
internal sealed class SeasonsJewelVire : NativeNpcRoomEntity
{
    private const int Substate = 0x45, Rising = 0, Speaking = 1, Departing = 2, SpawnJewel = 3;
    private const int RiseSpeed = -0x200, DepartureSpeed = -0x400, HoverZ = -32, DepartureZ = -80;
    private const int HoverPeriod = 8, JewelY = 0x7c, JewelX = 0x78, PuffY = 0x78;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private readonly byte[] _hover;

    internal SeasonsJewelVire(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, OracleRoomData room,
        NativeObjectInstruction source) : base(data.Create(source, room, session.World.SpritePalettes), session.Memory,
            session.Link, index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _source = source;
        _hover = data.NativeTable("vire-hover");
    }

    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        WriteByte(0x40, ReadByte(0x40) | 0x80);
        SetSpeedZ(RiseSpeed);
        Script = new VireScriptHost(this, _session, _data);
        _session.Sound.PlayNativeSound(SoundId.SndBeam2);
        SetAnimation(0);
        Npc.SetScriptVisible(true);
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return false;
    }

    private sealed class VireScriptHost(SeasonsJewelVire actor, SeasonsGameplaySession session, SeasonsTalkNpcDatabase data)
        : SeasonsTalkNpcScriptHost(actor, session, data, data.Program(SeasonsInteractionId.Vire, 0, 0))
    {
        public override void ScriptEnded()
        {
            Owner.WriteByte(Substate, Departing);
            Session.Sound.PlayNativeSound(SoundId.SndSwordSlash);
            Owner.SetSpeedZ(DepartureSpeed);
        }
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (ReadByte(Substate))
        {
            case Rising:
                AdvanceScriptedJump(0);
                if (Height < HoverZ)
                {
                    WriteByte(Substate, Speaking);
                    Script!.SetMusic(SeasonsSoundId.MusGreatMoblin);
                    SetAnimation(1);
                }
                break;
            case Speaking:
                // b4.s:seasonsFunc_0a_71ce runs even while text blocks the interpreter.
                if (_session.FrameCounter % HoverPeriod == 0)
                {
                    WriteByte(0x4f, Height + _hover[_session.FrameCounter / HoverPeriod % _hover.Length]);
                    Npc.SetScriptDrawOffset(new(0, Height));
                }
                Script!.AdvanceObjectUpdate(frame.Player);
                if (ReadByte(Substate) == Departing) goto case Departing;
                break;
            case Departing:
                AdvanceScriptedJump(0);
                if (Height >= DepartureZ) break;
                Script!.SetMusic(_session.Sound.NativeRoomMusic);
                _session.Memory.SetField("wMenuDisabled", 0);
                _session.DisabledObjects = 0;
                WriteByte(Substate, SpawnJewel);
                goto case SpawnJewel;
            case SpawnJewel:
                // retry only the helper. The second allocation is an optional puff.
                if (_session.Entities.TryAllocateInteraction(() => new SeasonsPyramidJewelHelper(_session, _data,
                    _source with { Id = SeasonsInteractionId.JewelHelper, SubId = SeasonsPyramidJewelHelper.Jewel,
                        X = JewelX, Y = JewelY }, _session.Room)) is null) return true;
                _session.Entities.TryCreatePuzzlePuff(new(JewelX, PuffY));
                Delete();
                return true;
        }
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return true;
    }

    private int Height => unchecked((sbyte)ReadByte(0x4f));
}
