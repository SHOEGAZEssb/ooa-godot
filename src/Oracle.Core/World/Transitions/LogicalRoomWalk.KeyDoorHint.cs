namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<ushort, NativeTextbox?>? _findKeyDoorHint;
    public NativeTextbox? KeyDoorHint { get; private set; }

    public void EnableKeyDoorHints(Func<ushort, NativeTextbox?> find) => _findKeyDoorHint = find;

    private void OpenKeyDoorHint(ushort text)
    {
        if (_findKeyDoorHint?.Invoke(text) is not { } box)
            return;
        KeyDoorHint = box;
        box.Open();
        ControlsLocked = true;
        PoseAngle = 0xff;
    }

    private bool TickKeyDoorHint(byte pressed, int frame)
    {
        if (KeyDoorHint is not { } box)
            return false;
        ControlsLocked = true;
        PoseAngle = 0xff;
        box.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
        if (!box.IsOpen)
            KeyDoorHint = null;
        return true;
    }
}
