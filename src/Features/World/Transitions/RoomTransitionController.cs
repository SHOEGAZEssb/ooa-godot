
namespace Oracles;

/// <summary>Owns transfer, scroll and camera state for one session. Disposal abandons unfinished transitions.</summary>
public class RoomTransitionController : IDisposable
{
	private bool _disposed;
	private IEnumerator<byte>? _transitionObjectPass;
	internal bool TransitionObjectPassSuspended => _transitionObjectPass is not null;

	// A transition may dispatch the same native object walker as ordinary
	// gameplay. Keep its exact iterator alive across graphics VBlanks.
	private protected void StartTransitionObjectPass(IEnumerator<byte> pass)
	{
		if (_transitionObjectPass is not null) throw new InvalidOperationException("A transition object pass is already suspended.");
		_transitionObjectPass = pass;
		ContinueTransitionObjectPass();
	}

	internal void ResumeTransitionObjectPass()
	{
		if (_transitionObjectPass is null) throw new InvalidOperationException("No transition object pass is suspended.");
		AdvanceTransitionGraphicsVBlank();
		ContinueTransitionObjectPass();
		if (_transitionObjectPass is null && _warpActive) UpdateCamera();
	}

	private void ContinueTransitionObjectPass()
	{
		if (_transitionObjectPass!.MoveNext()) return;
		CancelTransitionObjectPass();
	}

	internal void CancelTransitionObjectPass()
	{
		_transitionObjectPass?.Dispose();
		_transitionObjectPass = null;
	}

	private protected virtual void AdvanceTransitionGraphicsVBlank() => AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
	private protected string AssetRoot => _rooms.AssetRoot;

	public event Action<Vector2I>? ScrollingTransitionFinished;
	internal event Action? WarpDestinationLoading;
	internal event Action? CommonGraphicsReloadRequested;

	public const float WarpFadeFrames = 32.0f;
	/// <summary>White is complete at offset $1f. Update 32 only stops the palette thread.</summary>
	public const float WarpFadeMaximumOffset = 31.0f;
	/// <summary>After showing $1f through $00, fadeinFromWhite stops on the next subtraction's borrow.</summary>
	public const float WarpFadeInFrames = 33.0f;
	/// <summary>Delay 4 advances on updates 1, 5, …, 121 and stops at offset $20 on update 125.</summary>
	public const float DelayedWarpFadeFrames = 125.0f;
	public const float WarpLeaveFrames = 16.0f;
	public const float WarpEnterFrames = 28.0f;
	public const int RoomLoadRevealInitializationFrames = 3;
	public const int RoomLoadRevealColumnUpdates = 32;
	public const int RoomLoadRevealCompletionFrame =
		RoomLoadRevealInitializationFrames + RoomLoadRevealColumnUpdates + 1;
	public const int RoomLoadRevealVisibleColumns = 20;
	public const int RoomLoadRevealColumnWidth = 8;
	public const float FastPaletteFadeFrames = 11.0f;
	private protected readonly RoomSession _rooms;
	private protected readonly WarpDatabase _warps;
	private protected readonly RoomView _roomView;
	private readonly RoomLoadColumnRevealOverlay _roomLoadReveal;
	private protected readonly Player _player;
	private protected readonly Camera2D _camera;
	private int _gameplayScreenTop = OracleRoomData.GameplayScreenTop;
	private readonly ColorRect _warpFade;
	private protected readonly Hud _hud;
	private protected readonly DialogueBox _dialogue;
	private protected readonly RoomEntityManager _entities;
	private protected readonly DeathRespawnPointController _deathRespawnPoints;
	private protected readonly OracleSoundEngine _sound;

	private readonly RoomScrollController _scroll = new();
	private Vector2I _scrollDirection;
	private double _scrollTickAccumulator;
	private readonly ScreenBoundaryController _screenBoundary;
	private IPlayerScreenTransitionRoomEntity? _scrollPlayerOwner;

	private protected bool _warpActive;
	private bool _tileWarpCheckRequested;
	private Vector2? _roomPackArrival;
	private bool _roomArrivalGraphicsInitialization;
	private protected bool _suppressDestinationMusic;
	private WarpPhase _warpPhase;
	private protected Warp _pendingWarp;
	private bool _nativeWarpRequested;
	private bool _nativeWarpRequestedByLinkHandler;
	private protected float _warpFrame;
	private double _warpTickAccumulator;
	private float _warpFadeOutFrames = WarpFadeFrames;
	private int _warpFadeOutRate = 1;
	private bool _roomReloadPaletteScheduled;
	private bool _nativeFadeWaitsForPalettePoll;
	private bool _nativeLinkFadeSourceSelected;
    private bool _nativeWalkingFadeSourceSelected;
    private byte? _nativeSourceFadeVisibleFlags;
    private byte? _nativeSourceFadeCollisionType;
    private byte? _nativeDestinationWalkVisibleFlags;
    private bool _nativeState08FadeSourceSelected;
    private bool _nativeUnderwaterSourceSelected;
    private bool _nativeCutsceneNormalSourceSelected;
	private bool _directObjectFade;
	private bool _roomLoadColumnReveal;
	private bool _roomLoadPaletteStarted;
	private bool _arrivalRoomPaletteResolved;
	private bool _checkpointRoomLoad;
	private Vector2 _warpWalkStart;
	private Vector2 _warpWalkStep;
	private Vector2 _warpWalkEnd;
	private protected bool _destinationWalk;
	private int _destinationWalkFrame;
	private bool _destinationFall;
	private bool _destinationFallInitializationPending;
	private bool? _deferredFallArrivalReady;
	private bool _standingArrivalPending;
	public bool IsTransitioning => !_disposed && (_warpActive || _scroll.Active || _roomView.IsTransitioning);
	// cutscene00 becomes cutscene01 after the first destination object
	// pass. cutscene03's func_131f already loads the complete tilemap and
	// sets screenTransitionState2/$01, so falling arrivals keep normal
	// menu dispatch during the remaining palette and collapse updates.
	internal bool GameplayMenusAvailable => !IsTransitioning || ExtendedSequenceMenusAvailable ||
		StationaryArrivalFadeCanHandoff || _warpActive && _warpPhase == WarpPhase.FadeIn && _destinationFall &&
		!_destinationFallInitializationPending;
	internal bool AwaitingLinkWarpState => _warpActive && (_warpPhase == WarpPhase.AwaitingLinkState || _player.SubrosiaWarpPending);
	// cutscene00 initializes the destination, then switches to cutscene01.
	// That ordinary main handler can select a queued cutscene while the
	// independent mode-$07 palette still owns the arrival presentation.
	internal bool NativeOrdinaryArrivalPass => _warpActive && _warpPhase == WarpPhase.FadeIn &&
		!ExtendedSequenceActive && !_roomArrivalGraphicsInitialization &&
		!_standingArrivalPending && !_destinationFallInitializationPending &&
		_entities.RuntimeState.ReadField("wScrollMode") == 1;
	// The native cutscene01 main handler still executes on Link-owned
	// source warp visits and on ordinary arrival fades, even while the
	// presentation considers the room transition in progress.
	internal bool NativeOrdinaryTransitionPass => !ExtendedSequenceActive &&
		(_warpActive && _warpPhase is (WarpPhase.AwaitingLinkState or WarpPhase.InstantSource or
			WarpPhase.WalkSource or WarpPhase.FadeSource or WarpPhase.HoleFall or WarpPhase.LeaveScreen or WarpPhase.EnterScreen) ||
		 NativeOrdinaryArrivalPass);
	internal bool LinkArrivalActive => _warpActive && !ExtendedSequenceActive &&
		_warpPhase is WarpPhase.FadeIn or WarpPhase.RoomLoadColumnReveal or WarpPhase.EnterScreen;
	internal bool DeathUpdatesSuspendedByWarp => _warpActive && !AwaitingLinkWarpState;
	internal bool SuppressesDestinationMusic => _warpActive && _suppressDestinationMusic;
	public bool ScrollActive => _scroll.Active;

	// screenTransitionState2 selects the room before cutscene05 replaces its layout.
	internal int NativeSelectedRoomId => _roomPackArrival is null ? _rooms.CurrentRoom.Id : _pendingWarp.DestinationRoom;
	internal bool NativeRoomLoadPending => _warpPhase == WarpPhase.LoadRoom;

	internal bool RoomExitPending => !_disposed && !IsTransitioning &&
		(_entities.RuntimeState.ReadField("wScrollMode") & 4) != 0;
	internal bool RoomPackTransitionActive => _roomPackArrival is not null;
	internal bool UsesOwners(RoomSession rooms, RoomEntityManager entities) =>
		!_disposed && ReferenceEquals(_rooms,rooms) && ReferenceEquals(_entities,entities);
	public Vector2I ScrollDirection => _scrollDirection;
	internal Vector2I ScreenEntryDirection =>
		_scroll.Active || _roomPackArrival is not null ? _scrollDirection : Vector2I.Zero;
	internal Vector2 ScrollLinkPositionInDestination =>
		_scroll.LinkPosition + _scroll.FinishOffset;
	public float ScrollDistance => _scroll.Distance;
	public int ScrollFrames => _scroll.Frames;
	internal int ScrollTotalFrames => _scroll.TotalFrames;
	internal int ScreenTransitionDelay => _screenBoundary.Delay;
	internal int ActiveWarpDestinationPosition =>
		_warpActive ? _pendingWarp.DestinationPosition : -1;
	internal Func<bool> ScreenTransitionsDisabledSource { get; set; } =
		static () => false;
	internal Func<bool> AllScreenTransitionsDisabledSource { get; set; } =
		static () => false;
	// palette-thread lifetime, including its terminal update. A held black
	// screen or a landing animation after fade-in is not an active fade.
	private int _nativePaletteDirection, _nativePaletteOffset, _nativePaletteDelay = 1, _nativePaletteCounter = 1;
	private bool _nativePaletteDuringGraphicsTransfer;
	private Color _nativePaletteColor = Colors.White;
	private int _nativePaletteSpeed = 1;
	private Color[,]? _nativeBackgroundFadeSource;
	private OracleRoomData? _nativeBackgroundFadeRoom;
	private OracleRoomData? _nativeDarkeningRoom;
	private int _nativeDarkeningOffset;
	private int _nativeRoomColorSpeed = 1;
	private OracleRoomData? _nativePaletteMixRoom;
	private Color[,]? _nativePaletteMixSource;
	private int _nativePaletteMixCounter;
	private int _scrollDarkness;
	private bool _scrollRoomFade;
	private int _nativeRoomColorTarget;
	private Color[,]? _nativeMaskedBackground;
	private IReadOnlyDictionary<int,Color[]>? _nativeMaskedSprites;
	private int _nativeBackgroundMask,_nativeSpriteMask;
	internal void BeginNativeMaskedFade(Color color,bool fadeOut,int backgroundMask,int spriteMask,
		Color[,] background,IReadOnlyDictionary<int,Color[]> sprites,int delay=1,int speed=1)
	{
		BeginNativePaletteFade(color,fadeOut,delay,speed);
		_nativeMaskedBackground=background;_nativeMaskedSprites=sprites;
		_nativeBackgroundMask=backgroundMask;_nativeSpriteMask=spriteMask;
		_warpFade.Color=new Color(color,0);
	}
	private void PublishNativeMaskedFade()
	{
		if(_nativeMaskedBackground is null)return;
		int offset=Math.Clamp(_nativePaletteOffset,0,32)*(_nativePaletteColor==Colors.Black?-1:1);
		Color Blend(Color c)=>new(Math.Clamp(Mathf.RoundToInt(c.R*31)+offset,0,31)/31f,
			Math.Clamp(Mathf.RoundToInt(c.G*31)+offset,0,31)/31f,Math.Clamp(Mathf.RoundToInt(c.B*31)+offset,0,31)/31f,c.A);
		var bg=_rooms.BackgroundPalettes.Capture();
		for(int palette=0;palette<8;palette++)if((_nativeBackgroundMask&(1<<palette))!=0)
			for(int shade=0;shade<4;shade++)bg[palette,shade]=Blend(_nativeMaskedBackground[palette,shade]);
		_rooms.BackgroundPalettes.Restore(bg);
		var sprites=new Dictionary<int,Color[]>(_entities.NativeObjectPalettes??new Dictionary<int,Color[]>());
		foreach(var entry in _nativeMaskedSprites!)if((_nativeSpriteMask&(1<<entry.Key))!=0)
		{var colors=new Color[4];for(int shade=0;shade<4;shade++)colors[shade]=Blend(entry.Value[shade]);sprites[entry.Key]=colors;}
		_entities.SetNativeObjectPalette(sprites);
	}
	internal Vector2? NativeCameraFocus { get; set; }
	internal bool CutsceneCameraFrozen {get;set;}
	// native graphics states with the status window off-screen render the
	// room BG at display y=0 while retaining the original OBJ draw origin.
	internal bool NativeRoomUsesFullScreen {get;set;}
	internal int NativePaletteFadeOffset => _nativePaletteDirection == 0 ? 0 : _nativePaletteOffset;
	internal bool NativePaletteFadeActive => _nativePaletteDirection != 0 || _nativeDarkeningRoom is not null || _nativePaletteMixRoom is not null;
	internal bool ArrivalOwnsRoomDarkening => _warpActive && _warpPhase == WarpPhase.FadeIn &&
		_arrivalRoomPaletteResolved && ReferenceEquals(_nativeDarkeningRoom, _rooms.CurrentRoom);
	internal int NativePaletteThreadMode=>_nativePaletteMixRoom is not null ? 8 : _nativeDarkeningRoom is not null ? (_nativeRoomColorTarget == 0 ? 6 : 5) : _nativePaletteDirection==0?0:
		(_nativePaletteColor==Colors.Black?(_nativePaletteDirection>0?3:4):(_nativePaletteDirection>0?1:2))|(_nativePaletteDelay>1?8:0);
	internal void BeginNativeWhiteFade(bool fadeOut, int delay = 1, int speed = 1, bool advanceDuringGraphicsTransfer = false)
	{
		BeginNativePaletteFade(Colors.White, fadeOut, delay, speed);
		_nativePaletteDuringGraphicsTransfer = advanceDuringGraphicsTransfer;
	}
	internal void BeginNativeLightRoomDarkening()
		=> BeginNativeRoomDarkening(-9); // darkenRoomLightly: target $f7.
	internal void BeginNativeRoomDarkening(int offset, int speed = 1)
	{
		if(offset is < -31 or >= 0)throw new ArgumentOutOfRangeException(nameof(offset));
		if(speed is < 1 or > 31)throw new ArgumentOutOfRangeException(nameof(speed));
		ClearNativePaletteMix();
		_nativeRoomColorSpeed = speed;
		// bank0._darkenRoomHelper: BG 2-7 only, speed $01.
		_nativePaletteDirection = 0;
		_nativeDarkeningRoom = _rooms.CurrentRoom;
		_scrollRoomFade = false;
		_nativeDarkeningOffset = 0;
		_nativeRoomColorTarget = offset;
		_nativeDarkeningRoom.SetTemporaryBackgroundPaletteOffset(0);
	}
	// paletteFadeHandler07 restores the current room's darkness after the
	// menu's white reveal, using the same mode-five owner as room arrivals.
	internal bool BeginMenuRoomDarkening()
	{
		var room = _rooms.CurrentRoom;
		var handler = _entities.EntityAdapters<DarkRoomHandlerRoomEntity>().FirstOrDefault();
		int offset = handler is not null ? unchecked((sbyte)handler.State.Parameter) :
			ReferenceEquals(_nativeDarkeningRoom, room) ? _nativeRoomColorTarget : room.TemporaryBackgroundPaletteOffset ?? 0;
		if (offset >= 0) return false;
		BeginNativeRoomDarkening(offset);
		return true;
	}

