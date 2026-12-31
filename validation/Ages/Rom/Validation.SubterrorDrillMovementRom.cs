
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSubterrorDrillDistanceRom() => CompareSubterrorDrillMovementRom(distance: true);
    [Godot.IgnoreMember]
    private void ValidateSubterrorDrillFractionsRom() => CompareSubterrorDrillMovementRom(distance: false);

    [Godot.IgnoreMember]
    private void ValidateSubterrorExtraGraphicsRom()
    {
        foreach (bool warm in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(actor => actor.PresentationNode is SubterrorBoss);
            F1Retain(owner);
            var boss = (SubterrorBoss)owner.Node;
            var native = new BraceletRom(_currentRoom, _player.PrecisePosition, 0, 0xff, game: OracleGame.Ages);
            native.LoadSave(_saveData);
            native[0xcc2d] = 4;
            native[0xcd00] = 8;
            native[0xd080] = 1;
            native[0xd081] = 0x72;
            native[0xd08b] = (byte)boss.Position.Y;
            native[0xd08d] = (byte)boss.Position.X;
            _runtimeState.SetField("wScrollMode", 8);
            const int cursor = 0xcc06, headers = 0xcc08;
            _entities.ObjectGraphics.ClearResidentHeaders();
            for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
            _runtimeState.SetWramByte(cursor, 6); native.SetNativeByte(cursor, 6);
            if (warm)
            {
                _runtimeState.SetWramByte(headers + 10, 0xb1);
                native.SetResidentObjectGraphics(5, 0xb1);
            }
            native.AdvanceEnemies(_entities.FrameCounter);
            var transfers = new List<byte>();
            using (var pass = _entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player))
                while (pass.MoveNext()) transfers.Add(pass.Current);
            int request = _runtimeState.FieldAddress("wEnemyIDToLoadExtraGfx");
            FailIf(native[request] != 0x72 || _runtimeState.ReadWramByte(request) != native[request] ||
                _entities.ObjectGraphics.PendingExtraGraphicsWaits() != 3 ||
                !transfers.SequenceEqual(warm ? Array.Empty<byte>() : new byte[] { 0xb1 }),
                $"Subterror state zero must load the base $b1 header and request its $b1/$b2/$b3 chain, warm={warm}.");
            Check("base initialization");
            native.RefreshObjectGraphics();
            _entities.RefreshRoomObjectGraphicsOwners();
            Check("extra graphics refresh");
            FailIf(_runtimeState.ReadWramByte(request) != native[request] || native[request] != 0,
                "The common refresh must consume Subterror's native request exactly once.");

            void Check(string phase)
            {
                FailIf(_runtimeState.ReadWramByte(cursor) != native.ReadNativeByte(cursor), $"Subterror {phase}: cursor differs.");
                for (int i = 0; i < 16; i++)
                    FailIf(_runtimeState.ReadWramByte(headers + i) != native.ReadNativeByte(headers + i),
                        $"Subterror {phase}: resident byte {i:x2}, warm={warm}.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSubterrorTransitionAnimationRom()
    {
        foreach (var (state, substate, animation) in new[]
        {
            (SubterrorState.WaitingForDoors, 1, 6),
            (SubterrorState.Digging, 0, 4),
            (SubterrorState.Drilling, 1, 7),
        })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(actor => actor.PresentationNode is SubterrorBoss);
            F1Retain(owner);
            var boss = (SubterrorBoss)owner.Node;
            boss.Position = new(120, 88); boss.Health = 20;
            F1Set(boss, "_initialized", true);
            F1Set(boss, "_state", state); F1Set(boss, "_substate", substate);
            F1Set(boss, "_dirtEnabled", false);
            boss.Animation.SetAnimation(animation);
            var native = F1Native(0x72, 0, (int)state, boss.Position);
            native[0xd085] = (byte)substate; native[0xd0a9] = 20;
            native.SetEnemyAnimation(0, animation);
            bool completed = false;
            for (int visit = 1; visit <= 120; visit++)
            {
                F1Enemy(native);
                var spawns = new List<RoomEntitySpawn>();
                boss.UpdateFrame(_player, spawns);
                FailIf((int)boss.State != native[0xd084] || boss.Substate != native[0xd085] ||
                    boss.Animation.RemainingUpdates != native[0xd0a0] || boss.AnimationParameter != native[0xd0a1],
                    $"Subterror ${((int)state):x2}:{substate}, visit {visit}: the native animation parameter must gate the next state.");
                if (boss.State == state && boss.Substate == substate) continue;
                FailIf(visit == 1 || (state == SubterrorState.WaitingForDoors ?
                    spawns.Count(s => s is RockDebrisSpawn) != 1 : spawns.Count(s => s is SubterrorDirtSpawn) != 1),
                    "Subterror must wait through its animation and create the source child on completion.");
                completed = true;
                break;
            }
            FailIf(!completed, "Subterror animation transition never completed.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSubterrorShovelHandoffRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
            var owner = _entities.EntityAdapters<SubterrorBossRoomEntity>().Single();
            F1Retain(owner);
            var boss = (SubterrorBoss)owner.Node;
            _inventory.GiveTreasure(TreasureId.Shovel, 0);
            _inventory.EquipA(TreasureId.Shovel); _inventory.EquipB(0);
            _player.WarpTo(new(80, 98)); _player.Face(Vector2I.Up);
            boss.Position = new(80, 88); boss.Health = 20; boss.Visible = false;
            F1Set(boss, "_initialized", true); F1Set(boss, "_introActive", false);
            F1Set(boss, "_state", SubterrorState.UndergroundMoving); F1Set(boss, "_substate", 0);
            F1Set(boss, "_counter1", 4); F1Set(boss, "_counter2", 120);
            F1Set(boss, "_angle", 0xff); F1Set(boss, "_dirtEnabled", false);
            var native = F1Native(0x72, 0, 0x0a, boss.Position);
            native.InitializeLinkGameplay(); native[0xd008] = 0;
            native.HostileEnemiesEnabled = true; native.HostilePartsEnabled = true;
            native[0xd085] = 0; native[0xd086] = 4; native[0xd087] = 120; native[0xd089] = 0xff;
            native[0xd0a4] = 0xf2; native[0xd0a5] = 0x69;
            native[0xd0a6] = native[0xd0a7] = 6; native[0xd0a9] = 20;

            bool hit = false, emerged = false;
            for (int visit = 1; visit <= 12; visit++)
            {
                int edge = visit == 1 ? 1 : 0;
                StepGameplayUpdates(1, Vector2.Zero, held: visit == 1 ? ["attack"] : [],
                    pressed: visit == 1 ? ["attack"] : [], batched: batched, afterUpdate: () =>
                {
                    native.UpdateGameplay(edge, edge, 0xff, _entities.FrameCounter);
                    bool pending = (native[0xd0aa] & 0x80) != 0;
                    FailIf(boss.NativeHitPending != pending || (int)boss.State != native[0xd084] ||
                        boss.Substate != native[0xd085] || boss.Counter1 != native[0xd086] ||
                        boss.Position != new Vector2(native.Word(0xd08c), native.Word(0xd08a)) / 256f ||
                        (boss.ZFixed & 0xffff) != native.Word(0xd08e),
                        $"Subterror shovel handoff visit {visit}, batch={batched}: pending={boss.NativeHitPending}/{pending}, state={(int)boss.State:x2}.{boss.Substate}/{native[0xd084]:x2}.{native[0xd085]}, Z={boss.ZFixed}/{native.Word(0xd08e)}.");
                    if (pending && !hit)
                    {
                        FailIf(boss.State != SubterrorState.UndergroundMoving || !boss.ShovelCollisionEnabled,
                            "The shovel child must contact after the same update exposes the underground target, without advancing its AI immediately.");
                        hit = true;
                    }
                    if (boss.State == SubterrorState.AboveGround)
                    {
                        FailIf(!hit || boss.ZFixed != 0 && !emerged,
                            "The next native enemy visit must start emergence before gravity moves Z.");
                        emerged = true;
                    }
                });
                if (emerged && boss.ZFixed != 0) break;
            }
            FailIf(!hit || !emerged, "Real shovel input never reached the native underground/emergence handoff.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSubterrorBombEmergenceRom()
    {
        foreach (bool secondBounce in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
            var owner = _entities.EntityAdapters<SubterrorBossRoomEntity>().Single();
            F1Retain(owner);
            var boss = (SubterrorBoss)owner.Node;
            boss.Position = new(80, 80); boss.Health = 20; boss.Visible = true;
            F1Set(boss, "_initialized", true); F1Set(boss, "_introActive", false);
            F1Set(boss, "_state", SubterrorState.AboveGround); F1Set(boss, "_substate", 0);
            F1Set(boss, "_counter1", secondBounce ? 0 : 1);
            F1Set(boss, "_speed", 0); F1Set(boss, "_angle", 0);
            F1Set(boss, "_zFixed", -0x80); F1Set(boss, "_speedZ", 0x40);
            boss.Animation.SetAnimation(5);
            var native = F1Native(0x72, 0, 0x0c, boss.Position);
            native[0xd086] = secondBounce ? (byte)0 : (byte)1;
            native[0xd090] = 0; native[0xd089] = 0;
            native[0xd0a4] = 0xf2; native[0xd0a5] = secondBounce ? (byte)0x44 : (byte)0x69;
            native[0xd0a6] = native[0xd0a7] = 6; native[0xd0a9] = 20;
            native[0xd0be] = 1;
            native.Word(0xd08e, 0xff80); native.Word(0xd094, 0x0040);
            native.SetEnemyAnimation(0, 5);
            Vector2 origin = new(76, 80);
            var sounds = _sound.AttachPlayRequestAudit();
            native.HitEnemyWithItem(0, 0x18, 4, 0x03, origin);
            owner.ApplyItemCollision(RoomEntityItemCollision.Bomb, new(origin - new Vector2(6, 6), new(12, 12)), origin, 4, []);
            Compare("bomb contact");
            FailIf(boss.Health != (secondBounce ? 16 : 20) || sounds.Requests.Count(sound => sound == SoundId.SndBossDamage) != (secondBounce ? 1 : 0),
                "Standard miniboss mode accepts a bomb on the second bounce, not while the underground mode is retained.");
            native.AdvanceEnemies(_entities.FrameCounter);
            boss.UpdateFrame(_player, []);
            Compare("next enemy visit");

            void Compare(string phase)
            {
                FailIf(boss.Health != native[0xd0a9] || boss.InvincibilityCounter != native[0xd0ab] ||
                    boss.NativeHitPending != ((native[0xd0aa] & 0x80) != 0) ||
                    boss.KnockbackAngle != native[0xd0ac] || boss.KnockbackCounter != native[0xd0ad] ||
                    (int)boss.State != native[0xd084] || boss.Substate != native[0xd085],
                    $"Subterror {phase}, secondBounce={secondBounce}: health {boss.Health}/{native[0xd0a9]}, inv {boss.InvincibilityCounter}/{native[0xd0ab]}, pending {boss.NativeHitPending}/{((native[0xd0aa] & 0x80) != 0)}, angle {boss.KnockbackAngle}/{native[0xd0ac]}, recoil {boss.KnockbackCounter}/{native[0xd0ad]}, state {(int)boss.State:x2}.{boss.Substate}/{native[0xd084]:x2}.{native[0xd085]}.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSubterrorLethalDiggingRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
        var owner = _entities.EntityAdapters<SubterrorBossRoomEntity>().Single();
        F1Retain(owner);
        var boss = (SubterrorBoss)owner.Node;
        boss.Position = new(80, 80); boss.Health = 4; boss.Visible = true;
        F1Set(boss, "_initialized", true); F1Set(boss, "_introActive", false);
        F1Set(boss, "_state", SubterrorState.Digging); F1Set(boss, "_substate", 2);
        F1Set(boss, "_counter1", 0); F1Set(boss, "_angle", 0x14); F1Set(boss, "_speed", 0x14);
        boss.Animation.SetAnimation(4);
        var native = F1Native(0x72, 0, 9, boss.Position);
        native[0xd085] = 2; native[0xd086] = 0; native[0xd089] = 0x14; native[0xd090] = 0x14;
        native[0xd09a] = 0xc2; native[0xd0a4] = 0xf2; native[0xd0a5] = 0x44;
        native[0xd0a6] = native[0xd0a7] = 6; native[0xd0a9] = 4; native[0xd0be] = 1;
        native.SetEnemyAnimation(0, 4);
        Vector2 origin = new(88, 80);
        native.HitEnemyWithItem(0, 0x0b, 4, 0x02, origin);
        var sounds = _sound.AttachPlayRequestAudit();
        FailIf(!owner.ApplyMeleeItemCollision(ItemCollisionType.ExpertPunch,
                new(origin - new Vector2(6, 6), new(12, 12)), origin, 4, []),
            "Native standard miniboss mode remains vulnerable during the digging animation.");
        FailIf(boss.IsDead || boss.Health != native[0xd0a9] || boss.Health != 0 ||
            !boss.NativeHitPending || boss.DeathControlsLocked,
            "The lethal punch must publish zero HP and JUST_HIT without early teardown.");
        int disable = _runtimeState.FieldAddress("wDisableLinkCollisionsAndMenu");
        bool retired = false;
        for (int visit = 1; visit <= 122; visit++)
        {
            native.AdvanceEnemies(_entities.FrameCounter);
            var spawns = new List<RoomEntitySpawn>();
            boss.UpdateFrame(_player, spawns);
            FailIf(boss.IsDead != (native[0xd080] == 0), $"Subterror death retirement visit {visit} differs.");
            if (boss.IsDead)
            {
                FailIf(visit != 121 || native[0xd0c1] != 4 || native[0xd0c2] != 0x72 ||
                    _entities.PartSlots.Resolve(0)?.PresentationNode is not BossDeathExplosionEffect { BossId: 0x72 },
                    "The common death clock must allocate the native boss explosion at visit 121.");
                retired = true;
                break;
            }
            FailIf(boss.Counter1 != native[0xd086] || boss.Health != native[0xd0a9] ||
                boss.NativeHitPending != ((native[0xd0aa] & 0x80) != 0) ||
                boss.InvincibilityCounter != native[0xd0ab] || boss.Visible != ((native[0xd09a] & 0x80) != 0) ||
                boss.DeathControlsLocked != (native[disable] != 0) ||
                owner.DisablesMovement || owner.DisablesItems ||
                _entities.PlayerMenusDisabled != (native[disable] != 0),
                $"Subterror death visit {visit}: counter={boss.Counter1}/{native[0xd086]}, pending={boss.NativeHitPending}/{((native[0xd0aa] & 0x80) != 0)}, inv={boss.InvincibilityCounter}/{native[0xd0ab]}, visible={boss.Visible}/{((native[0xd09a] & 0x80) != 0)}, locked={boss.DeathControlsLocked}/{native[disable]}.");
        }
        FailIf(!retired || sounds.Requests.Count(sound => sound == SoundId.SndBossDead) != 1,
            "The native boss-death sequence must finish and request its death cue once.");
    }

    [Godot.IgnoreMember]
    private void ValidateSubterrorPlanarPublicationRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool intro in new[] { false, true })
        foreach (float x in intro ? new[] { 64.25f } : new[] { 64.25f, 16.25f })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
            _inventory.SetScriptedEquippedItems(0, 0); _player.WarpTo(new(24, 112)); _player.BeginCutsceneControl();
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(actor => actor.PresentationNode is SubterrorBoss); F1Retain(owner);
            var boss = (SubterrorBoss)owner.Node;
            var placed = SharedNativeEnemyReference(_rooms, _player, 0x72);
            placed[0xcd00] = 0;
            placed.GeneratePlacementBuffer();
            var declaration = NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot)
                .PlacementInstruction(4, 0x4d, null, 0x72, 0, boss.Position);
            FailIf(declaration.Opcode != 7, "Subterror must be admitted by the original fixed enemy opcode.");
            placed.ParseObjectStream([0xf7, (byte)declaration.Flags, (byte)declaration.Id,
                (byte)declaration.SubId, (byte)declaration.Y, (byte)declaration.X, 0xff]);
            int address = 0xd080 + _entities.EnemySlots.IndexOf(owner) * 256;
            FailIf(placed[address + 1] != 0x72 || _entities.EnemySlots.ReadPublishedEnabled(owner) != placed[address],
                "Subterror actual placed enabled byte differs from clean ROM.");
            F1Set(boss, "_initialized", true); F1Set(boss, "_introActive", intro);
            F1Set(boss, "_shuttersClosed", (System.Func<bool>)(() => true));
            F1Set(boss, "_state", intro ? SubterrorState.WaitingForDoors : SubterrorState.AboveGround);
            F1Set(boss, "_substate", intro ? 0 : 2); F1Set(boss, "_counter1", 3); F1Set(boss, "_counter2", intro ? 1 : 0);
            F1Set(boss, "_dirtEnabled", false); F1Set(boss, "_speed", intro ? 0x3c : 0x14); F1Set(boss, "_angle", intro ? 0x10 : 0x18);
            boss.Position = new(x, 64.5f); boss.Health = 12;
            var native = F1Native(0x72, 0, intro ? 8 : 12, boss.Position);
            native[0xd080] = placed[address];
            native[0xd085] = intro ? (byte)0 : (byte)2; native[0xd086] = 3; native[0xd087] = intro ? (byte)1 : (byte)0;
            native[0xd089] = intro ? (byte)0x10 : (byte)0x18; native[0xd090] = intro ? (byte)0x3c : (byte)0x14;
            native[0xd0a9] = 12; native[0xcc93] = 0;
            native.Word(0xd08a, 0x4080); native.Word(0xd08c, (int)(x * 256));
            byte[] scratch = new byte[4];
            var probe = new PartMovementScratchProbe(() =>
            {
                for (int i = 0; i < 4; i++) scratch[i] = _runtimeState.ReadWramByte(0xcec0 + i);
            });
            _entities.EnemySlots.Bind(probe, 15); _entities.AddEntity(probe);
            int update = 0;
            StepGameplayUpdates(3, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                F1Enemy(native); update++;
                FailIf(_entities.EnemySlots.ReadPublishedEnabled(owner) != native[0xd080] ||
                    boss.Position != new Vector2(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f) ||
                    (int)boss.State != native[0xd084] || boss.Substate != native[0xd085] || boss.Counter1 != native[0xd086] ||
                    Enumerable.Range(0, 4).Any(i => scratch[i] != native[0xcec0 + i]),
                    $"Subterror intro={intro} x={x}, visit={update}: port={boss.Position}/${(int)boss.State:x2}.{boss.Substate}/counter{boss.Counter1}/scratch{string.Join(',', scratch)}; source=({native.Word(0xd08c):x4},{native.Word(0xd08a):x4})/${native[0xd084]:x2}.{native[0xd085]}/counter{native[0xd086]}/scratch{string.Join(',', Enumerable.Range(0,4).Select(i => native[0xcec0+i]))}.");
            });
            FailIf(!intro && boss.State != SubterrorState.Digging, "Roaming's terminal counter visit must retain its last planar step before digging.");
            _entities.Clear();
        }
    }

    private void CompareSubterrorDrillMovementRom(bool distance)
    {
        foreach (bool batched in new[] { false, true })
        foreach (var test in distance
            ? new[] { (X: 80, Y: 81, Drill: false), (X: 76, Y: 77, Drill: false), (X: 88, Y: 65, Drill: false), (X: 87, Y: 65, Drill: true) }
            : new[] { (X: 80, Y: 65, Drill: true) })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x4d);
            _inventory.SetScriptedEquippedItems(0, 0);
            _player.WarpTo(new(test.X, test.Y)); _player.BeginCutsceneControl();
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(actor => actor.PresentationNode is SubterrorBoss);
            F1Retain(owner);
            var boss = (SubterrorBoss)owner.Node;
            // declare the already-underground state boundary, retaining the
            // imported miniboss room and real application/ENEMY dispatch.
            // SPEED_80 moving down adds $0080 before the distance gate.
            boss.Position = new(64.25f, 64.5f); boss.Health = 12;
            F1Set(boss, "_initialized", true); F1Set(boss, "_introActive", false);
            F1Set(boss, "_state", SubterrorState.UndergroundMoving); F1Set(boss, "_substate", 1);
            F1Set(boss, "_counter1", 30); F1Set(boss, "_counter2", 1);
            F1Set(boss, "_speed", 0x14); F1Set(boss, "_angle", 0x10); F1Set(boss, "_dirtEnabled", false);
            var native = F1Native(0x72, 0, 0x0a, boss.Position);
            native[0xd085] = 1; native[0xd086] = 30; native[0xd087] = 1;
            native[0xd089] = 0x10; native[0xd090] = 0x14; native[0xd0a9] = 12;
            native.Word(0xd08a, 0x4080); native.Word(0xd08c, 0x4040);
            byte[] scratch = new byte[4];
            var probe = new PartMovementScratchProbe(() =>
            {
                for (int i = 0; i < 4; i++) scratch[i] = _runtimeState.ReadWramByte(0xcec0 + i);
            });
            _entities.EnemySlots.Bind(probe, 15); _entities.AddEntity(probe);
            int update = 0;
            void Step(int count = 1) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                F1Enemy(native); update++;
                FailIf(Enumerable.Range(0, 4).Any(i => scratch[i] != native[0xcec0 + i]),
                    "Subterror underground movement must publish native velocity before the later PART/INTERACTION phases.");
                FailIf((int)boss.State != native[0xd084] || boss.Substate != native[0xd085] ||
                    boss.Counter1 != native[0xd086] || boss.Counter2 != native[0xd087] ||
                    boss.Position != new Vector2(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f),
                    $"Subterror $72 drill {(distance ? "distance" : "fraction")} Link=({test.X},{test.Y}), update={update}, batch={batched}: " +
                    $"runtime={(int)boss.State:x2}/{boss.Substate}/{boss.Counter1}/{boss.Counter2}/{boss.Position}; " +
                    $"native={native[0xd084]:x2}/{native[0xd085]}/{native[0xd086]}/{native[0xd087]}/({native.Word(0xd08c):x4},{native.Word(0xd08a):x4}).");
            });
            Step();
            FailIf((boss.State == SubterrorState.Drilling) != test.Drill,
                "Subterror $72 requires strict high-byte Manhattan distance < $18 after movement.");
            if (!distance)
            {
                FailIf(native.Word(0xd08c) != 0x5840 || native.Word(0xd08a) != 0x4800,
                    "Native Subterror drill copy must change coordinate high bytes only, retaining low X=$40.");
                Step(3);
                _dialogue.ShowGameplayMessage("Subterror drill pause", 100);
                int counter = boss.Counter2;
                StepGameplayUpdates(3, Vector2.Zero, batched: batched);
                FailIf(boss.Counter2 != counter || boss.Position != new Vector2(88.25f, 72),
                    "Paused Subterror drilling must preserve its wait and fractional coordinates.");
                _dialogue.Close(); Step();
            }
            _entities.Clear();
        }
        GD.Print($"Validated native Subterror $72 underground {(distance ? "strict Manhattan boundary" : "high-byte drill copy retaining fractions")} through split/batched application updates at a declared underground-state boundary.");
    }
}
