
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSwoopFlyingMovementRom() => CompareSwoopMovementRom(0);
    [Godot.IgnoreMember]
    private void ValidateSwoopStompTargetRom() => CompareSwoopMovementRom(1);
    [Godot.IgnoreMember]
    private void ValidateSwoopBounceAngleRom() => CompareSwoopMovementRom(2);

    [Godot.IgnoreMember]
    private void ValidateSwoopIntroFallRom()
    {
        foreach (int cameraY in new[] { 0, 0x30, 0x90 })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x34);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(entity => entity.PresentationNode is SwoopBoss);
            F1Retain(owner);
            var boss = (SwoopBoss)owner.Node;
            boss.Position = new(120,88);
            boss.Health = boss.Record.Health;
            _player.WarpTo(new(210,122));
            _transitions.SetCutsceneCameraOrigin(new(0,cameraY));
            F1Set(boss, "_initialized", true);
            F1Set(boss, "_shuttersClosed", (Func<bool>)(() => true));
            int shake = 0, text = 0;
            F1Set(boss, "_screenShake", (Action<int>)(value => shake = value));
            F1Set(boss, "_showDialogue", (Action<int,string,Vector2>)((id, _, _) => text = id));
            var native = F1Native(0x71, 0, 8, boss.Position);
            native[0xd0a9] = (byte)boss.Health;
            native[0xffaa] = (byte)cameraY;
            native[0xcc93] = 0;
            native[0xd085] = 0;
            int visits = 0;
            for (; visits < 180 && text == 0; visits++)
            {
                boss.UpdateFrame(_player, []);
                F1Enemy(native);
                FailIf(_runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                    _runtimeState.ReadField("wMenuDisabled") != native[0xcc02],
                    $"Swoop intro visit {visits}: original object/menu gates differ.");
                FailIf(boss.ZFixed != unchecked((short)native.Word(0xd08e)) ||
                    (SomariaPrivate<int>(boss,"_speedZ") & 0xffff) != native.Word(0xd094) ||
                    boss.IntroNativeSubstate != native[0xd085] ||
                    boss.IntroCounter1 != native[0xd086] || boss.IntroCounter2 != native[0xd087] ||
                    shake != native[0xcd18] || boss.Visible != ((native[0xd09a] & 0x80) != 0),
                    $"Swoop intro camera {cameraY:x2}, update {visits}: Z {boss.ZFixed}/{unchecked((short)native.Word(0xd08e))}, substate {boss.IntroNativeSubstate}/{native[0xd085]}, counters {boss.IntroCounter1}/{native[0xd086]},{boss.IntroCounter2}/{native[0xd087]}, shake {shake}/{native[0xcd18]}.");
            }
            FailIf(text != 0x2f00 || native[0xd085] != 2 || shake != 10,
                $"Swoop intro camera {cameraY:x2}: expected native landing shake and textbox handoff.");
            native[0xcba0] = 0;
            F1Set(boss, "_dialogueOpen", (Func<bool>)(() => false));
            for (int i = 0; i <= 144; i++)
            {
                boss.UpdateFrame(_player, []);
                F1Enemy(native);
                FailIf(boss.ZFixed != unchecked((short)native.Word(0xd08e)) ||
                    (SomariaPrivate<int>(boss,"_speedZ") & 0xffff) != native.Word(0xd094) ||
                    boss.IntroActive != (native[0xd084] == 8) ||
                    boss.IntroControlsLocked != (native[0xcc8a] != 0 || native[0xcc02] != 0) ||
                    _runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                    _runtimeState.ReadField("wMenuDisabled") != native[0xcc02] ||
                    i < 144 && (boss.IntroNativeSubstate != native[0xd085] ||
                        boss.IntroCounter1 != native[0xd086] || boss.IntroCounter2 != native[0xd087]),
                    $"Swoop camera {cameraY:x2} ascent update {i}: native state {native[0xd084]:x2}:{native[0xd085]}, Z {boss.ZFixed}/{unchecked((short)native.Word(0xd08e))}, speed {SomariaPrivate<int>(boss,"_speedZ")}/{unchecked((short)native.Word(0xd094))}, counters {boss.IntroCounter1}/{native[0xd086]},{boss.IntroCounter2}/{native[0xd087]}.");
            }
            FailIf(boss.IntroActive || boss.State != SwoopState.Flying || native[0xd084] != 0x0a,
                "Swoop must release Link after the three native 48-update flaps.");
            _entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSwoopGroundedDeathRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x34);
            _inventory.SetScriptedEquippedItems(0, 0);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(entity => entity.PresentationNode is SwoopBoss);
            F1Retain(owner);
            var boss = (SwoopBoss)owner.Node;
            FillValidationRoom(0xa2);
            _player.WarpTo(new(16,112)); _player.BeginCutsceneControl();
            var position = new Vector2(80,72);
            boss.Position = position;
            boss.Health = 8; boss.Visible = true;
            F1Set(boss, "_initialized", true);
            F1Set(boss, "_introActive", false);
            F1Set(boss, "_state", SwoopState.Bouncing);
            F1Set(boss, "_zFixed", -0x80); F1Set(boss, "_speedZ", 0x80);
            F1Set(boss, "_bounces", 1); F1Set(boss, "_angle", 8);
            boss.Animation.SetAnimation(2);

            // Declare the real end-of-recoil boundary for a hit on the
            // previous bounce. It must not become a persistent ascent flag.
            FailIf(!boss.TakeSwordHit(position, 4), "Swoop must accept a hit at its descending collision height.");
            boss.DeferNativeHitStatus();
            boss.InvincibilityCounter = 1;
            var native = F1Native(0x71, 0, 0x0b, position);
            native[0xd085] = 3; native[0xd086] = 1; native[0xd089] = 8;
            native[0xd090] = 0x28; native[0xd0a4] = (byte)(0x80 | ObjectCollisionDatabase.For(boss.AssetRoot).EnemyMode(0x71));
            native[0xd0a9] = 4; native[0xd0aa] = 0x80; native[0xd0ab] = 1;
            native.Word(0xd08e, -0x80); native.Word(0xd094, 0x80);
            native.SetEnemyAnimation(0, 2);

            int update = 0;
            void Visit(int count = 1) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                update++;
                native.AdvanceEnemies(_entities.FrameCounter);
                FailIf(boss.IsDead != (native[0xd080] == 0) ||
                    (!boss.IsDead && (boss.Health != native[0xd0a9] ||
                    boss.ZFixed != unchecked((short)native.Word(0xd08e)) ||
                    boss.InvincibilityCounter != native[0xd0ab] ||
                    boss.State == SwoopState.Grounded != (native[0xd084] == 0x0b && native[0xd085] == 2))),
                    $"Swoop grounded/death update {update}: runtime {boss.State}, HP {boss.Health}, Z {boss.ZFixed}, invincibility {boss.InvincibilityCounter}, dead {boss.IsDead}; native {native[0xd084]:x2}:{native[0xd085]}, HP {native[0xd0a9]}, Z {unchecked((short)native.Word(0xd08e))}, invincibility {native[0xd0ab]}, enabled {native[0xd080]}.");
            });
            Visit();
            FailIf(boss.State != SwoopState.Grounded || boss.InvincibilityCounter != 0,
                "Swoop must arrive on the ground with the expired invincibility byte.");
            Visit(20);
            FailIf(boss.State != SwoopState.Grounded, "Expired bounce damage must not start the next ascent.");

            FailIf(!boss.TakeSwordHit(boss.Position, 4), "Swoop must admit the lethal native boss hit.");
            boss.DeferNativeHitStatus();
            FailIf(boss.Health != 0 || !boss.NativeHitPending || boss.IsDead,
                "Lethal Swoop damage must publish JUST_HIT with zero HP, not start death in the collision pass.");
            native[0xd0a9] = 0; native[0xd0aa] = 0x80; native[0xd0ab] = 0x20;
            Visit();
            FailIf(boss.State != SwoopState.FlyingUp || native[0xd084] != 9,
                "The lethal JUST_HIT visit still executes the grounded ascent branch before NO_HEALTH.");
            Visit();
            FailIf(SomariaPrivate<int>(boss,"_deathCounter") != native[0xd086] || native[0xd086] != 119,
                $"Shared enemyBoss_dead must start the 120-update wait on NO_HEALTH, not on collision: clone {SomariaPrivate<int>(boss,"_deathCounter")}, native {native[0xd086]}.");
            _entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSwoopExtraGraphicsRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x34);
        var owner = _entities.EntityAdapters<IRoomEntity>().Single(entity => entity.PresentationNode is SwoopBoss);
        F1Retain(owner);
        var boss = (SwoopBoss)owner.Node;
        // group4Map34BeforeEventObjectData places the boss using op $07.
        var placement = SharedNativeEnemyReference(_gameplaySession!.Rooms, _player, 0x71);
        placement.ParseObjectStream([0xf7, 0, 0x71, 0, 0x58, 0x78, 0xff]);
        int page = _entities.EnemySlots.IndexOf(owner);
        FailIf(page != 0 || placement[0xd080] != 0x11 ||
            _entities.EnemySlots.ReadPublishedEnabled(owner) != placement[0xd080],
            "Swoop must retain the original checked room placement index.");
        var native = F1Native(0x71, 0, 0, boss.Position);
        native[0xd080] = placement[0xd080];
        native[0xcd00] = 8;
        _runtimeState.SetField("wScrollMode", 8);
        boss.PrepareForScreenTransition([]);
        F1Enemy(native);
        var slot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][page];
        FailIf(!slot.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[0xd080],
            "Swoop initialization must retain the physical enabled byte for normal native dispatch.");
        int request = _runtimeState.FieldAddress("wEnemyIDToLoadExtraGfx");
        FailIf(native[request] != 0x71 || _runtimeState.ReadWramByte(request) != native[request] ||
            _entities.ObjectGraphics.PendingExtraGraphicsWaits() != 2,
            "Swoop state zero must publish the native $71 request with the $af/$b0 graphics chain, before its entrance.");
    }

    private void CompareSwoopMovementRom(int kind)
    {
        foreach (bool batched in new[] { false, true })
        for (int test = 0; test < (kind == 0 ? 4 : kind == 1 ? 2 : 1); test++)
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x34);
            _inventory.SetScriptedEquippedItems(0, 0);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(entity => entity.PresentationNode is SwoopBoss);
            F1Retain(owner); var boss = (SwoopBoss)owner.Node;
            // already-active source state and clear floor are explicit inputs.
            // $a2 also suppresses unrelated stomp debris/tile mutation.
            FillValidationRoom(0xa2);
            Vector2 link = kind == 0 ? test switch { 0 => new(72, 72), 1 => new(96, 96), 2 => new(112, 64), _ => new(120, 80) }
                : kind == 1 ? new(120, 80) : new(64, 112);
            _player.WarpTo(link); _player.BeginCutsceneControl();
            Vector2 start = kind == 1 && test == 1 ? new(134.5f, 80) : kind == 0 && test == 3 ? new(17, 24) : new(64.25f, 64.5f);
            if (kind == 0 && test is 0 or 1 or 2) start = new(64, 64);
            boss.Position = start; boss.Health = kind == 2 ? 8 : 12;
            F1Set(boss, "_initialized", true); F1Set(boss, "_introActive", false);
            SwoopState initialState = kind == 0 ? SwoopState.Flying : kind == 1 ? test == 0 ? SwoopState.Telegraph : SwoopState.Stomping : SwoopState.Bouncing;
            F1Set(boss, "_state", initialState);
            F1Set(boss, "_counter", kind == 0 ? test == 2 ? 1 : 60 : 11);
            F1Set(boss, "_attackCounter", test < 2 ? 1 : 10);
            F1Set(boss, "_angle", kind == 2 ? 8 : kind == 0 && test == 3 ? 0x18 : 0x10);
            F1Set(boss, "_zFixed", kind == 2 ? -0x80 : -0x2000);
            F1Set(boss, "_speedZ", kind == 2 ? 0x80 : 8);
            F1Set(boss, "_bounces", 2); F1Set(boss, "_stompTarget", new Vector2(136, 80));
            boss.Animation.SetAnimation(0);
            if (kind == 0 && test == 3) _currentRoom.SetPositionTileAndCollision(new(8, 24), 0xa2, 0x0f, 0);
            var native = F1Native(0x71, 0, kind == 0 ? 0x0a : 0x0b, start);
            native.Word(0xd08a, (int)(start.Y * 256)); native.Word(0xd08c, (int)(start.X * 256));
            native[0xd085] = kind == 2 ? (byte)3 : kind == 1 && test == 1 ? (byte)1 : (byte)0;
            native[0xd086] = (byte)(kind == 0 ? test == 2 ? 1 : 60 : kind == 2 ? 2 : 11);
            native[0xd0b0] = (byte)(test < 2 ? 1 : 10); native[0xd0b2] = 80; native[0xd0b3] = 136;
            native[0xd089] = (byte)SomariaPrivate<int>(boss, "_angle");
            native[0xd090] = kind == 0 ? (byte)0x14 : kind == 1 ? (byte)0x50 : (byte)0x28;
            native[0xd0a9] = (byte)boss.Health; native.Word(0xd08e, boss.ZFixed);
            native.Word(0xd094, kind == 2 ? 0x80 : 8);
            int update = 0;
            void Step(int count = 1) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                F1Enemy(native); update++;
                SwoopState expected = native[0xd084] == 0x0a ? SwoopState.Flying : native[0xd085] switch
                {
                    0 => SwoopState.Telegraph, 1 => SwoopState.Stomping, 2 => SwoopState.Grounded, _ => SwoopState.Bouncing
                };
                FailIf(boss.State != expected || boss.Position != new Vector2(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f) ||
                    (boss.ZFixed & 0xffff) != native.Word(0xd08e) || (SomariaPrivate<int>(boss, "_speedZ") & 0xffff) != native.Word(0xd094) ||
                    SomariaPrivate<int>(boss, "_angle") != native[0xd089],
                    $"Swoop $71 movement kind={kind} case={test} update={update} batch={batched}: " +
                    $"runtime={boss.State}/{boss.Position}/Z{boss.ZFixed & 0xffff:x4}/speedZ{SomariaPrivate<int>(boss, "_speedZ") & 0xffff:x4}/angle{SomariaPrivate<int>(boss, "_angle"):x2}; " +
                    $"native={native[0xd084]:x2}:{native[0xd085]:x2}/({native.Word(0xd08c):x4},{native.Word(0xd08a):x4})/Z{native.Word(0xd08e):x4}/speedZ{native.Word(0xd094):x4}/angle{native[0xd089]:x2}.");
                if (kind == 1 && test == 0 && native[0xd086] <= 10)
                    FailIf(SomariaPrivate<Vector2>(boss, "_stompTarget") != new Vector2(native[0xd0b3], native[0xd0b2]),
                        "Swoop $71 must capture tile-top Y, centred X at telegraph counter $0a.");
            });
            Step();
            Vector2 pausedPosition = boss.Position;
            int pausedZ = boss.ZFixed;
            _dialogue.ShowGameplayMessage("Swoop movement pause", 100);
            StepGameplayUpdates(3, Vector2.Zero, batched: batched);
            FailIf(boss.Position != pausedPosition || boss.ZFixed != pausedZ,
                "Initialized Swoop $71 motion/height must freeze during text before resuming the source branch.");
            _dialogue.Close();
            Step(kind == 1 && test == 0 ? 13 : kind == 2 ? 33 : 2);
            if (kind == 1)
            {
                for (int wait = 0; boss.State == SwoopState.Stomping && wait < 60; wait++) Step();
                FailIf(boss.State != SwoopState.Grounded,
                    "Swoop $71 must finish the captured/quantized stomp through its native landing handoff.");
            }
            if (kind == 2)
                FailIf(SomariaPrivate<int>(boss, "_angle") != 8 || boss.State != SwoopState.Grounded,
                    "Swoop $71 must retain its angle through the intermediate bounce and complete the final landing.");
            _entities.Clear();
        }
        GD.Print($"Validated clean-US Swoop $71 movement branch {kind} at declared active-state boundaries through split/batched gameplay.");
    }
}
