
namespace Oracles;

// object_code/seasons/specialObjects/linkInCutscene.s: linkCutscene1/2.
internal sealed class SeasonsOpeningLink(SeasonsGameplaySession session)
{
    private int _mode = -1, _state, _counter, _z, _speedZ;
    internal bool Active => _mode >= 0;
    internal int State => _state;
    internal int Z => _z;
    private Player Link => session.Link;
    private SeasonsOpeningActor? Din => session.Actors.FirstOrDefault(actor => actor is { Id: 0x4e, Subid: 6 });
    internal void Begin(bool dance)
    {
        Link.BeginCutsceneControl(owner: this); Link.Show();
        _mode = dance ? 1 : 2; _state = -1; _z = _speedZ = 0;
    }
    internal void End()
    {
        _mode = -1; Link.SetCutsceneSpriteFrame(null); Link.SetCutsceneDrawZFixed(0);
        Link.EndCutsceneControl(owner: this);
    }
    private LinkNativeAnimationDatabase Animations => LinkNativeAnimationDatabase.For(SeasonsGameContent.AssetRoot);

    private void SetAnimation(int animation)
    {
        Animations.SetSpecialObject(session.Memory, SpecialObjectId.LinkCutscene, animation);
        PublishSprite();
    }

    private void Animate()
    {
        Animations.Animate(session.Memory);
        PublishSprite();
    }

