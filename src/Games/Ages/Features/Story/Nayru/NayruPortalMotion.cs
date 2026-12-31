
namespace Oracles;

/// <summary>Nayru's native interaction substates 3–7, between her two imported scripts.</summary>
internal sealed class NayruPortalMotion(NayruIntroEventRecord data)
{
    internal int Substate { get; private set; }
    internal int Counter1 { get; private set; }
    private int _zFixed, _speedZ;
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal bool Active => Substate is >= 3 and <= 8;

    internal void Start() { Substate = 3; Counter1 = 0; _zFixed = _speedZ = 0; }
    internal void Clear() { Substate = Counter1 = _zFixed = _speedZ = 0; }

    /// <summary>Advance one admitted interaction visit; true installs the second source script.</summary>
    internal bool Advance(NpcCharacter actor, bool release, Action<int> animation, Action<int> sound)
    {
        switch (Substate)
        {
            case 3:
                if (!release) return false;
                Substate = 4;
                Counter1 = data.NayruPortalWait;
                actor.SetAnimationRate(1);
                break;
            case 4:
                if (--Counter1 != 0) break;
                Substate = 5;
                _speedZ = data.NayruAscentSpeedZ;
                animation(5);
                actor.SetAnimationRate(0);
                sound(SoundId.SndSwordSpin);
                break;
            case 5:
                // The native word addition wraps through zero at $8000.
                // Its ordinary below-ground return is the cliff handoff.
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0))
                {
                    var position = OracleObjectPosition.FromPixels(actor.Position);
                    actor.Position = new OracleObjectPosition(
                        (ushort)((data.NayruLandingY << 8) | (position.YFixed & 0xff)),
                        (ushort)((data.NayruLandingX << 8) | (position.XFixed & 0xff))).PrecisePosition;
                    _zFixed = data.NayruTransferZ;
                    Counter1 = data.NayruLandingDelay;
                    Substate = 6;
                }
                break;
            case 6:
                if (--Counter1 != 0) break;
                Substate = 7;
                _speedZ = data.NayruFallSpeedZ;
                break;
            case 7:
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, data.NayruFallGravity))
                {
                    Substate = 8;
                    actor.SetScriptDrawOffset(Vector2.Zero);
                    actor.SetAnimationRate(1);
                    sound(SoundId.SndSlash);
                    return true;
                }
                break;
            default: return false;
        }
        actor.SetScriptDrawOffset(new Vector2(0, _zFixed / 256.0f));
        return false;
    }
}
