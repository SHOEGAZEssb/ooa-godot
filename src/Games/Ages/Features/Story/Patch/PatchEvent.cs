
namespace Oracles;

/// <summary>INTERAC_PATCH $94: each native slot runs after the preceding slot's writes.</summary>
internal sealed class PatchEvent : RoomCutsceneCommandHost, IRoomEntryEvent,
    ICutsceneCommandHost, IUpdatesDuringDialogueRoomEvent
{
    internal PatchDatabase Database { get; } = new();
    public override RoomEventContext Context { get; }
    private readonly CutsceneCommandRunner _runner;
    private NpcCharacter? _patch;
    internal PatchRoomEntity? CartOwner { get; private set; }
    private NpcCharacter? Cart => CartOwner?.Npc;
    private NpcCharacter? _broken;
    private NpcCharacter? _fixed;
    private Vector2 _patchPosition;
    private int _z, _speedZ, _var38;
    private bool _buttonSensitive, _buttonPressed, _upstairs, _patchInitializing;
    private int _brokenState;
    private int _managerState, _managerCounter, _extraPending, _extraSpawned, _wonSignal;
    private int _fixedCounter;
    private int _fadeDirection, _fadeOffset, _fadeCounter, _fadeDelay;
    private readonly List<HardhatBeetleCharacter> _beetles = new();
    private readonly List<GroundTreasurePickup> _rewards = new();
    private OracleRoomData? _room;
    private bool _stairsClosed;
    public bool HasState => _patch is not null || Cart is not null;
    public bool BlocksGameplay => InputControlHeld;
    public bool MenusDisabled => InputControlHeld;
    public bool ScreenTransitionsDisabled => InputControlHeld;
    internal bool FreezesObjects => State == 3;
    internal bool KeepsInteractionsRunning => FreezesObjects && (Read(AgesWramAddress.wDisabledObjects) & 0x82) == 0;
    internal bool SlotInitializationPending(int subid) => subid switch
    {
        0 or 1 => _patchInitializing,
        2 => CartOwner?.CartState == 0,
        4 or 5 => _brokenState == 0,
        6 or 7 => _fixedCounter < 0,
        _ => false,
    };
    internal bool GraphicsAdmissionReady(int subid) => subid switch
    {
        2 => CartOwner?.CartState == 0 && Context.Entities.InteractionSlotAvailable,
        4 or 5 => _brokenState == 0,
        6 or 7 => _fixedCounter < 0 && Read(0xcfd3) != 0,
        0 => _patchInitializing && Read(0xcfd2) != 1,
        1 => _patchInitializing,
        _ => false,
    };
    internal int State { get; private set; }
    internal int BrokenItemState => _brokenState;
    internal int? FixedItemState(NpcCharacter actor) => ReferenceEquals(_fixed, actor) ? _fixedCounter < 0 ? 0 : 1 : null;
    internal int? FixedItemCounter(NpcCharacter actor) => ReferenceEquals(_fixed, actor) && _fixedCounter >= 0 ? _fixedCounter : null;
    internal NpcCharacter? FixedItemParent(NpcCharacter actor) => ReferenceEquals(_fixed, actor) ? _patch : null;
    internal int BeetlesRemaining => _managerCounter;
    internal int ScriptIndex => _runner.Instruction;
    internal bool Fading => _fadeDirection != 0;
    private byte Read(int address) => Context.Entities.RuntimeState.ReadWramByte(address);
    private void Write(int address, int value) => Context.Entities.RuntimeState.SetWramByte(address, unchecked((byte)value));
    internal PatchEvent(RoomEventContext context) { Context = context; _runner = new(this); }
    internal IRoomEntity CreateReset(OracleRoomData room, NativeObjectInstruction source)
    {
        if (room.Group != Database.ResetGroup || room.Id != Database.ResetRoom ||
            source is not { Id: AgesInteractionId.MiscPuzzles, SubId: 0x10 })
            throw new InvalidOperationException($"{source.Source}: invalid Patch reset placement.");
        // miscPuzzles_subid10 clears the imported scratch range on its
        // physical state-zero visit, then deletes itself.
        return new NativeStateZeroInteractionRoomEntity(NpcCharacter.CreateLogicOnly(room, source),
            Context.Entities.RuntimeState, Context.Player, () =>
            {
                for (int offset = 0; offset < Database.ResetLength; offset++)
                    Write(Database.ResetAddress + offset, 0);
                return true;
            });
    }

    public bool Matches(int group, OracleRoomData room) => Context.Entities.EntityAdapters<PatchRoomEntity>().Any();
    public void Start(OracleRoomData room)
    {
        Cancel();
        _room = room;
        foreach (var entity in Context.Entities.EntityAdapters<PatchRoomEntity>())
        {
            entity.Bind(this);
            entity.Npc.SetAnimationRate(0);
            entity.Npc.SetScriptButtonSensitive(false);
            if (entity.Npc.Record.SubId == 2) CartOwner = entity;
            else _patch = entity.Npc;
        }
        _upstairs = _patch!.Record.SubId == 0;
        _patchPosition = _patch.Position;
        _patchInitializing = true;
        if (!_upstairs)
        {
            Context.Entities.ObjectFellInHole += OnObjectFellInHole;
            Cart!.SetScriptVisible(false);
        }
    }

    private void InitializePatchActor()
    {
        _patchInitializing = false;
        State = 1;
        if (_upstairs)
        {
            // state 0 repairs the in-progress inventory bytes even when Patch deletes himself.
            if (Context.Inventory.TuniNutState == 1) Context.Inventory.SetRestorationItemState(TreasureVariable.TuniNutState, 0);
            if (Context.Inventory.TradeItem == 0x0c) Context.Inventory.SetRestorationItemState(TreasureVariable.TradeItem, 0x0b);
            if (Read(0xcfd2) == 1) { _patch!.SetActive(false); _patch = null; return; }
            if (Context.Rooms.SaveData.HasGlobalFlag(Database.Constant("repaired-flag")))
                StartScript("upstairsRepairedEverythingScript");
            else if (Context.Inventory.HasTreasure(TreasureId.TradeItem) && Context.Inventory.TradeItem == 0x0b)
            {
                Write(0xcfd7, 0x13); Write(0xcfd0, 1); Write(0xcfd1, Context.Inventory.SwordLevel & 1);
                StartScript("upstairsRepairSwordScript_body");
            }
            else
            {
                Write(0xcfd7, 0x12); Write(0xcfd0, 0);
                _var38 = Context.Inventory.HasTreasure(TreasureId.TuniNut) && Context.Inventory.TuniNutState == 0 ? 0 : 1;
                StartScript("upstairsRepairTuniNutScript");
            }
        }
        else
        {
            if (Read(0xcfd2) == 0) { _patch!.SetActive(false); _patch = null; return; }
            InitializeDownstairs();
        }
        // patch.s subids $00/$01 publish objectSetVisiblec2 in state 0;
        // all deletion branches above return before exposing a renderer.
        _patch?.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
    }
    private void InitializeDownstairs()
    {
        State = Read(0xcfd3) != 0 ? 4 : 1;
        if (State == 1)
        {
            Write(0xcfd4, 0); Write(0xcfd5, 0); Write(0xcfd6, 0);
            Write(AgesWramAddress.wDiggingUpEnemiesForbidden, 1);
        }
        StartScript(State == 4 ? "downstairsAfterBeatingMinigameScript" : "downstairsScript_body");
    }
    private void StartScript(string name)
    {
        _runner.Start(Database.Commands, Database.Entry(name));
        _runner.SetInitialMotionRegisters("Patch", Database.Constant("speed"), ObjectAngle.Up);
    }
    public void UpdateFrame() { }
    internal void UpdateActorSlot(int subid)
    {
        switch (subid)
        {
            case 0: case 1:
                if (_patchInitializing) { InitializePatchActor(); break; }
                UpdateFade();
                if (_patch is not null) { if (_upstairs) UpdateUpstairs(); else UpdateDownstairs(); }
                break;
            case 2: UpdateCart(); break;
            case 4: case 5: UpdateBrokenItem(); break;
            case 6: case 7: UpdateFixedItem(); break;
        }
    }
    private void OnObjectFellInHole(ObjectFellInHoleKind kind)
    {
        if (kind != ObjectFellInHoleKind.HarmlessHardhatBeetle) return;
        // fallDownHole.s:@checkUpdateHoleEvent writes directly on the
        // physical interaction's state-zero visit. A reused lower page
        // can precede the manager; a higher page is consumed next pass.
        for (int address = 0xcfd8; address < 0xcfe0; address += 2)
        {
            if (Read(address) != 0xff) continue;
            Write(address, 0x80); Write(address + 1, 0x5f); break;
        }
    }
    public void UpdateDuringDialogueFrame() => UpdateFrame();
    private void UpdateUpstairs()
    {
        if (State == 1)
        {
            bool landed = OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 0x20);
            _patch!.SetScriptDrawOffset(new Vector2(0, _z >> 8));
            if (!landed) return;
            _runner.AdvanceFrame();
            if (_runner.Active) _patch.FaceLinkAndAnimateOneUpdate(Context.Player);
            else { State = 2; StartScript("upstairsMoveToStaircaseScript"); }
        }
        else
        {
            _runner.AdvanceFrame();
            if (_runner.Active) _patch!.AdvanceAnimationUpdates(1);
            else
            {
                SetInputEnabled(true); Write(0xcfd2, 1);
                _patch!.SetActive(false); _patch = null;
            }
        }
    }
    private void UpdateDownstairs()
    {
        switch (State)
        {
            case 1:
                if (Fading) return;
                _runner.AdvanceFrame();
                if (_runner.Active) { _patch!.FaceLinkAndAnimateOneUpdate(Context.Player); return; }
                Write(0xcfd4, 1);
                Context.Sound.PlaySound(Database.Constant("whistle"));
                Context.Sound.PlaySound(SoundId.MusMiniboss); // MUS_MINIBOSS
                if (!Context.Entities.InteractionSlotAvailable) return;
                _managerState = 1; _managerCounter = Database.Constant("beetle-delay");
                Context.Entities.AddEntity(new PatchBeetleManagerRoomEntity(this));
                _extraPending = _extraSpawned = 0;
                ClearHoleBuffer();
                Context.Inventory.SetRestorationItemState(Read(0xcfd0) == 0 ? TreasureVariable.TuniNutState : TreasureVariable.TradeItem,
                    Read(0xcfd0) == 0 ? 1 : 0x0c);
                SetAnimation(6); State = 2; _wonSignal = 0;
                StartScript("duringMinigameScript");
                goto case 2;
            case 2:
                if (Read(0xcfd5) != 0)
                {
                    if (!Context.Player.PatchCollisionsEnabled || MenusDisabled) return;
                    base.SetDisabledObjects(0x01); State = 5; BeginFade(1, 4); return;
                }
                if (_wonSignal != 0)
                {
                    Write(0xcfd4, 0);
                    Context.Player.ClearInteractionKnockback();
                    if (!Context.Player.PatchCollisionsEnabled || MenusDisabled || Context.Player.InvincibilityFrames != 0) return;
                    base.SetDisabledObjects(0x80); SetNativeMenuDisabled(0x80);
                    _fixed = SpawnVisual(Read(0xcfd0) + 6, Vector2.Zero);
                    _fixed.SetScriptVisible(false); _fixedCounter = -1;
                    State = 3; StartScript("linkWonMinigameScript");
                    Context.Sound.PlaySound(Database.Constant("solve-sound")); RestoreMusic(); return;
                }
                _runner.AdvanceFrame(); _patch!.AnimateAsNpcOneUpdate(Context.Player); return;
            case 3:
                if (Fading || Context.DialogueOpen) { _patch!.AdvanceAnimationUpdates(1); return; }
                _runner.AdvanceFrame();
                if (!_runner.Active)
                {
                    if (Read(0xcfd0) != 0) Context.Rooms.SaveData.SetGlobalFlag(Database.Constant("repaired-flag"));
                    State = 4; StartScript("downstairsAfterBeatingMinigameScript");
                }
                else _patch!.FaceLinkAndAnimateOneUpdate(Context.Player);
                return;
            case 4:
                _runner.AdvanceFrame(); _patch!.FaceLinkAndAnimateOneUpdate(Context.Player); return;
            case 5:
                if (Fading) return;
                foreach (var beetle in _beetles) if (GodotObject.IsInstanceValid(beetle)) beetle.DeleteForRoomEvent();
                _beetles.Clear();
                Context.Inventory.SetRestorationItemState(Read(0xcfd0) == 0 ? TreasureVariable.TuniNutState : TreasureVariable.TradeItem,
                    Read(0xcfd0) == 0 ? 0 : 0x0b);
                State = 6; RestoreMusic(); StartScript("linkFailedMinigameScript"); return;
            case 6:
                _runner.AdvanceFrame();
                if (!_runner.Active) State = 0;
                _patch!.FaceLinkAndAnimateOneUpdate(Context.Player); return;
            case 0: InitializeDownstairs(); return;
        }
    }
    private void UpdateCart()
    {
        if (CartOwner is not { } cart) return;
        Write(AgesGameContent.SwitchStateAddress, Context.Entities.ActiveTriggers);
        switch (cart.CartState)
        {
            case 0:
                // The native cart retries state zero until its shared $78 child
                // can reserve a physical interaction slot.
                if (Context.Entities.TryCreateInteractionEntity(new SwitchTileTogglerSpawn(
                    Database.Constant("cart-switch-mask"), Database.Constant("cart-switch-position"),
                    Database.Constant("cart-switch-index"), "patch_subid02@state0")) is null) return;
                cart.InitializeCart(Database.Constant("cart-angle"), Database.Constant("cart-speed"), Database.Constant("cart-radius"));
                return;
            case 1:
                if (Read(0xcfd4) == 0) return;
                _broken = SpawnVisual(Read(0xcfd0) + 4, new Vector2(0x78, 0x18));
                _brokenState = 0; cart.CartState = 2; return;
            case 2:
                if (Read(0xcfd4) == 0) { cart.CartState = 3; return; }
                if (Read(0xcfd5) != 0)
                {
                    if (Read(0xcfd6) == 0) return;
                    cart.ResetCartPositionHigh(new Vector2(0x68, 8)); cart.CartState = 3; return;
                }
                cart.AdvanceCart(Context.Entities.RuntimeState);
                cart.Npc.AdvanceAnimationUpdates(1);
                int x = (int)cart.Npc.Position.X, y = (int)cart.Npc.Position.Y;
                if ((x & 15) != 8 || (y & 15) != 8) return;
                int packed = ((y >> 4) << 4) | (x >> 4);
                int tile = Context.Rooms.CurrentRoom.GetMetatile(cart.Npc.Position);
                int angle = packed == 0x15 ? ObjectAngle.Right : tile switch { 0x5c => ObjectAngle.Down, 0x5a => ObjectAngle.Left, 0x5b => ObjectAngle.Up, 0x59 => ObjectAngle.Right, _ => -1 };
                if (angle < 0) return;
                cart.CartAngle = angle; cart.Npc.SetScriptAnimation(Database.Animation((angle & 8) == 0 ? 7 : 8)); return;
            case 3: if (Read(0xcfd4) == 0) cart.CartState = 1; return;
        }
    }
    internal bool ManagerInitializationPending => _managerState == 1;
    internal bool ManagerFinished => _managerState == 0;
    internal int ManagerNativeState => _managerState - 1;
    internal int ManagerNativeCounter => _managerCounter;
    internal NpcCharacter? ManagerSourceNpc => _patch;
    internal void UpdateManager()
    {
        if (_managerState == 0) return;
        if (_managerState == 1)
        {
            // the newly created manager's state 0 does not decrement its delay.
            _managerState = 2; return;
        }
        if (_managerState == 2)
        {
            if (--_managerCounter != 0) return;
            _managerCounter = 4 + Read(0xcfd0) * 4; _managerState = 3;
            foreach (int packed in new[] { 0x44, 0x4a, 0x75, 0x78 }) SpawnBeetle(packed);
            return;
        }
        if (Read(0xcfd5) != 0) { _managerState = 0; return; }
        for (int slot = 0; slot < 4; slot++)
        {
            if (Read(0xcfd9 + slot * 2) != 0x5f) continue;
            if (--_managerCounter == 0) { _wonSignal++; _managerState = 0; return; }
            if (_managerCounter >= 4) _extraPending++;
        }
        if (_extraPending != 0 && SpawnBeetle(new[] { 0x4a, 0x57, 0x75, 0x78 }[_extraSpawned]))
        { _extraPending--; _extraSpawned++; }
        ClearHoleBuffer();
    }
    private bool SpawnBeetle(int packed)
    {
        var position = new Vector2((packed & 15) * 16 + 8, (packed >> 4) * 16 + 8);
        // The native producer first allocates its puff, then calls getFreeEnemySlot.
        if (Context.Entities.TryCreateInteraction(new PuzzlePuffSpawn(position, SoundId.SndPoof)) is null) return false;
        if (!Context.Entities.TrySpawnEnemy(AgesEnemyId.HarmlessHardhatBeetle, 0, position, "patch.s:@spawnBeetle", out string error, nativeEnabled: 1))
        {
            if (error.Contains("slots are occupied", StringComparison.Ordinal)) return false;
            throw new InvalidOperationException($"patch.s:@spawnBeetle: {error}");
        }
        _beetles.Add(Context.Entities.Entities<HardhatBeetleCharacter>().Last());
        return true;
    }
    private void ClearHoleBuffer() { for (int i = 0; i < 8; i++) Write(0xcfd8 + i, 0xff); }
    private void UpdateBrokenItem()
    {
        if (_broken is null) return;
        if (_brokenState == 0) { _brokenState = 1; return; }
        if (_brokenState == 1)
        {
            if (Fading) { _brokenState = 2; return; }
            if (!Player.EnemyCollisionOverlaps(Cart!.Position, new Rect2(_broken.Position - Vector2.One * 6, Vector2.One * 12))) return;
            Write(0xcfd5, 1);
            if (!Context.Entities.InteractionSlotAvailable) return;
            Context.Entities.Spawn(new InteractionExplosionSpawn(_broken.Position - Vector2.Right * 8, 0, Database.ExplosionVisual));
            _brokenState = 2;
        }
        else if (Read(0xcfd6) != 0) { _broken.SetActive(false); _broken = null; }
    }
    private void UpdateFixedItem()
    {
        if (_fixed is null) return;
        if (_fixedCounter < 0)
        {
            if (Read(0xcfd3) == 0) return;
            _fixedCounter = Database.Constant("fixed-item-life");
            _fixed.Position = _patch!.Position + new Vector2(-8, -14); _fixed.SetScriptVisible(true);
            if (Read(0xcfd0) != 0 && Read(0xcfd1) == 0)
            { _fixed.SetSourceOamFlags(4); _fixed.SetScriptAnimation(Database.Animation(12)); }
            return;
        }
        if (--_fixedCounter == 0) { _fixed.SetActive(false); _fixed = null; }
    }
    private NpcCharacter SpawnVisual(int subid, Vector2 position)
    {
        var visual = Database.Visual(subid);
        var record = new NpcRecord(Context.Rooms.ActiveGroup, Context.Rooms.CurrentRoom.Id, AgesInteractionId.Patch, subid,
            (int)position.Y, (int)position.X, 0, 0, visual.Sprite, visual.TileBase, visual.Palette, 0, false,
            visual.Animation, visual.Animation, visual.Animation, visual.Animation, string.Empty, NpcImplementationClassification.EventOwned);
        var actor = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
        actor.Name = $"PatchItem{subid:x2}";
        var owner = new PatchRoomEntity(actor, Context.Entities.RuntimeState); owner.Bind(this);
        Context.Entities.AddEntity(owner);
        actor.SetAnimationRate(0);
        // patch_subid04/05 uses objectSetVisible83: the broken item is behind
        // Patch and the cart. Only the repaired item (06/07) uses visible81.
        actor.SetFixedDrawPriority(subid is 4 or 5
            ? ObjectDrawPriority.FixedLowPriorityZIndex : ObjectDrawPriority.InFrontOfLinkZIndex);
        return actor;
    }
    private void SpawnPuff(Vector2 position) => Context.Entities.Spawn(new PuzzlePuffSpawn(position, SoundId.SndPoof));
    private void SetTile(int packed, int tile) => Context.Rooms.CurrentRoom.SetPositionTileAndCollision(
        new Vector2((packed & 15) * 16 + 8, (packed >> 4) * 16 + 8), (byte)tile, null, Context.AnimationTick());
    private void SetAnimation(int animation) => _patch!.SetScriptAnimation(Database.Animation(animation));
    private void RestoreMusic() => Context.Sound.PlayRoomMusic(Context.Rooms.ActiveGroup, Context.Rooms.CurrentRoom.Id);
    private void BeginFade(int direction, int delay)
    {
        EventResources.CaptureFullScreenFade(); _fadeDirection = direction; _fadeDelay = delay;
        _fadeCounter = 1; _fadeOffset = direction > 0 ? 0 : 32;
    }
    private void UpdateFade()
    {
        if (!Fading || --_fadeCounter != 0) return;
        _fadeCounter = _fadeDelay;
        _fadeOffset += _fadeDirection;
        if (_fadeOffset >= 32 || _fadeOffset < 0) { _fadeDirection = 0; return; }
        Context.Fade.Color = new Color(1, 1, 1, Math.Min(_fadeOffset, 31) / 31f);
    }
    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (!ReferenceEquals(_patch, npc) || !_buttonSensitive || BlocksGameplay || Context.DialogueOpen) return false;
        _buttonPressed = true; return true;
    }
    public void Cancel()
    {
        Context.Entities.ObjectFellInHole -= OnObjectFellInHole;
        Context.Player.CancelOwnedNativeState08(this);
        ReleaseInputControl(); EventResources.ReleaseFullScreenFade();
        if (_stairsClosed && ReferenceEquals(_room, Context.Rooms.CurrentRoom)) SetTile(0x49, 0x44);
        _stairsClosed = false; _room = null;
        foreach (var beetle in _beetles)
            if (GodotObject.IsInstanceValid(beetle)) beetle.DeleteForRoomEvent();
        foreach (var reward in _rewards)
            if (GodotObject.IsInstanceValid(reward)) reward.Finish(Context.Player);
        _rewards.Clear();
        _patch?.SetScriptButtonSensitive(false); _patch = null; CartOwner = null;
        if (_broken is not null && GodotObject.IsInstanceValid(_broken)) _broken.SetActive(false);
        if (_fixed is not null && GodotObject.IsInstanceValid(_fixed)) _fixed.SetActive(false);
        _broken = _fixed = null; _beetles.Clear(); _runner.Clear();
        _buttonSensitive = _buttonPressed = _patchInitializing = false; _z = _speedZ = _var38 = 0;
        _managerState = _extraPending = _extraSpawned = _wonSignal = _fadeDirection = 0;
        State = 0;
    }
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Patch";
    public override void ScriptEnded() { } // carry is consumed by the native state handler above.
    public override void InitializeActorCollisionRadii(string actor) => _patch!.InitializeCollisionRadii(OracleGame.Ages);
    public override void SetActorButtonSensitive(string actor) { _buttonSensitive = true; _patch!.SetScriptButtonSensitive(true); }
    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        bool value = _buttonPressed; _buttonPressed = false;
        return value;
    }
    public override void SetActorAnimation(string actor, int animation, string encodedAnimation) => _patch!.SetScriptAnimation(encodedAnimation);
    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) => _patch!.SetScriptAnimation(encodedAnimation);
    public override void MoveActorAtSpeed(string actor, int speed, int angle) => _patch!.Position = NativeObjectMovement.ApplySpeed(Context.Entities.RuntimeState, ref _patchPosition, speed, angle);
    public override int ReadMemory(string binding) => binding switch
    {
        "MetPatch" => (Context.Rooms.SaveData.GetRoomFlags(1, 0xbe) & 6) != 0 ? 1 : 0,
        "Interaction.var38" => _var38,
        "wTmpcfc0.patchMinigame.fixingSword" => Read(0xcfd0),
        "wTmpcfc0.patchMinigame.swordLevel" => Read(0xcfd1),
        _ => throw UnsupportedCommand($"read Patch memory {binding}")
    };
    public override void WriteMemory(string binding, int value)
    {
        if (binding != "wTmpcfc0.patchMinigame.wonMinigame") throw UnsupportedCommand($"write Patch memory {binding}");
        Write(0xcfd3, value);
    }
    public override bool TextOptionEquals(int value) => EventResources.RequireDialogueChoice("patch.s: missing dialogue choice.") == value;
    public override void ShowText(int textId, string message, int? textboxPosition)
    {
        int flags = Database.TextFlags(textId);
        if (message.Contains(@"\call(0xff)", StringComparison.Ordinal))
            message = message.Replace(@"\call(0xff)", Database.ItemName(0x5800 | Read(0xcbaf)), StringComparison.Ordinal);
        if (message.Contains(@"\opt(", StringComparison.Ordinal)) Context.ShowChoiceDialogue(message, textboxPosition: textboxPosition, textboxFlags: flags);
        else Context.ShowDialogue(message, textboxPosition, flags);
    }
    protected override void OnScriptTreasureSpawned(GroundTreasurePickup treasure) => _rewards.Add(treasure);

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "MetPatch": Context.Rooms.SaveData.SetRoomFlag(1, 0xbe, 6); break;
            case "patch_jump":
                _speedZ = -0x180; base.SetDisabledObjects(0x01); SetNativeMenuDisabled(0x01);
                // patch_jump writes DISABLE_LINK (1) to wTextIsActive too.
                Context.Dialogue.ResumeNativeText();
                Context.Sound.PlaySound(Database.Constant("jump-sound")); break;
            case "patch_updateTextSubstitution": Write(0xcbaf, Read(0xcfd7)); break;
            case "patch_turnToFaceLink":
                SetAnimation(((OracleObjectMovement.Shared.RelativeAngle(_patch!.Position, Context.Player.Position) + 4) & ObjectAngle.CardinalMask) >> 3); break;
            case "patch_setStairTile:160": _stairsClosed = true; SetTile(0x49, 0xa0); SpawnPuff(new Vector2(0x98, 0x48)); break;
            case "patch_restoreControlAndStairs": _stairsClosed = false; SetInputEnabled(true); SetTile(0x49, 0x44); SpawnPuff(new Vector2(0x98, 0x48)); break;
            case "patch_moveLinkPositionAtMinigameEnd":
                Context.Entities.ClearPhysicalPlayerItems(); Context.Player.PutOnGroundForScript();
                // scriptHelper.s queues state08 after grounding Link; the
                // next Link visit owns its initialization and standing pose.
                Context.Player.RequestNativeState08Control(this);
                Context.Player.ResetLinkInvincibility();
                // scriptHelper.s writes w1Link.yh/xh, preserving the low bytes.
                // Update Link's gameplay coordinates before releasing DISABLE_LINK.
                Context.Player.SetScriptedCoordinateHigh(horizontal: false, 0x48);
                Context.Player.SetScriptedCoordinateHigh(horizontal: true, 0x78);
                Context.Player.Face(Vector2I.Up); Write(0xcfd6, 1); break;
            case "fadeoutToWhiteWithDelay:2": BeginFade(1, 2); break;
            case "fadeinFromWhiteWithDelay:2": BeginFade(-1, 2); break;
            case "fadeinFromWhiteWithDelay:4": BeginFade(-1, 4); break;
            case "loseTreasure:65": Context.Inventory.LoseTreasure(TreasureId.TradeItem); break;
            default: throw UnsupportedCommand($"run Patch helper {handler}");
        }
    }
}
