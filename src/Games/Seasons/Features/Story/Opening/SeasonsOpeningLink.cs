
namespace Oracles;

// object_code/seasons/specialObjects/linkInCutscene.s: linkCutscene1/2.
internal sealed class SeasonsOpeningLink(SeasonsGameplaySession session) : IExternalNativeLinkHandler
{
    private int _mode = -1, _state, _counter, _z, _speedZ;
    private SeasonsOpeningActor? _dancePartner;
    private int _dancePartnerPage;
    internal bool Active => _mode >= 0;
    internal int State => _state;
    internal int Z => _z;
    // Both native opening handlers keep state1 after their initializer and
    // use their own substate and countdown, not the scene's signal counter.
    internal (int Substate, int? Counter)? NativeLinkDispatch => _mode >= 0 && _state >= 0
        ? (_state, (_mode == 1 && _state is 1 or 2 or 3 or 4 or 5 or 8 or 9 or 10 or 12 or 14 or 17 or 18 or 19) ||
            (_mode == 2 && _state == 2) ? _counter : (int?)null)
        : null;
    // The source gravity handlers read this signed 8.8 velocity until landing.
    internal int? NativeVerticalSpeed => (_mode == 1 && _state is 13 or 16 ||
        _mode == 2 && _state == 1) ? _speedZ : null;
    // linkCutscene1 writes its planar speed/angle at the transition
    // from substate $0c; the same physical registers survive its waiting,
    // jumping and jitter substates until the next movement write or retirement.
    internal (int Angle, int Speed)? NativePlanarMotion => _mode == 1 && _state is >= 13 and <= 21
        ? (session.Memory.ReadWramByte(0xd009), session.Memory.ReadWramByte(0xd010)) : null;
    private Player Link => session.Link;
    private SeasonsOpeningActor? Din => _dancePartner is { Finished: false } ? _dancePartner : null;
    internal int? NativeDancePartnerPage => _mode == 1 && _state is >= 0 and <= 6 && Din is not null
        ? _dancePartnerPage : null;
    bool IExternalNativeLinkHandler.RetainsPendingAppearance(int subtype) => subtype is 1 or 2;

    ExternalNativeLinkDispatch? IExternalNativeLinkHandler.ObserveNativeDispatch(int subtype, int overrideRequest)
    {
        if (overrideRequest != 0 || NativeLinkDispatch is not { } dispatch) return null;
        var planar = NativePlanarMotion;
        return new(1, dispatch.Substate, dispatch.Counter, planar.HasValue,
            planar?.Angle, planar?.Speed, NativeVerticalSpeed, NativeDancePartnerPage);
    }

    internal void Begin(bool dance, SeasonsOpeningActor? partner = null)
    {
        if (dance && partner is not { Id: 0x4e, Subid: 6, Finished: false })
            throw new InvalidOperationException("The original dance requires its allocated Din interaction.");
        _dancePartner = dance ? partner : null;
        Link.BeginCutsceneControl(owner: this); Link.Show();
        _mode = dance ? 1 : 2; _state = -1; _z = _speedZ = 0;
        Link.RequestExternalNativeLinkId(this, SpecialObjectId.LinkCutscene, _mode);
        if (_dancePartner is { } din)
        {
            _dancePartnerPage = 0xd0 + din.Slot;
            // dinDancingEvent.s writes only the related interaction page.
            session.Memory.SetWramByte(0xd019, (byte)_dancePartnerPage);
        }
    }
    internal void End(bool clearNativeObject = true)
    {
        if (clearNativeObject) Link.ClearExternalNativeLinkIdentity(this);
        _mode = -1; _dancePartner = null; Link.SetCutsceneSpriteFrame(null); Link.SetCutsceneDrawZFixed(0);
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
        Link.PublishNativeCutsceneSprite(frames);
    }
    private bool Tick() { _counter = (_counter - 1) & 0xff; return _counter == 0; }
    private bool Gravity(int acceleration, bool cap = false)
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, acceleration);
        if (cap && _speedZ >= 0x300) _speedZ = 0x300;
        Link.SetCutsceneDrawZFixed(_z); return landed;
    }
    private void SetPlanarMotion(int speed, int angle)
    {
        session.Memory.SetWramByte(0xd010, (byte)speed);
        session.Memory.SetWramByte(0xd009, (byte)angle);
    }
    private void Move() => Link.SetScriptedPosition(
        NativeObjectMovement.ApplySpeed(session.Memory, OracleObjectPosition.FromPixels(Link.PrecisePosition),
            session.Memory.ReadWramByte(0xd010), session.Memory.ReadWramByte(0xd009)).PrecisePosition);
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
        Link.ConsumeExternalNativeLinkId();
        if (_state == -1)
        {
            Link.InitializeNativeCutsceneAppearance();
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
                if (Din is { } din)
                {
                    var position = OracleObjectPosition.FromPixels(din.Node.Position);
                    din.Node.Position = new(0x60 + (position.XFixed & 0xff) / 256f,
                        0x30 + (position.YFixed & 0xff) / 256f);
                }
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
                SetPlanarMotion(0x50, 0x0e); Link.SetScriptedCoordinateHigh(true, 0x40); _speedZ = -0x180; SetAnimation(8); _state++; break;
            case 13:
                Move();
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
                _state++; _counter = 0x19; SetPlanarMotion(0x50, 2); break;
            case 18:
                Animate(); Move();
                if (!Tick()) return;
                BeginJitter(); break;
            case 19:
                if (!Tick()) { Jitter(); return; }
                _state++; SetPlanarMotion(0x78, 0x19); Link.Face(Vector2I.Up); SetAnimation(8); session.Memory.SetField("wScrollMode", 0); break;
            case 20:
                Animate(); Move(); Move();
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
                End(clearNativeObject: false);
                Link.RequestExternalNativeLinkId(this, SpecialObjectId.Link);
                // linkCutscene2@substate3 switches back through Link's initialization pass.
                Link.RequestNativeLinkInitialization();
                session.FinishOpening();
                break;
        }
    }
}
