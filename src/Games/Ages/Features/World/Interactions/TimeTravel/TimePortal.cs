
namespace Oracles;

/// <summary>An active portal can draw during scroll preload before destination updates resume.</summary>
public partial class TimePortal : TransitionOffsetNode2D
{
    private readonly List<TimePortalAnimationFrame> _frames = new();
    private int _frame;
    private int _frameTicks;
    private int _loopStart;
    private int _initialOamFlags;
    private int? _nativeOamFlags;
    private IReadOnlyList<int> _animationCursors = Array.Empty<int>();
    private int _temporaryCollisionRadius;
    private int? _collisionRadius;
    private OracleRoomData _room = null!;
    private OracleSaveData? _save;
    private Func<int> _playingInstrument = static () => 0;
    private Action<int> _playSound = static _ => { };
    private Func<bool> _menuDisabled = static () => false;
    private byte? _nativeShortPosition;
    private bool _linkWasOutside;
    private TimePortalState _state;
    private bool _ranActiveUpdate;
    private int _temporaryState;

    public PortalRecord Record { get; private set; }
    public bool Entered { get; private set; }
    internal bool Expired { get; private set; }
    public bool Active => !Entered && !Expired && _state == TimePortalState.Active;
    public bool Temporary { get; private set; }
    internal bool TemporaryMenuDisabled => Temporary && _menuDisabled();
    internal int NativeId => Temporary ? 0xde : 0xe1;
    internal int NativeSubId { get; private set; }
    internal int NativeState => Temporary ? _temporaryState : (int)_state;
    internal byte? NativeShortPosition => _nativeShortPosition;
    internal void ExpireTemporary()
    {
        Expired = true;
        Visible = false;
    }
    internal bool Awakening => _state == TimePortalState.AwaitSongEnd;
    internal bool NativeInitializationPending => Temporary ? _temporaryState == 0 : _state == TimePortalState.AwaitPortalTile;
    internal byte? PendingGraphicsHeader => !Temporary && NativeInitializationPending &&
        _room.GetMetatile(Position) == 0xd7
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0xe1, Record.SubId) : null;
    // The allocator clears the physical visible byte. Presentation may
    // separately reveal an active portal during scroll preload.
    internal int NativeVisibleFlags { get; private set; }
    internal int? NativeCollisionRadius => _collisionRadius;
    // The placed/temporary allocation clears Z and neither portal handler
    // moves vertically; both contact and rendering use this ground plane.
    internal int GroundZFixed { get; private set; }
    internal int CurrentFrame => _frame;
    internal int CurrentPalette => (_nativeOamFlags ?? _initialOamFlags) & (Temporary ? 3 : 7);
    internal int? NativeOamFlags => _nativeOamFlags;
    internal int NativeTileOffset { get; private set; }
    internal int? NativeOamFlagsBackup => _nativeOamFlags.HasValue ? _initialOamFlags : null;
    internal int? NativeAnimationPointer => _nativeOamFlags.HasValue ? _animationCursors[_frame] : null;
    internal int NativeAnimationCounter => NativeInitializationPending ? 0 :
        (_frames[_frame].Duration - _frameTicks) & 0xff;
    internal int NativeAnimationParameter => NativeInitializationPending ? 0 : _frames[_frame].Parameter;

    internal void InitializePlaced(
        PortalRecord record,
        OracleRoomData room,
        OracleSaveData? save,
        Func<int> playingInstrument,
        Action<int> playSound)
    {
        AssetRoot = room.AssetRoot;
        Record = record;
        _room = room;
        NativeSubId = record.SubId;
        _save = save;
        _playingInstrument = playingInstrument;
        _playSound = playSound;
        _linkWasOutside = true;
        Position = new Vector2(record.X, record.Y);
        GroundZFixed = 0;
        _initialOamFlags = record.InitialOamFlags;
        _animationCursors = record.AnimationCursors;
        BuildAnimation(
            record.SpriteName, record.TileBase, record.Palette,
            record.Animation, cyclePalettes: false);
        _loopStart = record.LoopStart;
        if (_loopStart < 0 || _loopStart >= _frames.Count)
            throw new InvalidOperationException("Time portal has invalid animation data.");
        // $e1's state-zero visit owns the tile gate and native graphics
        // request; parsing creates only an invisible pending interaction.
        _state = TimePortalState.AwaitPortalTile;
        Visible = false;
        QueueRedraw();
    }

    internal void InitializeTemporary(
        TemporaryPortalVisualRecord visual,
        OracleRoomData room,
        Vector2 position,
        OracleSaveData? save = null,
        Func<bool>? menuDisabled = null)
    {
        AssetRoot = room.AssetRoot;
        _room = room;
        Temporary = true;
        _save = save;
        _menuDisabled = menuDisabled ?? (static () => false);
        Position = position;
        GroundZFixed = 0;
        _initialOamFlags = visual.InitialOamFlags;
        _animationCursors = visual.AnimationCursors;
        _temporaryCollisionRadius = visual.CollisionRadius;
        BuildAnimation(
            visual.SpriteName, visual.TileBase, visual.Palette,
            visual.Animation, cyclePalettes: true);
        _loopStart = OracleGraphicsCache.GetAnimationDefinition(
            visual.Animation).LoopStart;
        if (_loopStart < 0 || _loopStart >= _frames.Count)
            throw new InvalidOperationException(
                "Temporary time portal has invalid animation data.");
        _state = TimePortalState.Active;
        Visible = false;
        QueueRedraw();
    }

    internal void UpdateFrame(int frameCounter, Player? player = null)
    {
        if (Entered || Expired) return;
        if (Temporary && _menuDisabled())
        {
            NativeVisibleFlags &= 0x7f; // objectSetInvisible retains low bits.
            Visible = false;
            return;
        }
        if (Temporary && player is not null)
        {
            NativeVisibleFlags |= 0x80; // objectSetVisible before state dispatch.
            Visible = true;
            if (_temporaryState == 0)
            {
                _collisionRadius = _temporaryCollisionRadius;
                _nativeOamFlags = _initialOamFlags;
                NativeVisibleFlags = 0x83; // state-zero tail calls objectSetVisible83.
            }
            bool overlaps = player.OverlapsTimePortalHeightAt(GroundZFixed >> 8) &&
                Overlaps(player.EnemyContactPosition, player.NativeLinkCollisionRadii);
            if (_temporaryState == 0)
            {
                _nativeShortPosition = (byte)_room.GetPackedPosition(Position);
                _temporaryState = overlaps ? 1 : 2;
                _linkWasOutside = !overlaps;
                return;
            }
            if (_temporaryState == 1 && !overlaps)
            {
                _temporaryState = 2;
                _linkWasOutside = true;
                return;
            }
            if (_temporaryState == 2 && _save is not null &&
                _save.TimePortalPosition != _nativeShortPosition)
            {
                Expired = true;
                Visible = false;
                return;
            }
        }
        if (_state == TimePortalState.AwaitPortalTile)
        {
            TryInitializePlaced();
            return;
        }

        if (_state == TimePortalState.AwaitEchoes)
        {
            Visible = false;
            if (_playingInstrument() != 1)
                return;
            MarkSpotDiscovered();
            _state = TimePortalState.AwaitSongEnd;
            return;
        }

        if (_state == TimePortalState.AwaitSongEnd)
        {
            Visible = false;
            if (_playingInstrument() != 0)
                return;
            _playSound(SoundId.SndCtrlStopSfx);
            _playSound(SoundId.SndTeleport);
            _state = TimePortalState.Active;
            // interactionCodee1 state 2 returns after interactionIncState.
            // Presentation and contact belong to the following state-3 update.
            return;
        }

        _ranActiveUpdate = true;
        if (!Temporary)
        {
            // The state-three handler writes $83 then flickers only bit 7.
            NativeVisibleFlags = (frameCounter & 1) != 0 ? 0x83 : 0x03;
            Visible = (NativeVisibleFlags & 0x80) != 0;
            MarkSpotDiscovered();
        }
        else
        {
            Visible = true;
            if ((frameCounter & 1) == 0 && _nativeOamFlags is int flags)
                _nativeOamFlags = (flags + 1) & 0x0b;
        }

        _frameTicks++;
        if (_frameTicks < _frames[_frame].Duration)
        {
            if (Temporary)
                QueueRedraw();
            return;
        }
        _frameTicks = 0;
        _frame++;
        if (_frame >= _frames.Count)
            _frame = _loopStart;
        QueueRedraw();
    }

    internal override void ClearNativeScrollVisibility()
    {
        // The rejected outgoing native page clears the entire visible byte.
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    /// <summary>
    /// Portals resolve tiles and graphics during scroll preload. Active portals reach visible state 3
    /// before arrival. Dormant spots wait for Tune of Echoes.
    /// </summary>
    internal ScreenTransitionPresentation PrepareForScreenTransition()
    {
        if (_state == TimePortalState.AwaitPortalTile)
            TryInitializePlaced();
        if (_state != TimePortalState.Active || Temporary && NativeInitializationPending)
            return ScreenTransitionPresentation.Hidden;

        Visible = true;
        QueueRedraw();
        return ScreenTransitionPresentation.Visible;
    }

    internal bool CheckLinkContact(Vector2 linkPosition, Vector2 linkRadii)
    {
        if (!Active || !_ranActiveUpdate || Entered)
            return false;
        bool overlaps = Overlaps(linkPosition, linkRadii);
        if (!overlaps)
        {
            _linkWasOutside = true;
            return false;
        }
        // a return portal is created at Link's arrival position. Its source
        // state waits for Link to leave before accepting a fresh collision.
        if (!_linkWasOutside)
            return false;
        if (!Temporary && (Record.SubId & 0x40) != 0)
            _save?.SetRoomFlag(Record.Group, Record.Room, 0x02);
        Entered = true;
        Visible = false;
        return true;
    }

    private bool Overlaps(Vector2 position, Vector2 linkRadii)
    {
        if (_collisionRadius is not int radius)
            return false;
        Vector2 radii = Vector2.One * radius;
        return RoomEntityManager.ObjectCollisionXYOverlaps(
            new Rect2(Position - radii, radii * 2),
            new Rect2(position - linkRadii, linkRadii * 2));
    }

    public override void _Draw()
    {
        if (_frames.Count == 0)
            return;
        Texture2D[] palettes = _frames[_frame].PaletteTextures;
        int palette = Temporary ? CurrentPalette : 0;
        DrawTexture(
            palettes[Math.Clamp(palette, 0, palettes.Length - 1)],
            new Vector2(-16, -16 + (GroundZFixed >> 8)) + TransitionDrawOffset);
    }

    private void TryInitializePlaced()
    {
        // timeportalSpawner.s state zero mutates the actual subid for the
        // Maku/seed-satchel variants before testing the portal tile.
        int type = NativeSubId & 0x0f;
        if (type == 1 && _save?.HasGlobalFlag(AgesGlobalFlag.MakuTreeSaved) != true ||
            type == 2 && _save?.HasTreasure(TreasureId.SeedSatchel) != true)
            NativeSubId |= 0x80;
        if (_room.GetMetatile(Position) != 0xd7)
        {
            Visible = false;
            return;
        }
        // The bit-6 room override sets bit 7 only in the local state-zero
        // decision, not in the live subid byte.
        bool active = (NativeSubId & 0x80) != 0 ||
            (NativeSubId & 0x40) != 0 && _save?.HasRoomFlag(Record.Group, Record.Room, 0x02) != true;
        _collisionRadius = Record.CollisionRadius;
        _nativeOamFlags = _initialOamFlags;
        _state = active ? TimePortalState.Active : TimePortalState.AwaitEchoes;
        Visible = false;
    }

    private void MarkSpotDiscovered()
    {
        if (_save is null)
            return;
        _save.SetRoomFlag(
            Record.Group,
            Record.Room,
            OracleSaveData.RoomFlagPortalSpotDiscovered);
    }

    private void BuildAnimation(
        string spriteName,
        int tileBase,
        int basePalette,
        string encodedAnimation,
        bool cyclePalettes)
    {
        NativeTileOffset = tileBase;
        Image source = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + $"gfx/{spriteName}.png");
        AnimationDefinition definition =
            OracleGraphicsCache.GetAnimationDefinition(encodedAnimation);
        foreach (AnimationFrameDefinition frame in definition.Frames)
        {
            int paletteCount = cyclePalettes ? 4 : 1;
            var textures = new Texture2D[paletteCount];
            for (int palette = 0; palette < paletteCount; palette++)
            {
                textures[palette] = OracleOamCompositor.BuildOamTexture(
                    source,
                    frame.EncodedOam,
                    NativeTileOffset,
                    cyclePalettes ? palette : basePalette);
            }
            _frames.Add(new TimePortalAnimationFrame(textures, frame.Duration, frame.Parameter));
        }
        if (_frames.Count == 0)
            throw new InvalidOperationException("Time portal has no animation frames.");
    }
}

internal sealed record TimePortalAnimationFrame(
    Texture2D[] PaletteTextures,
    int Duration,
    int Parameter);

internal enum TimePortalState
{
    AwaitPortalTile,
    AwaitEchoes,
    AwaitSongEnd,
    Active
}