	internal bool AdvanceMenuRoomDarkening()
	{
		if (_nativeDarkeningRoom is null) return false;
		AdvanceNativeRoomColorFade(_rooms.CurrentRoom);
		return true;
	}

	internal void BeginNativeRoomBrightening(int speed = 1)
	{
		if(speed is < 1 or > 31)throw new ArgumentOutOfRangeException(nameof(speed));
		ClearNativePaletteMix();
		_nativeRoomColorSpeed = speed;
		_scrollRoomFade = false;
		_nativePaletteDirection = 0;
		_nativeDarkeningRoom = _rooms.CurrentRoom;
		_nativeRoomColorTarget = 0;
	}
	internal void AdvanceNativeRoomColorFade(OracleRoomData room)
	{ if (ReferenceEquals(room, _nativeDarkeningRoom)) AdvanceNativeWhiteFade(); }
	internal void CancelNativeRoomColorFade(OracleRoomData room)
	{ if (ReferenceEquals(room, _nativeDarkeningRoom)) _nativeDarkeningRoom = null; }
	internal void BeginNativeBlackFade(bool fadeOut, int speed = 1,int delay=1)
		=> BeginNativePaletteFade(Colors.Black, fadeOut,delay:delay,speed: speed);
	internal void BeginNativeBackgroundBlackFade(int delay)
	{
		BeginNativeBlackFade(true,delay:delay);
		// ganonRevivalCutscene_controller clears the sprite-source mask.
		// Keep bright enemy OAM while the shared palette thread darkens BG.
		_nativeBackgroundFadeRoom=_rooms.CurrentRoom;
		_nativeBackgroundFadeSource=_nativeBackgroundFadeRoom.BackgroundPalettes.Capture();
	}
	private void RestoreNativeBackgroundFade()
	{
		if(_nativeBackgroundFadeSource is not null)_nativeBackgroundFadeRoom!.BackgroundPalettes.Restore(_nativeBackgroundFadeSource);
		_nativeBackgroundFadeSource=null;_nativeBackgroundFadeRoom=null;
	}
	private void BeginNativePaletteFade(Color color, bool fadeOut, int delay = 1, int speed = 1)
	{
		if (delay < 1) throw new ArgumentOutOfRangeException(nameof(delay));
		if (speed < 1) throw new ArgumentOutOfRangeException(nameof(speed));
		RestoreNativeBackgroundFade();_nativeDarkeningRoom = null;
		ClearNativePaletteMix();
		_nativeMaskedBackground=null;_nativeMaskedSprites=null;
		_nativePaletteDuringGraphicsTransfer = false;
		_nativePaletteColor = color;
		_nativePaletteSpeed = speed;
		_nativePaletteDirection = fadeOut ? 1 : -1;
		_nativePaletteOffset = fadeOut ? 0 : 32;
		// setPaletteThreadDelay starts at one, then refills with the delay.
		_nativePaletteDelay = delay; _nativePaletteCounter = 1;
	}
	// bank0.startFadeBetweenTwoPalettes / bank1.paletteFadeHandler08.
	// Own the native countdown independently of the caller's story state.
	internal void BeginNativeBackgroundPaletteMix(Color[,] source)
	{
		CancelNativeWhiteFade();
		_nativePaletteMixRoom = _rooms.CurrentRoom;
		_nativePaletteMixSource = source;
		_nativePaletteMixCounter = 32;
		_nativePaletteMixRoom.SetTemporaryBackgroundPalette(source, 1);
	}
	private void ClearNativePaletteMix()
	{
		_nativePaletteMixRoom = null; _nativePaletteMixSource = null; _nativePaletteMixCounter = 0;
	}
	internal int NativePaletteMixCounter => _nativePaletteMixCounter;

	internal void AdvanceNativeWhiteFade()
	{
		if (_nativePaletteMixRoom is { } mixRoom)
		{
			_nativePaletteMixCounter--;
			mixRoom.SetTemporaryBackgroundPalette(_nativePaletteMixSource!, (_nativePaletteMixCounter >> 1) / 16.0f);
			if (_nativePaletteMixCounter == 0)
			{
				ClearNativePaletteMix();
			}
			return;
		}
		if (_nativeDarkeningRoom is { } room)
		{
			if (_nativeDarkeningOffset == _nativeRoomColorTarget) { _nativeDarkeningRoom = null; return; }
			int delta = _nativeRoomColorTarget - _nativeDarkeningOffset;
			int next = _nativeDarkeningOffset + Math.Sign(delta) * _nativeRoomColorSpeed;
			// Ages paletteFadeHandler05 stops without publishing an
			// overshooting dark offset; handler06 stops at or beyond zero.
			if (delta < 0 && next < _nativeRoomColorTarget)
			{
				_nativeDarkeningRoom = null;
				return;
			}
			_nativeDarkeningOffset = delta > 0 ? Math.Min(next, _nativeRoomColorTarget) : next;
			// bank1.paletteFadeHandler06 stops at the target in Ages;
			// Seasons writes the target and stops on the following update.
			if (_nativeRoomColorTarget == 0 && _nativeDarkeningOffset == 0 && _rooms.SaveData.Game == OracleGame.Ages)
			{
				_nativeDarkeningRoom = null;
				// paletteThread_stop clears the mode without uploading a final colour.
				if (_scrollRoomFade) return;
			}
			room.SetTemporaryBackgroundPaletteOffset(_nativeDarkeningOffset);
			return;
		}
		if (_nativePaletteDirection == 0) return;
		if (--_nativePaletteCounter != 0) return;
		_nativePaletteCounter = _nativePaletteDelay;
		_nativePaletteOffset += _nativePaletteDirection * _nativePaletteSpeed;
		if(_nativeBackgroundFadeSource is not null)
		{
			var colors=(Color[,])_nativeBackgroundFadeSource.Clone();
			float offset=Math.Clamp(_nativePaletteOffset,0,32)/31f;
			for(int palette=0;palette<8;palette++)for(int shade=0;shade<4;shade++)
			{var c=colors[palette,shade];colors[palette,shade]=new(Math.Max(0,c.R-offset),Math.Max(0,c.G-offset),Math.Max(0,c.B-offset),c.A);}
			_nativeBackgroundFadeRoom!.BackgroundPalettes.Restore(colors);
		}
		// black fades use the native negative offset ($e0..$ff). Fade-in
		// stops on carry to $00; white fade-in stops below zero instead.
		bool finished = _nativePaletteColor == Colors.Black
			? _nativePaletteOffset > 32 || _nativePaletteOffset <= 0
			: _nativePaletteOffset >= 32 || _nativePaletteOffset < 0;
		if (finished)
		{
			_nativePaletteDirection = 0;
			return;
		}
		PublishNativeMaskedFade();
		if(_nativeBackgroundFadeSource is null&&_nativeMaskedBackground is null)_warpFade.Color = new Color(_nativePaletteColor, Math.Min(_nativePaletteOffset, 31) / 31f);
	}
	internal void CancelNativeWhiteFade(bool clearPresentation = false)
	{
		RestoreNativeBackgroundFade();
		_nativePaletteDirection = 0;
		_nativeDarkeningRoom = null;
		ClearNativePaletteMix();
		_nativeMaskedBackground=null;_nativeMaskedSprites=null;
		if (clearPresentation) SetFade(0);
	}
	internal int? NativeArrivalPaletteOffset => _warpActive && _warpPhase == WarpPhase.FadeIn && _warpFrame < WarpFadeInFrames
		? (int)Math.Max(0, WarpFadeFrames - _warpFrame) : null;
	internal virtual bool PaletteFadeActive => NativePaletteFadeActive || _warpActive && (_warpPhase switch
	{
		WarpPhase.FadeOut => _warpFrame < _warpFadeOutFrames,
		WarpPhase.FadeIn => _warpFrame < WarpFadeInFrames,
		_ => false
	});
	internal bool RoomLoadColumnRevealActive => _roomLoadColumnReveal;
	public RoomTransitionController(
		RoomSession rooms,
		WarpDatabase warps,
		RoomView roomView,
		RoomLoadColumnRevealOverlay roomLoadReveal,
		Player player,
		Camera2D camera,
		ColorRect warpFade,
		Hud hud,
		DialogueBox dialogue,
		RoomEntityManager entities,
		DeathRespawnPointController deathRespawnPoints,
		OracleSoundEngine sound)
	{
		if (rooms.AssetRoot != warps.AssetRoot || rooms.AssetRoot != entities.AssetRoot ||
			!ReferenceEquals(rooms.RuntimeState,entities.RuntimeState) || !ReferenceEquals(rooms.SaveData,entities.SaveData))
			throw new ArgumentException("Transitions require the selected pack and authoritative room, save and runtime owners.");
		_rooms = rooms;
		_warps = warps;
		_roomView = roomView;
		_roomLoadReveal = roomLoadReveal;
		_player = player;
		_camera = camera;
		_warpFade = warpFade;
		_hud = hud;
		_dialogue = dialogue;
		_entities = entities;
		_screenBoundary = new(entities.RuntimeState,
			() => AllScreenTransitionsDisabledSource() || ScreenTransitionsDisabledSource());
		_entities.PaletteFadeActiveSource = () => PaletteFadeActive;
		_deathRespawnPoints = deathRespawnPoints;
		_sound = sound;
		ResetLoadedScrollGraphics();
		_rooms.RoomChanged += RoomChanged;

	}
	private void RoomChanged(int group, OracleRoomData room)
	{
		if (_disposed) return;
		if (_scrollRoomFade)
		{
			_nativeDarkeningRoom = null;
			_scrollRoomFade = false;
		}
		if (!_scroll.Active) ResetLoadedScrollGraphics();
	}

