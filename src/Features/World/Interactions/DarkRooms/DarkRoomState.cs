
namespace Oracles;

/// <summary>
/// The room-local wNumTorchesLit count and palette-thread state shared by one
/// PART_DARK_ROOM_HANDLER and its generated PART_LIGHTABLE_TORCH children.
/// </summary>
internal sealed class DarkRoomState : LightableTorchState
{
    private readonly OracleRoomData _room;
    private int _fadeOffset;
    private int _fadeDirection;
    internal int Parameter { get; private set; }
    internal int RenderedOffset => _fadeOffset;
    internal bool FadeActive { get; private set; }

    internal DarkRoomState(OracleRoomData room, LightableTorchDatabase data, bool transitionOwnsPalette = false,
        int? initialParameter = null)
    {
        _room = room;
        Parameter = initialParameter ?? data.FullDarkParameter;
        _fadeOffset = SignedParameter(Parameter);
        // screenTransitionState0/3 owns the initial palette during room entry.
        if (!transitionOwnsPalette) _room.SetTemporaryBackgroundPaletteOffset(_fadeOffset);
    }

    internal void BeginBrighten(int targetParameter) => BeginFade(targetParameter, 1);
    internal void BeginDarken(int targetParameter) => BeginFade(targetParameter, -1);

    internal void AdvanceFade()
    {
        if (!FadeActive)
            return;
        int target = SignedParameter(Parameter);
        // darkenRoom and brightenRoom both select a palette speed of one.
        int candidate = _fadeOffset + _fadeDirection;
        // paletteFadeHandler06 publishes the target in Seasons. Ages stops
        // before writing it, leaving the last uploaded colour on screen.
        bool finished = _fadeDirection > 0
            ? candidate > target || candidate == target && OracleAssetPack.GameFor(_room.AssetRoot) == OracleGame.Ages
            : candidate < target;
        if (finished)
        {
            FadeActive = false;
            return;
        }
        _fadeOffset = candidate;
        _room.SetTemporaryBackgroundPaletteOffset(_fadeOffset);
    }

    private void BeginFade(int targetParameter, int direction)
    {
        if (targetParameter is < 0 or > 0xff || direction is not (-1 or 1))
            throw new ArgumentOutOfRangeException(nameof(targetParameter));
        // _setDarkeningVariables starts from the previous parameter, not the
        // last rendered offset, then immediately stores the new target.
        _fadeOffset = SignedParameter(Parameter);
        Parameter = targetParameter;
        _fadeDirection = direction;
        FadeActive = true;
    }

    private static int SignedParameter(int parameter) => unchecked((sbyte)(byte)parameter);
}
