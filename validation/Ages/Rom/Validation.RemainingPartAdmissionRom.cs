using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private const BindingFlags F1Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void F1Set(object owner, string field, object value) =>
        owner.GetType().GetField(field, F1Hidden)!.SetValue(owner, value);
    private PartSlotPool F1Parts => _entities.PartSlots;
    private void F1StageBeforeEnemyProbe(IRoomEntity owner,IRoomEntity probe)
    {
        // keep the observer after target sampling and before the composite's
        // handler. The native fixture uses its beforeEnemies hook for this
        // no-op observer; it does not claim the full composite slot footprint.
        int slot = F8Enemies.IndexOf(owner);
        FailIf(slot!=0,"Scratch fixture requires its declared controller slot0.");
        // Preserve the followers' physical order when this fixture also
        // stages their independently dispatched source handlers.
        foreach (var follower in _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>()
            .OrderByDescending(follower => F8Enemies.IndexOf(follower)))
        {
            int followerSlot = F8Enemies.IndexOf(follower);
            F8Enemies.Release(follower);
            F8Enemies.Bind(follower, followerSlot + 1);
        }
        F8Enemies.Release(owner);
        _entities.EnemySlots.Bind(owner,1);
        _entities.EnemySlots.Bind(probe,0);
        _entities.AddEntity(probe);
    }
    private void F1Retain(IRoomEntity parent, bool retainPumpkinFollowers = false)
    {
        foreach (var actor in _entities.EntityAdapters<IRoomEntity>().Where(actor => !ReferenceEquals(actor, parent) &&
            (!retainPumpkinFollowers || actor is not PumpkinHeadFollowerRoomEntity)).ToArray())
            _entities.RetireEntity(actor);
    }
    // Existing combat matrices stage an already allocated body. Exercise the
    // real spawner, then isolate that body instead of waiting through the intro.
    private PumpkinHeadBossRoomEntity StagePumpkinBody(bool retainFollowers = false)
    {
        var spawner = _entities.EntityAdapters<MultipartBossSpawner>().Single();
        F1Retain(spawner);
        var frame = new RoomEntityFrame(_player, _entities.FrameCounter, false);
        spawner.UpdateFrame(frame, []);
        spawner.UpdateFrame(frame, []);
        var parent = _entities.EntityAdapters<PumpkinHeadBossRoomEntity>().Single();
        F1Retain(parent, retainFollowers);
        _entities.EnemySlots.Release(parent);
        _entities.EnemySlots.Bind(parent, 0);
        if (retainFollowers)
        {
            var followers = _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>()
                .OrderBy(follower => F8Enemies.IndexOf(follower)).ToArray();
            foreach (var follower in followers) F8Enemies.Release(follower);
            foreach (var (follower, index) in followers.Select((entity, index) => (entity, index)))
                F8Enemies.Bind(follower, index + 1);
            F1Set(parent.Node, "_ghostIntroState", 11);
            F1Set(parent.Node, "_headIntroState", 10);
        }
        // Isolated handler matrices declare their synthetic controller at $d080.
        // Preserve the actual room allocation in the separate admission proof.
        _entities.RefreshRoomObjectGraphicsOwners();
        return parent;
    }

    private void F1Fill(int free, SomariaRom native, Action? observePart = null)
    {
        // declared no-op occupied slots are high, avoiding the separate source
        // checkBPartSlotsAvailable out-of-pool scan when its last slot is free.
        foreach (int slot in Enumerable.Range(0, 16).Where(slot => !F1Parts.OccupiedSlots().Select(slot => slot.Index).Contains(slot)).Skip(free).ToArray())
        {
            var actor = new ItemPhaseValidationEntity(observePart ?? (() => { }));
            F1Parts.Bind(actor, slot); _entities.AddEntity(actor);
            int at = 0xd0c0 + slot * 256;
            native[at] = 1; native[at + 1] = 0x7f; native[at + 4] = 1;
        }
    }
    private SomariaRom F1Native(int id, int sub, int state, Vector2 point)
    {
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, (int)_player.Position.X, (int)_player.Position.Y);
        native[0xd080] = 1; native[0xd081] = (byte)id; native[0xd082] = (byte)sub; native[0xd084] = (byte)state;
        native[0xd089] = 8; native[0xd08b] = (byte)point.Y; native[0xd08d] = (byte)point.X;
        native[0xd0a9] = 8; native[0xd0a0] = 0x7f;
        native[0xffae] = 0x80; native[0xffaf] = 0xd0;
        byte[] caller = [0x16, 0xd0, 0xcd, 0x07, 0x2f, 0xc9];
        for (int i = 0; i < caller.Length; i++) native[0xc100 + i] = caller[i];
        return native;
    }
    private void F1Enemy(SomariaRom native, int slot = 0)
    {
        // other source helpers use the same scratch caller (for example setTile).
        byte bank = (byte)(0xd0 + slot);
        byte[] caller = [0x16, bank, 0xcd, 0x07, 0x2f, 0xc9];
        for (int i = 0; i < caller.Length; i++) native[0xc100 + i] = caller[i];
        native[0xcc00] = (byte)_entities.FrameCounter;
        native[0xffae] = 0x80; native[0xffaf] = bank;
        SomariaPrivate<FrontendRom>(native, "_rom").Call(0xc100, 0x0d);
    }

    [Godot.IgnoreMember]
    private void ValidatePumpkinHeadMultipartAdmissionRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x13);
        var spawner = _entities.EntityAdapters<MultipartBossSpawner>().Single();
        F1Retain(spawner);
        var frame = new RoomEntityFrame(_player, _entities.FrameCounter, false);
        spawner.UpdateFrame(frame, []);
        FailIf(_entities.EnemySlots.IndexOf(spawner) != 0, "Pumpkin fixture must preserve the placed spawner page.");
        var native = F1Native(0x78, 0, 1, spawner.Position);
        // Original group4Map13 placement precedes the staged spawner visit.
        var placement = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff, game: OracleGame.Ages);
        placement.LoadSave(_saveData);
        placement[0xcc05] = 2; placement.GeneratePlacementBuffer(); placement.ParseObjectAddress(0x66ca);
        native[0xd080] = placement[0xd080];
        FailIf(placement[0xd081] != 0x78 || _entities.EnemySlots.ReadPublishedEnabled(spawner) != placement[0xd080],
            "Pumpkin spawner must retain its actual counted placement byte before the checked child allocation.");
        native[0xcc93] = 0;
        // Keep only two free enemy pages while the original spawner is live.
        for (int index = 3; index < 16; index++)
        {
            var filler = new ItemPhaseValidationEntity(() => { });
            _entities.EnemySlots.Bind(filler, index); _entities.AddEntity(filler);
            native[0xd080 + index * 256] = 1;
        }
        F1Fill(0, native);
        spawner.UpdateFrame(frame, []); F1Enemy(native);
        FailIf(spawner.Finished || native[0xd080] == 0 || _entities.EnemySlots.ReservedCount != 14,
            "Pumpkin spawner must wait with only two free ENEMY slots, even though its own slot could be reused after deletion.");
        _entities.RetireEntity(_entities.EnemySlots.Resolve(3)!); native[0xd380] = 0;
        spawner.UpdateFrame(frame, []); F1Enemy(native);
        FailIf(!spawner.Finished || native[0xd080] != 0,
            "Pumpkin spawner must delete itself after three successful allocations.");
        var boss = _entities.Entities<PumpkinHeadBoss>().Single();
        var body = _entities.EntityAdapters<PumpkinHeadBossRoomEntity>().Single();
        var followers = _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>().OrderBy(f => f.SubId).ToArray();
        FailIf(followers.Length != 2 || _entities.EnemySlots.IndexOf(body) != 1 ||
            _entities.EnemySlots.IndexOf(followers[0]) != 2 || _entities.EnemySlots.IndexOf(followers[1]) != 3,
            "Pumpkin body, ghost and head must allocate $d180/$d280/$d380 in source order.");
        for (int sub = 1; sub <= 3; sub++)
        {
            FailIf(native[0xd081 + sub * 256] != 0x78 || native[0xd082 + sub * 256] != sub,
                $"Pumpkin native child slot {sub} identity differs.");
            var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][sub];
            FailIf(!physical.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[0xd080 + sub * 256],
                $"Pumpkin child {sub}: actual allocated byte differs from the original spawner transfer.");
        }
        for (int visit = 1; visit <= 2; visit++)
        {
            body.UpdateFrame(frame, []); F1Enemy(native, 1);
            followers[0].UpdateFrame(frame, []); F1Enemy(native, 2);
            followers[1].UpdateFrame(frame, []); F1Enemy(native, 3);
            for (int sub = 1; sub <= 3; sub++)
            {
                int address=0xd080+sub*256;
                FailIf(boss.IntroState(sub) != native[address+4],
                    $"Pumpkin visit {visit}: component {sub} state {boss.IntroState(sub):x2}/{native[address+4]:x2}.");
                var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["enemy"][sub].fields;
                FailIf(!fields.TryGetValue("visible_flags",out var flags) || Convert.ToInt32(flags)!=native[address+0x1a],
                    $"Pumpkin component {sub} actual initialized visible flags {flags}/{native[address+0x1a]}.");
                if ((native[address+0x1a]&0x80)!=0 && fields.TryGetValue("oam_flags",out var palette))
                    FailIf(Convert.ToInt32(palette)!=native[address+0x1c],
                        $"Pumpkin component {sub} actual renderer palette {palette}/{native[address+0x1c]}.");
            }
        }
        FailIf(boss.IntroState(1) != 8 || boss.IntroState(2) != 9 || boss.IntroState(3) != 9,
            "A full PART pool may stall body shadow creation, but may not stall ghost or head initialization.");
        _entities.RetireEntity(F1Parts.Resolve(0)!); native[0xd0c0] = 0;
        body.UpdateFrame(frame, []); F1Enemy(native, 1);
        FailIf(boss.IntroState(1) != 9 || native[0xd184] != 9 || F1Parts.Resolve(0) is null || native[0xd0c0] == 0,
            "The body must retry its own PART allocation without reallocating any ENEMY children.");
    }

    [Godot.IgnoreMember]
    private void ValidatePumpkinHeadExposureRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x13);
        var spawner = _entities.EntityAdapters<MultipartBossSpawner>().Single();
        F1Retain(spawner);
        var frame = new RoomEntityFrame(_player, _entities.FrameCounter, false);
        spawner.UpdateFrame(frame, []); spawner.UpdateFrame(frame, []);
        _entities.RetireEntity(spawner);
        var body = _entities.EntityAdapters<PumpkinHeadBossRoomEntity>().Single();
        var followers = _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>().OrderBy(f => f.SubId).ToArray();
        var boss = (PumpkinHeadBoss)body.Node;
        F1Set(boss, "_initialized", true); F1Set(boss, "_bodyIntroStarted", true);
        F1Set(boss, "_state", BossState.Active); F1Set(boss, "_bodyHealth", 0);
        F1Set(boss, "_bodyZFixed", 0); F1Set(boss, "_headZ", -16); F1Set(boss, "_ghostZ", 0);
        F1Set(boss, "_stompHeadZFixed", -3968); F1Set(boss, "_stompGhostZFixed", 112);
        var pos = new Vector2(120, 144);
        boss.Position = pos; F1Set(boss, "_precisePosition", pos);
        F1Set(boss, "_ghostPosition", pos); F1Set(boss, "_headPosition", pos + Vector2.Right);
        // Recreate the original related pages at the real allocation slots.
        var native = F1Native(0x78, 1, 0x0b, pos);
        int bodySlot = _entities.EnemySlots.IndexOf(body), ghostSlot = _entities.EnemySlots.IndexOf(followers[0]), headSlot = _entities.EnemySlots.IndexOf(followers[1]);
        for (int i = 0; i < 64; i++) native[0xd080 + i] = 0;
        int b = 0xd080 + bodySlot * 256, g = 0xd080 + ghostSlot * 256, h = 0xd080 + headSlot * 256;
        foreach (var (address, subId, state, health, position, z) in new[]
        {
            (b, 1, 0x0b, 0, pos, 0), (g, 2, 0x0b, 8, pos, 112), (h, 3, 0x0a, 8, pos + Vector2.Right, -3968)
        })
        {
            native[address] = 1; native[address + 1] = 0x78; native[address + 2] = (byte)subId; native[address + 4] = (byte)state;
            native[address + 0x29] = (byte)health; native.Word(address + 10, (int)position.Y * 256);
            native.Word(address + 12, (int)position.X * 256); native.Word(address + 14, z);
        }
        native[b + 0x24] = 0x78; native[b + 0x25] = 0x49;
        native[g + 0x24] = 0x78; native[g + 0x25] = 0x5e;
        native[h + 0x24] = 0xf8; native[h + 0x25] = 0x5d;
        native.Word(b + 0x16, g); native.Word(b + 0x18, h);
        native.Word(g + 0x16, b); native.Word(h + 0x16, b);
        _player.WarpTo(pos + Vector2.Left * 40, recordSafe: false);
        native.Word(0xd00c, (int)_player.PrecisePosition.X * 256); native.Word(0xd00a, (int)_player.PrecisePosition.Y * 256);
        for (int visit = 0; visit < 30; visit++)
        {
            body.UpdateFrame(frame, []); F1Enemy(native, bodySlot);
            followers[0].UpdateFrame(frame, []); F1Enemy(native, ghostSlot);
            followers[1].UpdateFrame(frame, []); F1Enemy(native, headSlot);
            foreach (var (subId, address) in new[] { (2, g), (3, h) })
            {
                FailIf(boss.NativeExposedState(subId) != native[address + 4] ||
                    boss.NativeExposedZFixed(subId) != unchecked((short)native.Word(address + 14)),
                    $"Pumpkin exposed slot {subId} visit {visit}: state {boss.NativeExposedState(subId):x2}/{native[address + 4]:x2}, Z {boss.NativeExposedZFixed(subId)}/{unchecked((short)native.Word(address + 14))}.");
            }
        }
        FailIf(boss.NativeExposedState(3) != 0x12 || boss.HeadZ != 0,
            "The original exposed-head fixture must reach its grabbable grounded state.");
        var headPhysical = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["enemy"][headSlot].fields;
        FailIf(!headPhysical.TryGetValue("visible_flags",out var headDraw) || Convert.ToInt32(headDraw)!=native[h+0x1a],
            $"Original grabbable head retains the actual state10 draw byte {headDraw}/{native[h+0x1a]}.");
        _player.WarpTo(boss.HeadPosition + Vector2.Down * 13);
        _player.Face(Vector2I.Up);
        // Enter the original admitted collision continuation of
        // checkGrabbableObjects (bank 0:$1cbb). Its stack contains the saved
        // reserved ITEM DE and the grabbable-buffer cursor; HL is the
        // already accepted detached ENEMY object. Clone geometry is tested
        // independently by TryUseBracelet below.
        byte[] pickup = [0x16, 0xd2, 0xd5, 0x26, (byte)(h >> 8), 0x2e, 0x80, 0xe5, 0xc3, 0xbb, 0x1c];
        for (int i = 0; i < pickup.Length; i++) native[0xc100 + i] = pickup[i];
        SomariaPrivate<FrontendRom>(native, "_rom").Call(0xc100, 0);
        bool grabbed = followers[1].TryUseBracelet(_player, Vector2I.Zero);
        byte? enabled = _entities.EnemySlots.ReadPublishedEnabled(followers[1]);
        FailIf(!grabbed || !boss.HeadHeld || enabled != native[h] || native[h] != 3 || native[h + 4] != 2,
            $"Detached Pumpkin head must publish original checkGrabbableObjects enabled bit1: accepted {grabbed}, held {boss.HeadHeld}, enabled {enabled:x2}/{native[h]:x2}, native state {native[h + 4]:x2}.");
        followers[1].UpdateFrame(frame, []); F1Enemy(native, headSlot);
        FailIf(_entities.EnemySlots.ReadPublishedEnabled(followers[1]) != native[h],
            "Detached head's admitted grabbed visit must retain its live enabled byte.");
        FailIf(boss.NativeExplicitDrawFlags(3) != native[h+0x1a] || native[h+0x1a] != 0xc1,
            "Actual grabbed head writes visiblec1 before the held visit.");
        body.UpdateFrame(frame, []); F1Enemy(native, ghostSlot);
        FailIf(native[g+4] != 0x14 || native[g+0x1a] != 0xc2 ||
            boss.NativeExplicitDrawFlags(2)!=native[g+0x1a],
            "Ghost state13 must publish the original visiblec2.");
        // Stage the actual at-rest dispatch while the fleeing countdown
        // remains nonzero, before the next ghost handler visit.
        // Release retains the c1 source byte; the native bounce completion
        // then selects @atRest and writes c2 on its next handler visit.
        boss.ReleaseNativeHead(ObjectAngle.Right); native[h+5]=2;
        followers[1].UpdateFrame(frame, []); F1Enemy(native, headSlot);
        FailIf(boss.NativeExplicitDrawFlags(3) != native[h+0x1a] || native[h+0x1a] != 0xc1,
            "Actual released head must retain its c1 draw register.");
        boss.FinishNativeHeadBounce(); native[h+5]=3;
        followers[1].UpdateFrame(frame, []); F1Enemy(native, headSlot);
        FailIf(native[g+4]!=0x15 || native[g+0x1a]!=0xc2 ||
            boss.NativeExplicitDrawFlags(2)!=native[g+0x1a],
            "Head at-rest writes ghost state15 but must retain its c2 draw register.");
        FailIf(boss.NativeExplicitDrawFlags(3) != native[h+0x1a] || native[h+0x1a] != 0xc2,
            "Actual resting head writes c2 before state16." );
        // Declare the terminal health boundary, then dispatch the real
        // enemyBoss_dead routine with the live ghost draw byte from above.
        F1Set(boss,"_ghostHealth",0); native[g+0x29]=0;
        for (int visit=0; visit<8; visit++)
        {
            followers[0].UpdateFrame(frame, []); F1Enemy(native, ghostSlot);
            if (visit == 0)
            {
                followers[1].UpdateFrame(frame, []); F1Enemy(native, headSlot);
                FailIf(native[h] == 0 || boss.NativeExplicitDrawFlags(3) != native[h+0x1a],
                    "First ghost death visit retains the live resting head's actual c2 draw register.");
            }
            FailIf(boss.NativeExplicitDrawFlags(2) != native[g+0x1a],
                $"Ghost death flicker visit {visit} must retain the actual priority and terrain flags.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidatePumpkinHeadFollowOffsetsRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x13);
        var owner = StagePumpkinBody(retainFollowers: true);
        var boss = (PumpkinHeadBoss)owner.Node;
        var bodyPosition = new Vector2(120, 144);
        var initialHead = new Vector2(96.5f, 104.25f);
        boss.Position = bodyPosition;
        F1Set(boss, "_precisePosition", bodyPosition);
        F1Set(boss, "_initialized", true);
        F1Set(boss, "_state", BossState.Active);
        F1Set(boss, "_walkCounter", 40);
        F1Set(boss, "_stompTimer", 90);
        F1Set(boss, "_headPosition", initialHead);
        F1Set(boss, "_ghostPosition", initialHead);
        var followers = _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>()
            .OrderBy(follower => F8Enemies.IndexOf(follower)).ToArray();
        // Noncontiguous slots make the intervening observation independent
        // of the body's own movement and the later follower's visit.
        F8Enemies.Release(followers[1]); F8Enemies.Bind(followers[1], 5);
        var frame = new RoomEntityFrame(_player, _entities.FrameCounter, false);
        owner.UpdateFrame(frame, []);
        FailIf(boss.HeadPosition != initialHead || boss.GhostPosition != initialHead,
            "The body must not publish the later followers before their visits.");
        followers[0].UpdateFrame(frame, []);
        FailIf(boss.GhostPosition == initialHead || boss.HeadPosition != initialHead,
            "The earlier ghost visit must not publish the later head.");
        boss.Position = bodyPosition;
        F1Set(boss, "_angle", ObjectAngle.Down);
        F1Set(boss, "_headAngle", ObjectAngle.Down);
        var bodyAnimation = SomariaPrivate<EnemyAnimationPlayer>(boss, "_body");
        var headAnimation = SomariaPrivate<EnemyAnimationPlayer>(boss, "_head");
        foreach (int parameter in new[] { 0, 2, 4 })
        foreach (int linkY in new[] { 64, 144 })
        {
            F1Set(boss, "_headPosition", initialHead);
            F1Set(boss, "_headZ", 0);
            _player.WarpTo(new Vector2(120, linkY), recordSafe: false);
            F1Set(boss, "_stompHeadZFixed", 0x80);
            bodyAnimation.SetParameter(parameter);
            headAnimation.SetAnimation(4);
            var native = F1Native(0x78, 3, 0x0a, initialHead);
            native.Word(0xd08a, (int)(initialHead.Y * 256));
            native.Word(0xd08c, (int)(initialHead.X * 256));
            native.Word(0xd08e, 0x80); native[0xd089] = ObjectAngle.Down;
            native[0xd00b]=(byte)linkY; native[0xcc2c]=0xd0;
            native.Word(0xd096, 0xd180); native[0xd180] = 1;
            native[0xd18b] = (byte)bodyPosition.Y; native[0xd18d] = (byte)bodyPosition.X;
            native[0xd189] = ObjectAngle.Down; native[0xd1a1] = (byte)parameter;
            native.SetEnemyAnimation(0, 4);
            F1Enemy(native);
            followers[1].UpdateFrame(frame, []);
            FailIf((int)(boss.HeadPosition.X * 256) != native.Word(0xd08c) ||
                (int)(boss.HeadPosition.Y * 256) != native.Word(0xd08a) ||
                boss.FollowerNormalZFixed(3) != unchecked((short)native.Word(0xd08e)) ||
                ObjectDrawPriority.ToVisibleBucket(boss.HeadDrawPriority) != (native[0xd09a]&3),
                $"Pumpkin raw head-offset parameter {parameter}: runtime {boss.HeadPosition}, Z {boss.FollowerNormalZFixed(3)}, native {native.Word(0xd08c)}/{native.Word(0xd08a)}/{unchecked((short)native.Word(0xd08e))}.");
        }
    }

    private void F1Birth(SomariaRom native)
    {
        // State0 is admitted by the original masked walk while initialized
        // filler slots are held. This is a declared no-op filler boundary.
        native[0xcc8a] = 8; native.AdvanceParts(_entities.FrameCounter); native[0xcc8a] = 0;
    }
    private static int F1Count(SomariaRom native, int id) => Enumerable.Range(0, 16)
        .Count(slot => native[0xd0c0 + slot * 256] != 0 && native[0xd0c1 + slot * 256] == id);

    [Godot.IgnoreMember]
    private void ValidateRemainingPartAdmissionRom()
    {
        CompareHeadThwompAdmissionRom();
        ComparePumpkinAdmissionRom();
        CompareLegacyBossDeathAdmissionRom();
        CompareShadowBatchAdmissionRom();
        CompareBossShadowAdmissionRom();
        CompareOptionalPartAdmissionRom();
        CompareFountainHeartAdmissionRom();
        CompareMaplePartAdmissionRom();
        ComparePickupPartAdmissionRom();
        ReinitializeGameplayForValidation();
        GD.Print("Validated remaining F1 checked PART callers, counted/partial/atomic batches, retry boundaries and native side effects.");
    }

    private void CompareHeadThwompAdmissionRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (string mode in new[] { "bomb", "fireball", "circular", "boulder" })
        foreach (int free in mode == "bomb" ? new[] { 0, 1, 2 } : new[] { 0, 1 })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x2b);
            _inventory.SetScriptedEquippedItems(0, 0); _player.WarpTo(new(16, 160)); _player.BeginCutsceneControl();
            var parent = _entities.EntityAdapters<HeadThwompBossRoomEntity>().Single();
            var boss = (HeadThwompBoss)parent.Node; F1Retain(parent);
            F1Set(boss, "_initialized", true); boss.Position = new(80, 72);
            _runtimeState.SetWramByte(0xcc00, 1);
            _saveData.WriteField("wPlaytimeCounter", 1);
            int state = mode switch { "bomb" => 9, "fireball" => 0x0d, "circular" => 0x0e, _ => 0x0f };
            F1Set(boss, "_state", mode switch { "bomb" => HeadThwompState.Spinning, "fireball" => HeadThwompState.Green,
                "circular" => HeadThwompState.Blue, _ => HeadThwompState.Purple });
            int counter = mode switch { "bomb" => 100, "fireball" => 65, "circular" => 1, _ => 113 };
            F1Set(boss, "_phase", mode == "boulder" ? 2 : 1); F1Set(boss, "_counter", counter);
            F1Set(boss, "_spinDelay", 2); F1Set(boss, "_projectileCounter", 81);
            if (mode == "bomb")
            {
                var prediction = new OracleRandom(); prediction.RestoreState(_random.CaptureState());
                while (true) { var seed = prediction.CaptureState(); if ((prediction.Next().Value & 7) == 0) { _random.RestoreState(seed); break; } }
            }
            var native = F1Native(0x79, 0, state, boss.Position); F1Fill(free, native);
            native[0xd085] = (byte)(mode == "boulder" ? 2 : 1); native[0xd086] = (byte)counter;
            native[0xd0b3] = 2; native[0xd0b4] = 81; native[0xcc00] = 2;
            var before = _random.CaptureState(); _sound.ClearPlayRequestAudit();
            StepGameplayUpdates(1, Vector2.Zero, batched: batched); F1Enemy(native); F1Birth(native);
            int id = mode switch { "bomb" => 0x40, "fireball" => 0x39, "circular" => 0x3c, _ => 0x3b };
            int admitted = free >= (mode == "bomb" ? 2 : 1) ? 1 : 0;
            int runtime = mode == "bomb" ? _entities.EntityAdapters<HeadThwompBombDropRoomEntity>().Count() :
                mode == "boulder" ? _entities.Entities<HeadThwompBoulder>().Count : _entities.Entities<HeadThwompProjectile>().Count;
            FailIf(runtime != admitted || F1Count(native, id) != admitted || F1Parts.OccupiedSlots().Count() != 16 - free + admitted * (mode == "bomb" ? 2 : 1),
                $"Head Thwomp {mode} must preserve native checked admission and physical footprint, free={free}.");
            FailIf(_random.Calls - before.Calls != native.RandomCalls, $"Rejected {mode} must not consume child initialization RNG.");
            int cue = mode == "circular" ? SoundId.SndBeam : SoundId.SndFallInHole;
            FailIf(_sound.PlayRequestsFor(cue) != native.Sounds.Count(sound => sound == cue), "Head Thwomp attack cue must require successful admission.");
            if (mode == "bomb")
                FailIf(F1Count(native, 1) != admitted || _entities.Entities<ItemDropEffect>().Count != admitted,
                    "Head Thwomp's Bomb pickup and physics helper must occupy separate live PART slots.");
            F1Set(boss, "_state", HeadThwompState.WaitingForLink);
            void ComparePair()
            {
                if (mode != "bomb" || admitted == 0) return;
                var fillers = F1Parts.OccupiedSlots().Where(pair => pair.Entity is ItemPhaseValidationEntity).Select(pair => pair.Index).ToArray();
                foreach (int slot in fillers) native[0xd0c0 + slot * 256] = 0;
                native.AdvanceParts(_entities.FrameCounter);
                foreach (int slot in fillers) native[0xd0c0 + slot * 256] = 1;
                FailIf(_entities.EntityAdapters<HeadThwompBombDropRoomEntity>().Count() != F1Count(native, 0x40) ||
                    _entities.Entities<ItemDropEffect>().Count != F1Count(native, 1),
                    "Bomb helper landing/deletion must release its own slot while leaving its pickup independently live.");
                var pickup = _entities.Entities<ItemDropEffect>().Single();
                FailIf(pickup.Position != new Vector2(native[0xd0cd], native[0xd0cb]),
                    $"Bomb helper must copy its source high coordinates into the independent pickup: runtime={pickup.Position}, native={native[0xd0cd]},{native[0xd0cb]}.");
            }
            StepGameplayUpdates(3, Vector2.Zero, batched: batched, afterUpdate: ComparePair);
            FailIf(mode == "bomb" && admitted == 1 && _entities.Entities<ItemDropEffect>().Single().ElapsedFrames != 4,
                "The Bomb pickup must receive one shared PART dispatch per update independently of its helper.");
            if (mode == "bomb" && admitted == 1)
            {
                for (int update = 0; update < 120 && _entities.EntityAdapters<HeadThwompBombDropRoomEntity>().Any(); update++)
                    StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: ComparePair);
                FailIf(_entities.EntityAdapters<HeadThwompBombDropRoomEntity>().Any() || _entities.Entities<ItemDropEffect>().Count != 1,
                    "The Bomb physics helper must retire on landing without retiring or retaining an extra slot for its ordinary pickup.");
                StepGameplayUpdates(2, Vector2.Zero, batched: batched, afterUpdate: ComparePair);
            }
            _entities.Clear(); FailIf(F1Parts.OccupiedSlots().Count() != 0, "Cancellation must free both Bomb pair allocations.");
        }
    }

    private void ComparePumpkinAdmissionRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (int free in new[] { 0, 1, 2, 3 })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x13);
            _inventory.SetScriptedEquippedItems(0, 0); _player.WarpTo(new(16, 112)); _player.BeginCutsceneControl();
            var parent = StagePumpkinBody(retainFollowers: true); var boss = (PumpkinHeadBoss)parent.Node;
            F1Retain(parent, retainPumpkinFollowers: true); F1Set(boss, "_initialized", true);
            F1Set(boss, "_state", BossState.Firing); F1Set(boss, "_counter", 37); F1Set(boss, "_angle", 8);
            F1Set(boss, "_headAngle", 8); F1Set(boss, "_headFireState", 0x0c); F1Set(boss, "_headFireCounter", 1);
            F1Set(boss, "_headPosition", new Vector2(80, 72)); F1Set(boss, "_headZ", 0); F1Set(boss, "_bodyZFixed", 0);
            var native = F1Native(0x78, 3, 0x0c, new(80, 72)); native[0xd086] = 1;
            int observed = 0;
            F1Fill(free, native, () =>
            {
                observed++;
                FailIf(_sound.PlayRequestsFor(SoundId.SndVeranFairyAttack) != (free == 0 ? 0 : 1),
                    "Pumpkin Head's ENEMY firing cue must precede every physical PART observer.");
            });
            _sound.ClearPlayRequestAudit(); StepGameplayUpdates(1, Vector2.Zero, batched: batched); F1Enemy(native);
            FailIf(F1Count(native, 0x42) != (free == 0 ? 0 : 1) || observed != 16 - free,
                "Pumpkin Head must admit only the checked primary in its parent dispatch.");
            // the native ENEMY handler precedes PART; the primary and its
            // later siblings therefore initialize in this same gameplay update.
            F1Birth(native);
            F1Set(boss, "_projectileFired", true); F1Set(boss, "_counter", 10000);
            var shots = _entities.Entities<PumpkinHeadProjectile>();
            FailIf(shots.Count != free || F1Count(native, 0x42) != free || shots.Any(shot => shot.Delay != 8),
                "Pumpkin PART$42 must stop its ordered $02/$01 sibling attempts at the first allocation failure.");
            for (int slot = 0; slot < free; slot++)
            {
                var shot = (PumpkinHeadProjectile)_entities.PartSlots.Resolve(slot)!.Node;
                FailIf(shot.Angle != native[0xd0c9 + slot * 256] || native[0xd0c4 + slot * 256] != 1 || native[0xd0c6 + slot * 256] != 8,
                    $"Pumpkin siblings must initialize on birth in source slot/angle order: free={free}, slot={slot}, runtime=${shot.Angle:x2}, native=${native[0xd0c9 + slot * 256]:x2}, nativeState={native[0xd0c4 + slot * 256]}.");
            }
            FailIf(_sound.PlayRequestsFor(SoundId.SndVeranFairyAttack) != native.Sounds.Count(sound => sound == SoundId.SndVeranFairyAttack),
                "Failed Pumpkin primary allocation must skip the attack sound.");
            StepGameplayUpdates(2, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                // original initialized projectile updates, with the declared
                // inert filler reservations excluded from native execution.
                var held = Enumerable.Range(0, 16).Select(slot => 0xd0c0 + slot * 256)
                    .Where(at => native[at + 1] == 0x7f).Select(at => (At: at, Enabled: native[at])).ToArray();
                foreach (var row in held) native[row.At] = 0;
                native.AdvanceParts(_entities.FrameCounter);
                foreach (var row in held) native[row.At] = row.Enabled;
                foreach (var shot in shots)
                {
                    int slot = F1Parts.OccupiedSlots().Single(pair => pair.Entity.Node == shot).Index;
                    FailIf(shot.Delay != native[0xd0c6 + slot * 256], "Pumpkin's post-birth counter must advance on the same native updates.");
                }
            });
            FailIf(shots.Any(shot => shot.Delay != 6), "Every admitted Pumpkin projectile must continue advancing without unpooled siblings.");
            foreach (var shot in shots)
                _entities.RetireEntity(F1Parts.OccupiedSlots().Single(pair => pair.Entity.Node == shot).Entity);
            // partDelete clears all $40 bytes; merely clearing enabled would
            // leave a stale state1 and suppress the next primary's setup.
            for (int slot = 0; slot < free; slot++)
                for (int offset = 0; offset < 0x40; offset++) native[0xd0c0 + slot * 256 + offset] = 0;
            F1Set(boss, "_projectileFired", false); F1Set(boss, "_counter", 37);
            F1Set(boss, "_headFireState", 0x0c); F1Set(boss, "_headFireCounter", 1);
            native[0xd084] = 0x0c; native[0xd086] = 1; observed = 0;
            _sound.ClearPlayRequestAudit();
            StepGameplayUpdates(1, Vector2.Zero, batched: batched); F1Enemy(native); F1Birth(native);
            FailIf(observed != 16 - free || _entities.Entities<PumpkinHeadProjectile>().Count != free || F1Count(native, 0x42) != free ||
                _entities.Entities<PumpkinHeadProjectile>().Any(shot => shot.Delay != 8),
                $"Repeated firing free={free}: PART observers={observed}, runtime children={_entities.Entities<PumpkinHeadProjectile>().Count}, source={F1Count(native, 0x42)}, delays={string.Join(',', _entities.Entities<PumpkinHeadProjectile>().Select(shot => shot.Delay))}; ENEMY must precede PART.");
            _entities.Clear();
            FailIf(F1Parts.OccupiedSlots().Count() != 0, "Pumpkin cancellation must release all real PART slots.");
        }
    }
}
