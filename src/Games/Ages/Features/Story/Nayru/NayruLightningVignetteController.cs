
namespace Oracles;

/// <summary>INTERAC_MISCELLANEOUS_1 $6b:$05: original storm script, then its native lightning counter.</summary>
internal sealed class NayruLightningVignetteController : NativeLogicOnlyRoomEntity
{
    private readonly RoomEventContext _context;
    private readonly NayruIntroEventDatabase _data;
    private readonly Action<Vector2, int?> _spawnLightning;
    private CutsceneCommandRunner _runner = null!;

    internal NayruLightningVignetteController(RoomEventContext context, NativeObjectInstruction instruction,
        NayruIntroEventDatabase data, Action<Vector2, int?> spawnLightning)
        : base(NpcCharacter.CreateLogicOnly(context.Rooms.CurrentRoom, instruction), context.Entities.RuntimeState, context.Player)
    {
        _context = context;
        _data = data;
        _spawnLightning = spawnLightning;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _runner = new(new ScriptHost(_context, this), Npc.NativeState);
        _runner.Start(_data.VignetteLightningCommands);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(0x45) == 0)
        {
            _runner.AdvanceFrame();
            if (_runner.Active) return true;
            WriteByte(0x45, 1);
            WriteByte(0x46, 1);
            WriteByte(0x47, 0);
        }

        int counter = (ReadByte(0x46) - 1) & 0xff;
        WriteByte(0x46, counter);
        if (counter != 0) return true;
        WriteByte(0x46, _data.LightningVignetteInterval);
        int index = ReadByte(0x47);
        if (index == _data.LightningVignetteStrikes.Count)
        {
            _context.Entities.RuntimeState.SetWramByte(0xcfd1, 3);
            Delete();
            return true;
        }
        WriteByte(0x47, index + 1);
        _spawnLightning(_data.LightningVignetteStrikes[index], 1);
        return true;
    }

    private sealed class ScriptHost(RoomEventContext context, NayruLightningVignetteController owner) : RoomCutsceneCommandHost
    {
        public override RoomEventContext Context => context;
        public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Self";
        public override void WriteObjectByte(string actor, int address, int value)
        {
            if (actor != "Self") throw UnsupportedCommand(actor);
            owner.WriteByte(address, value);
        }
        public override bool GateOpen(string gate) => gate == "PaletteDone"
            ? !context.Transitions.NativePaletteFadeActive : throw UnsupportedCommand(gate);
        public override void WriteMemory(string binding, int value)
        {
            if (binding != "VignetteSignal") throw UnsupportedCommand(binding);
            context.Entities.RuntimeState.SetWramByte(0xcfd1, (byte)value);
        }
        public override void RunNativeHandler(string handler)
        {
            if (handler == "RestartSound")
            {
                context.Sound.RestartSound();
                return;
            }
            string[] fields = handler.Split(':');
            if (fields.Length != 2 || !int.TryParse(fields[1], out int speed)) throw UnsupportedCommand(handler);
            switch (fields[0])
            {
                case "DarkenRoom": context.Transitions.BeginNativeRoomDarkening(-16, speed); break;
                case "BrightenRoom": context.Transitions.BeginNativeRoomBrightening(speed); break;
                default: throw UnsupportedCommand(handler);
            }
        }
        public override void ScriptEnded() { }
    }
}
