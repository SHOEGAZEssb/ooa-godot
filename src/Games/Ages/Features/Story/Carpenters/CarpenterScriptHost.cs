
namespace Oracles;

internal sealed class CarpenterScriptHost(CarpenterEvent owner, CarpenterRoomEntity entity)
    : RoomCutsceneCommandHost, ICutsceneCommandHost
{
    public override RoomEventContext Context => owner.Context;
    public NpcCharacter Npc => entity.Npc;
    internal CutsceneCommandRunner Runner { get; set; } = null!;
    internal string LaneName => $"Carpenter{Npc.Record.SubId:x2}";
    internal bool ButtonSensitive { get; private set; }
    internal bool ButtonPressed { get; set; }
    private int _z;
    private int _speedZ;
    internal bool Departing { get; private set; }
    private bool _returnWarpRequested;

    public override void WriteObjectByte(string actor, int address, int value)
    {
        if (actor != "Carpenter" || address != 0x44 || value != 2)
            throw UnsupportedCommand($"write carpenter byte ${address:x2} = ${value:x2}");
        Departing = true;
        entity.NativeSlot[0x44] = 2;
        Npc.SetScriptButtonSensitive(false);
        Runner.Clear(); // native state $02 supersedes the suspended script.
    }

    internal void UpdateDeparture()
    {
        if (_returnWarpRequested) return; // the original actor waits for room reload.
        Npc.AdvanceAnimationUpdates(1);
        entity.NativeSlot[0x49] = ObjectAngle.Left;
        entity.NativeSlot[0x50] = owner.Database.Constant("departure-speed");
        Move(entity.NativeSlot[0x50], ObjectAngle.Left);
        Vector2 screenPosition = OracleObjectMath.NormalizeSourceScreenPosition(
            Context.Transitions.WorldToGameplayScreen(Npc.Position));
        if (!OracleObjectMath.IsInsideOriginalScreenBoundary(screenPosition))
        {
            _returnWarpRequested = owner.ReturnWorker(Npc.Record.SubId);
            if (!_returnWarpRequested) Npc.SetActive(false);
            return;
        }
        if (OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, owner.Database.Constant("departure-gravity")))
        {
            _speedZ = owner.Database.Constant("jump-speed");
            Context.Sound.PlaySound(owner.Database.Constant("jump-sound"));
        }
        PublishVerticalState();
    }

    internal void UpdateNative()
    {
        Npc.AnimateAsNpcOneUpdate(Context.Player);
        OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, owner.Database.Constant("gravity"));
        PublishVerticalState();
    }

    private void PublishVerticalState()
    {
        entity.NativeSlot.SetWord(0x4e, _z);
        entity.NativeSlot.SetWord(0x54, _speedZ);
        Npc.SetScriptDrawOffset(new(0, _z >> 8));
    }

    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Carpenter";
    public override void SetActorButtonSensitive(string actor)
    {
        ButtonSensitive = true;
        Npc.SetScriptButtonSensitive(true);
    }
    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        bool pressed = ButtonPressed;
        ButtonPressed = false;
        if (pressed) Context.Player.ApplyObjectInteractionGrace();
        return pressed;
    }
    public override void SetActorAnimation(string actor, int animation, string encodedAnimation) =>
        Npc.SetScriptAnimation(encodedAnimation);
    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) =>
        Npc.SetScriptAnimation(encodedAnimation);
    public override void MoveActorAtSpeed(string actor, int speed, int angle) => Move(speed, angle);

    private void Move(int speed, int angle)
    {
        Vector2 position = Npc.Position;
        Npc.SetStatePosition(NativeObjectMovement.ApplySpeed(Context.Entities.RuntimeState, ref position, speed, angle));
    }
    public override void SetInputEnabled(bool enabled) => owner.SetInputEnabled(enabled);
    public override void SetMenuEnabled(bool enabled) => owner.SetMenuEnabled(enabled);
    public override void SetDisabledObjects(int value)
    {
        if (value != 0) throw UnsupportedCommand($"set disabled objects ${value:x2}");
        owner.SetInputEnabled(true);
    }
    public override int ReadMemory(string binding)
    {
        if (binding == "SearchState") return owner.SearchState;
        if (binding == "Returned") return entity.Returned ? 1 : 0;
        if (binding.StartsWith("Global:", StringComparison.Ordinal) &&
            int.TryParse(binding.AsSpan(7), out int flag))
            return Context.Rooms.SaveData.HasGlobalFlag(flag) ? 1 : 0;
        throw UnsupportedCommand($"read carpenter memory '{binding}'");
    }
    public override void WriteMemory(string binding, int value)
    {
        if (binding != "SearchState") throw UnsupportedCommand($"write carpenter memory '{binding}'");
        owner.SearchState = value;
    }
    public override bool TextOptionEquals(int value)
    {
        if (!Context.TryTakeDialogueChoice(out int choice))
            throw UnsupportedCommand("read an absent carpenter dialogue choice");
        return choice == value;
    }
    public override void ShowText(int textId, string message)
    {
        if (textId is 0x2302 or 0x2304 or 0x2305) Context.ShowChoiceDialogue(message);
        else Context.ShowDialogue(message);
    }
    public override void RunNativeHandler(string handler)
    {
        if (handler == "Jump") { _speedZ = owner.Database.Constant("jump-speed"); PublishVerticalState(); }
        else if (handler == "EnableMenu") owner.SetMenuEnabled(true);
        else if (handler == "FaceLink")
        {
            Vector2 target = Context.Entities.ActiveScentSeedTarget() ?? Context.Player.Position;
            int direction = ((OracleObjectMovement.Shared.RelativeAngle(Npc.Position, target) + 4) & ObjectAngle.CardinalMask) >> 3;
            Npc.SetScriptAnimation(owner.Database.FacingAnimation(direction));
        }
        else if (handler.StartsWith("BuildColumn:", StringComparison.Ordinal) &&
            int.TryParse(handler.AsSpan(12), System.Globalization.NumberStyles.HexNumber, null, out int position))
            owner.BuildColumn(position);
        else throw UnsupportedCommand($"run carpenter helper '{handler}'");
    }
    public override void ScriptEnded()
    {
        Npc.SetScriptButtonSensitive(false);
        if (!Departing) Npc.SetActive(false);
    }
}
