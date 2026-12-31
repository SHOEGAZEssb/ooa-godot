
namespace Oracles;

internal sealed partial class SeasonsOpeningActor : INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity, ITalkTarget, IRoomBlocker,
    INativeObjectGraphicsInitialization
{
    private readonly SeasonsGameplaySession _session;
    internal int Slot => _session.Entities.InteractionSlots.RequireIndex(this);
    internal int Id { get; }
    internal int Subid { get; private set; }
    internal int Variable { get; }
    internal NpcCharacter Node { get; }
    private readonly int _nativeOamFlags;
    internal int NativeOamFlags => _nativeOamFlags;
    internal CutsceneCommandRunner Runner { get; }
    internal byte[] Bytes { get; } = new byte[256];
    internal ScriptActorBinding<NpcCharacter> Binding { get; } = new("Self");
    internal bool Initialized { get; private set; }
    private NativeInteractionState? _openingAllocation;
    internal int? NativeOpeningEnabled => _openingAllocation?[0x40];
    internal bool AlwaysUpdate => Id == 0x88 && Initialized ||
        (_openingAllocation is not null && (_openingAllocation[0x40] & 0x80) != 0);

    public void BindNativeInteractionSlot(int slot)
    {
        if (Id is not (0x4e or 0x4f)) return;
        _openingAllocation = new(_session.Memory, slot);
        // getFreeInteractionSlot / the object parser publish the physical
        // allocation and identity before the first handler visit.
        _openingAllocation[0x40] = 1;
        _openingAllocation[0x41] = Id;
        _openingAllocation[0x42] = Subid;
        _openingAllocation[0x43] = Variable;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _openingAllocation?.Clear();
        _openingAllocation = null;
    }
    internal int ZFixed, SpeedZ;
    internal int State { get; private set; }
    private int _counter, _counter2, _angle, _speed, _lightningRow;
    private bool _scriptStarted, _deleted;
    private int? _explosionNextFrame;
    // The source cursor is advanced at initialization, even while the
    // initial frame is still displayed. The retained target owns the
    // first actual transition and the corresponding imported cursor.
    internal int? ExplosionAnimationPointer => _explosionNextFrame is int nextFrame
        ? Node.NativeAnimationPointerAfterFrame(nextFrame - 1) : Node.CurrentNativeAnimationPointer;
    internal int ExplosionSceneLatch => _counter2;
    internal int LightningCounter => _counter;
    internal int LightningPalette => _session.OpeningData.CastleLightning[_lightningRow].Palette;
    internal int LightningPaletteApplied => _counter2;
    // seasonsFunc_09_7f01 writes the high byte before the low byte.
    // The following tick reads this actual table row to advance the flash.
    internal int LightningRowNativeWord
    {
        get
        {
            int address = _session.OpeningData.CastleLightning[_lightningRow].NativeAddress;
            return (address >> 8) | ((address & 0xff) << 8);
        }
    }
    internal int TroupeMotionAngle => _angle;
    internal int TroupeMotionSpeed => _speed;


    Node2D IRoomEntity.Node => Node;
    public bool Finished => _deleted;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Initialized && !Finished &&
        (Id == SeasonsInteractionId.Din || Id == SeasonsInteractionId.Impa &&
            !_session.Save.HasGlobalFlag(SeasonsGlobalFlag.FinishedGame))
        ? InteractionGraphicsHeaders.For(SeasonsGameContent.AssetRoot).Get(Id, Subid) : null;
    bool IRoomBlocker.BlocksLink(Vector2 center) => BlocksLink(center);
    public bool UpdatesDuringDialogue => !Initialized || AlwaysUpdate;
    public bool UpdatesDuringRoomEntityFreeze => !Initialized || AlwaysUpdate;
    public void SetTransitionDrawOffset(Vector2 offset) => Node.SetTransitionDrawOffset(offset);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => AdvanceFrame();
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (AlwaysUpdate || !Initialized) AdvanceFrame();
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!Initialized) AdvanceFrame();
        return Finished || !Node.Visible ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }
    internal SeasonsOpeningActor(SeasonsGameplaySession session, int id, int subid, Vector2 position, int variable)
    {
        _session = session; Id = id; Subid = subid; Variable = variable;
        Node = id == 0x85 ? new NpcCharacter { AssetRoot = SeasonsGameContent.AssetRoot } : session.OpeningData.CreateActor(id, subid, position, out _nativeOamFlags);
        Node.ZIndex = id switch {
            0x4e => subid == 7 ? ObjectDrawPriority.FixedHighPriorityZIndex : ObjectDrawPriority.FixedLowPriorityZIndex,
            0x4f => subid switch { 2 => ObjectDrawPriority.InFrontOfLinkZIndex, 3 => ObjectDrawPriority.FixedHighPriorityZIndex,
                4 when variable == 0 => ObjectDrawPriority.FixedLowPriorityZIndex, _ => ObjectDrawPriority.BehindLinkZIndex },
            0x86 => ObjectDrawPriority.InFrontOfLinkZIndex,
            0x77 when subid == 1 => ObjectDrawPriority.FixedLowPriorityZIndex,
            _ => ObjectDrawPriority.BehindLinkZIndex };
        if (id == 0xa5 || id == 0x4f && subid == 0)
            Node.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        Node.SetWorldToScreen(point => session.Opening?.Screen is { Visible: true } screen
            ? point - new Vector2(screen.CameraX, screen.CameraY) : point,
            () => session.Scrolling);
        Binding.Bind(Node);
        Runner = new(new SeasonsOpeningScriptHost(session, this));
        Node.Hide();
    }
    internal void SetAnimation(int animation)
    {
        Node.SetScriptAnimation(_session.OpeningData.Animation(Id, animation), frameSourceOffsets: null,
            nativeAnimationCursors: _session.OpeningData.AnimationCursors(Id, animation));
    }
    internal void SetZ(int zFixed) { ZFixed = zFixed; Node.SetScriptDrawOffset(new(0, zFixed >> 8)); }
    internal void Move(int speed, int angle) => Node.Position = NativeObjectMovement.ApplySpeed(_session.Memory,
        OracleObjectPosition.FromPixels(Node.Position), speed, angle).PrecisePosition;
    // dinDancingEvent.s pushes Link from the troupe's object pass, after Link
    // has moved. Pre-blocking that same corner prevents native side resolution.
    internal bool BlocksLink(Vector2 position) => Initialized && Id == 0x9d && Node.BlocksLinkCenter(position);
    public NpcCharacter? FindTalkTarget(Player player) =>
        Initialized && (Id == 0x9d || Id == 0x4e && Subid is >= 0 and <= 4 or 6) &&
        !Binding.ButtonSelected && Node.CanScriptTalkTo(player) ? Node : null;

    public bool TryRunTalkScript(NpcInteractionTarget target, Player player, DialogueBox dialogue) =>
        Binding.QueueButton(target.Npc);

    private void Script(string name)
    {
        int speed = Runner.ActorSpeed("Self"), angle = Runner.ActorAngle("Self"), counter = Runner.NativeCounter1;
        Runner.Start(_session.OpeningData.Scripts[name]);
        Runner.SetInitialMotionRegisters("Self", speed, angle);
        // The troupe and imprisonment script transitions call
        // interactionSetScript, clearing counters but retaining motion.
        Runner.NativeCounter1 = Id is 0x4e or 0x4f ? 0 : counter;
        _scriptStarted = true;
    }
    private bool Tick() { _counter = (_counter - 1) & 0xff; return _counter == 0; }
    private void Delete() { _deleted = true; Runner.Clear(); Binding.Clear(); Node.Hide(); _session.Entities.RetireEntity(this); }
    // impa.s:state0/subid4 only starts the linked rescue after the second Essence.
    internal static bool LinkedImpaRescuePending(OracleSaveData save) =>
        save.IsLinkedGame && !save.HasGlobalFlag(SeasonsGlobalFlag.FinishedGame) &&
        save.HasTreasure(TreasureId.Essence) && (save.ReadField("wEssencesObtained") & 2) != 0 &&
        !save.HasGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);

    internal void AdvanceFrame()
    {
        if (Id == 0x85) { MusicController(); return; }
        if (Id == 0x88 && !Initialized && _session.Fading) return;
        if (!Initialized)
        {
            Initialized = true; Node.ShowInitializedPresentation();
            switch (Id)
            {
                case 0xa5:
                    if (Subid == 6) { Node.Position = new(0x80, 0x48); Node.Show(); return; }
                    if (Subid != 9) throw Unsupported();
                    if (_session.RoomFlag(0x40)) { Delete(); return; }
                    Script("dinScript_discoverLinkCollapsed_body"); return;
                case 0x4e:
                    if (Subid == 0x0b)
                    {
                        if (!_session.RoomFlag(0x40))
                        {
                            foreach (var placement in _session.OpeningData.TroupePlacements()) _session.StartOpening(SeasonsOpeningPhase.Troupe).Spawn(placement.Id, placement.Subid, placement.Position);
                            _session.Signal(0, 0); _session.Signal(1, 0); _session.Signal(2, 0); _session.Sound.SetMusicVolume(3);
                        }
                        Delete(); return;
                    }
                    // dinDancingEvent.s initializes the actual visible byte
                    // ($83 for the troupe, $80 for the tornado). The troupe's
                    // later relative-priority routine owns subsequent writes.
                    Node.SetExplicitDrawPriority(Subid == 7 ? ObjectDrawPriority.FixedHighPriorityZIndex : ObjectDrawPriority.FixedLowPriorityZIndex);
                    if (Subid != 5)
                        Script(Subid switch { 0 => "troupeScript1", 1 => "troupeScript2", 2 => "troupeScript3", 3 => "troupeScript4",
                            4 => "troupeScript_Impa", 6 => "troupeScript_Din", 7 => "tornadoScript_startDestruction", _ => throw Unsupported() });
                    else Node.SetCollisionRadii(6, 6);
                    // dinDancingEvent.s state zero returns after publishing
                    // the tornado's always-update and visible bits.
                    if (Subid == 7)
                    {
                        var allocation = _openingAllocation ?? throw new InvalidOperationException("Tornado has no physical interaction allocation.");
                        allocation[0x40] |= 0x80;
                        return;
                    }
                    break;
                case 0x9d:
                    if (_session.Save.HasGlobalFlag(SeasonsGlobalFlag.FinishedGame) ||
                        Subid == 4 && !LinkedImpaRescuePending(_session.Save) ||
                        Subid == 0 && _session.Save.HasTreasure(TreasureId.Essence)) { Delete(); return; }
                    if (Subid != 0) throw Unsupported();
                    if (_session.RoomFlag(0x40)) { Node.Position = new(0x18, 0x28); Subid = 1; }
                    else _session.Sound.PlaySound(SoundId.MusSadness);
                    Script("impaScript_afterOnoxTakesDin"); return;
                case 0x4f: InitializeImprisonment(); return;
                case 0x77: SetAnimation(Subid); return;
                case 0x86:
                    // The initializer publishes bucket $01, and the later
                    // flicker toggles only the visibility bit.
                    Node.SetExplicitDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex);
                    SetAnimation(0); _explosionNextFrame = Subid + 1;
                    RepositionExplosion(); return;
                case 0x88:
                    Node.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
                    // interactionCode88 publishes bucket $02 but clears
                    // the visible bit until a lightning palette is applied.
                    Node.SetScriptVisible(false);
                    Node.Position = new(0, Subid == 0 ? 0x28 : (0x28 - _session.ActiveOpening.Screen.ScrollY) & 255);
                    if (Subid == 0) { State = 1; SetLightningRow(0); }
                    else if (_session.Save.HasGlobalFlag(0x30)) Delete();
                    else _counter = 60;
                    return;
                default: throw Unsupported();
            }
        }
        switch (Id)
        {
            case 0xa5:
                if (Subid == 6)
                {
                    if ((_session.FrameCounter & 7) == 0)
                        SetZ(_session.OpeningData.OscillatingHeight(_session.FrameCounter) << 8);
                    Node.AdvanceAnimationUpdates(1);
                    break;
                }
                if ((Bytes[0x78] & 0x80) == 0) Node.AdvanceAnimationUpdates((Bytes[0x78] & 0x7f) == 0 ? 1 : 2);
                Runner.AdvanceFrame();
                if (!Runner.Active && !_deleted)
                {
                    if (State == 0) { State = 1; _session.ActiveOpening.BeginForestExit(); }
                }
                break;
            case 0x4e: Troupe(); break;
            case 0x9d:
                Runner.AdvanceFrame();
                if (Subid == 1) Node.FaceLinkImmediatelyAndAnimateAsNpcOneUpdate(_session.Link);
                else
                {
                    if (State == 0)
                    {
                        // interactionCode9d@state1/subid0 takes over Link on Impa's first script update.
                        State = 1;
                        var opening = _session.StartOpening(SeasonsOpeningPhase.Aftermath);
                        opening.Phase = SeasonsOpeningPhase.Aftermath;
                        opening.NativeLink.Begin(false);
                        _session.Link.SetScriptedPosition(new(0x58, 0x48));
                        _session.Link.Face(Vector2I.Up);
                    }
                    if (_session.RoomFlag(0x40)) Subid = 1;
                    Node.AdvanceAnimationUpdates(1); Node.PushPlayerAwayAndUpdateDrawPriority(_session.Link);
                }
                break;
            case 0x4f: Imprisonment(); break;
            case 0x77:
                Node.SetScriptVisible((_session.Signal(3) & 0x80) == 0);
                var screen = _session.ActiveOpening.Screen;
                Node.Position = Subid == 0 ? new((0x54 - screen.ScrollX) & 255, (0x7d - screen.ScrollY) & 255) :
                    new((0x19 + screen.WindowX + 7) & 255, (0xe9 + screen.WindowY) & 255); break;
            case 0x86: Explosion(); break;
            case 0x88: CastleLightning(); break;
        }
    }
    private void MusicController()
    {
        if (!Initialized)
        {
            Initialized = true;
            if ((_session.Save.GetRoomFlags(0, 0x98) & 0x40) != 0) { Delete(); return; }
            if (_session.Signal(7) != 0) return;
            _session.Signal(7, 1); _session.Sound.PlaySound(SeasonsSoundId.MusCarnival);
        }
        int volume = _session.Link.Position.X < 0x70 ? 1 : 2;
        if (Bytes[0x77] != volume) { Bytes[0x77] = (byte)volume; _session.Sound.SetMusicVolume(volume); }
    }
    private void SetLightningRow(int row)
    {
        if (row == _session.OpeningData.CastleLightning.Length)
        {
            if (Subid == 0) Delete(); else { State = 0; _counter = 60; }
            return;
        }
        // seasonsFunc_09_7f01 increments the imported duration byte before storing counter1.
        _lightningRow = row; _counter = _session.OpeningData.CastleLightning[row].Duration + 1; _counter2 = 0;
    }
    private void CastleLightning()
    {
        if (!_session.Save.HasGlobalFlag(0x0a) && _session.Fading) { Delete(); return; }
        if (State == 0)
        {
            if (!Tick()) return;
            _counter = 60;
            if ((_session.Random.Next().Value & 1) == 0) return;
            _session.Random.Next(); State = 1; SetLightningRow(0); return;
        }
        int palette = _session.OpeningData.CastleLightning[_lightningRow].Palette;
        if (_counter2 == 0)
        {
            _counter2 = 1;
            string name = new[] { "PALH_TILESET_ONOX_CASTLE_OUTSIDE_WINTER", "PALH_SEASONS_99", "PALH_SEASONS_9a" }[palette];
            _session.World.Palettes.Restore(OracleGraphicsData.LoadPalette(SeasonsOpeningData.Root + $"opening/{name}-bg.bin"));
            if (palette != 0) _session.Sound.PlaySound(SoundId.SndLightning);
            if (palette != 2) Node.SetScriptVisible(false);
            else
            {
                int direction = _session.Random.Next().Value & 1;
                Node.Position = new(direction == 0 ? 0x13 : 0x8d, Node.Position.Y);
                var colors = OracleGraphicsData.LoadPalette(SeasonsOpeningData.Root + "opening/PALH_SEASONS_9a-spr.bin");
                Node.SetScriptPaletteOverrides(new System.Collections.Generic.Dictionary<int, Color[]> {
                    [7] = [Colors.Transparent, colors[7, 1], colors[7, 2], colors[7, 3]] });
                SetAnimation(direction); Node.SetScriptVisible(true);
            }
        }
        if (palette == 2) { Node.AdvanceAnimationUpdates(1); if (Node.CurrentAnimationParameter == 0xff) Node.SetScriptVisible(false); }
        if (Tick()) SetLightningRow(_lightningRow + 1);
    }
    private void Troupe()
    {
        if (Subid == 6) { Din(); return; }
        if (Subid == 7)
        {
            if (State != 1) Runner.AdvanceFrame();
            if (State == 0 && !Runner.Active) { _session.Signal(0, 4); State = 1; }
            else if (State == 1 && _session.Signal(0) == 6) { State = 2; Script("tornadoScript_endDestruction"); }
            else if (State == 2 && !Runner.Active) { Delete(); return; }
            Node.AdvanceAnimationUpdates(1);
            if ((_session.FrameCounter & 0x3f) == 0) _session.Sound.PlaySound(SoundId.SndWind);
            return;
        }
        if (Subid == 5)
        {
            if (_session.Signal(0) != 0) { _session.Entities.TryCreatePuzzlePuff(Node.Position); Delete(); return; }
            Node.AdvanceAnimationUpdates(1); Node.PushPlayerAwayAndUpdateDrawPriority(_session.Link); return;
        }
        switch (State)
        {
            case 0:
                if (_session.Signal(0) != 0) State = 1;
                Node.AdvanceAnimationUpdates(1); RunAndPush(); break;
            case 1:
                if ((_session.Signal(1) & (1 << Subid)) != 0)
                {
                    State = 2; Runner.NativeCounter1 = 0x20;
                    // The native handler copies xh into xl as the shaking
                    // origin. The fractional byte remains part of the actual
                    // position when the actor later flees.
                    int xHigh = OracleObjectPosition.HighByte(Node.Position.X);
                    Node.Position = new(xHigh + xHigh / 256f, Node.Position.Y);
                }
                RunAndPush(); break;
            case 2:
                // dinDancingEvent.s decrements Interaction.counter1 here and
                // interactionRunScript uses that same register in RunAndPush.
                if (Runner.NativeCounter1 == 0 || --Runner.NativeCounter1 == 0)
                {
                    State = 3; _angle = new[] { 4, 0x1d, 0x1e, 5, 0x15 }[Subid]; _speed = 0x78; return;
                }
                int savedX = OracleObjectPosition.FromPixels(Node.Position).XFixed & 0xff;
                int shakenX = (savedX + (_session.Random.Next().Value & 15) - 8) & 0xff;
                Node.Position = new(shakenX + savedX / 256f, Node.Position.Y);
                RunAndPush(); break;
            case 3:
                Move(_speed, _angle); Move(_speed, _angle);
                // objectCheckWithinScreenBoundary uses unsigned high bytes
                // relative to the camera, with the shared seven-pixel margin.
                if (!OracleObjectMath.IsInsideOriginalScreenBoundary(Node.SourceScreenPosition)) Delete();
                break;
        }
    }
    private void RunAndPush()
    {
        if (_scriptStarted) Runner.AdvanceFrame();
        Node.PushPlayerAwayAndUpdateDrawPriority(_session.Link);
    }
    private void Din()
    {
        switch (State)
        {
            case 0:
                if (_session.Signal(3) == 0x3f) { State = 1; Script("troupeScript_startDanceScene"); goto case 1; }
                Node.AdvanceAnimationUpdates(1); RunAndPush(); break;
            case 1:
                Node.AdvanceAnimationUpdates(1); RunAndPush();
                if ((_session.Signal(3) & 0x40) == 0) return;
                _session.StartOpening(SeasonsOpeningPhase.Troupe).Fade(true, fast: true); State = 2; break;
            case 2:
                if (_session.Fading) return;
                _session.Signal(3, 0x80);
                _session.Memory.SetField("wCutsceneTrigger", 0x06);
                _session.ActiveOpening.NativeLink.Begin(true, this);
                State = 3; break;
            case 3:
                if (_session.Signal(0) != 0) return;
                RunAndPush(); State = 4; break;
            case 4:
                if (_session.Signal(0) != 4) return;
                State = 5; SetAnimation(0x0d); break;
            case 5:
                if (_session.Signal(0) != 7) return;
                State = 6; _speed = 0x0a; _angle = 8; break;
            case 6:
                Move(_speed, _angle);
                if ((_session.Signal(1) & 0x80) == 0) return;
                _session.Signal(0, 8); Delete(); break;
        }
    }
    private void RepositionExplosion()
    {
        int[][] positions = [[0x79,0x42,0x7b,0x4e,0x7e,0x5b,0x80,0x70,0x81,0x8a],
            [0,0x38,0x6c,0x20,0x48,0x40,0x3c,0x91,0x34,0x64],
            [0x2c,0x7e,0x1e,0x9e,0x50,0x6e,0x28,0x24,0x60,0x20],
            [0x1c,0x18,0x44,0x64,0,0x5c,0x68,0x70,0x74,0x34],
            [0xe0,0xe0,0x7b,0x4e,0x7e,0x58,0x80,0x68,0x81,0x80]];
        int scene = _session.Signal(3) & 0x7f;
        if (scene >= positions.Length) throw Unsupported();
        int y = positions[scene][Subid * 2] + (_session.Random.Next().Value & 3) - 2;
        int x = positions[scene][Subid * 2 + 1] + (_session.Random.Next().Value & 3) - 2;
        Node.Position = new(x & 255, y & 255);
    }
    private void Explosion()
    {
        if (_session.Signal(3) == 0xff) { Delete(); return; }
        // templeSinkingExplosion.s relocates on a scene change or a $ff
        // animation marker; it does not restart the animation.
        int scene = _session.Signal(3) & 0x7f;
        if (_counter2 != scene)
        {
            // State zero loads coordinates but only state one publishes
            // the new scene in var03 and consumes the second RNG pair.
            _counter2 = scene;
            RepositionExplosion();
        }
        else if (Node.CurrentAnimationParameter == 0xff)
            RepositionExplosion();
        Node.AdvanceAnimationUpdates(1);
        // The native initializer offsets the next animation pointer by the
        // subid without altering the first visible frame or its duration.
        if (_explosionNextFrame is int nextFrame && Node.CurrentAnimationFrame != 0)
        {
            _explosionNextFrame = null;
            for (int skipped = Node.CurrentAnimationFrame; skipped < nextFrame; skipped++) Node.ForceNextAnimationFrame();
        }
        Node.SetScriptVisible(((_session.FrameCounter ^ Subid) & 1) != 0);
    }
    private NotSupportedException Unsupported() => new($"Seasons opening interaction ${Id:x2}:${Subid:x2} state ${State:x2} is unsupported.");
}
