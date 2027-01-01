using static Oracles.SeasonsInteractionId;
using static Oracles.SeasonsMoblinHouse;

namespace Oracles;

// kingMoblin.s and moblin.s use the same actors outside, with separate escape and trap poses.
internal sealed class SeasonsHouseMoblin : NativeNpcRoomEntity
{
    private const int Phase = 0x45, Delay = 0x46, RelatedPage = 0x57, Waiting = 0x76, FreezePose = 0x77;
    private const int WorkerText = 0x3801, CenterX = 0x50, Footstep = 0x70;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly OracleRoomData _room;
    private readonly NativeObjectInstruction _source;
    private OracleRuntimeState Memory => _session.Memory;
    private bool King => _source.Id == KingMoblin;
    private bool Inside => _source.SubId < (King ? 1 : 2);
    private int SignalValue => Memory.ReadField(HouseSignal);

    internal SeasonsHouseMoblin(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, OracleRoomData room,
        NativeObjectInstruction source)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _room = room;
        _source = source;
    }

    private void Show(int priority)
    {
        WriteByte(0x5a, priority);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(priority));
        Npc.SetScriptVisible(true);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (King) WriteByte(0x5d, 0x80);
        if (!Inside)
        {
            Npc.SetBlocksLink(false);
            if (!King && _source.SubId == 3) SetAnimation(2);
            Show(King || _source.SubId == 3 ? 0x80 : 0x82);
            return false;
        }
        if (!King)
        {
            if (_source.SubId == 1) Show(0x81);
            else Npc.SetScriptVisible(true);
            Script = new HouseScript(this, _session, _data, _source.SubId == 0 ? "script73f3" : "script73f6");
            return true;
        }
        if (!_session.Save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed))
        {
            Delete();
            return false;
        }
        _session.Save.SetGlobalFlag(SeasonsGlobalFlag.VisitedMoblinHouse);
        string program = (_session.Save.GetRoomFlags(_room.Group, _room.Id) & DamageMask) switch
        {
            0 => "script73ab", DamageMask => "script73bf", _ => "script73b5"
        };
        Script = new HouseScript(this, _session, _data, program);
        var worker = _session.Entities.TryAllocateInteraction(() => new SeasonsHouseMoblin(_session, _data, _room,
            _source with { Id = Moblin, SubId = 1, Y = 0, X = 0 }));
        if (worker != null) WriteByte(RelatedPage, 0xd0 + _session.Entities.InteractionSlots.RequireIndex(worker));
        SpawnBomb();
        _session.Entities.ParseNativeObjectStream("objectData7ea0");
        Show(0x83);
        Memory.SetField(HouseSignal, 0);
        Memory.SetField(Departures, 0);
        return true;
    }

    private void SpawnBomb()
    {
        var source = _source with { Id = MoblinBomb, Y = ReadByte(0x4b) + 12, X = ReadByte(0x4d) + 2 };
        var bomb = _session.Entities.TryAllocateInteraction(() => new CarriedBomb(_session, _data, _room, source));
        bomb?.WriteByte(RelatedPage, ReadByte(RelatedPage));
    }

    internal override bool TryNativeTalk(NpcInteractionTarget target)
    {
        if (King || _source.SubId != 1) return false;
        WriteByte(0x71, 1);
        target.Begin();
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Inside) { Outside(); return true; }
        if (ReadByte(Phase) != 0)
        {
            if (King) TrapKing(frame.Player);
            else TrapGuard(frame.Player);
            return true;
        }
        if (SignalValue == Dismiss) { Delete(); return true; }
        if (SignalValue != Trap) return false;
        WriteByte(Phase, 1);
        if (King)
        {
            WriteByte(Waiting, 0);
            _session.Sound.PlayNativeSound(SeasonsSoundId.MusGreatMoblin);
            Npc.AnimateAsNpcOneUpdate(frame.Player);
        }
        else ApproachLink(frame.Player);
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if (!King)
        {
            if (_source.SubId == 0) { Npc.FaceLinkAndAnimateOneUpdate(frame.Player); return; }
            if (ReadByte(0x47) != 0) Npc.AdvanceAnimationUpdates(1);
            if (ReadByte(0x71) != 0)
            {
                WriteByte(0x71, 0);
                Script!.ShowText(WorkerText, Text(WorkerText));
            }
        }
        // both the king and the carrier separate Link after animating, keeping their fixed draw priority.
        Npc.AdvanceAnimationUpdates(1);
        Npc.PreventPlayerPassing(frame.Player);
        if (!King) return;
        bool ready = Npc.CurrentAnimationParameter == 0xff;
        if (ready == (ReadByte(Waiting) != 0)) return;
        WriteByte(Waiting, ready ? 1 : 0);
        if (ready) Memory.SetField("wTmpcfc0", 1);
        else SpawnBomb();
    }

    private void Outside()
    {
        Npc.AdvanceAnimationUpdates(1);
        if (_source.SubId == (King ? 2 : 3))
        {
            if (SignalValue == Dismiss) Delete();
            return;
        }
        if (ReadByte(Phase) == 0)
        {
            if (Countdown())
            {
                WriteByte(0x50, ObjectSpeed.Speed200);
                WriteByte(Phase, 1);
            }
            return;
        }
        Npc.AdvanceAnimationUpdates(1);
        PlayFootstep();
        Move(ReadByte(0x50), ReadByte(0x49));
        if (!OracleObjectMath.IsInsideOriginalScreenBoundary(Npc.Position)) Delete();
    }

    private bool Countdown()
    {
        WriteByte(Delay, ReadByte(Delay) - 1);
        return ReadByte(Delay) == 0;
    }

    private void PlayFootstep()
    {
        if (Npc.CurrentAnimationParameter != Footstep) return;
        Npc.ConsumeAnimationParameter();
        _session.Sound.PlaySound(SoundId.SndDoorClose);
    }

    private void TrapKing(Player player)
    {
        if (ReadByte(Waiting) == 0)
        {
            WriteByte(Waiting, 1);
            _session.Entities.TryCreateInteractionEntity(new ExclamationMarkSpawn(Npc.Position + new Vector2(0, -32),
                Duration: 80, PlaySound: false));
            Script = new HouseScript(this, _session, _data, "kingMoblin_trapLinkInBombedHouse");
            return;
        }
        Script!.AdvanceObjectUpdate(player);
        if (Finished) return;
        Npc.ClearFixedDrawPriority();
        Npc.UpdateDrawPriority(player, withTerrainEffects: true);
        if (ReadByte(FreezePose) != 0) return;
        Npc.AdvanceAnimationUpdates(2);
        PlayFootstep();
    }

    private void ApproachLink(Player player)
    {
        const int steps = 32;
        WriteByte(Delay, steps);
        Component(0x50, (int)player.Position.Y - ReadByte(0x4b));
        Component(0x52, (int)player.Position.X + (_source.SubId == 0 ? -12 : 12) - ReadByte(0x4d));
        int angle = OracleObjectMovement.Shared.RelativeAngle(Npc.Position, player.Position);
        SeasonsTalkNpcScriptHost.SetAngleAndAnimation(this, angle);
        WriteByte(0x48, ((angle + 4) & ObjectAngle.Mask) / ObjectAngle.Right);
        void Component(int offset, int delta)
        {
            int speed = (sbyte)delta * 256 / steps;
            WriteByte(offset, speed & 255);
            WriteByte(offset + 1, (speed >> 8) & 255);
        }
    }

    private void TrapGuard(Player player)
    {
        int departures = Memory.ReadField(Departures);
        switch (ReadByte(Phase))
        {
            case 1:
                Npc.AdvanceAnimationUpdates(2);
                if (!Countdown())
                {
                    Npc.Position += new Vector2(Component(0x52), Component(0x50));
                    return;
                }
                player.RequestMoblinCapture(_data.NativeTable("house-link-animations"), _session.Entities);
                WriteByte(Phase, 2);
                break;
            case 2:
                if (departures == 0) { Npc.FaceLinkAndAnimateOneUpdate(player); return; }
                WriteByte(Phase, 3);
                SetAnimation(11 + _source.SubId);
                break;
            case 3:
                Npc.AdvanceAnimationUpdates(1);
                if (Npc.CurrentAnimationParameter == 0xff) WriteByte(Phase, 4);
                break;
            case 4:
                if (departures != _source.SubId + 1) { Npc.FaceLinkAndAnimateOneUpdate(player); return; }
                WriteByte(0x50, ObjectSpeed.Speed100);
                if (ReadByte(0x4d) == CenterX) { RunDown(); return; }
                WriteByte(Phase, 5);
                SeasonsTalkNpcScriptHost.SetAngleAndAnimation(this, ReadByte(0x4d) < CenterX ? ObjectAngle.Right : ObjectAngle.Left);
                break;
            case 5:
                Move(ReadByte(0x50), ReadByte(0x49));
                if (ReadByte(0x4d) == CenterX) { WriteByte(Phase, 6); WriteByte(Delay, 5); }
                Npc.AdvanceAnimationUpdates(2);
                break;
            case 6:
                if (Countdown()) RunDown();
                else Npc.AdvanceAnimationUpdates(1);
                break;
            case 7:
                Npc.AdvanceAnimationUpdates(2);
                Move(ReadByte(0x50), ReadByte(0x49));
                if (OracleObjectMath.IsInsideOriginalScreenBoundary(Npc.Position)) return;
                Memory.SetField(Departures, (byte)(_source.SubId + 2));
                Delete();
                break;
        }
        float Component(int offset) => (short)(ReadByte(offset) | (ReadByte(offset + 1) << 8)) / 256f;
        void RunDown()
        {
            WriteByte(Phase, 7);
            SeasonsTalkNpcScriptHost.SetAngleAndAnimation(this, ObjectAngle.Down);
        }
    }

    private sealed class HouseScript(SeasonsHouseMoblin actor, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(actor, session, data, data.Program(program))
    {
        public override void WriteMemory(string binding, int value)
        {
            if (binding == "$cfd1") Session.Memory.SetField(Departures, (byte)value);
            else base.WriteMemory(binding, value);
        }

        public override void WriteObjectByte(string name, int address, int value)
        {
            if (address == 0x5a) actor.Show(value);
            else base.WriteObjectByte(name, address, value);
        }

        public override void RunNativeHandler(string handler)
        {
            if (handler != "asm15 scriptHelp.kingMoblin_func_61eb") { base.RunNativeHandler(handler); return; }
            Owner.SetAnimation(1);
            SetActorCoordinates("Self", 0x30, 0x78);
        }
    }

    private sealed class CarriedBomb(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, OracleRoomData room,
        NativeObjectInstruction source)
        : NativeNpcRoomEntity(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            Npc.SetBlocksLink(false);
            Npc.SetScriptVisible(true);
            Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x83));
            return false;
        }

        protected override void AdvanceNpc(RoomEntityFrame frame)
        {
            var memory = session.Memory;
            if (memory.ReadField(HouseSignal) == Dismiss) { Delete(); return; }
            int bits = memory.ReadField("wTmpcfc0");
            switch (ReadByte(Phase))
            {
                case 0:
                    if (memory.ReadField(HouseSignal) == Trap) return;
                    Npc.AdvanceAnimationUpdates(1);
                    if ((bits & 2) == 0) return;
                    WriteByte(Phase, 1);
                    Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x81));
                    break;
                case 1:
                    if ((bits & 8) != 0)
                    {
                        WriteByte(Phase, 2);
                        SetSpeedZ(-0x180);
                    }
                    break;
                case 2:
                    if (AdvanceScriptedJump(0x20)) Delete();
                    else Move(ObjectSpeed.Speed80, ObjectAngle.Down);
                    return;
            }
            int page = ReadByte(RelatedPage) << 8;
            Npc.Position = new((memory.ReadWramByte(page + 0x4d) + 1) & 255, (memory.ReadWramByte(page + 0x4b) + 3) & 255);
        }
    }
}