	public virtual void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		CancelTransitionObjectPass();
		_rooms.RoomChanged -= RoomChanged;
		_scroll.Cancel();
		_player.CancelHoleWarp();
		if (_player.SubrosiaWarpActive)
		{
			_player.CancelSubrosiaWarp(); _roomView.ClearHorizontalWave();
			CancelNativeWhiteFade(clearPresentation: true);
		}
		_warpActive = false;
		_roomPackArrival = null;
		_nativeWarpRequested = false;
		_tileWarpCheckRequested = false;
		_standingArrivalPending = false;
		_nativePaletteDirection = 0;
		_nativeDarkeningRoom = null;
		_nativeBackgroundFadeRoom = null;
		_nativeBackgroundFadeSource = null;
		_nativeMaskedBackground = null;
		_nativeMaskedSprites = null;
		ScrollingTransitionFinished = null;
		WarpDestinationLoading = null;
		CommonGraphicsReloadRequested = null;
	}
	private protected void RequireActive() => ObjectDisposedException.ThrowIf(_disposed,this);

	private protected virtual bool ExtendedSequenceActive => false;
	private protected virtual bool ExtendedSequenceMenusAvailable => false;
	private protected virtual bool IsFallingArrival(WarpTransitionHandler handler) => handler == WarpTransitionHandler.Fall;
	private protected virtual bool RetainsDestinationLinkPosition => _roomPackArrival is not null || _pendingWarp.MountedArrival;
	internal string PhaseName => _warpPhase.ToString();
    // Diagnostics only: distinguish the actual controller phase from the
    // presentation's transitioning flag at a physical-object handoff.
    internal object CaptureTasTransitionContext() => new
    {
        warp_active = _warpActive,
        phase = _warpPhase.ToString(),
        warp_frame = _warpFrame,
        destination_walk_frame = _destinationWalkFrame,
        extended = ExtendedSequenceActive,
        scroll_active = _scroll.Active,
        view_transition = _roomView.IsTransitioning,
        standing_pending = _standingArrivalPending,
        destination_walk = _destinationWalk,
        destination_fall = _destinationFall,
        arrival_graphics = _roomArrivalGraphicsInitialization,
        cutscene_normal_source = _nativeCutsceneNormalSourceSelected,
        cutscene_source_transition = NativeCutsceneNormalSourceTransition,
        ordinary_arrival_pass = NativeOrdinaryArrivalPass,
        direct_object_fade = _directObjectFade,
        pending_normal_source = NativePendingOrdinaryLinkWarp,
        room_load_pending = NativeRoomLoadPending,
        requested_warp = _nativeWarpRequested,
    };
	private protected virtual void UpdateContinuingEffects() { }
	private protected virtual void OnOrdinaryWarpStarting() { }
	private protected virtual void BeforeDestinationLoad() { }
	private protected virtual void BeforeDestinationLayout(Warp warp) { }
	private protected virtual OracleRoomData LoadDestinationRoom(Warp warp) =>
		_rooms.Load(warp.DestinationGroup,warp.DestinationRoom);
	private protected virtual void InitializeDestinationEntities(OracleRoomData room, Warp warp)
	{
		// bank4.applyWarpDest_b04 installs the unadjusted packed position
		// before initializeRoom. Link's warp handler changes facing and
		// applies entrance/fall/$0e offsets only after room code has run.
		if (RetainsDestinationLinkPosition)
			_deathRespawnPoints.RecordRoomInitialization();
		else
			_deathRespawnPoints.RecordRoomInitialization(
				PackedPositionCenter(warp.DestinationPosition), facing: 0);
		// bank1.loadingRoom sets $02 for the column reveal. Faded loads
		// (cutscene03/05) retain RoomSession.Load's $01 through initializeRoom,
		// so enemyBoss_initializeRoom does not request a forced entrance walk.
		const byte columnRevealScrollMode = 0x02;
		if (_roomLoadColumnReveal)
			_entities.RuntimeState.SetField("wScrollMode", columnRevealScrollMode);
		_entities.LoadRoom(
			_rooms.ActiveGroup, room,
			EnemyPlacementContext.FromWarpDestination(warp.MountedArrival || _roomPackArrival is not null ?
				_entities.RuntimeState.ReadField("wWarpDestPos") : warp.DestinationPosition),
			retainReservedInteractions: _roomPackArrival is not null || warp.MountedArrival);
	}
	private protected virtual void BeginDestinationPresentation(Vector2 spawn)
	{
		_warpPhase = _roomLoadColumnReveal ? WarpPhase.RoomLoadColumnReveal : WarpPhase.FadeIn;
	}
	private protected virtual void OnWarpFinished() { }
	private protected virtual bool TryResolveTileWarp(OracleRoomData room, int position, byte tile, out Warp warp, out bool staircaseCue)
	{
		staircaseCue = false;
		return _warps.TryGetTileWarp(_rooms.ActiveGroup,room,position,tile,out warp);
	}
	private protected virtual bool TryGetSpecialHoleWarp(int packedPosition, out Warp warp)
	{ warp = default; return false; }
	internal virtual bool TryGetScreenTransitionDestination(Vector2I direction, out int targetId) =>
		_rooms.TryGetNeighbor(direction,out targetId);
	private protected virtual void CommitScreenTransition(Vector2I direction) { }
	private protected virtual void PrepareRoomPackTransition(int targetId) { }

	/// <summary>
	/// Advances warp effects and scroll together. The gameplay dispatcher separates these phases around
	/// interactions.
	/// </summary>
	public void Update(double delta)
	{
		UpdateWarpAndEffects(delta);
		UpdateScroll(delta);
	}

	internal void UpdateWarpAndEffects(double delta)
	{
		UpdateContinuingEffects();
		UpdateWarp(delta);
		// updateAllObjects calls updateCamera once after Link and the other
		// objects. Ordinary gameplay receives that sample from GameRoot's
		// post-object pass; active warps do not reach that pass, so retain the
		// same single sample here while their Link state is moving.
		if (_warpActive && !TransitionObjectPassSuspended)
			UpdateCamera();
	}

	internal void CompleteWarpRequestAfterObjects()
	{
		if (_disposed || !_warpActive || _warpPhase is not (WarpPhase.HoleFall or WarpPhase.FadeSource or WarpPhase.InstantSource or WarpPhase.LeaveScreen)) return;
		byte request = _entities.RuntimeState.ReadField("wWarpTransition2");
		if (request == 0) return;
		// cutscene01 consumes Link's request after this update's object pass.
		_entities.RuntimeState.SetField("wWarpTransition2", 0);
        // warpTransition3's counter-zero visit requests the load, but
        // does not change Link's state0a or initialized warpVar1. A
        // large-room edge selects cutscene03 just like warpTransition2.
        _nativeWalkingFadeSourceSelected = _warpPhase == WarpPhase.LeaveScreen;
        _nativeLinkFadeSourceSelected = _nativeWalkingFadeSourceSelected ||
            _warpPhase is WarpPhase.FadeSource or WarpPhase.InstantSource;
		_nativeFadeWaitsForPalettePoll = _warpPhase == WarpPhase.FadeSource;
		_warpPhase = request == 1 ? WarpPhase.LoadRoom : WarpPhase.FadeOut;
		_warpFrame = 0;
		if (_warpPhase == WarpPhase.FadeOut)
		{
			SetFade(0);
			if (_nativeFadeWaitsForPalettePoll) AdvanceWarpUpdate(); // this source update ends with the first palette visit
		}
	}

	internal void BeginCheckpointRoomLoad()
	{
		// initializeGame / func_5a60 selects loading-room cutscene00.
		// The host has constructed the graph, but no original initialization
		// update or destination object visit has occurred yet.
		RequireActive();
		if (IsTransitioning) throw new InvalidOperationException("Checkpoint entry cannot replace another transition.");
		_player.StageCheckpointLinkAllocation();
		_hud.Hide(); // the file-menu display persists until func_593a selects the room registers.
		_checkpointRoomLoad = true;
		_warpActive = true;
		_warpPhase = WarpPhase.LoadRoom;
		_warpFrame = 0;
		_warpTickAccumulator = 0;
	}

	internal bool InitializeCheckpointRoomBeforeObjects()
	{
		if (!_checkpointRoomLoad || _warpPhase != WarpPhase.LoadRoom) return false;
		// initializeGame returns after loading the room. Link's first
		// state-zero visit belongs to the following cutscene00 update.
		_entities.RuntimeState.SetField("wScrollMode", 2);
		// initializeGame clears live WRAM after mainThreadStart advances
		// the saved playtime. Subsequent visits republish the low byte.
		_entities.RuntimeState.FrameCounter = 0;
		// Native initializeGame calls initializeRoom and parses the object
		// stream (including the placement RNG) on this first main-thread visit.
		_rooms.CurrentRoom.PublishNativeCollisionPadding(_entities.RuntimeState);
		// initializeGame clears wWarpDestPos in both builds. Only Seasons
		// then writes Link's saved short position before initializeRoom.
		var memory = _entities.RuntimeState;
		memory.SetField("wWarpDestPos", memory.Game == OracleGame.Seasons
			? (byte)_rooms.CurrentRoom.GetPackedPosition(_player.PrecisePosition) : (byte)0);
		_entities.LoadRoom(_rooms.ActiveGroup, _rooms.CurrentRoom,
			EnemyPlacementContext.FromRuntime(memory));
		CheckDisplayEraInfoAfterFullRoomLoad();
		_player.ClearNativeLinkRegistersForRoomLoad();
		// initializeGame writes load protection after clearing the object bank.
		GameplayInitialization.RestorePlayer(_rooms.SaveData, _player);
		_player.RequestNativeLinkInitialization();
		_hud.ShowStatusBar(); // func_593a loads common graphics and register state $02.
		_roomLoadColumnReveal = true;
		_roomLoadReveal.SetReveal(_rooms.CurrentRoom.ClearedTilemapTexture, 0);
		_roomArrivalGraphicsInitialization = true;
		_warpPhase = WarpPhase.RoomLoadColumnReveal;
		SetFade(0);
		return true;
	}

	// reloadTileMap calls setScreenTransitionState02 after rebuilding the
	// screen. Ordinary camera/scroll-mode state is restored on that visit.
	internal void RestoreNativeTilemapScreenState()
	{
		var memory = _entities.RuntimeState;
		memory.SetField("wScreenOffsetY", 0);
		memory.SetField("wScreenOffsetX", 0);
		memory.SetField("wInstrumentsDisabledCounter", 8);
		memory.SetField("wScrollMode", 1);
		memory.SetField("wScreenTransitionState", 2);
		memory.SetField("wScreenTransitionState2", 0);
		memory.SetField("wScreenTransitionState3", 0);
	}

	internal bool AdvanceRoomLoadBeforeObjects(double delta)
	{
		if (InitializeCheckpointRoomBeforeObjects()) return true;
		// both loadingRoom and the terminal CUTSCENE_03 fade update return
		// after initializing the room. Destination objects start next tick.
		if (!_warpActive || ExtendedSequenceActive || _warpPhase is not (WarpPhase.FadeOut or WarpPhase.LoadFadedRoom or WarpPhase.LoadRoom))
			return false;
		UpdateWarpAndEffects(delta);
		// cutscene03 and room-pack cutscene05 start mode $07 while the LCD
		// is off. Its first palette visit precedes the destination main pass.
		if (_roomArrivalGraphicsInitialization && (_roomPackArrival is not null || _nativeFadeWaitsForPalettePoll))
			AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
		return true;
	}

	// cutscene03's independent palette thread visits after the main-thread
	// object pass, including its graphics continuations. A falling Link
	// still runs warpTransition5 before the enemy pass.
	internal bool DefersNativeArrivalPaletteUntilTail => _warpActive &&
		_warpPhase == WarpPhase.FadeIn && _nativeFadeWaitsForPalettePoll &&
		_roomPackArrival is null && !_destinationWalk && !ExtendedSequenceActive;

	internal void AdvanceDeferredFallingArrivalBeforeObjects()
	{
		if (!DefersNativeArrivalPaletteUntilTail || !_destinationFall) return;
		if (_deferredFallArrivalReady.HasValue)
			throw new InvalidOperationException("The falling arrival has already visited Link this update.");
		_deferredFallArrivalReady = AdvanceDestinationFall(_destinationFallInitializationPending);
		_destinationFallInitializationPending = false;
	}

	internal bool AdvanceStandingArrivalPaletteBeforeObjects(double delta)
	{
		// the palette thread precedes cutscene01/updateAllObjects. Basic
		// arrivals initialize Link during the fade; its terminal borrow
		// therefore permits the first normal Link update on this same tick.
		if (!_warpActive || _warpPhase != WarpPhase.FadeIn || _destinationWalk ||
			ExtendedSequenceActive) return false;
		// Native cutscene03 has already consumed the load update's palette
		// visit. Its destination main pass must read the published mode before
		// the next palette visit; advancing here would unlock Link or an
		// interaction one main update before the original. The shared object
		// pass advances the stationary arrival at its tail instead.
		if (DefersNativeArrivalPaletteUntilTail) return false;
		// cutscene05 has already advanced the palette when it enables the LCD.
		// This first destination pass uses that offset; only its actual VBlank
		// continuations and the following main pass advance the thread again.
		if (_roomPackArrival is not null && _roomArrivalGraphicsInitialization) return true;
		// warpTransition5 can land in water before the fade ends. Link is
		// already in state $01 when the palette thread releases input.
		var handler = _warps.HandlerFor(_pendingWarp.DestinationTransition);
		if (handler == WarpTransitionHandler.Fall)
		{
			if (_destinationFallInitializationPending || _player.IsRoomWarpFalling) return false;
		}
		else if (handler is not (WarpTransitionHandler.Standing or
				WarpTransitionHandler.SetRespawn or WarpTransitionHandler.Instant or WarpTransitionHandler.KeepFacing or
				WarpTransitionHandler.ParameterFacing or WarpTransitionHandler.Shifted or WarpTransitionHandler.Walk))
			return false;
		UpdateWarpAndEffects(delta);
		return true;
	}

	internal void RequestRoomArrivalGraphicsInitialization() => _roomArrivalGraphicsInitialization = true;

	internal bool TakeRoomArrivalGraphicsInitialization()
	{
		bool firstPass = _roomArrivalGraphicsInitialization;
		_roomArrivalGraphicsInitialization = false;
		return firstPass;
	}

	internal void AdvanceRoomArrivalPaletteDuringGraphicsTransfer()
	{
		// the palette thread keeps running while the room's first object pass
		// yields to VBlank for object graphics, without another Link update.
		if (_nativePaletteDuringGraphicsTransfer && _nativePaletteDirection != 0)
			AdvanceNativeWhiteFade();
		else if (_warpPhase == WarpPhase.FadeIn && !ExtendedSequenceActive)
			AdvanceWarpUpdate(paletteOnly: true);
	}

	internal void HandOffArrivalPaletteToMenu()
	{
		if (TryHandOffStationaryArrivalFade()) return;
		if (!_warpActive || _warpPhase != WarpPhase.FadeIn || !_destinationFall)
			return;
		// openMenu replaces the single native palette thread. Its closing
		// fastFadeinFromWhiteToRoom finishes that replacement; the interrupted
		// ordinary arrival fade is never resumed. Link's fall remains intact.
		if (ArrivalOwnsRoomDarkening) CancelNativeRoomColorFade(_rooms.CurrentRoom);
		_arrivalRoomPaletteResolved = true; // the menu now owns the replacement mode $07.
		_warpFrame = Mathf.Max(_warpFrame, WarpFadeInFrames);
		SetFade(0.0f);
	}

	internal bool CompleteCheckpointRoomLoadAfterObjects()
	{
		if (!_checkpointRoomLoad || _roomLoadColumnReveal) return false;
		// The cutscene00 terminal update is not an ordinary collision pass.
		_checkpointRoomLoad = false;
		_warpActive = false;
		_warpPhase = WarpPhase.None;
		_entities.RuntimeState.SetField("wDisableLinkCollisionsAndMenu", 0);
		_player.DisableInstruments(8);
		NativeObjectStreamDatabase.For(AssetRoot).CompleteRoomInitialization(_entities.RuntimeState);
		_rooms.MarkCurrentRoomVisited();
		return true;
	}

	internal void BeginLinkUpdate()
	{
		_tileWarpCheckRequested = false;
		if (_warpPhase == WarpPhase.RoomLoadColumnReveal && _warpFrame == 0 &&
			_entities.RuntimeState.ReadField("wLinkForceState") == Player.WarpingState)
		{
			_entities.RuntimeState.SetField("wLinkForceState", 0);
			if (_destinationWalk)
			{
				_player.InitializeNativeLinkCollisionProperties();
				InitializeWarpWalk(_warpWalkStart, (Vector2I)(_warpWalkEnd - _warpWalkStart).Sign(), WarpEnterFrames);
				// linkState00 writes visiblec1 before consuming the force
				// request. warpTransition3 retains that same physical byte.
                _player.PublishNativeLinkVisibility(0xc1);
                _nativeDestinationWalkVisibleFlags = _entities.RuntimeState.ReadWramByte(0xd01a);
				// screenTransitionState1 resets the camera after warpTransition3 places Link, before revealing columns.
				ResetCamera();
				_entities.RuntimeState.SetField("wMenuDisabled", 1);
			}
		}
		// A non-column walking arrival has already prepared its position.
		// Its first real Link visit, not the room loader, publishes visibility.
		if (_warpPhase == WarpPhase.FadeIn && _destinationWalk && _destinationWalkFrame == 0 && !ExtendedSequenceActive)
		{
            _player.InitializeNativeLinkCollisionProperties();
            _player.PublishNativeLinkVisibility(0xc1);
            _nativeDestinationWalkVisibleFlags = _entities.RuntimeState.ReadWramByte(0xd01a);
		}
		if (!_standingArrivalPending) return;
		_standingArrivalPending = false;
		_player.InitializeStandingWarpAnimation();
		WarpTransitionHandler handler = _warps.HandlerFor(_pendingWarp.DestinationTransition);
		// A full destination's state00 first writes c1. The ordinary
		// standing handler sets bit7; invisible arrival instead clears it.
		// Keep the low priority/terrain flags owned by the original.
		if (handler != WarpTransitionHandler.Invisible)
			_player.PublishNativeLinkVisibility(0xc1);
		else
			_player.Visible = false;
		if (handler == WarpTransitionHandler.Shifted)
			_player.SetScriptedPosition(_player.PrecisePosition - new Vector2(8,0));
		if (handler == WarpTransitionHandler.Walk)
			_player.InitializePackedWalkingWarpMotion((_pendingWarp.DestinationParameter & 4) != 0 ? Vector2I.Down : Vector2I.Up);
		else if (handler == WarpTransitionHandler.ParameterFacing)
			_player.Face((Vector2I)OracleObjectMath.StrictCardinalVector((_entities.RuntimeState.ReadField("wcc50") & 3) * 8));
		else if (handler is not (WarpTransitionHandler.KeepFacing or WarpTransitionHandler.Invisible))
			_player.Face(_warps.FacingDirection(_rooms.CurrentRoom.ActiveCollisions,_rooms.CurrentRoom.GetMetatile(_player.PrecisePosition)));
		if (handler is WarpTransitionHandler.SetRespawn or WarpTransitionHandler.Shifted)
		{
			// warpUpdateRespawnPoint records both points only outside sidescroll groups.
			if (_rooms.ActiveGroup < 6) _player.SetLocalRespawnPosition(_player.PrecisePosition);
			_deathRespawnPoints.RecordWarpDestination(_pendingWarp.DestinationTransition);
		}
	}

	internal void RequestTileWarpCheck() => _tileWarpCheckRequested = true;

	internal bool CheckRequestedTileWarp(Player player)
	{
		bool requested = _tileWarpCheckRequested;
		_tileWarpCheckRequested = false;
		return requested && CheckTileWarp(player);
	}

	public bool CheckTileWarp(Player player)
	{
		if (_warpActive || _scroll.Active) return false;
		if (_entities.NativeWarpTilesDisabled) return false;
		OracleRoomData room = _rooms.CurrentRoom;
		Vector2 linkPosition = OracleObjectMath.ToPixelPosition(player.Position);
		if (player.TopDownAirborne || _entities.TextActiveSource() ||
			_entities.RuntimeState.ReadField("wWarpsDisabled") != 0)
			return false;
		Vector2 standingPoint = linkPosition + new Vector2(0, 4);
		int position = room.GetPackedPosition(standingPoint);
		byte tile = room.GetMetatile(standingPoint);
		int deactivatedWarp = _entities.RuntimeState.ReadField("wEnteredWarpPosition");
		if (deactivatedWarp != 0xff)
		{
			if (deactivatedWarp == position ||
				(deactivatedWarp - 1 == position &&
					_warps.IsWarpTile(room.ActiveCollisions, tile)))
			{
				return false;
			}
		}

		if (deactivatedWarp != 0xff)
			ClearDeactivatedWarp();


		// unlike func_60e9's earlier wLinkInAir check, checkTileWarps rejects
		// nonzero Link.zh and wLinkGrabState after updating the entered-warp
		// marker. A later hook/item pass can
		// change Z after Link's air-state update. Screen edges are separate.
		if (player.TopDownAirZ != 0 || _entities.MenuDisablesWarpTiles)
			return FinishUnmatchedTileWarpCheck();

		bool chimney = _warps.TryGetWarpTileParameter(room.ActiveCollisions,tile,out byte parameter) && parameter == 1;
		if (chimney)
		{
			// checkTileWarps@chimney bypasses grab/centering after clearing the native parents and damage block.
			player.ClearNativeItemParents();
			player.DropHeldItemsForScript();
			player.ResetLinkInvincibility();
		}
		else if (player.GrabStateActive) return FinishUnmatchedTileWarpCheck();

		if (!TryResolveTileWarp(room,position,tile,out Warp warp,out bool staircaseCue))
			return FinishUnmatchedTileWarpCheck();
		if (!chimney && !LinkWithinTileWarpBounds(
				room, position, linkPosition))
		{
			return FinishUnmatchedTileWarpCheck();
		}
		if (staircaseCue)
			_sound.PlaySound(SoundId.SndEnterCave);
		ApplyWarp(player, warp);
		return true;
	}

	private bool FinishUnmatchedTileWarpCheck()
	{
		// checkWarpsTopDown falls through to checkScreenEdgeWarps even when
		// checkTileWarps rejects height/menu/grab or finds no tile source.
		// Its $ff write precedes findScreenEdgeWarpSource's scroll-mode gate.
		// An actual boundary match is resolved by CheckRoomExit below.
		_entities.RuntimeState.SetField("wTmpcec0", 0xff);
		return false;
	}

	private bool TrySelectScreenEdgeWarp(
		OracleRoomData room, Vector2I direction, Vector2 position, out Warp warp)
	{
		_entities.RuntimeState.SetField("wTmpcec0", 0xff);
		if (!_warps.TryGetEdgeWarp(_rooms.ActiveGroup, room.Id, direction,
				position, out warp))
			return false;
		// bank4.findScreenEdgeWarpSource @foundWarpSource clears the byte.
		_entities.RuntimeState.SetField("wTmpcec0", 0);
		return true;
	}

	/// <summary>
	/// Mirrors wEnteredWarpPosition. Hazard respawns write Link's object
	/// position before the invisible delay so a safe anchor on a stair or
	/// doorway cannot immediately initiate another warp.
	/// </summary>
	public void DeactivateWarpAtPlayerPosition(Player player)
	{
		OracleRoomData room = _rooms.CurrentRoom;
		Vector2 linkPosition =
			OracleObjectMath.ToPixelPosition(player.Position);
		_entities.RuntimeState.SetField("wEnteredWarpPosition", (byte)room.GetPackedPosition(linkPosition));
	}

	/// <summary>
	/// Mirrors checkLinkCloseEnoughToWarpTileCenter and its horizontally
	/// adjacent multi-tile-door branch. The original tests Link's high-byte
	/// coordinates after selecting the standing tile at yh+4.
	/// </summary>
	internal static bool LinkWithinTileWarpBounds(
		OracleRoomData room,
		int packedPosition,
		Vector2 linkPosition)
	{
		byte collision = room.GetTerrainInfo(
			PackedPositionCenter(packedPosition)).Collision;
		int yOffset = collision == 0 ? 4 : 2;
		if (!WarpAxisWithinCenter(linkPosition.Y, yOffset))
			return false;

		bool multiTileDoor =
			WarpDatabase.For(room.AssetRoot).IsWarpTile(
				room.ActiveCollisions,
				MetatileAtPackedPosition(room, packedPosition + 1)) ||
			WarpDatabase.For(room.AssetRoot).IsWarpTile(
				room.ActiveCollisions,
				MetatileAtPackedPosition(room, packedPosition - 1));
		return collision != 0 || multiTileDoor ||
			WarpAxisWithinCenter(linkPosition.X, 0);
	}

	private static bool WarpAxisWithinCenter(float coordinate, int offset)
	{
		int withinTile = (Mathf.FloorToInt(coordinate) + offset) & 0x0f;
		return withinTile is >= 4 and <= 13;
	}

	private static byte MetatileAtPackedPosition(
		OracleRoomData room,
		int packedPosition)
	{
		int x = packedPosition & 0x0f;
		int y = packedPosition >> 4;
		if (x < 0 || x >= room.WidthInTiles ||
			y < 0 || y >= room.HeightInTiles)
		{
			return 0xff;
		}
		return room.GetMetatile(PackedPositionCenter(packedPosition));
	}

	private static Vector2 PackedPositionCenter(int packedPosition) => new(
		(packedPosition & 0x0f) * OracleRoomData.MetatileSize +
			OracleRoomData.MetatileSize / 2.0f,
		(packedPosition >> 4) * OracleRoomData.MetatileSize +
			OracleRoomData.MetatileSize / 2.0f);

	/// <summary>Samples and commits immediately. The shared object pass can separate those steps.</summary>
	public void CheckRoomExit(Player player)
	{
		SampleRoomExit(player);
		CommitRoomExit(player);
	}

	internal void CommitRoomExit(Player player)
	{
		if (_disposed || IsTransitioning || !player.NativeObjectSlotAllocated)
			return;
		if (_entities.RuntimeState.ReadField("wScrollMode") == 0)
		{
			// bank1.func_4000 omits the boundary pass. cutscene01 still
			// checks screen-edge warp sources, whose scroll gate rejects it.
			FinishUnmatchedTileWarpCheck();
			return;
		}

		OracleRoomData room = _rooms.CurrentRoom;
		Vector2 pixel = OracleObjectMath.ToPixelPosition(
			_entities.PlayerScreenTransitionOwner?.ScreenTransitionPosition ?? player.PrecisePosition);
		// bank4.findScreenEdgeWarpSource requires scroll bit $04 and uses
		// the accepted boundary direction, not Link's clamped coordinate.
		Vector2I direction = RoomExitPending ? _screenBoundary.PendingDirection : Vector2I.Zero;
		if (!AllScreenTransitionsDisabledSource() && !_entities.TextActiveSource() && direction.Y != 0 &&
			TrySelectScreenEdgeWarp(room, direction, pixel, out Warp warp))
		{
			_screenBoundary.ClearDelay();
			ApplyWarp(player, warp);
			return;
		}
		if (direction == Vector2I.Zero ||
			!TryGetScreenTransitionDestination(direction, out int targetId) ||
			!_rooms.HasRoom(_rooms.ActiveGroup, targetId))
			return;
		BeginScroll(player, direction, targetId);
		_hud.Refresh();
	}

	// bank0.updateAllObjects calls bank1.screenTransitionState2 before
	// cutscene01 selects a toggle. Its clamp and state3 request survive
	// cutscene02; only the later getNextActiveRoom starts destination loading.
	internal void SampleRoomExit(Player player)
	{
		if (_disposed || IsTransitioning) return;
		if (!player.NativeObjectSlotAllocated)
		{
			if (_entities.RuntimeState.ReadField("wScrollMode") != 0)
				ScreenBoundaryController.ClampRetiredLink(player, _rooms.CurrentRoom);
			return;
		}
		if (RoomExitPending) return;
		_screenBoundary.Sample(player, _rooms.CurrentRoom,
			_entities.PlayerScreenTransitionOwner);
	}

	public bool HasNeighborFor(Vector2 point)
	{
		OracleRoomData room = _rooms.CurrentRoom;
		Vector2I direction = point.X < 0 ? Vector2I.Left
			: point.X >= room.Width ? Vector2I.Right
			: point.Y < 0 ? Vector2I.Up
			: Vector2I.Down;
		bool hasEdgeWarp = _warps.TryGetEdgeWarp(
			_rooms.ActiveGroup,
			room.Id,
			direction,
			point,
			out _);
		return hasEdgeWarp ||
			(TryGetScreenTransitionDestination(direction, out int id) &&
				_rooms.HasRoom(_rooms.ActiveGroup, id));
	}

	internal void BeginLedgeScroll(Player player)
	{
		RequireActive();
		const int sourceDirection = ScreenBoundaryController.ForcedDown;
		if (IsTransitioning)
		{
			throw new InvalidOperationException(
				"LINK_STATE_JUMPING_DOWN_LEDGE tried to start source " +
				$"transition ${sourceDirection:x2} during another transition.");
		}
		// linkState12 publishes after its landing calculation. The later
		// object-tail boundary pass consumes bit 7 before room loading.
		_entities.RuntimeState.SetField("wScreenTransitionDirection",sourceDirection);
	}



	/// <summary>Pack changes use a faded full reload instead of continuous scrolling.</summary>
	public void BeginScroll(Player player, Vector2I direction, int targetId)
	{
		RequireActive();
		_screenBoundary.Request(direction);
		CommitScreenTransition(direction);
		using var diagnostics = OracleRoomLoadDiagnostics.Begin("scroll", _rooms.ActiveGroup, targetId);
		OracleRoomData source = _rooms.CurrentRoom;
		if (_rooms.RequiresRoomPackFade(_rooms.ActiveGroup, source.Id, targetId))
		{
			// cutscene01 marks the outgoing objects before checkRoomPack.
			// The faded edge uses the same allocation lifecycle as a scroll.
			NativeObjectEnabledState.MarkRoomObjectsForDeletion(_entities.RuntimeState);
			PrepareRoomPackTransition(targetId);
			// cutscene01 -> checkRoomPack -> CUTSCENE_05 performs a full
			// reload. func_4493 adds byte offsets to the clamped coordinates,
			// preserving the orthogonal coordinate and both subpixels.
			Vector2 arrival = player.PrecisePosition;
			if (direction.X != 0)
				arrival.X = (direction.X > 0 ? 10 : 150) + arrival.X - Mathf.Floor(arrival.X);
			else
				arrival.Y = (direction.Y > 0 ? 9 : 118) + arrival.Y - Mathf.Floor(arrival.Y);
			var warp = new Warp(_rooms.ActiveGroup, source.Id, -1, 0, 0,
				_rooms.ActiveGroup, targetId,
				((Mathf.FloorToInt(arrival.Y) >> 4) << 4) | (Mathf.FloorToInt(arrival.X) >> 4),
				0, WarpDestinationTransition.Basic);
			BeginWarp(player, warp, false, forceFadeOut: true, preserveItemParentsUntilReload: true);
			_roomPackArrival = arrival;
			_scrollDirection = direction;
			return;
		}
		// coalesce only the synchronous setup's texture publications; the
		// screenTransitionState3-5 graphics schedule remains in UpdateScroll.
		// palette/VRAM writes, native initialization and RNG keep their order.
		using var texturePublication = _rooms.DeferTexturePublication();
		Image sourceGraphics = source.CaptureLiveGraphics();
		Color[,] sourceColors = source.BackgroundPalettes.Capture();
		diagnostics?.Mark("source-snapshot");
		OracleRoomData target = _rooms.GetRoom(_rooms.ActiveGroup, targetId);
		diagnostics?.Mark("destination-data");
		IPlayerScreenTransitionRoomEntity? transitionOwner =
			_entities.PlayerScreenTransitionOwner;
		UpdateCamera();
		Vector2 start =
			transitionOwner?.ScreenTransitionPosition ??
			player.PrecisePosition;
		_scrollDirection = direction;
		_scrollTickAccumulator = 0;
		_scroll.Begin(start, direction, source, target);
		int previousDarkness = DungeonRoomIsDark(source) ? source.TemporaryBackgroundPaletteOffset ?? 0 : 0;
		_scrollDarkness = DungeonRoomIsDark(target) && !SkipDungeonDarkening(target)
			? unchecked((sbyte)LightableTorchDatabase.For(AssetRoot).FullDarkParameter) : 0;
		if (_scrollDarkness < 0)
			_scroll.IncludeDarkeningDelay(previousDarkness - _scrollDarkness);

		Vector2 transitionEnd = _scroll.DestinationPosition;
		// the two rooms share one camera. Their origins stay a room apart
		// even when the camera is still catching up to Link at the edge.
		Vector2 incomingStartOffset = -_scroll.FinishOffset;
		_entities.ReservedKeyDoor?.BeginScreenTransition();
		_entities.ReservedPushBlock?.BeginScreenTransition();
		_entities.RuntimeState.SetField("wScrollMode",8);
		_rooms.SetLoadedRoom(_rooms.ActiveGroup, target, updateMinimap: false);
		_entities.SetScreenShakeMagnitude(0);
		if (previousDarkness < 0 || _scrollDarkness < 0)
			target.SetTemporaryBackgroundPaletteOffset(previousDarkness);
		// screenTransitionState2 writes the edge-clamped high coordinate
		// before destination object initialization observes Link.
		if (transitionOwner is null)
			player.SetScriptedPosition(start);
		_deathRespawnPoints.RecordRoomInitialization();
		_roomView.StartScreenTransition(target, direction, _scroll.Distance, incomingStartOffset);
		_entities.BeginScreenTransition(
			_rooms.ActiveGroup, target, incomingStartOffset, direction,
			target.GetPackedPosition(transitionEnd), player);
		diagnostics?.Mark("destination-objects");
		_scroll.BindGraphics(source, target, sourceGraphics, sourceColors, _rooms.SaveData,
			_entities.RuntimeState.ReadField("wRoomStateModifier"));
		diagnostics?.Mark("transition-graphics");
		_scrollPlayerOwner = transitionOwner;
		_scrollPlayerOwner?.BeginScreenTransition(target);
		// State0 may change either coordinate (platform contact), not only
		// the orthogonal one (soldierSubid05 writes w1Link.xh=$50).
		// transitionUpdateScrollAndLinkPosition adds to the resulting live
		// coordinates; it does not restore the pre-initialization position.
		if (_scrollPlayerOwner is null)
			start = player.PrecisePosition;
		_scroll.SetStart(start);
		if (_scrollPlayerOwner is null)
		{
			player.BeginScrollingTransition(start);
		}
		else
		{
			_scrollPlayerOwner.SetScreenTransitionPosition(
				start, Vector2.Zero, player);
		}
	}

	// bank0.func_1383 loads the next layout without initializeRoom. Link
	// state $0e skips both the per-step motion and finishScrollingTransition.
	internal void BeginBackgroundScroll(Vector2I direction, int targetId)
	{
		RequireActive();
		if (IsTransitioning || !_player.BackgroundScrollActive)
			throw new InvalidOperationException("func_1383 requires Link state $0e and an idle camera.");
		using var publication = _rooms.DeferTexturePublication();
		var source = _rooms.CurrentRoom;
		var graphics = source.CaptureLiveGraphics();
		var colors = source.BackgroundPalettes.Capture();
		_screenBoundary.Request(direction);
		var memory = _entities.RuntimeState;
		memory.SetField("wScrollMode", 8);
		memory.SetField("wScreenTransitionState2", 0);
		memory.SetField("wScreenTransitionState3", 0);
		_sound.SelectRoomMusic(_rooms.ActiveGroup, targetId, _rooms.SaveData);
		var target = _rooms.ScrollCutsceneBackground(targetId);
		_entities.SetScreenShakeMagnitude(0);
		_entities.RebindCutsceneBackground(target);
		_scrollDirection = direction;
		_scrollTickAccumulator = 0;
		_scrollDarkness = 0;
		_scroll.Begin(_player.PrecisePosition, direction, source, target);
		_roomView.StartScreenTransition(target, direction, _scroll.Distance, -_scroll.FinishOffset);
		_scroll.BindGraphics(source, target, graphics, colors, _rooms.SaveData, memory.ReadField("wRoomStateModifier"));
	}

	private protected void BeginRoomReload(Player player)
	{
		RequireActive();
		if (IsTransitioning) return;
		OracleRoomData room = _rooms.CurrentRoom;
		Vector2 arrival = player.PrecisePosition;
		var warp = new Warp(_rooms.ActiveGroup, room.Id, -1, 0, 0, _rooms.ActiveGroup, room.Id,
			room.GetPackedPosition(arrival), 0, WarpDestinationTransition.Basic) { PreserveDestinationSeason = true };
		BeginWarp(player, warp, false, forceFadeOut: true, preserveItemParentsUntilReload: true);
		if (!_warpActive) return;
		_roomPackArrival = arrival;
		_scrollDirection = Vector2I.Zero;
		// bank1.triggerFadeoutTransition starts mode $01 after the object
		// pass. The palette thread visits it immediately and then sleeps
		// wPaletteThread_updateRate frames between successive offsets.
		_warpFadeOutRate = Math.Max(1, (int)_entities.RuntimeState.ReadField("wPaletteThread_updateRate"));
		_warpFadeOutFrames = 1 + (WarpFadeFrames - 1) * _warpFadeOutRate;
		_roomReloadPaletteScheduled = true;
		AdvanceWarpUpdate();
	}

	/// <summary>Advance only a scroll active at the start of this object pass.</summary>
	public void UpdateScroll(double delta)
	{
		if (_disposed) return;
		_scrollTickAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
		while (_scroll.Active && _scrollTickAccumulator + 0.000001 >= 1.0)
		{
			_scrollTickAccumulator -= 1.0;
			AdvanceScrollUpdate();
		}
		if (!_scroll.Active)
			_scrollTickAccumulator = 0;
	}

	private void ResetLoadedScrollGraphics()
	{
		_scroll.ResetGraphics(_rooms.CurrentRoom);
	}

	private bool DungeonRoomIsDark(OracleRoomData room)
	{
		const int dark = 0x80; // DUNGEONROOMPROPERTY_DARK
		int dungeon = _rooms.GetDungeonIndex(room.Group, room.Id);
		return dungeon >= 0 && _rooms.DungeonMaps.GetDungeon(dungeon).TryGetRoom(room.Id, out var cell) &&
			(cell.Properties & dark) != 0;
	}

	private protected virtual bool SkipDungeonDarkening(OracleRoomData room) => false;

	private void BeginScrollRoomFade()
	{
		_nativePaletteDirection = 0;
		_nativeDarkeningRoom = _rooms.CurrentRoom;
		_nativeDarkeningOffset = _nativeDarkeningRoom.TemporaryBackgroundPaletteOffset ?? 0;
		_nativeRoomColorSpeed = 1;
		_nativeRoomColorTarget = _scrollDarkness;
		_scrollRoomFade = true;
	}

	internal void AdvanceScrollRoomFade()
	{
		if (!_scrollRoomFade) return;
		AdvanceNativeRoomColorFade(_rooms.CurrentRoom);
		_scroll.RefreshOutgoingPalette();
		_scrollRoomFade = _nativeDarkeningRoom is not null;
	}

	private void AdvanceScrollUpdate()
	{
		if (!_scroll.Active)
			return;
		// cutscene00 can return to gameplay before state 3 moves a pixel.
		// keep the source background through the pending fade.
		if (_scroll.NativePhase.State == 3 && _entities.RuntimeState.ReadField("wScrollMode") == 1 &&
			_entities.RuntimeState.ReadField("wWarpTransition2") != 0)
		{
			_scroll.Cancel();
			_roomView.CancelTransition();
			_player.DisableInstruments(8);
			// no state 5 position adjustment or animal respawn checkpoint.
			_scrollPlayerOwner = null;
			_entities.FinishScreenTransition();
			_rooms.UpdateMinimapLocation();
			return;
		}
		// bank1.checkDarkenRoom starts the palette thread in state 3.
		// state 4 can upload graphics while the screen darkens.
		AdvanceScrollRoomFade();
		if (_scroll.NativePhase.State == 3 && _scrollDarkness < 0)
			BeginScrollRoomFade();
		// bank1.screenTransitionState5Substate0 resets both axes to Link
		// after graphics setup and before the first row or column moves.
		if (_scroll.NativePhase is { State: 5, Substate: 0 })
		{
			if (_scrollRoomFade) return;
			SetCameraOrigin(GetCameraOrigin(_rooms.CurrentRoom, _scroll.LinkPosition));
			// screenTransitionState5Substate0 resets both shake counters after resetCamera.
			_entities.ClearScreenShakeCounters();
		}
		bool positionChanged = _scroll.Advance();
		var phase = _scroll.NativePhase;
		_entities.RuntimeState.SetField("wScreenTransitionState",phase.State);
		_entities.RuntimeState.SetField("wScreenTransitionState2",phase.Substate);
		_entities.RuntimeState.SetField("wScreenTransitionState3",phase.Step);
		if (!_scroll.Active) _entities.RuntimeState.SetField("wScrollMode",1);
		if (!positionChanged) return;
		Vector2 linkPosition = _scroll.LinkPosition;
		float scrollPixels = _scroll.Pixels;
		Vector2 screenScroll = new(_scrollDirection.X * scrollPixels, _scrollDirection.Y * scrollPixels);
		_roomView.SetTransitionFrame(_scroll.Frame);
		if (_player.BackgroundScrollActive)
			linkPosition = _player.PrecisePosition;
		else
			_entities.SetScreenTransitionOffsets(-screenScroll, -_scroll.FinishOffset - screenScroll);
		if (_scrollPlayerOwner is null)
		{
			_player.SetScrollingTransitionPosition(
				linkPosition, screenScroll);
		}
		else
		{
			_scrollPlayerOwner.SetScreenTransitionPosition(
				linkPosition, -screenScroll, _player);
		}
		if (_scroll.Active)
			return;

		_scroll.FinishGraphics();
		// checkBrightenRoom runs on the final scroll update, before gameplay resumes.
		if (_scrollDarkness == 0 && _rooms.CurrentRoom.TemporaryBackgroundPaletteOffset is < 0)
			BeginScrollRoomFade();
		_player.DisableInstruments(8);
		_roomView.FinishTransition();
		if (_player.BackgroundScrollActive) return;
		Vector2 destinationPosition =
			linkPosition + _scroll.FinishOffset;
		if (_scrollPlayerOwner is null)
		{
			_player.FinishScrollingTransition(destinationPosition);
		}
		else
		{
			_scrollPlayerOwner.FinishScreenTransition(
				destinationPosition, _player);
		}
		ScrollingTransitionFinished?.Invoke(_scrollDirection);
		_entities.FinishScreenTransition();
		_rooms.UpdateMinimapLocation();
		_scrollPlayerOwner = null;
		ResetCamera();
	}

	/// <summary>Uses the native fade delay.</summary>
	/// <exception cref="InvalidOperationException">The delay is neither one nor four updates.</exception>
	public virtual void ApplyWarp(Player player, Warp warp)
	{
		if (warp.NativeFadeDelay is not (1 or 4))
			throw new InvalidOperationException($"Unsupported native warp fade delay {warp.NativeFadeDelay}.");
		// A direct room-object request goes straight to cutscene03, where
		// the first destination object pass can wait for visible-LCD VRAM.
		bool alreadyTransitioning = _warpActive;
		BeginWarp(player, warp, warp.NativeFadeDelay == 4, directObjectFade: warp.DirectFadeOut);
		if (!alreadyTransitioning && warp.DirectFadeOut && _warpActive && _warpPhase == WarpPhase.FadeOut)
		{
			// Room-object requests are consumed after updateAllObjects, like
			// applyWarpTransition2. Its first palette visit belongs to this
			// source update; cutscene03 polls the terminal palette next visit.
			_nativeFadeWaitsForPalettePoll = true;
			AdvanceWarpUpdate();
		}
	}

	// setWarpDestVariables installs bytes only. A native cutscene may return
	// to CUTSCENE_01, which consumes them after the following object pass.
	internal void RequestNativeFadeOutWarp(Warp warp, bool linkHandlerRequest = false)
	{
		RequireActive();
		if (_nativeWarpRequested || IsTransitioning)
			throw new InvalidOperationException("setWarpDestVariables: a warp is already pending.");
		_pendingWarp = warp;
		_nativeWarpRequested = true;
		_nativeWarpRequestedByLinkHandler = linkHandlerRequest;
	}

	internal bool BeginRequestedNativeWarp(Player player)
	{
		if (!_nativeWarpRequested) return false;
		bool linkHandlerRequest = _nativeWarpRequestedByLinkHandler;
        bool underwaterNormalSource = linkHandlerRequest && _pendingWarp.DirectFadeOut &&
            player.NativeDispatchId == SpecialObjectId.Link && player.NativeDispatchState == 1;
		CancelRequestedNativeWarp();
		BeginWarp(player, _pendingWarp, delayedFadeOut: _pendingWarp.NativeFadeDelay == 4, forceFadeOut: true);
		if (linkHandlerRequest && _warpActive && _warpPhase == WarpPhase.FadeOut)
		{
            _nativeUnderwaterSourceSelected = underwaterNormalSource;
			// Link's wWarpTransition2=$03 is consumed after the object pass,
			// with the first palette visit before the next main update. The
			// terminal whiteout returns; cutscene03 loads on its next visit.
			_nativeFadeWaitsForPalettePoll = true;
			AdvanceWarpUpdate();
		}
		return true;
	}

	internal void CancelRequestedNativeWarp()
	{
		_nativeWarpRequested = false;
		_nativeWarpRequestedByLinkHandler = false;
	}

	/// <summary>
	/// Starts cutscene $03's ordinary white fade even when the source warp
	/// byte is $00. Some scripted interactions install the warp and select
	/// the cutscene independently instead of encoding a fade in that byte.
	/// </summary>
    public void ApplyWarpWithFadeOut(Player player, Warp warp, bool preserveActiveState08 = false)
    {
        BeginWarp(player, warp, false, forceFadeOut: true,preserveActiveState08: preserveActiveState08);
    }

	// a native cutscene can select CUTSCENE_03 after its own palette has
	// already reached white. Keep that palette; load on the next update.
	internal void ApplyWarpAfterNativeFadeOut(Player player, Warp warp)
	{
		BeginWarp(player, warp, false, forceFadeOut: true);
		_warpFrame = _warpFadeOutFrames;
		SetFade(1.0f);
	}

	internal void CancelPendingFadeOutWarp(int destinationGroup, int destinationRoom)
	{
		// a cancelled room event may still have a source-side fade request.
		// The terminal load invokes room-entry cancellation too; that committed
		// load must retain its arrival transition.
		if (!_warpActive || ExtendedSequenceActive || _warpPhase != WarpPhase.FadeOut ||
			_warpFrame >= _warpFadeOutFrames ||
			_pendingWarp.DestinationIsIndex ||
			_pendingWarp.DestinationGroup != destinationGroup || _pendingWarp.DestinationRoom != destinationRoom)
			return;
		_warpActive = false;
		_warpPhase = WarpPhase.None;
		_warpFrame = 0;
		_warpTickAccumulator = 0;
		_roomPackArrival = null;
		ClearRoomLoadColumnReveal();
		SetFade(0);
	}

	/// <summary>Selects the four-update fade cadence and optionally suppresses destination music.</summary>
	public void ApplyWarpWithDelayedFadeOut(
		Player player, Warp warp, bool suppressDestinationMusic = false)
	{
		BeginWarp(player, warp, true,
			suppressDestinationMusic: suppressDestinationMusic);
	}

	/// <summary>Starts a native cutscene03 fade whose terminal palette visit precedes the room-load handler.</summary>
	internal void ApplyNativeCutsceneWarp(Player player, Warp warp)
	{
		if (_warpActive) return;
		if (warp.NativeFadeDelay is not (1 or 4))
			throw new InvalidOperationException($"Unsupported native warp fade delay {warp.NativeFadeDelay}.");
        // A cutscene can install hardcoded wWarpTransition2 directly.
        // Unlike initiateWarp, it need not select Link state0a first.
		BeginWarp(player, warp, delayedFadeOut: warp.NativeFadeDelay == 4, forceFadeOut: true);
		if (_warpActive && _warpPhase == WarpPhase.FadeOut)
			_nativeFadeWaitsForPalettePoll = true;
	}

	/// <summary>Descends one floor at the same packed position via cutscene $03 and TRANSITION_DEST_FALL ($05).</summary>
	public void ApplyDungeonHoleWarp(Player player, int packedPosition)
	{
		if (_warpActive)
		{
			throw new InvalidOperationException(
				"A dungeon warphole descent cannot start during another transition.");
		}
		if (TryGetSpecialHoleWarp(packedPosition,out Warp keepWarp))
		{
			BeginWarp(player, keepWarp, delayedFadeOut: false);
			return;
		}
		int dungeon = _rooms.CurrentDungeonIndex;
		if (dungeon < 0)
		{
			throw new InvalidOperationException(
				$"TILETYPE_WARPHOLE in room {_rooms.ActiveGroup:x1}:" +
				$"{_rooms.CurrentRoom.Id:x2} cannot resolve a dungeon floor.");
		}

		DungeonCell destination = _rooms.DungeonMaps.DungeonHoleDestination(
			dungeon,
			_rooms.CurrentRoom.Id);
		// bank1.initiateFallDownHoleWarp writes the warp bytes and transition
		// request only. The foreground consumes them after Link's object pass.
		RequestNativeFadeOutWarp(
			new Warp(
				_rooms.ActiveGroup,
				_rooms.CurrentRoom.Id,
				packedPosition,
				EdgeMask: 0,
				SourceTransition: WarpSourceTransition.FadeOut,
				DestinationGroup: _rooms.ActiveGroup,
				DestinationRoom: destination.Room,
				DestinationPosition: packedPosition,
				DestinationParameter: 0,
				DestinationTransition: WarpDestinationTransition.Fall),
			linkHandlerRequest: true);
	}

	private protected void BeginWarp(
		Player player,
		Warp warp,
		bool delayedFadeOut,
		bool forceFadeOut = false,
		bool suppressDestinationMusic = false,
		bool directObjectFade = false,
		bool preserveItemParentsUntilReload = false,
        bool preserveActiveState08 = false)
	{
		RequireActive();
		if (_warpActive) return;
		if (!CanBeginWarp(player, warp, delayedFadeOut || forceFadeOut || warp.DirectFadeOut || warp.DirectRoomLoad)) return;
		if (warp.DestinationIsIndex ? !Enumerable.Range(0,256).Any(room => _rooms.HasRoom(warp.DestinationGroup,room)) :
			!_rooms.HasRoom(warp.DestinationGroup,warp.DestinationRoom))
			throw new NotSupportedException($"bank4.applyWarpDest_b04: {AssetRoot} warp from ${warp.SourceGroup:x1}:${warp.SourceRoom:x2} " +
				$"to ${warp.DestinationGroup:x1}:${warp.DestinationRoom:x2} {(warp.DestinationIsIndex ? "(native index)" : "room")} has no imported room content.");
		RequireOrdinaryHandlers(warp,delayedFadeOut || forceFadeOut || warp.DirectFadeOut || warp.DirectRoomLoad);
        // Direct cutscene03 requests skip the source Link warp handler.
        // Capture the actual admitted normal owner before marking the
        // presentation transitional. Palette-only visits do not change D0.
        // Retain already-published source Link appearance at the warp
        // request. The palette-only host skips Link's ordinary object visit.
        bool ordinarySourceWarp = !delayedFadeOut && !forceFadeOut && !warp.DirectFadeOut && !warp.DirectRoomLoad &&
            _warps.HandlerFor(warp.SourceTransition) is WarpTransitionHandler.FadeOut or WarpTransitionHandler.Instant or WarpTransitionHandler.Walk &&
            player.NativeDispatchId == SpecialObjectId.Link && !player.CompanionRideActive &&
            !player.MinecartRideActive && !player.RaftRideActive;
        _nativeSourceFadeVisibleFlags = ordinarySourceWarp && player.NativeLinkVisibilityPublished
            ? _entities.RuntimeState.ReadWramByte(0xd01a) : null;
        _nativeSourceFadeCollisionType = ordinarySourceWarp && player.NativeLinkCollisionTypePublished
            ? _entities.RuntimeState.ReadWramByte(0xd024) : null;
        _nativeDestinationWalkVisibleFlags = null;
        // A direct cutscene03 warp requested by an already-admitted state08
        // script leaves that physical handler live until loadingRoom.
        _nativeState08FadeSourceSelected = preserveActiveState08 &&
            player.NativeDispatchId == SpecialObjectId.Link && player.NativeDispatchState == 8;
        bool directNormalSource = (delayedFadeOut || forceFadeOut || warp.DirectFadeOut || warp.DirectRoomLoad) &&
            player.NativeDispatchId == SpecialObjectId.Link && player.NativeDispatchState == 1 &&
            !player.CompanionRideActive && !player.MinecartRideActive && !player.RaftRideActive;
		_dialogue.Close();
		_pendingWarp = warp;
		_roomPackArrival = null;
		_suppressDestinationMusic = suppressDestinationMusic;
		OnOrdinaryWarpStarting();
		_warpActive = true;
		_warpFrame = 0.0f;
		_warpFadeOutFrames = delayedFadeOut ? DelayedWarpFadeFrames : WarpFadeFrames;
		_warpFadeOutRate = delayedFadeOut ? 4 : 1;
		_roomReloadPaletteScheduled = false;
		_directObjectFade = directObjectFade;
		_nativeFadeWaitsForPalettePoll = false;
        _nativeLinkFadeSourceSelected = _nativeWalkingFadeSourceSelected = false;
        _nativeUnderwaterSourceSelected = false;
        _nativeCutsceneNormalSourceSelected = directNormalSource;
		_warpTickAccumulator = 0;
		ClearRoomLoadColumnReveal();
		_destinationWalk = false;
		_destinationFall = false;
		_destinationFallInitializationPending = false;
		_deferredFallArrivalReady = null;
		_standingArrivalPending = false;
		if (warp.DirectRoomLoad)
		{
			// setWarpDestVariables / applyWarpTransition2 $01 selects
			// loadingRoom after the source object pass. Link remains live
			// until the next main-thread room initialization visit.
			var memory = _entities.RuntimeState;
			memory.SetField("wWarpDestGroup", (byte)((warp.DestinationIsIndex ? 0 : 0x80) |
                (warp.PreserveDestinationSeason ? 0x40 : 0) | warp.DestinationGroup));
			memory.SetField("wWarpDestRoom", (byte)warp.DestinationRoom);
			memory.SetField("wWarpDestPos", (byte)warp.DestinationPosition);
			memory.SetField("wWarpTransition", (byte)(0x80 | warp.DestinationParameter << 4 | warp.DestinationTransition));
			memory.SetField("wWarpTransition2", 0);
			_warpPhase = WarpPhase.LoadRoom;
			SetFade(0);
			return;
		}
		// initiateWarp requests wLinkForceState=$0a; it does not dispatch
		// warpTransition2 itself. State03 never calls checkLinkForceState,
		// so lethal recoil can select a stair but cannot start its fade.
		// Keep the selected warp while Link continues dying. Direct
		// cutscene-owned fades bypass this request.
		if (player.IsDying && !delayedFadeOut && !forceFadeOut && !warp.DirectFadeOut)
		{
			_warpPhase = WarpPhase.AwaitingLinkState;
			return;
		}
		var sourceHandler = _warps.HandlerFor(warp.SourceTransition);
		bool sourceAlreadyHandled = delayedFadeOut || forceFadeOut || warp.DirectFadeOut;
		if (sourceAlreadyHandled || sourceHandler != WarpTransitionHandler.Hole &&
			!(warp.EdgeMask != 0 && sourceHandler == WarpTransitionHandler.Walk))
		{
			// warpTransition2/4 only request the load; initiateWarp has already
			// frozen item dispatch with $1e. clearItems/clearAllParentItems
			// belong to the subsequent destination reload, not the source tile.
			// The dungeon-stair fallback writes the same fade request directly.
			// Sources which explicitly clear items (chimney, hole) already do so
			// before entering this common fade lifecycle.
			bool retainSourceItems = sourceHandler is WarpTransitionHandler.FadeOut or WarpTransitionHandler.Instant;
			player.BeginRoomWarpTransition(preserveItemParentsUntilReload || retainSourceItems,
                preserveState08UntilReload: _nativeState08FadeSourceSelected ||
                    directObjectFade && player.NativeDispatchId == SpecialObjectId.Link && player.NativeDispatchState == 8);
		}
		if (delayedFadeOut || forceFadeOut || warp.DirectFadeOut)
		{
			_warpPhase = WarpPhase.FadeOut;
			SetFade(0.0f);
			return;
		}
		switch (sourceHandler)
		{
			case WarpTransitionHandler.Hole:
				_warpPhase=WarpPhase.HoleFall;
				player.RequestHoleWarp((byte)(warp.SourceParameter << 4 | warp.SourceTransition));
				SetFade(0);
				break;
			case WarpTransitionHandler.FadeOut:
				// initiateWarp selects $0a. Link's next admitted visit requests
				// cutscene03; the foreground consumes that after the object pass.
				player.RequestNativeWarp((byte)(warp.SourceParameter << 4 | warp.SourceTransition));
				_warpPhase = WarpPhase.FadeSource;
				SetFade(0.0f);
				break;
			case WarpTransitionHandler.Walk when warp.EdgeMask != 0:
				// initiateScreenEdgeWarp queues state $0a after Link's normal
				// update. warpTransition3 initializes on the next Link visit.
				player.RequestNativeWarp((byte)(warp.SourceParameter << 4 |
					(warp.SourceGroup >= 6 ? 0x30 : 0x10) | warp.SourceTransition));
				_warpPhase = WarpPhase.WalkSource;
				break;
			case WarpTransitionHandler.Walk:
				StartSourceWarpWalk(warp, player.Position);
				break;
			case WarpTransitionHandler.Instant:
				// initiateWarp selects Link state $0a. The source object pass
				// still runs with the native category mask on the next visit.
				player.RequestNativeWarp((byte)(warp.SourceParameter << 4 | warp.SourceTransition));
				_warpPhase = WarpPhase.InstantSource;
				break;
			default:
				SetFade(1.0f);
				LoadWarpDestination();
				break;
		}
	}

	private void StartSourceWarpWalk(Warp warp, Vector2 position)
	{
		Vector2I direction = (warp.SourceParameter & 4) != 0 ? Vector2I.Down : Vector2I.Up;
		_warpPhase = WarpPhase.LeaveScreen;
		_warpFrame = 0;
		InitializeWarpWalk(position, direction, WarpLeaveFrames);
		_sound.PlaySound(SoundId.SndEnterCave);
	}

	private void InitializeWarpWalk(Vector2 position, Vector2I direction, float frames)
	{
		_warpWalkStart = position;
		_warpWalkStep = _player.BeginRoomWarpWalk(position, direction);
		_warpWalkEnd = position + _warpWalkStep * (frames - 1);
	}

	private protected virtual bool CanBeginWarp(Player player, Warp warp, bool sourceAlreadyHandled) => true;

	private protected void RequireOrdinaryHandlers(Warp warp, bool sourceAlreadyHandled)
	{
		WarpTransitionHandler source = _warps.HandlerFor(warp.SourceTransition);
		// a direct CUTSCENE_03 load has already bypassed Link's source handler.
		if (!sourceAlreadyHandled && warp.SourceTransition != 0 && source is not
			(WarpTransitionHandler.FadeOut or WarpTransitionHandler.Walk or WarpTransitionHandler.Instant or WarpTransitionHandler.Hole))
			throw new NotSupportedException($"{AssetRoot}{_warps.HandlerSource(warp.SourceTransition)}: source mode 0x{warp.SourceTransition:x2} " +
				$"({source}) requires its native sequence before an ordinary room load.");
		if (warp.DestinationIsIndex) return;
		WarpTransitionHandler arrival = _warps.HandlerFor(warp.DestinationTransition);
		if (!IsFallingArrival(arrival) && arrival is not (WarpTransitionHandler.Standing or WarpTransitionHandler.SetRespawn or
			WarpTransitionHandler.Walk or WarpTransitionHandler.Instant or
			WarpTransitionHandler.KeepFacing or WarpTransitionHandler.ParameterFacing or WarpTransitionHandler.Shifted or WarpTransitionHandler.Invisible))
			throw new NotSupportedException($"{AssetRoot}{_warps.HandlerSource(warp.DestinationTransition)}: destination mode 0x{warp.DestinationTransition:x2} " +
				$"({arrival}) is not bound to the ordinary arrival lifecycle.");
	}

	public virtual void UpdateWarp(double delta)
	{
		if (_disposed || !_warpActive)
			return;
		_warpTickAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
		while (_warpActive && _warpTickAccumulator + 0.000001 >= 1.0)
		{
			_warpTickAccumulator -= 1.0;
			AdvanceWarpUpdate();
		}
		if (!_warpActive) _warpTickAccumulator = 0;
	}

	private void AdvanceWarpUpdate(bool paletteOnly = false)
	{
		_warpFrame++;
		switch (_warpPhase)
		{
			case WarpPhase.AwaitingLinkState:
				break;
			case WarpPhase.WalkSource:
			case WarpPhase.FadeSource:
			case WarpPhase.InstantSource:
				if (_entities.RuntimeState.ReadField("wLinkForceState") != Player.WarpingState ||
					NativePaletteFadeActive || _entities.RuntimeState.ReadField("wPaletteThread_mode") != 0 ||
					(_entities.RuntimeState.ReadField("wScrollMode") & 0x0e) != 0) break;
				_entities.RuntimeState.SetField("wLinkForceState", 0);
				if (_warpPhase == WarpPhase.WalkSource)
				{
					_player.BeginRoomWarpTransition();
					StartSourceWarpWalk(_pendingWarp, _player.PrecisePosition);
					break;
				}
				_entities.RuntimeState.SetField("wWarpTransition2", _warpPhase == WarpPhase.FadeSource ? (byte)3 : (byte)1);
				_sound.PlaySound(SoundId.SndEnterCave);
				break;
			case WarpPhase.LoadFadedRoom:
				LoadWarpDestination();
				break;
			case WarpPhase.LoadRoom:
				_entities.RuntimeState.SetField("wDisabledObjects", 0);
				LoadWarpDestination();
				break;
			case WarpPhase.FadeOut:
				SetFade((1 + Mathf.Floor((_warpFrame - 1) / _warpFadeOutRate)) / WarpFadeMaximumOffset);
				if (_warpFrame >= _warpFadeOutFrames)
				{
					SetFade(1.0f);
					// cutscene03 has already polled the palette on the update
					// that stops it. Dispatch the room load on its next visit.
					if (_nativeFadeWaitsForPalettePoll || _roomReloadPaletteScheduled) _warpPhase = WarpPhase.LoadFadedRoom;
					else LoadWarpDestination();
				}
				break;
			case WarpPhase.LeaveScreen:
				// warpTransition3 decrements $10 before moving; its zero
				// update requests the load without a sixteenth displacement.
				float leaveFrame = Mathf.Min(_warpFrame, WarpLeaveFrames - 1);
				_player.SetRoomWarpWalkPosition(
					_warpWalkStart + _warpWalkStep * leaveFrame);
				if (_warpFrame >= WarpLeaveFrames)
				{
					if (_pendingWarp.EdgeMask == 0) LoadWarpDestination();
					else
					{
						var memory = _entities.RuntimeState;
						memory.SetField("wScrollMode", 1);
						memory.SetField("wMenuDisabled", 0);
						memory.SetField("wWarpTransition2", (byte)((memory.ReadField("wWarpTransition") >> 4) & 3));
					}
				}
				break;
			case WarpPhase.FadeIn:
				bool destinationReady = !paletteOnly && (!_destinationFall ||
					(_deferredFallArrivalReady ?? AdvanceDestinationFall(_destinationFallInitializationPending)));
				// A graphics-transfer VBlank runs the palette thread, not Link's
				// destination handler. Preserve the fall's fixed point and first
				// visit until the next real object update.
				if (!paletteOnly)
				{
					_deferredFallArrivalReady = null;
					_destinationFallInitializationPending = false;
					if (_destinationWalk)
					{
						AdvanceEntranceWalk();
						destinationReady &= _destinationWalkFrame >= WarpEnterFrames;
					}
				}
				SetFade((WarpFadeFrames - _warpFrame) / WarpFadeMaximumOffset);
				if (_warpFrame >= WarpFadeInFrames)
				{
					// paletteFadeHandler07 hands the white fade to mode $05
					// when checkDarkenRoom selected a dark destination. The
					// new thread begins at offset zero on this same visit.
					if (!_arrivalRoomPaletteResolved)
					{
						_arrivalRoomPaletteResolved = true;
						var room = _rooms.CurrentRoom;
						if (DungeonRoomIsDark(room) && !SkipDungeonDarkening(room))
							BeginNativeRoomDarkening(unchecked((sbyte)LightableTorchDatabase.For(AssetRoot).FullDarkParameter));
					}
					else if (ArrivalOwnsRoomDarkening)
						AdvanceNativeRoomColorFade(_rooms.CurrentRoom);
					if (destinationReady && !ArrivalOwnsRoomDarkening)
						FinishWarp();
				}
				break;
			case WarpPhase.RoomLoadColumnReveal:
				if (AdvanceRoomLoadPaletteBeforeReveal())
				{
					_warpFrame--;
					break;
				}
				AdvanceRoomColumnReveal();
				if (_warpFrame >= RoomLoadRevealCompletionFrame)
				{
					ClearRoomLoadColumnReveal();
					_warpFrame = 0.0f;
					if (_checkpointRoomLoad)
					{
						// cutscene00 finishes without a warp destination handler.
						_entities.RuntimeState.SetField("wScrollMode", 1);
						_player.DisableInstruments(8); // setInstrumentsDisabledCounterAndScrollMode
						// release only after the remaining updateAllObjects tail.
						break;
					}
					if (_destinationWalk)
						_warpPhase = WarpPhase.EnterScreen;
					else
						FinishWarp();
				}
				break;
			case WarpPhase.EnterScreen:
				AdvanceEntranceWalk();
				if (_destinationWalkFrame >= WarpEnterFrames)
					FinishWarp();
				break;
		}
	}

	// warpTransition3 retains LINK_STATE_WARPING throughout the source walk
	// and the destination column reveal/entrance walk. Only the destination
	// counter-zero visit restores LINK_STATE_NORMAL; a queued source request
	// alone must not change the state seen by later objects.
    // The Link source handler has actually consumed force-state $0a.
    // A queued request remains normal Link; direct object fades do not
    // enter warpTransition2/4 just because they use the same presentation.
    internal bool NativeLinkFadeSourceWarp => _warpActive &&
        (_nativeLinkFadeSourceSelected && _warpPhase is WarpPhase.FadeOut or WarpPhase.LoadFadedRoom or WarpPhase.LoadRoom ||
         _warpPhase is WarpPhase.FadeSource or WarpPhase.InstantSource &&
         _entities.RuntimeState.ReadField("wLinkForceState")==0 &&
         _entities.RuntimeState.ReadField("wWarpTransition2") is 1 or 3);
    internal bool NativeWalkingFadeSourceSelected => NativeLinkFadeSourceWarp && _nativeWalkingFadeSourceSelected;
    internal bool NativeSourceFadeVisibilityRetained => NativeLinkFadeSourceWarp &&
        _nativeSourceFadeVisibleFlags is byte flags && _entities.RuntimeState.ReadWramByte(0xd01a) == flags;
    internal bool NativeSourceFadeCollisionRetained => NativeLinkFadeSourceWarp &&
        _nativeSourceFadeCollisionType is byte type && _entities.RuntimeState.ReadWramByte(0xd024) == type;
    // warpTransition3 has no writes to the live draw register. Capture
    // the admitted source publication or the destination state00 write
    // independently of the movement counter and retain while unchanged.
    internal bool NativeWalkingVisibilityRetained => NativeLinkWalkingWarp && !ExtendedSequenceActive &&
        (_warpPhase == WarpPhase.LeaveScreen ? _nativeSourceFadeVisibleFlags : _nativeDestinationWalkVisibleFlags) is byte flags &&
        _entities.RuntimeState.ReadWramByte(0xd01a) == flags;
    // checkForUnderwaterTransition / overworldSwimmingState3 request a
    // direct fade from the normal Link handler, not LINK_STATE_WARPING.
    internal bool NativeUnderwaterSourceFade =>
        _nativeWarpRequested && _nativeWarpRequestedByLinkHandler && _pendingWarp.DirectFadeOut ||
        _warpActive && _nativeUnderwaterSourceSelected && _warpPhase is WarpPhase.FadeOut or WarpPhase.LoadFadedRoom;
    internal bool NativeDirectObjectFadeSource => _warpActive && (_directObjectFade || _nativeState08FadeSourceSelected) &&
        _warpPhase is WarpPhase.FadeOut or WarpPhase.LoadFadedRoom;
    // An object-issued $01 request selects loadingRoom without changing
    // the admitted D0 handler. Its page remains live until the next load.
    internal bool NativeCutsceneNormalSourceTransition => _warpActive && _nativeCutsceneNormalSourceSelected &&
        (_warpPhase is WarpPhase.FadeOut or WarpPhase.LoadFadedRoom ||
         _warpPhase == WarpPhase.LoadRoom && _pendingWarp.DirectRoomLoad);
    internal bool NativePendingOrdinaryLinkWarp => _warpActive &&
        _warpPhase is WarpPhase.FadeSource or WarpPhase.InstantSource or WarpPhase.WalkSource &&
        _entities.RuntimeState.ReadField("wLinkForceState")==Player.WarpingState;

	internal bool NativeLinkWalkingWarp =>
		_warpActive && (_warpPhase == WarpPhase.LeaveScreen ||
			_destinationWalk && _destinationWalkFrame < WarpEnterFrames &&
			_warpPhase is WarpPhase.RoomLoadColumnReveal or WarpPhase.FadeIn or WarpPhase.EnterScreen);

	// The source walk starts with $10; the counter-zero visit requests
	// the room load without moving. Expose that actual lifecycle clock.
	internal int? NativeSourceWalkingWarpCounter => _warpActive && _warpPhase == WarpPhase.LeaveScreen
		? Math.Max(0, (int)WarpLeaveFrames - (int)_warpFrame) : null;
	// During a column-reveal destination, the first Link visit consumes
	// the actual force request and initializes the entrance movement.
	// Subsequent reveal visits leave $1c untouched; EnterScreen consumes
	// it through the real entrance movement clock. Do not infer the
	// pre-initialization value or a different fade-owned arrival.
	internal int? NativeDestinationWalkingWarpCounter =>
		_warpActive && _destinationWalk && !ExtendedSequenceActive &&
		_warpPhase is WarpPhase.RoomLoadColumnReveal or WarpPhase.EnterScreen &&
		_entities.RuntimeState.ReadField("wLinkForceState") == 0 &&
		_destinationWalkFrame < WarpEnterFrames
			? (int)WarpEnterFrames - _destinationWalkFrame : null;
	internal int? NativeWalkingWarpCounter => NativeSourceWalkingWarpCounter ?? NativeDestinationWalkingWarpCounter;


	private void AdvanceEntranceWalk()
	{
		// warpTransition3 decrements $1c before moving. Its zero visit
		// restores scroll/menu control without taking a 28th step.
		if (++_destinationWalkFrame < WarpEnterFrames)
		{
			_entities.RuntimeState.SetField("wScrollMode", 0);
			_player.SetRoomWarpWalkPosition(_warpWalkStart + _warpWalkStep * _destinationWalkFrame);
		}
		else if (_destinationWalkFrame == WarpEnterFrames)
		{
			_entities.RuntimeState.SetField("wScrollMode", 1);
			_entities.RuntimeState.SetField("wMenuDisabled", 0);
		}
	}

	private protected void LoadWarpDestination()
	{
		Warp warp = _warps.ResolveDestination(_pendingWarp, _rooms.SaveData);
		if (!_rooms.HasRoom(warp.DestinationGroup,warp.DestinationRoom))
			throw new NotSupportedException($"bank4.applyWarpDest_b04: {warp.NativeSource ?? AssetRoot} resolved unavailable room 0x{warp.DestinationGroup:x1}:0x{warp.DestinationRoom:x2}.");
		if (!ExtendedSequenceActive) RequireOrdinaryHandlers(warp,sourceAlreadyHandled:true);
		_pendingWarp = warp;
		bool loadingRoom = _warpPhase == WarpPhase.LoadRoom;
		_roomLoadColumnReveal = loadingRoom || _warpFadeOutFrames != DelayedWarpFadeFrames && UsesRoomLoadColumnReveal(warp);
		using var publication = _rooms.DeferTexturePublication();
		_roomView.ClearHorizontalWave();
		BeforeDestinationLoad();
		if (_roomReloadPaletteScheduled)
		{
			// checkDarkenRoomAndClearPaletteFadeState clears the scheduler
			// rate before fadeinFromWhiteToRoom begins its normal cadence.
			_entities.RuntimeState.SetField("wPaletteThread_updateRate", 0);
			_roomReloadPaletteScheduled = false;
		}

		// loadingRoom clears the source room's interaction memory before
		// applying and initializing the destination. Terrain-owned transient
		// interactions such as INTERAC_SPLASH follow that same full-load
		// boundary instead of surviving under the destination tilemap.
		WarpDestinationLoading?.Invoke();
        _nativeLinkFadeSourceSelected = _nativeWalkingFadeSourceSelected = false;
        _nativeUnderwaterSourceSelected = false;
        _nativeCutsceneNormalSourceSelected = false;
		_player.ResetDeathAnimationForRoomLoad();
		// loadingRoom and cutscene03 clear w1Link before applyWarpDest.
		// cutscene05 retains the object across room-pack changes.
		if (_roomPackArrival is null && !ExtendedSequenceActive && !warp.MountedArrival)
		{
			_player.ClearItemsForFullRoomLoad();
			_player.ResetSwimmingForRoomLoad();
			_player.Face(Vector2I.Up);
		}
		WarpTransitionHandler arrivalHandler = _warps.HandlerFor(warp.DestinationTransition);
		if (_roomPackArrival is null && !warp.MountedArrival)
		{
			_entities.RuntimeState.SetField("wWarpDestPos", (byte)warp.DestinationPosition);
			_entities.RuntimeState.SetField("wWarpTransition", (byte)(0x80 | warp.DestinationParameter << 4 | warp.DestinationTransition));
		}
		if (loadingRoom)
		{
			// applyWarpDest publishes the packed Link position before initializeRoom.
			_player.SetScriptedPosition(PackedPositionCenter(warp.DestinationPosition));
			_entities.RuntimeState.SetField("wLinkForceState", Player.WarpingState);
		}
		BeforeDestinationLayout(warp);
		// full room loading retains the mounted animal slot. Update its room
		// and packed destination before the factory reconstitutes that slot.
        bool mountedPackArrival = false;
		if (_entities.PlayerRidingObject && CompanionRuntimeState.AnyActive(_entities.RuntimeState))
		{
			ActiveCompanion companion = CompanionRuntimeState.Read(_entities.RuntimeState);
			if (companion.Id is SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh)
			{
				Vector2 destination;
				if (_roomPackArrival is not null && _scrollDirection != Vector2I.Zero)
				{
                    mountedPackArrival = true;
					// bank1.func_4493 indexes w1Companion while mounted. Link's riding
					// offset and the packed warp tile do not participate in this addition.
					const int packOffsetPixels = 0x70;
					// up/right add $70, down/left add $90 (−$70 modulo $100).
					var offset = new Vector2(_scrollDirection.X, -_scrollDirection.Y) * packOffsetPixels;
					destination = OracleObjectPosition.FromPixels(companion.Position + offset).PrecisePosition;
				}
				else
				{
					destination = PackedPositionCenter(warp.DestinationPosition);
					if (warp.MountedArrival)
						destination += companion.Position - companion.Position.Floor();
					if (arrivalHandler == WarpTransitionHandler.Shifted) destination.X -= 8;
				}
				CompanionRuntimeState.Update(_entities.RuntimeState, companion.Id,
					destination, companion.Direction);
				if (!warp.MountedArrival)
					CompanionRuntimeState.SetLastAnimalMountPosition(_rooms.SaveData, destination);
			}
		}
		OracleRoomData room = LoadDestinationRoom(warp);
		_roomView.SetRoom(room);
		// bank1.screenTransitionState1 starts at camera X + $50. Mask the
		// entire playfield once in screen space, including actors and priority tiles.
		if (_roomLoadColumnReveal)
			_roomLoadReveal.SetReveal(room.ClearedTilemapTexture, 0);
		// room-palette darkening belongs to the source room. Time-warp already
		// clears it above; ordinary/delayed warps must not carry it into the
		// destination either (notably after an Essence get sequence).
		_roomView.ClearBackgroundFade();
		// standard warp loading clears wEnemiesKilledList only when the
		// destination's wDungeonIndex is $ff. Dungeon-to-dungeon warps retain
		// the same transient last-eight-room suppression as scrolling.
		if (_rooms.CurrentDungeonIndex < 0 && _roomPackArrival is null && !warp.MountedArrival)
			_entities.ClearRecentEnemyDefeats();
		if (warp.MountedArrival)
		{
			// cutscene04 leaves Link at the source until the next rider copy.
			DeactivateWarpAtPlayerPosition(_player);
			_entities.RuntimeState.SetField("wWarpDestPos", _entities.RuntimeState.ReadField("wEnteredWarpPosition"));
		}
		else if (_roomPackArrival is { } arrival)
		{
			// cutscene05 calls func_4493 without replacing Link's object or animation.
            // Mounted func_4493 adjusts only wLinkObjectIndex (the animal); the
            // next updateAllObjects rider copy publishes Link's wrapped position.
			if (!mountedPackArrival)
                _player.WarpTo(arrival, preserveNativeAnimation: true, preserveNativeAngle: true, preserveNativeContact: true, preserveNativeSubstate: true);
			// cutscene05 publishes the retained Link position through both
			// native packed warp bytes before initializeRoom and later parses.
			byte packed = (byte)room.GetPackedPosition(_player.PrecisePosition);
			_entities.RuntimeState.SetField("wWarpDestPos", packed);
			_entities.RuntimeState.SetField("wEnteredWarpPosition", packed);
			DeactivateWarpAtPlayerPosition(_player);
		}
		else
			// cutscene03: applyWarpDest places Link before setEnteredWarpPosition,
			// including normal packed destinations of warpTransition3.
			_entities.RuntimeState.SetField("wEnteredWarpPosition", (byte)warp.DestinationPosition);
		InitializeDestinationEntities(room,warp);
		CheckDisplayEraInfoAfterFullRoomLoad();

		Vector2 spawn;
		if (_roomPackArrival is not null || warp.MountedArrival)
		{
			spawn = _player.PrecisePosition;
		}
		else if (arrivalHandler == WarpTransitionHandler.Walk)
		{
			Vector2I direction = (warp.DestinationParameter & 0x04) != 0 ? Vector2I.Down : Vector2I.Up;
			bool entersFromScreen = true;
			if (warp.DestinationPosition == 0xff)
			{
				float middleX = _rooms.ActiveGroup >= 4 ? 0x78 : 0x50;
				spawn = new Vector2(middleX, direction == Vector2I.Up ? room.Height : -16.0f);
			}
			else if ((warp.DestinationPosition & 0xf0) == 0xf0)
			{
				float x = (warp.DestinationPosition & 0x0f) * OracleRoomData.MetatileSize;
				if (_rooms.ActiveGroup >= 4) x += 8.0f;
				spawn = new Vector2(x, direction == Vector2I.Up ? room.Height : -16.0f);
			}
			else
			{
				int tileX = warp.DestinationPosition & 0x0f;
				int tileY = (warp.DestinationPosition >> 4) & 0x0f;
				spawn = new Vector2(tileX * OracleRoomData.MetatileSize + 8, tileY * OracleRoomData.MetatileSize + 8);
				entersFromScreen = false;
			}
			if (entersFromScreen)
			{
				_warpWalkStart = spawn;
				_warpWalkEnd = spawn + (Vector2)direction * (WarpEnterFrames - 1);
				_destinationWalk = true;
				_destinationWalkFrame = 0;
				if (!loadingRoom)
				{
					InitializeWarpWalk(spawn, direction, WarpEnterFrames);
					_entities.RuntimeState.SetField("wMenuDisabled", 1);
				}
			}
			else
			{
				// warpTransition3:@destInit only runs the 28-update entrance
				// walk for destination positions $ff or $f0-$ff. A normal
				// packed position is placed during the room load. The first
				// Link visit then runs initLinkStateAndAnimateStanding.
				_destinationWalk = false;
				_standingArrivalPending = !ExtendedSequenceActive;
				_player.WarpTo(spawn);
				_player.Face(_standingArrivalPending ? Vector2I.Up : direction);
			}
		}
		else if (IsFallingArrival(arrivalHandler))
		{
			int tileX = warp.DestinationPosition & 0x0f;
			int tileY = (warp.DestinationPosition >> 4) & 0x0f;
			Vector2 shortPosition = new(
				tileX * OracleRoomData.MetatileSize + 8,
				tileY * OracleRoomData.MetatileSize + 8);
			spawn = shortPosition;
			_destinationFall = true;
			// full loading leaves LINK_STATE_00 and a forced $0a request.
			// linkSetState dispatches warpTransition5_00 immediately when
			// the first object update consumes that forced state request.
			_destinationFallInitializationPending = true;
			_player.WarpTo(spawn);
			_player.Face(Vector2I.Up); // clearScreenVariablesAndWramBank1.
			// the cleared Link object stays hidden until linkState00 consumes
			// the forced warp state and initializes its airborne presentation.
			_player.Visible = false;
		}
		else
		{
			int tileX = warp.DestinationPosition & 0x0f;
			int tileY = (warp.DestinationPosition >> 4) & 0x0f;
			spawn = new Vector2(tileX * OracleRoomData.MetatileSize + 8, tileY * OracleRoomData.MetatileSize + 8);
			// Link's first destination dispatch precedes initialized actors;
			// loading the room itself does not run warpTransition0/1/A/C/E/F.
			_standingArrivalPending = !ExtendedSequenceActive;
			PlaceStandingWarpDestination(spawn);
		}

		if (_roomPackArrival is null && !ExtendedSequenceActive && !warp.MountedArrival)
		{
			// bank1.func_593a saves the packed arrival and the cleared Link
			// direction before the destination state's first special-object visit.
			_player.SetLocalRespawnPosition(PackedPositionCenter(warp.DestinationPosition), Vector2I.Up);
			_player.ClearNativeLinkRegistersForRoomLoad();
		}
		// a full warp has allocated a new Link object but its cleared visible
		// byte remains zero until the first standing or walking-state visit.
		// Room-pack/mounted and scrolling handoffs retain their objects.
		if (_standingArrivalPending || _destinationWalk && !ExtendedSequenceActive ||
			warp.DestinationTransition == WarpDestinationTransition.Invisible)
			_player.Visible = false;
		BeginDestinationPresentation(spawn);
		// loadingRoom enables the LCD before the first object pass, including
		// while screenTransitionState1 reveals the new room's columns.
		_roomArrivalGraphicsInitialization = !ExtendedSequenceActive &&
			(_warpPhase == WarpPhase.RoomLoadColumnReveal || _warpPhase == WarpPhase.FadeIn &&
				(_nativeFadeWaitsForPalettePoll || _directObjectFade || _roomPackArrival is not null || warp.MountedArrival ||
				 _warpFadeOutFrames == DelayedWarpFadeFrames));
		_warpFrame = 0.0f;
		ResetCamera();
		// Ages cutscene03 clears wDontUpdateStatusBar after initializeRoom.
		// Full loading replaces any cutscene BG occupying the status strip.
		if (_rooms.SaveData.Game == OracleGame.Ages) _hud.ShowStatusBar();
		else _hud.RestoreStatusBarPresentation();
		CommonGraphicsReloadRequested?.Invoke();
		_hud.Refresh();
		// cutscene03 starts fadeinFromWhiteToRoom after initializeRoom.
		// Outgoing event cleanup can restore its old fade color during that
		// load; the new arrival owns the final white endpoint.
		if (!ExtendedSequenceActive)
			SetFade(_roomLoadColumnReveal ? 0.0f : 1.0f);
	}
	private protected virtual void PlaceStandingWarpDestination(Vector2 spawn) => _player.WarpTo(spawn);

	/// <summary>Called after full room loads; ordinary scrolling retains banner state.</summary>
	internal bool CheckDisplayEraInfoAfterFullRoomLoad()
	{
		return EraOrSeasonInfoDatabase.For(AssetRoot).TryDisplay(_rooms,_entities);
	}

	private protected virtual bool AdvanceDestinationFall(bool initializing)
	{
		if (!initializing)
			return _player.AdvanceRoomWarpFall();
		// objectGetZAboveScreen samples the packed destination before
		// warpTransition5_00 subtracts $04 from Link's Y.
		int screenY = Mathf.FloorToInt(WorldToGameplayScreen(_player.PrecisePosition).Y);
		_player.SetScriptedPosition(_player.PrecisePosition + new Vector2(0, -4));
		_player.BeginRoomWarpFall(Player.RoomWarpFallInitialZ(screenY), nativeWarpArrival: true);
		return false;
	}


	// once the destination's first object pass has initialized Link, cutscene01
	// can replace the arrival palette with a menu or interaction palette.
	// The admitted ordinary destination completed its state00/warp handler
	// on the first Link visit. Subsequent palette visits retain state01.
	// Invisible, extended, mounted and actual walking handlers own other states.
	internal bool NativeStationaryArrivalNormalLink => _warpActive && (_warpPhase is WarpPhase.FadeIn or WarpPhase.RoomLoadColumnReveal) &&
		!_standingArrivalPending && !_destinationWalk && !_destinationFall && !ExtendedSequenceActive &&
		_roomPackArrival is null && !_pendingWarp.MountedArrival &&
		_warps.HandlerFor(_pendingWarp.DestinationTransition) != WarpTransitionHandler.Invisible;

	private bool StationaryArrivalFadeCanHandoff =>
		_warpActive && _warpPhase == WarpPhase.FadeIn && _warpFrame > 0 &&
		!_standingArrivalPending && !_roomArrivalGraphicsInitialization &&
		!_destinationWalk && !_destinationFall && !ExtendedSequenceActive;

	internal bool TryHandOffStationaryArrivalFade()
	{
		if (!StationaryArrivalFadeCanHandoff) return false;
		if (ArrivalOwnsRoomDarkening) CancelNativeRoomColorFade(_rooms.CurrentRoom);
		FinishWarp();
		return true;
	}

	private protected void FinishWarp()
	{
		_entities.RuntimeState.SetField("wScrollMode", 1);
		// cutscene04/05 retain the active rider object and its animation cursor.
		// Completing the palette must not run the ordinary Link warp reset.
		bool retainedMount = (_roomPackArrival is not null || _pendingWarp.MountedArrival) &&
			CompanionRuntimeState.ControlsLink(_entities.RuntimeState);
		// A destination interaction can select Link's native special-object
		// handler while the palette is still fading in. Completing the palette
		// cannot reinitialize that object's state, counters or animation.
		bool retainedLinkSpecialObject = _player.NativeObjectSlotAllocated &&
			_entities.RuntimeState.ReadWramByte(0xd001) == SpecialObjectId.LinkCutscene;
		if (!retainedMount && !retainedLinkSpecialObject)
		{
			// Full room loads clear Object.angle. Ordinary standing handlers do
			// not write it; warpTransition3 explicitly selects up/down even for
			// packed destinations. Water entry retains that angle during its lock.
			int? arrivalAngle = null;
			if (!ExtendedSequenceActive && _roomPackArrival is null && !_pendingWarp.MountedArrival)
			{
				arrivalAngle = _warps.HandlerFor(_pendingWarp.DestinationTransition) switch
				{
					WarpTransitionHandler.Walk => (_pendingWarp.DestinationParameter & 4) != 0 ? ObjectAngle.Down : ObjectAngle.Up,
					WarpTransitionHandler.Standing or WarpTransitionHandler.SetRespawn or WarpTransitionHandler.Instant or
					WarpTransitionHandler.KeepFacing or WarpTransitionHandler.ParameterFacing or WarpTransitionHandler.Shifted or
					WarpTransitionHandler.Invisible or WarpTransitionHandler.Fall => ObjectAngle.Up,
					_ => null
				};
			}
			// A basic standing or falling destination changes pose/direction,
			// not the local checkpoint sampled by func_593a. Only the completed
			// entrance walk calls warpUpdateRespawnPoint at this stage.
			bool recordLocalRespawn = ExtendedSequenceActive || _roomPackArrival is not null ||
				_pendingWarp.MountedArrival || _destinationWalk && _rooms.ActiveGroup < 6;
			_player.FinishRoomWarpTransition(_destinationWalk ? _warpWalkEnd :
				_roomPackArrival is not null ? _player.PrecisePosition : _player.Position,
				arrivalMovementAngle: arrivalAngle, preserveNativeAnimation: _roomPackArrival is not null,
				preserveNativeAngle: _roomPackArrival is not null, recordSafe: recordLocalRespawn,
				preserveNativeSubstate: _roomPackArrival is not null,
				preserveNativeVisibility: !ExtendedSequenceActive && !_pendingWarp.MountedArrival &&
					_warps.HandlerFor(_pendingWarp.DestinationTransition) != WarpTransitionHandler.Invisible,
				retainWalkingMotion: _destinationWalk && !ExtendedSequenceActive &&
					_destinationWalkFrame >= WarpEnterFrames && _roomPackArrival is null && !_pendingWarp.MountedArrival,
                retainFallingMotion: _destinationFall && !ExtendedSequenceActive &&
                    _roomPackArrival is null && !_pendingWarp.MountedArrival &&
                    _warps.HandlerFor(_pendingWarp.DestinationTransition) == WarpTransitionHandler.Fall);
		}
		if (_warps.HandlerFor(_pendingWarp.DestinationTransition) is not (WarpTransitionHandler.SetRespawn or WarpTransitionHandler.Shifted))
			_deathRespawnPoints.RecordWarpDestination(_pendingWarp.DestinationTransition);
		OnWarpFinished();
		_destinationWalk = false;
		_destinationFall = false;
		_warpActive = false;
		_roomPackArrival = null;
		_warpPhase = WarpPhase.None;
		// link.s warpTransitionF keeps objectSetInvisible after arrival;
		// FinishRoomWarpTransition/WarpTo must not publish Link again.
		if (!retainedLinkSpecialObject)
			_player.Visible = _pendingWarp.DestinationTransition != WarpDestinationTransition.Invisible;
		ClearRoomLoadColumnReveal();
		SetFade(0.0f);
	}

	public void ClearDeactivatedWarp()
	{
		_entities.RuntimeState.SetField("wEnteredWarpPosition", 0xff);
	}

	/// <summary>Sample after interaction-owned displacement so the view follows the final player position.</summary>
	public void UpdateCamera()
	{
		if (_disposed) return;
		if (_scroll.Active || CutsceneCameraFrozen || !_entities.NativeCameraUpdatesAllowed)
			return;
		Vector2 focusPosition =
			NativeCameraFocus ??
			_entities.SwitchHook?.CameraFocus ??
			_entities.PlayerScreenTransitionOwner?.ScreenTransitionPosition ??
			_player.Position;
		Vector2 target = GetCameraOrigin(
			_rooms.CurrentRoom, focusPosition);
		var memory = _entities.RuntimeState;
		const int cameraMoving = 0x80;
		byte scrollMode = (byte)(memory.ReadField("wScrollMode") & ~cameraMoving);
		if (_rooms.CurrentRoom.Width <= OracleRoomData.ViewportWidth &&
			_rooms.CurrentRoom.Height <= OracleRoomData.ViewportHeight)
		{
			memory.SetField("wScrollMode", scrollMode);
			SetCameraOrigin(target);
			return;
		}
		// updateCameraPosition clears bit7, then sets it on either component's
		// one-pixel movement. A live text thread also sets it without moving,
		// even when the camera is already aligned. Respawn state02 reads
		// this publication on its next visit.
		if (_dialogue.IsOpen)
		{
			memory.SetField("wScrollMode", (byte)(scrollMode | cameraMoving));
			return;
		}

		Vector2 current = CurrentCameraOrigin;
		if (current.Floor() != target.Floor()) scrollMode |= cameraMoving;
		memory.SetField("wScrollMode", scrollMode);
		SetCameraOrigin(new Vector2(
			MoveCameraComponent(current.X, target.X),
			MoveCameraComponent(current.Y, target.Y)));
	}

	/// <summary>
	/// Mirrors calculateCameraPosition, used only at room-load boundaries
	/// where the original places hCameraY/X at their targets immediately.
	/// </summary>
	public void ResetCamera()
	{
		Vector2 focusPosition =
			NativeCameraFocus ??
			_entities.SwitchHook?.CameraFocus ??
			_entities.PlayerScreenTransitionOwner?.ScreenTransitionPosition ??
			_player.Position;
		SetCameraOrigin(GetCameraOrigin(_rooms.CurrentRoom, focusPosition));
	}

	private void SetCameraOrigin(Vector2 origin)
	{
		_camera.Position = origin + GameplayCameraOffset;
		if (!_camera.IsInsideTree() || !_camera.Enabled || !_camera.IsCurrent()) return;
		_camera.ForceUpdateScroll();
	}
	// native fullscreen cutscenes write hCameraY/X independently of SCY/SCX.
	internal void SetCutsceneCameraOrigin(Vector2 origin)=>SetCameraOrigin(origin);

	private static float MoveCameraComponent(float current, float target)
	{
		int currentPixel = Mathf.FloorToInt(current);
		int targetPixel = Mathf.FloorToInt(target);
		return currentPixel == targetPixel
			? targetPixel
			: currentPixel + Math.Sign(targetPixel - currentPixel);
	}

	/// <summary>Returns physical 160x144 display coordinates below the HUD.</summary>
	public Vector2 WorldToScreen(Vector2 worldPosition) =>
		WorldToGameplayScreen(worldPosition) +
		new Vector2(0, OracleRoomData.GameplayScreenTop);

	/// <summary>
	/// Returns the original engine's 160x128 gameplay-field coordinates.
	/// Object bounds and textbox-side selection use this coordinate space.
	/// </summary>
	internal Vector2 WorldToGameplayScreen(Vector2 worldPosition) =>
		worldPosition - CurrentCameraOrigin;

	private Vector2 CurrentCameraOrigin => _camera.Position -
		GameplayCameraOffset;

	internal void SetGameplayScreenTop(int top)
	{
		if (_gameplayScreenTop == top)
			return;
		Vector2 origin = CurrentCameraOrigin;
		_gameplayScreenTop = top;
		SetCameraOrigin(origin);
	}

	private Vector2 GameplayCameraOffset => new(
		OracleRoomData.ViewportWidth / 2.0f,
		OracleRoomData.ScreenHeight / 2.0f - _gameplayScreenTop);

	private static Vector2 GetCameraOrigin(OracleRoomData room, Vector2 playerPosition)
	{
		float maxX = Mathf.Max(0.0f, room.Width - OracleRoomData.ViewportWidth);
		float maxY = Mathf.Max(0.0f, room.Height - OracleRoomData.ViewportHeight);
		Vector2 highBytes = OracleObjectMath.ToPixelPosition(playerPosition);
		return new Vector2(
			Mathf.Clamp(highBytes.X - OracleRoomData.ViewportWidth / 2.0f, 0.0f, maxX),
			Mathf.Clamp(highBytes.Y - OracleRoomData.ViewportHeight / 2.0f, 0.0f, maxY));
	}

	private protected void SetFade(float alpha) =>
		SetFadeColor(Colors.White, alpha);

	private void SetFadeColor(Color color, float alpha) =>
		_warpFade.Color = new Color(color.R, color.G, color.B, Mathf.Clamp(alpha, 0.0f, 1.0f));

	// bank1.screenTransitionState0 starts checkDarkenRoom. State1/substate0
	// cannot begin the column reveal until that palette thread stops.
	private bool AdvanceRoomLoadPaletteBeforeReveal()
	{
		var room = _rooms.CurrentRoom;
		if (!_roomLoadPaletteStarted)
		{
			_roomLoadPaletteStarted = true;
			if (DungeonRoomIsDark(room) && !SkipDungeonDarkening(room))
				BeginNativeRoomDarkening(unchecked((sbyte)LightableTorchDatabase.For(AssetRoot).FullDarkParameter));
		}
		AdvanceNativeRoomColorFade(room);
		return ReferenceEquals(_nativeDarkeningRoom, room);
	}

	private void AdvanceRoomColumnReveal()
	{
		// screenTransitionState1 has three setup visits and 32 actual
		// alternating columns. Its final visit changes to state $02.
		int frame = Mathf.FloorToInt(_warpFrame);
		int columns = Math.Clamp(frame - RoomLoadRevealInitializationFrames, 0, RoomLoadRevealColumnUpdates);
		SetFade(0);
		_roomLoadReveal.SetLoadedColumns(columns);
		if (!_checkpointRoomLoad) return;
		var memory = _entities.RuntimeState;
		bool complete = frame >= RoomLoadRevealCompletionFrame;
		memory.SetField("wScreenTransitionState", complete ? (byte)2 : (byte)1);
		memory.SetField("wScreenTransitionState2", complete ? (byte)0 : (byte)Math.Clamp(frame - 1, 0, 2));
		if (frame == 1 || complete) memory.SetField("wScreenTransitionState3", 0);
		memory.SetField("wScreenScrollCounter", (byte)columns);
	}

	private protected void ClearRoomLoadColumnReveal()
	{
		_roomLoadColumnReveal = false;
		_roomLoadPaletteStarted = false;
		_arrivalRoomPaletteResolved = false;
		_roomLoadReveal.ClearReveal();
	}

	private static bool UsesRoomLoadColumnReveal(Warp warp) =>
		warp.EdgeMask != 0 &&
		warp.SourceTransition == WarpSourceTransition.LeaveScreen &&
		warp.DestinationTransition == WarpDestinationTransition.EnterScreen &&
		warp.DestinationPosition == 0xff;

	internal static (int Left, int Right) RoomLoadRevealBounds(
		int loadedColumns)
	{
		int clamped = Mathf.Clamp(
			loadedColumns, 0, RoomLoadRevealColumnUpdates);
		int loadedLeft = (clamped + 1) / 2;
		int loadedRight = clamped / 2;
		int center = RoomLoadRevealVisibleColumns / 2;
		return (
			Math.Max(0, (center - loadedLeft) * RoomLoadRevealColumnWidth),
			Math.Min(
				OracleRoomData.ViewportWidth,
				(center + loadedRight) * RoomLoadRevealColumnWidth));
	}

	internal static bool RoomLoadRevealIsClearedAtPixel(
		int x,
		int loadedColumns)
	{
		(int left, int right) =
			RoomLoadRevealBounds(loadedColumns);
		int pixel = Mathf.Clamp(x, 0, OracleRoomData.ViewportWidth - 1);
		return pixel < left || pixel >= right;
	}


}


internal enum WarpPhase
{
	None,
	AwaitingLinkState,
	InstantSource,
	WalkSource,
	FadeSource,
	LoadRoom,
	LoadFadedRoom,
	HoleFall,
	FadeOut,
	LeaveScreen,
	FadeIn,
	RoomLoadColumnReveal,
	EnterScreen
}