    private void PublishSprite()
    {
        int animation = session.Memory.ReadWramByte(0xd030);
        int direction = session.Memory.ReadWramByte(0xd008);
        var frames = session.OpeningData.LinkFrames(animation, direction);
        int frame = Animations.SpecialObjectFrameIndex(session.Memory, SpecialObjectId.LinkCutscene, animation, frames.Length);
        Link.SetCutsceneSpriteFrame(frames[frame]);
    }
    private bool Tick() { _counter = (_counter - 1) & 0xff; return _counter == 0; }
    private bool Gravity(int acceleration, bool cap = false)
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, acceleration);
        if (cap && _speedZ >= 0x300) _speedZ = 0x300;
        Link.SetCutsceneDrawZFixed(_z); return landed;
    }
    private void Move(int speed, int angle) => Link.SetScriptedPosition(
        NativeObjectMovement.ApplySpeed(session.Memory, OracleObjectPosition.FromPixels(Link.PrecisePosition), speed, angle).PrecisePosition);
    private void BeginJitter()
    {
        _counter = 0x14;
        // seasonsFunc_06_7025 saves xh in the live xl byte, not private scratch.
        int x = OracleObjectPosition.HighByte(Link.PrecisePosition.X);
        Link.SetScriptedPosition(new(x + x / 256.0f, Link.PrecisePosition.Y));
        _state++;
    }

    private void Jitter()
    {
        int baseX = Mathf.FloorToInt(Link.PrecisePosition.X * 256) & 0xff;
        Link.SetScriptedCoordinateHigh(true, (baseX + (session.Random.Next().Value & 0xf) - 8) & 0xff);
    }
    private void DanceAnimation()
    {
        SetAnimation(7); Din?.SetAnimation(8);
    }
    private void AnimatePair() { Animate(); Din?.Node.AdvanceAnimationUpdates(1); }
    internal void AdvanceFrame()
    {
        if (_state == -1)
        {
            _state = 0;
            // linkCutscene1 state zero only initializes OAM; its first pose comes later.
            if (_mode == 1) return;
            SetAnimation(9);
        }
        if (_mode == 2) { Wake(); return; }
        switch (_state)
        {
            case 0:
                if (session.Signal(0) != 0) return;
                _state++; _counter = 0xaa; Link.Face(Vector2I.Up);
                Link.SetScriptedCoordinateHigh(horizontal: true, 0x50);
                Link.SetScriptedCoordinateHigh(horizontal: false, 0x30);
                if (Din is { } din) din.Node.Position = new(0x60, 0x30);
                DanceAnimation(); break;
            case 1:
                if (!Tick()) { AnimatePair(); return; }
                _counter = 0x1e; _state++; DanceAnimation(); break;
            case 2:
                if (!Tick()) return;
                _counter = 0x28; _state++; SetAnimation(0x10); Din?.SetAnimation(0x0d); break;
            case 3:
                if (!Tick()) return;
                _counter = 0x3c; _state++; session.ShowText(0x0c17); break;
            case 4:
                if (session.Dialogue.IsOpen || !Tick()) return;
                _counter = 0x96; _state++; DanceAnimation(); break;
            case 5:
                if (!Tick()) { AnimatePair(); return; }
                session.Signal(0, 2); _state++; break;
            case 6:
                if (session.Signal(0) != 3) { AnimatePair(); return; }
                DanceAnimation(); _state++; break;
            case 7:
                if (session.Signal(0) != 4) return;
                _state++; _counter = 0x5a; Link.Face(Vector2I.Left); SetAnimation(0); break;
            case 8:
                if (!Tick()) return;
                _counter = 0x12; _state++; break;
            case 9:
                if (!Tick()) { Link.SetScriptedCoordinateHigh(true, ((int)Link.Position.X - 1) & 0xff); Animate(); return; }
                _counter = 0x46; _state++; SetAnimation(0); break;
            case 10:
                if (!Tick()) return;
                session.Signal(0, 5); _state++; break;
            case 11:
                if ((session.Signal(1) & 0x40) == 0) return;
                BeginJitter(); break;
            case 12:
                if (!Tick()) { Jitter(); return; }
                Link.SetScriptedCoordinateHigh(true, 0x40); _speedZ = -0x180; SetAnimation(8); _state++; break;
            case 13:
                Move(0x50, 0x0e);
                if (!Gravity(0x20)) return;
                _state++; _counter = 0x28; SetAnimation(0x14); break;
            case 14:
                if (!Tick()) return;
                session.Signal(0, 7); _state++; break;
            case 15:
                if (session.Signal(0) != 9) return;
                _state++; _speedZ = -0x210; Link.Face(Vector2I.Down); SetAnimation(0x0a); session.Sound.PlaySound(SoundId.SndJump); break;
            case 16:
                Animate();
                if (!Gravity(0x20)) return;
                _state++; _counter = 0x1e; Link.Face(Vector2I.Up); SetAnimation(0); break;
            case 17:
                if (!Tick()) return;
                _state++; _counter = 0x19; break;
            case 18:
                Animate(); Move(0x50, 2);
                if (!Tick()) return;
                BeginJitter(); break;
            case 19:
                if (!Tick()) { Jitter(); return; }
                _state++; Link.Face(Vector2I.Up); SetAnimation(8); session.Memory.SetField("wScrollMode", 0); break;
            case 20:
                Animate(); Move(0x78, 0x19); Move(0x78, 0x19);
                if (OracleObjectMath.IsInsideOriginalScreenBoundary(session.Transitions.WorldToGameplayScreen(Link.Position))) return;
                session.Signal(0, 0x0a); _state++; break;
        }
    }
    private void Wake()
    {
        switch (_state)
        {
            case 0:
                if (session.Signal(0) != 1) return;
                Animate();
                if (session.Memory.ReadWramByte(0xd021) != 0xff) return;
                _state++; _speedZ = -0x210; Link.Face(Vector2I.Down); SetAnimation(0x0a); session.Sound.PlaySound(SoundId.SndJump);
                goto case 1;
            case 1:
                Animate();
                if (!Gravity(0x20, cap: true)) return;
                SetAnimation(0); _counter = 0x1e; _state++; break;
            case 2:
                if (!Tick()) return;
                session.Signal(0, 2); _state++; Link.Face(Vector2I.Left); SetAnimation(0); break;
            case 3:
                if (session.Signal(0) != 3) return;
                End();
                // linkCutscene2@substate3 switches back through Link's initialization pass.
                Link.RequestNativeLinkInitialization();
                session.FinishOpening();
                break;
        }
    }
}
